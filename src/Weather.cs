using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net.Http;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;

namespace DeskForma
{
    public class WeatherCity
    {
        public string Name="";
        public double Latitude,Longitude;
        internal string Query
        { get {return String.Format(CultureInfo.InvariantCulture,"latitude={0:F4}&longitude={1:F4}",Latitude,Longitude);} }
        public override string ToString() {return Name;}
    }
    sealed class WeatherReading
    {
        public double Temperature,High,Low;
        public int Code;
        public bool Day;
        public DateTime FetchedUtc;
        public string Condition
        {
            get
            {
                if(Code==0) return "晴";
                if(Code<=3) return Code==3 ? "阴" : "多云";
                if(Code<=48) return "雾";
                if((Code>=71 && Code<=77) || Code==85 || Code==86) return "雪";
                return Code>=95 ? "雷雨" : "雨";
            }
        }
        public string Degrees {get{return Temperature.ToString("0")+"°";}}
    }
    sealed class WeatherService : IDisposable
    {
        sealed class CacheEntry
        {
            public DateTime Next;
            public WeatherReading Value;
        }
        readonly Dictionary<string,CacheEntry> cache=new Dictionary<string,CacheEntry>();
        readonly HttpClient http=new HttpClient {Timeout=TimeSpan.FromSeconds(10)};
        bool disposed;
        public WeatherService()
        {
            System.Net.ServicePointManager.SecurityProtocol=System.Net.SecurityProtocolType.SystemDefault;
        }

        public WeatherReading Read(WeatherCity city,Action ready)
        {
            if(disposed || city==null) return null;
            string query=city.Query;
            CacheEntry entry;
            if(!cache.TryGetValue(query,out entry)) {entry=new CacheEntry();cache.Add(query,entry);}
            if(entry.Next<=DateTime.UtcNow)
            {
                entry.Next=DateTime.MaxValue;
                Fetch(query,entry,ready);
            }
            return entry.Value;
        }
        async void Fetch(string query,CacheEntry entry,Action ready)
        {
            try
            {
                var json=await http.GetStringAsync("https://api.open-meteo.com/v1/forecast?"+query+
                    "&current=temperature_2m,weather_code,is_day&daily=temperature_2m_max,temperature_2m_min&timezone=auto&forecast_days=1");
                entry.Value=ParseWeather(json);
                entry.Next=DateTime.UtcNow.AddMinutes(20);
            }
            catch(Exception)
            {
                entry.Next=DateTime.UtcNow.AddMinutes(5);
            }
            if(!disposed) ready();
        }
        internal static WeatherReading ParseWeather(string json)
        {
            var data=new JavaScriptSerializer().Deserialize<Forecast>(json);
            return new WeatherReading {Temperature=data.current.temperature_2m,Code=data.current.weather_code,Day=data.current.is_day==1,
                High=data.daily.temperature_2m_max[0],Low=data.daily.temperature_2m_min[0],FetchedUtc=DateTime.UtcNow};
        }
        public async Task<List<WeatherCity>> Search(string name)
        {
            string query=Uri.EscapeDataString(name);
            var json=await http.GetStringAsync("https://geocoding-api.open-meteo.com/v1/search?name="+query+"&count=10&language=zh&format=json");
            var data=new JavaScriptSerializer().Deserialize<SearchResults>(json);
            return (data.results ?? new Place[0]).Select(p=>new WeatherCity {
                Name=String.Join(" · ",new[]{p.name,p.admin1,p.country}.Where(s=>!String.IsNullOrEmpty(s)).Distinct()),
                Latitude=p.latitude,Longitude=p.longitude}).ToList();
        }
        public void Dispose() {disposed=true;http.Dispose();}
        public sealed class Forecast {public Current current {get;set;} public Daily daily {get;set;}}
        public sealed class Current {public double temperature_2m {get;set;} public int weather_code {get;set;} public int is_day {get;set;}}
        public sealed class Daily {public double[] temperature_2m_max {get;set;} public double[] temperature_2m_min {get;set;}}
        public sealed class SearchResults {public Place[] results {get;set;}}
        public sealed class Place
        {
            public string name {get;set;} public string admin1 {get;set;} public string country {get;set;}
            public double latitude {get;set;} public double longitude {get;set;}
        }
    }

