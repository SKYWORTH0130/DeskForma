using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Forms = System.Windows.Forms;

namespace DeskForma
{
    sealed class OpenApp
    {
        public string Name, Path;
    }

    static class OpenApps
    {
        delegate bool Enumeration(IntPtr window,IntPtr unused);
        [DllImport("user32")] static extern bool EnumWindows(Enumeration callback,IntPtr unused);
        [DllImport("user32")] static extern bool EnumChildWindows(IntPtr parent,Enumeration callback,IntPtr unused);
        [DllImport("user32")] static extern bool IsWindowVisible(IntPtr window);
        [DllImport("user32")] static extern int GetWindowTextLength(IntPtr window);
        [DllImport("user32")] static extern uint GetWindowThreadProcessId(IntPtr window,out uint id);
        [DllImport("user32")] static extern IntPtr GetWindow(IntPtr window,uint command);
        [DllImport("user32",EntryPoint="GetWindowLongW")] static extern int GetWindowLong(IntPtr window,int index);
        [DllImport("dwmapi")] static extern int DwmGetWindowAttribute(IntPtr window,int attribute,out int value,int bytes);

        public static List<OpenApp> Snapshot()
        {
            var result=new List<OpenApp>();
            var known=new HashSet<uint>();
            uint own=(uint)Process.GetCurrentProcess().Id;
            EnumWindows(delegate(IntPtr hwnd,IntPtr unused) {
                const int extendedStyle=-20, appWindow=0x40000, toolWindow=0x80, noActivate=0x8000000;
                const uint owner=4;
                if(!IsWindowVisible(hwnd) || GetWindowTextLength(hwnd)==0) return true;
                int style=GetWindowLong(hwnd,extendedStyle);
                if((style&(toolWindow|noActivate))!=0 || ((style&appWindow)==0 && GetWindow(hwnd,owner)!=IntPtr.Zero)) return true;
                int cloak;
                if(DwmGetWindowAttribute(hwnd,14,out cloak,sizeof(int))==0 && cloak!=0) return true;
                uint id;GetWindowThreadProcessId(hwnd,out id);
                if(id==0 || id==own) return true;
                var app=Describe(id);
                if(app==null) return true;
                if(String.Equals(Path.GetFileNameWithoutExtension(app.Path),"ApplicationFrameHost",StringComparison.OrdinalIgnoreCase))
                {
                    uint host=id;
                    EnumChildWindows(hwnd,delegate(IntPtr child,IntPtr ignored) {
                        uint childId;GetWindowThreadProcessId(child,out childId);
                        if(childId==0 || childId==host) return true;
                        id=childId;
                        return false;
                    },IntPtr.Zero);
                    if(id==host) return true;
                    app=Describe(id);
                }
                if(app!=null && known.Add(id) && !result.Any(other=>other.Path==app.Path)) result.Add(app);
                return result.Count<12;
            },IntPtr.Zero);
            return result;
        }
        static OpenApp Describe(uint id)
        {
            try
            {
                using(var process=Process.GetProcessById((int)id))
                {
                    string name=process.ProcessName;
                    string filename="";
                    try
                    {
                        var module=process.MainModule;
                        if(module!=null)
                        {
                            filename=module.FileName;
                            var version=module.FileVersionInfo;
                            var label=version.ProductName;
                            if(!String.IsNullOrWhiteSpace(label)) name=label.Trim();
                        }
                    }
                    catch(System.ComponentModel.Win32Exception) {}
                    return new OpenApp {Name=name,Path=filename.Length==0 ? name : filename};
                }
            }
            catch(ArgumentException) {return null;}
            catch(InvalidOperationException) {return null;}
            catch(System.ComponentModel.Win32Exception) {return null;}
        }
    }

