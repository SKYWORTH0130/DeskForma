using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net.Http;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Threading;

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
        public double? FeelsLike,Humidity,Wind;
        public int Code;
        public bool Day;
        public DateTime FetchedUtc;
        public WeatherHour[] Hours=new WeatherHour[0];
        public WeatherDay[] Days=new WeatherDay[0];
        public string Condition {get {return Describe(Code);}}
        public static string Describe(int code)
        {
            if(code==0) return "晴";
            if(code<=3) return code==3 ? "阴" : "多云";
            if(code<=48) return "雾";
            if((code>=71 && code<=77) || code==85 || code==86) return "雪";
            return code>=95 ? "雷雨" : "雨";
        }
        public string Degrees {get{return Temperature.ToString("0")+"°";}}
    }
    sealed class WeatherHour
    {
        public string Time;
        public double? Temperature, RainChance;
    }
    sealed class WeatherDay
    {
        public string Date;
        public double? High, Low;
        public int? Code;
    }
    sealed class WeatherService : IDisposable
    {
        sealed class CacheEntry
        {
            public DateTime Next;
            public WeatherReading Value;
            public bool Failed;
        }
        static readonly WeatherCity[] Presets={
            City("深圳",22.54,114.06),City("广州",23.13,113.26),City("北京",39.90,116.41),City("上海",31.23,121.47),
            City("杭州",30.27,120.16),City("成都",30.57,104.07),City("重庆",29.56,106.55),City("武汉",30.59,114.31),
            City("南京",32.06,118.80),City("苏州",31.30,120.59),City("西安",34.26,108.94),City("长沙",28.23,112.94),
            City("厦门",24.48,118.09),City("福州",26.07,119.30),City("天津",39.08,117.20),City("香港",22.32,114.17),
            City("澳门",22.20,113.55),City("台北",25.03,121.57),City("新加坡",1.35,103.82)
        };
        static WeatherCity City(string name,double latitude,double longitude)
        { return new WeatherCity {Name=name,Latitude=latitude,Longitude=longitude}; }
        public static IEnumerable<WeatherCity> PopularCities()
        { return Presets.Select(city=>City(city.Name,city.Latitude,city.Longitude)); }
        readonly Dictionary<string,CacheEntry> cache=new Dictionary<string,CacheEntry>();
        readonly Dispatcher dispatcher=Dispatcher.CurrentDispatcher;
        readonly HttpClient http=new HttpClient {Timeout=TimeSpan.FromSeconds(10)};
        bool disposed;
        public WeatherReading Read(WeatherCity city,Action ready,out bool failed)
        {
            failed=false;
            if(disposed || city==null) return null;
            string query=city.Query;
            CacheEntry entry;
            if(!cache.TryGetValue(query,out entry)) {entry=new CacheEntry();cache.Add(query,entry);}
            if(entry.Next<=DateTime.UtcNow)
            {
                entry.Next=DateTime.MaxValue;
                Fetch(query,entry,ready);
            }
            failed=entry.Failed;
            return entry.Value;
        }
        async void Fetch(string query,CacheEntry entry,Action ready)
        {
            WeatherReading reading=null;
            try
            {
                var json=await http.GetStringAsync("https://api.open-meteo.com/v1/forecast?"+query+
                    "&current=temperature_2m,weather_code,is_day,apparent_temperature,relative_humidity_2m,wind_speed_10m"+
                    "&hourly=temperature_2m,precipitation_probability&daily=temperature_2m_max,temperature_2m_min,weather_code"+
                    "&timezone=auto&forecast_days=5").ConfigureAwait(false);
                reading=ParseWeather(json);
            }
            catch(Exception) {}
            Publish(entry,reading,ready);
        }
        void Publish(CacheEntry entry,WeatherReading reading,Action ready)
        {
            dispatcher.BeginInvoke(DispatcherPriority.Background,new Action(()=>{
                if(disposed) return;
                if(reading!=null) entry.Value=reading;
                entry.Failed=reading==null;
                entry.Next=DateTime.UtcNow.AddMinutes(entry.Failed ? 5 : 20);
                ready();
            }));
        }
        public void RetryFailed(WeatherCity city)
        {
            CacheEntry entry;
            if(city!=null && cache.TryGetValue(city.Query,out entry) && entry.Failed && entry.Next!=DateTime.MaxValue)
                entry.Next=DateTime.MinValue;
        }
        internal static WeatherReading ParseWeather(string json)
        {
            var data=new JavaScriptSerializer().Deserialize<Forecast>(json);
            var current=data.current;var daily=data.daily;
            var reading=new WeatherReading {Temperature=current.temperature_2m,Code=current.weather_code,Day=current.is_day==1,
                FeelsLike=current.apparent_temperature,Humidity=current.relative_humidity_2m,Wind=current.wind_speed_10m,
                High=daily.temperature_2m_max[0] ?? current.temperature_2m,Low=daily.temperature_2m_min[0] ?? current.temperature_2m,
                FetchedUtc=DateTime.UtcNow};
            if(data.hourly!=null && data.hourly.time!=null)
            {
                var hourly=data.hourly;
                reading.Hours=hourly.time.Select((time,i)=>new WeatherHour {Time=time,
                    Temperature=At(hourly.temperature_2m,i),RainChance=At(hourly.precipitation_probability,i)})
                    .Where(h=>String.CompareOrdinal(h.Time,current.time)>=0).Take(6).ToArray();
            }
            if(daily.time!=null)
                reading.Days=daily.time.Select((day,i)=>new WeatherDay {Date=day,High=At(daily.temperature_2m_max,i),
                    Low=At(daily.temperature_2m_min,i),Code=At(daily.weather_code,i)}).ToArray();
            return reading;
        }
        static T? At<T>(T?[] values,int index) where T:struct
        { return values!=null && index<values.Length ? values[index] : null; }
        public async Task<List<WeatherCity>> Search(string name)
        {
            var local=PopularCities().Where(city=>city.Name==name.Trim() || city.Name+"市"==name.Trim()).ToList();
            if(local.Count>0) return local;
            string query=Uri.EscapeDataString(name);
            var json=await http.GetStringAsync("https://geocoding-api.open-meteo.com/v1/search?name="+query+"&count=10&language=zh&format=json");
            var data=new JavaScriptSerializer().Deserialize<SearchResults>(json);
            return (data.results ?? new Place[0]).Select(p=>new WeatherCity {
                Name=String.Join(" · ",new[]{p.name,p.admin1,p.country}.Where(s=>!String.IsNullOrEmpty(s)).Distinct()),
                Latitude=p.latitude,Longitude=p.longitude}).ToList();
        }
        public void Dispose() {disposed=true;http.Dispose();}
        public sealed class Forecast {public Current current {get;set;} public Daily daily {get;set;} public Hourly hourly {get;set;}}
        public sealed class Current
        {
            public string time {get;set;} public double temperature_2m {get;set;} public int weather_code {get;set;} public int is_day {get;set;}
            public double? apparent_temperature {get;set;} public double? relative_humidity_2m {get;set;} public double? wind_speed_10m {get;set;}
        }
        public sealed class Daily
        {
            public string[] time {get;set;} public double?[] temperature_2m_max {get;set;} public double?[] temperature_2m_min {get;set;}
            public int?[] weather_code {get;set;}
        }
        public sealed class Hourly
        {
            public string[] time {get;set;} public double?[] temperature_2m {get;set;} public double?[] precipitation_probability {get;set;}
        }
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
            if(ambientWeather!=null) ambientWeather(DateTime.Now);
        }
    }

    sealed partial class TileWindow
    {
        TextBlock weatherLine;
        Action<WeatherReading,bool> refreshWeatherDetails;
        internal void UpdateClockWeather(DateTime now)
        {
            if(weatherLine==null || !Tile.WeatherEnabled || Tile.ClockCity==null) return;
            bool failed;
            var weather=studio.Weather.Read(Tile.ClockCity,studio.WeatherUpdated,out failed);
            ShowClockWeather(weather,now,failed);
        }
        internal void ShowClockWeather(WeatherReading weather,DateTime now,bool failed=false)
        {
            if(refreshWeatherDetails!=null) refreshWeatherDetails(weather,failed);
            string city=Tile.ClockCity.Name.Split('·')[0].Trim();
            if(weather==null)
            {
                weatherLine.Text=city+(failed ? "  ·  天气暂不可用" : "  ·  正在获取天气");
                weatherLine.ToolTip=failed ? "天气接口暂无响应，桌构会自动重试。" : "正在从 Open-Meteo 获取天气。";
                if(cardArt!=null) cardArt.SetSky(now.Hour>=6 && now.Hour<18,"");
                return;
            }
            bool old=failed || DateTime.UtcNow-weather.FetchedUtc>TimeSpan.FromMinutes(40);
            string details="  "+weather.Condition+(old ? "  ·  缓存" :
                Tile.Width>=260 ? "  "+weather.Low.ToString("0")+"°–"+weather.High.ToString("0")+"°" : "");
            if(weatherLine.Text!=city+"  "+weather.Degrees+details)
            {
                weatherLine.Inlines.Clear();
                weatherLine.Inlines.Add(new Run(city+"  "));
                weatherLine.Inlines.Add(new Run(weather.Degrees) {FontWeight=FontWeights.SemiBold});
                weatherLine.Inlines.Add(new Run(details) {Foreground=V.Brush(muted),FontSize=12});
            }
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
            foreach(var preset in WeatherService.PopularCities())
                if(Tile.ClockCity==null || Tile.ClockCity.Name!=preset.Name) places.Items.Add(preset);
            places.SelectionChanged+=delegate {if(places.SelectedItem!=null) active.IsChecked=true;};
            var note=V.Text("可直接选择常用城市，也可在线搜索。",12,V.Soft);
            note.TextWrapping=TextWrapping.Wrap;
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
                    foreach(var preset in WeatherService.PopularCities())
                        if(!results.Any(result=>result.Name==preset.Name)) places.Items.Add(preset);
                    places.SelectedIndex=0;active.IsChecked=true;
                    note.Text="Open-Meteo  ·  天气数据";
                }
                catch(TaskCanceledException) {if(!closed) note.Text="在线搜索超时。仍可从「显示城市」选择常用城市。";}
                catch(HttpRequestException) {if(!closed) note.Text="在线搜索暂不可用。仍可从「显示城市」选择常用城市。";}
                catch(Exception) {if(!closed) note.Text="暂时无法读取在线城市列表。可选择常用城市。";}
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
                if(Tile.WeatherEnabled) studio.Weather.RetryFailed(Tile.ClockCity);
                studio.Changed();dialog.DialogResult=true;
            },true));
            if(dialog.ShowDialog()==true) Draw();
        }
    }
}