    sealed partial class Studio
    {
        internal readonly WeatherService Weather=new WeatherService();
        internal void WeatherUpdated()
        {
            if(quitting) return;
            foreach(var tile in tiles.Where(item=>item.Tile.Kind==Kind.Clock)) tile.UpdateClockWeather(DateTime.Now);
        }
    }

    sealed partial class TileWindow
    {
        TextBlock weatherLine;
        internal void UpdateClockWeather(DateTime now)
        {
            if(weatherLine==null || !Tile.WeatherEnabled || Tile.ClockCity==null) return;
            var weather=studio.Weather.Read(Tile.ClockCity,studio.WeatherUpdated);
            ShowClockWeather(weather,now);
        }
        internal void ShowClockWeather(WeatherReading weather,DateTime now)
        {
            string city=Tile.ClockCity.Name.Split('·')[0].Trim();
            if(weather==null)
            {
                weatherLine.Text=city+"  ·  等待天气";
                weatherLine.ToolTip="正在获取天气。连接失败时会稍后重试。";
                if(cardArt!=null) cardArt.SetSky(now.Hour>=6 && now.Hour<18,"");
                return;
            }
            bool old=DateTime.UtcNow-weather.FetchedUtc>TimeSpan.FromMinutes(40);
            weatherLine.Text=city+"  "+weather.Degrees+"  "+weather.Condition+(old ? "  ·  缓存" :
                Tile.Width>=260 ? "  "+weather.Low.ToString("0")+"°–"+weather.High.ToString("0")+"°" : "");
            weatherLine.ToolTip="Open-Meteo · 获取于 "+weather.FetchedUtc.ToLocalTime().ToString("HH:mm");
            if(cardArt!=null) cardArt.SetSky(weather.Day,weather.Condition);
        }
        void ClockWeatherSettings()
        {
            StackPanel panel;
            var dialog=V.Dialog("时钟天气",430,400,out panel);
            var city=V.Input("");
            var active=SettingToggle("在时钟显示天气",Tile.WeatherEnabled);
            panel.Children.Add(active);V.Field(panel,"搜索城市",city);
            var places=V.Select("城市");
            if(Tile.ClockCity!=null) {places.Items.Add(Tile.ClockCity);places.SelectedIndex=0;}
            var note=V.Text("Open-Meteo  ·  天气数据",12,V.Soft);
            bool closed=false;dialog.Closed+=delegate {closed=true;};
            Button search=null;
            search=V.LineButton("搜索",async ()=>{
                string name=city.Text.Trim();
                if(name.Length<2) {note.Text="请输入至少两个字符。";return;}
                search.IsEnabled=false;
                note.Text="正在搜索城市…";
                try
                {
                    var results=await studio.Weather.Search(name);
                    if(closed) return;
                    if(results.Count==0) {note.Text="没有找到城市，可试试英文名称。";return;}
                    places.Items.Clear();
                    foreach(var result in results) places.Items.Add(result);
                    places.SelectedIndex=0;active.IsChecked=true;
                    note.Text="Open-Meteo  ·  天气数据";
                }
                catch(Exception) {if(!closed) note.Text="连接天气服务失败，请稍后再试。";}
                finally {if(!closed) search.IsEnabled=true;}
            });
            panel.Children.Add(search);V.Field(panel,"显示城市",places);
            panel.Children.Add(note);
            var actions=V.Actions();panel.Children.Add(actions);
            actions.Children.Add(V.FormButton("取消",dialog.Close,false));
            actions.Children.Add(V.FormButton("保存",()=>{
                if(active.IsChecked==true && places.SelectedItem==null) {note.Text="请选择一个城市。";return;}
                Tile.WeatherEnabled=active.IsChecked==true;
                if(places.SelectedItem!=null) Tile.ClockCity=(WeatherCity)places.SelectedItem;
                studio.Changed();dialog.DialogResult=true;
            },true));
            if(dialog.ShowDialog()==true) Draw();
        }
    }
}