    sealed partial class Studio
    {
        [DllImport("kernel32")] static extern uint SetThreadExecutionState(uint flags);
        const uint Continuous=0x80000000, DisplayRequired=2;
        Window ambient;
        Action refreshAmbientNotices;
        Action<DateTime> ambientFocus,ambientWeather;
        readonly List<Action<DateTime>> ambientUpdates=new List<Action<DateTime>>();
        sealed class AmbientNotice
        {
            public DateTime CreatedUtc;
            public string Message;
            public Func<bool> IsRelevant;
        }
        readonly List<AmbientNotice> recentNotices=new List<AmbientNotice>();
        static readonly CultureInfo AmbientCulture=CultureInfo.GetCultureInfo("zh-CN");

        void RecordNotice(string message,Func<bool> isRelevant=null)
        {
            recentNotices.Insert(0,new AmbientNotice {CreatedUtc=DateTime.UtcNow,Message=message,IsRelevant=isRelevant});
            if(recentNotices.Count>8) recentNotices.RemoveAt(recentNotices.Count-1);
            if(refreshAmbientNotices!=null) refreshAmbientNotices();
        }
        void PruneNotices(DateTime utc)
        {
            if(recentNotices.RemoveAll(notice=>utc-notice.CreatedUtc>=TimeSpan.FromMinutes(5) ||
                (notice.IsRelevant!=null && !notice.IsRelevant()))>0 && refreshAmbientNotices!=null)
                refreshAmbientNotices();
        }
        void UpdateAmbient(DateTime now)
        {
            foreach(var update in ambientUpdates) update(now);
        }
        void PositionAmbient(Window window)
        {
            var screen=Forms.Screen.AllScreens.FirstOrDefault(s=>s.DeviceName==State.Current.Monitor) ?? Forms.Screen.PrimaryScreen;
            DesktopLayer.FillMonitor(window,screen);
        }

        internal void Ambient()
        {
            if(ambient!=null) {ambient.Close();return;}
            OpenAmbient(OpenApps.Snapshot());
        }
        internal void OpenAmbient(List<OpenApp> apps,AmbientOptions preview=null)
        {
            if(ambient!=null) return;
            PruneNotices(DateTime.UtcNow);
            var options=preview ?? State.AmbientLayout;
            var window=new Window {Title="DeskForma · 全屏息屏界面",WindowStyle=WindowStyle.None,
                ResizeMode=ResizeMode.NoResize,ShowInTaskbar=false,Topmost=true,Background=V.Brush("#050609"),
                Left=Grid.Area.Left,Top=Grid.Area.Top,Width=Grid.Area.Width,Height=Grid.Area.Height,
                WindowStartupLocation=WindowStartupLocation.Manual,Cursor=Cursors.None,
                UseLayoutRounding=true,SnapsToDevicePixels=true};
            DesktopLayer.ToolWindow(window,false);
            V.SetTextRendering(window);
            var display=new Grid {Background=V.Brush("#050609")};
            var center=new StackPanel {HorizontalAlignment=HorizontalAlignment.Center};
            if(options.ShowClock)
            {
                var time=V.Text("",158,"#F2F4FB");time.FontFamily=V.Display;time.FontWeight=FontWeights.Medium;
                time.HorizontalAlignment=HorizontalAlignment.Center;
                var day=V.Text("",23,"#B2C0D4");day.HorizontalAlignment=HorizontalAlignment.Center;
                var clock=new StackPanel {HorizontalAlignment=HorizontalAlignment.Center,Margin=new Thickness(0,0,0,28)};
                clock.Children.Add(time);clock.Children.Add(day);center.Children.Add(clock);
                ambientUpdates.Add(now=>{
                    time.Text=now.ToString("HH:mm");
                    day.Text=now.ToString("M 月 d 日    dddd",AmbientCulture);
                });
            }
            var widgets=AmbientWidgets(options);
            if(widgets.Length!=0)
                center.Children.Add(AmbientRows(widgets,206,14,kind=>BuildAmbientWidget(kind,apps)));
            var wrap=new Viewbox {Child=center,Stretch=Stretch.Uniform,StretchDirection=StretchDirection.DownOnly,
                HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center,
                Margin=new Thickness(26,28,26,55)};
            display.Children.Add(wrap);
            var hint=V.Text("点击任意位置  /  Esc  退出",12,"#A1ADC1");
            hint.HorizontalAlignment=HorizontalAlignment.Center;hint.VerticalAlignment=VerticalAlignment.Bottom;hint.Margin=new Thickness(0,0,0,21);
            display.Children.Add(hint);
            window.Content=display;
            window.PreviewMouseDown+=(s,e)=>{e.Handled=true;window.Close();};
            window.PreviewKeyDown+=(s,e)=>{if(e.Key==Key.Escape) {e.Handled=true;window.Close();}};
            window.Closed+=delegate {
                SetThreadExecutionState(Continuous);
                ambient=null;ambientUpdates.Clear();
                ambientFocus=null;ambientWeather=null;refreshAmbientNotices=null;
                Pulse();
            };
            ambient=window;UpdateAmbient(DateTime.Now);
            window.Show();PositionAmbient(window);window.Activate();
            SetThreadExecutionState(Continuous|DisplayRequired);
            Pulse();
        }

