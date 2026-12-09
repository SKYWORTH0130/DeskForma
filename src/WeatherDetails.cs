using System;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace DeskForma
{
    sealed partial class TileWindow
    {
        Window weatherPage;
        void ShowWeatherForecast()
        {
            if(weatherPage!=null) {weatherPage.Activate();return;}
            StackPanel panel;
            var dialog=V.Dialog("天气预报",476,650,out panel);
            var header=new DockPanel {Margin=new Thickness(0,0,0,10)};
            var settings=V.ActionIcon("\uE713","天气设置",V.Accent,()=>{
                ClockWeatherSettings();
                if(!Tile.WeatherEnabled) dialog.Close();
            });
            DockPanel.SetDock(settings,Dock.Right);header.Children.Add(settings);
            var city=V.Text("",18,V.Ink);city.FontWeight=FontWeights.SemiBold;
            header.Children.Add(city);panel.Children.Add(header);
            var details=new StackPanel();panel.Children.Add(details);
            WeatherReading last=null;
            bool lastFailed=false;
            string lastCity=null;
            refreshWeatherDetails=(reading,failed)=>{
                string currentCity=Tile.ClockCity.Name;
                if(reading==last && failed==lastFailed && currentCity==lastCity) return;
                last=reading;lastFailed=failed;lastCity=currentCity;
                city.Text=currentCity;
                details.Children.Clear();
                if(reading==null)
                {
                    details.Children.Add(V.Text(failed ? "暂时无法获取天气。" : "正在获取预报…",14,V.Soft));
                    if(failed) details.Children.Add(V.LineButton("重试",()=>{
                        studio.Weather.RetryFailed(Tile.ClockCity);UpdateClockWeather(DateTime.Now);
                    }));
                    return;
                }
                var now=new StackPanel();
                var temp=V.Text(reading.Degrees+"  "+reading.Condition,32,theme.Ink);temp.FontFamily=V.Display;
                now.Children.Add(temp);
                var summary=V.Text("体感 "+Number(reading.FeelsLike,"°")+"    湿度 "+Number(reading.Humidity,"%")+
                    "    风速 "+Number(reading.Wind," km/h"),13,theme.Ink);
                summary.Margin=new Thickness(0,4,0,0);now.Children.Add(summary);
                details.Children.Add(V.Box(now,theme.Card,12,14));
                if(reading.Hours.Length>0)
                {
                    Caption(details,"未来 6 小时");
                    var hours=new UniformGrid {Columns=reading.Hours.Length};
                    foreach(var hour in reading.Hours)
                    {
                        var cell=new StackPanel();
                        cell.Children.Add(Center(FormatTime(hour.Time,"HH:mm"),12,V.Soft));
                        cell.Children.Add(Center(Number(hour.Temperature,"°"),17,V.Ink));
                        cell.Children.Add(Center(Number(hour.RainChance,"%"),12,V.Accent));
                        var chip=V.Box(cell,V.Quiet,8,6);
                        chip.Margin=new Thickness(1,0,1,0);hours.Children.Add(chip);
                    }
                    details.Children.Add(hours);
                    Caption(details,"百分比为降水概率",false);
                }
                if(reading.Days.Length>0)
                {
                    Caption(details,"未来五天");
                    for(int i=0;i<reading.Days.Length;i++)
                    {
                        var day=reading.Days[i];
                        var row=new UniformGrid {Columns=3,Margin=new Thickness(0,4,0,0)};
                        row.Children.Add(V.Text((i==0 ? "今天  " : "")+FormatTime(day.Date,"M/d"),13,V.Ink));
                        row.Children.Add(Center(day.Code.HasValue ? WeatherReading.Describe(day.Code.Value) : "—",13,V.Soft));
                        row.Children.Add(Center(Number(day.Low,"°")+" – "+Number(day.High,"°"),13,V.Ink));
                        details.Children.Add(V.Box(row,V.Quiet,8,6));
                    }
                }
                bool stale=failed || DateTime.UtcNow-reading.FetchedUtc>TimeSpan.FromMinutes(40);
                Caption(details,(stale ? "缓存 · " : "")+"Open-Meteo · 更新于 "+reading.FetchedUtc.ToLocalTime().ToString("HH:mm"),false);
            };
            weatherPage=dialog;
            EventHandler closePage=(s,e)=>dialog.Close();
            Window.Closed+=closePage;
            dialog.Closed+=delegate {Window.Closed-=closePage;refreshWeatherDetails=null;weatherPage=null;};
            UpdateClockWeather(DateTime.Now);
            V.ShowPage(dialog);
        }
        static string Number(double? value,string unit) {return value.HasValue ? value.Value.ToString("0")+unit : "—";}
        static string FormatTime(string value,string format)
        {
            DateTime time;
            return DateTime.TryParse(value,CultureInfo.InvariantCulture,DateTimeStyles.None,out time) ? time.ToString(format,CultureInfo.InvariantCulture) : "—";
        }
        static void Caption(Panel panel,string value,bool heading=true)
        {
            var text=V.Text(value,heading ? 14 : 11,heading ? V.Ink : V.Soft);
            text.FontWeight=heading ? FontWeights.SemiBold : FontWeights.Normal;
            text.Margin=new Thickness(0,heading ? 12 : 7,0,5);panel.Children.Add(text);
        }
    }
}