        Border BuildAmbientWidget(AmbientWidget kind,List<OpenApp> apps)
        {
            var column=new DockPanel();
            var title=new DockPanel {Margin=new Thickness(0,0,0,8)};
            var symbol=V.Icon(AmbientIcons[(int)kind],14,"#AFCDFF");symbol.Margin=new Thickness(0,0,7,0);
            title.Children.Add(symbol);
            var label=V.Text(AmbientNames[(int)kind],15,"#DDE9F9");label.FontWeight=FontWeights.SemiBold;
            title.Children.Add(label);V.DockTop(column,title);
            var content=new StackPanel();column.Children.Add(content);
            var card=V.Box(column,"#0C131E",18,14);
            card.BorderBrush=V.Brush("#263349");card.BorderThickness=new Thickness(1);
            System.Windows.Automation.AutomationProperties.SetName(card,AmbientNames[(int)kind]);
            if(kind==AmbientWidget.Apps)
            {
                FillAmbientApps(content,apps);
            }
            else if(kind==AmbientWidget.Notices)
            {
                refreshAmbientNotices=()=>{
                    content.Children.Clear();
                    foreach(var notice in recentNotices.Take(3))
                    {
                        var lines=notice.Message.Replace(Environment.NewLine," · ");
                        var row=new DockPanel();
                        var time=AmbientLabel(notice.CreatedUtc.ToLocalTime().ToString("HH:mm"),12,true);time.Margin=new Thickness(9,0,0,0);
                        DockPanel.SetDock(time,Dock.Right);row.Children.Add(time);
                        row.Children.Add(AmbientLabel(lines,14));
                        var message=V.Box(row,"#151E2B",8,8);message.Margin=new Thickness(0,0,0,4);
                        content.Children.Add(message);
                    }
                    if(recentNotices.Count==0) content.Children.Add(AmbientLabel("暂无桌构提醒",12,true));
                };
                refreshAmbientNotices();
            }
            else
            {
                var primary=AmbientLabel("",31);
                primary.FontFamily=V.Display;primary.FontWeight=FontWeights.SemiBold;
                var detail=AmbientLabel("",12,true);
                detail.TextWrapping=TextWrapping.Wrap;
                detail.MaxHeight=85;
                content.Children.Add(primary);content.Children.Add(detail);
                Action<DateTime> update=now=>UpdateAmbientWidget(kind,now,primary,detail);
                if(kind==AmbientWidget.Focus) ambientFocus=update;
                if(kind==AmbientWidget.Weather) ambientWeather=update;
                ambientUpdates.Add(update);
            }
            return card;
        }

        static TextBlock AmbientLabel(string text,int size,bool subtle=false)
        {return V.Text(text,size,subtle ? "#A5B4CA" : "#EFF5FF");}

        void UpdateAmbientWidget(AmbientWidget kind,DateTime now,TextBlock primary,TextBlock detail)
        {
            switch(kind)
            {
                case AmbientWidget.Time:
                    primary.Text=now.ToString("HH:mm");
                    detail.Text=now.ToString("M 月 d 日 · dddd",AmbientCulture);
                    break;
                case AmbientWidget.Calendar:
                    primary.Text=now.ToString("M月d日");
                    var lunar=LunarDate.For(now.Date);
                    var festivals=CalendarHighlights.Festivals(now.Date,lunar).ToArray();
                    var first=State.Events.FirstOrDefault(item=>item.OccursOn(now.Date));
                    string dateLabel=lunar.Month.Length>0 ? "农历"+lunar.Month+lunar.Day : now.ToString("dddd",AmbientCulture);
                    detail.Text=String.Join("\n",new[]{festivals.Length!=0 ? String.Join(" · ",festivals) : dateLabel,
                        first==null ? "" : first.Text}.Where(text=>text.Length!=0));
                    break;
                case AmbientWidget.Weather:
                    var clock=State.Current.Tiles.FirstOrDefault(t=>t.Kind==Kind.Clock && t.WeatherEnabled && t.ClockCity!=null);
                    if(clock==null) {primary.Text="—";detail.Text="请在时钟组件设置天气城市";break;}
                    bool failed;
                    var weather=Weather.Read(clock.ClockCity,WeatherUpdated,out failed);
                    primary.Text=weather==null ? "—" : weather.Degrees;
                    detail.Text=clock.ClockCity.Name.Split('·')[0].Trim()+"\n"+
                        (weather==null ? (failed ? "天气暂不可用" : "正在查询") :
                        weather.Condition+"  "+weather.Low.ToString("0")+"°–"+weather.High.ToString("0")+"°"+
                        (failed ? " · 缓存" : ""));
                    break;
                case AmbientWidget.Tasks:
                    var pending=State.Tasks.Where(task=>!task.Done).OrderByDescending(task=>task.Important)
                        .ThenBy(task=>task.Due==DateTime.MinValue ? DateTime.MaxValue : task.Due).ToArray();
                    primary.Text=pending.Length+" 项";
                    detail.Text=pending.Length==0 ? "暂无未完成待办" :
                        String.Join("\n",pending.Take(3).Select(task=>"· "+task.Text));
                    break;
                case AmbientWidget.Note:
                    var tile=State.Current.Tiles.FirstOrDefault(t=>t.Kind==Kind.Note);
                    var memo=tile==null ? null : tile.Memos.FirstOrDefault(m=>m.Id==tile.ActiveMemoId);
                    string title=memo!=null ? memo.Label : tile==null || String.IsNullOrWhiteSpace(tile.NoteTitle) ? "桌面便签" : tile.NoteTitle;
                    string body=memo!=null ? memo.Body : tile==null ? "" : tile.Note;
                    primary.FontSize=16;primary.Text=title;
                    detail.Text=String.IsNullOrWhiteSpace(body) ? "暂无便签内容" : body.Trim();
                    break;
                case AmbientWidget.Focus:
                    var focus=State.Focus;
                    int remaining=focus.SecondsLeft(now.ToUniversalTime());
                    primary.Text=String.Format("{0:00}:{1:00}",remaining/60,remaining%60);
                    detail.Text=(focus.Rest ? "休息" : "专注")+(focus.Running ? "进行中" : " · 未运行");
                    break;
            }
        }

        static void FillAmbientApps(StackPanel column,List<OpenApp> apps)
        {
            if(apps.Count==0) {column.Children.Add(AmbientLabel("暂无打开的应用",12,true));return;}
            var grid=new System.Windows.Controls.Primitives.UniformGrid {Columns=2};
            foreach(var app in apps.Take(8))
            {
                var row=new DockPanel {Margin=new Thickness(0,0,0,5)};
                var source=File.Exists(app.Path) ? Launcher.Icon(app.Path) : null;
                var icon=source==null ? (UIElement)V.Icon("\uE737",14,"#AFCDFF") : new Image {Source=source,Width=16,Height=16};
                var badge=V.Box(icon,"#192538",7,3);badge.Width=27;badge.Height=27;badge.Margin=new Thickness(0,0,7,0);
                row.Children.Add(badge);row.Children.Add(AmbientLabel(app.Name,13));grid.Children.Add(row);
            }
            column.Children.Add(grid);
        }
    }
}
