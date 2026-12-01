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
using LayoutGrid = System.Windows.Controls.Grid;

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
        TextBlock ambientTime, ambientDate;
        StackPanel ambientNotices;
        readonly List<Tuple<DateTime,string>> recentNotices=new List<Tuple<DateTime,string>>();
        static readonly CultureInfo AmbientCulture=CultureInfo.GetCultureInfo("zh-CN");

        void RecordNotice(string message)
        {
            recentNotices.Insert(0,Tuple.Create(DateTime.Now,message));
            if(recentNotices.Count>8) recentNotices.RemoveAt(recentNotices.Count-1);
            if(ambient!=null) DrawAmbientNotices();
        }
        void DrawAmbientNotices()
        {
            ambientNotices.Children.Clear();
            foreach(var notice in recentNotices.Take(3))
            {
                var content=new StackPanel();
                var body=V.Text(notice.Item2.Replace(Environment.NewLine," · "),14,"#EEF1F7");
                body.TextTrimming=TextTrimming.CharacterEllipsis;
                content.Children.Add(body);
                var detail=V.Text(notice.Item1.ToString("HH:mm"),11,"#A1ADC1");
                detail.Margin=new Thickness(0,3,0,0);content.Children.Add(detail);
                var row=V.Box(content,"#10151D",9,8);
                row.Margin=new Thickness(0,0,0,5);ambientNotices.Children.Add(row);
            }
            if(recentNotices.Count==0)
                ambientNotices.Children.Add(V.Text("暂无桌构提醒",14,"#A1ADC1"));
        }
        void UpdateAmbient(DateTime now)
        {
            ambientTime.Text=now.ToString("HH:mm");
            ambientDate.Text=now.ToString("M 月 d 日    dddd",AmbientCulture);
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
        internal void OpenAmbient(List<OpenApp> apps)
        {
            var window=new Window {Title="DeskForma · 全屏息屏界面",WindowStyle=WindowStyle.None,
                ResizeMode=ResizeMode.NoResize,ShowInTaskbar=false,Topmost=true,Background=V.Brush("#050609"),
                Left=Grid.Area.Left,Top=Grid.Area.Top,Width=Grid.Area.Width,Height=Grid.Area.Height,
                WindowStartupLocation=WindowStartupLocation.Manual,Cursor=Cursors.None};
            DesktopLayer.ToolWindow(window,false);
            var display=new Grid {Background=V.Brush("#050609")};
            display.RowDefinitions.Add(new RowDefinition {Height=new GridLength(1,GridUnitType.Star)});
            display.RowDefinitions.Add(new RowDefinition {Height=GridLength.Auto});
            display.RowDefinitions.Add(new RowDefinition {Height=new GridLength(1,GridUnitType.Star)});

            var center=new Grid {Width=860,Height=516};
            center.RowDefinitions.Add(new RowDefinition {Height=new GridLength(263)});
            center.RowDefinitions.Add(new RowDefinition {Height=new GridLength(1,GridUnitType.Star)});
            var clock=new StackPanel {HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center};
            ambientTime=V.Text("",158,"#F2F4FB");ambientTime.FontFamily=V.Display;
            ambientDate=V.Text("",24,"#B2C0D4");ambientDate.HorizontalAlignment=HorizontalAlignment.Center;
            clock.Children.Add(ambientTime);clock.Children.Add(ambientDate);
            center.Children.Add(clock);

            var info=new Grid {Margin=new Thickness(0,8,0,24)};
            info.ColumnDefinitions.Add(new ColumnDefinition {Width=new GridLength(1,GridUnitType.Star)});
            info.ColumnDefinitions.Add(new ColumnDefinition {Width=new GridLength(14)});
            info.ColumnDefinitions.Add(new ColumnDefinition {Width=new GridLength(1,GridUnitType.Star)});
            info.Children.Add(AmbientPanel("正在运行",AppsPanel(apps)));
            ambientNotices=new StackPanel();
            var notices=AmbientPanel("桌构通知",ambientNotices);LayoutGrid.SetColumn(notices,2);info.Children.Add(notices);
            LayoutGrid.SetRow(info,1);center.Children.Add(info);
            var wrap=new Viewbox {Child=center,Stretch=Stretch.Uniform,StretchDirection=StretchDirection.DownOnly,
                MaxHeight=Math.Max(235,Grid.Area.Height*.84),Margin=new Thickness(24,0,24,0)};
            LayoutGrid.SetRow(wrap,1);display.Children.Add(wrap);
            var hint=V.Text("点击任意位置  /  Esc  退出",12,"#A1ADC1");
            hint.HorizontalAlignment=HorizontalAlignment.Center;hint.VerticalAlignment=VerticalAlignment.Bottom;hint.Margin=new Thickness(0,0,0,21);
            LayoutGrid.SetRow(hint,2);display.Children.Add(hint);
            window.Content=display;
            window.PreviewMouseDown+=(s,e)=>{e.Handled=true;window.Close();};
            window.PreviewKeyDown+=(s,e)=>{if(e.Key==Key.Escape) {e.Handled=true;window.Close();}};
            window.Closed+=delegate {
                SetThreadExecutionState(Continuous);
                ambient=null;ambientTime=null;ambientDate=null;ambientNotices=null;
            };
            ambient=window;UpdateAmbient(DateTime.Now);DrawAmbientNotices();
            window.Show();PositionAmbient(window);window.Activate();
            SetThreadExecutionState(Continuous|DisplayRequired);
        }

        static Border AmbientPanel(string title,UIElement content)
        {
            var column=new DockPanel();
            var label=V.Text(title,15,"#D6E0F0");label.FontWeight=FontWeights.SemiBold;label.Margin=new Thickness(0,0,0,10);
            V.DockTop(column,label);column.Children.Add(content);
            var panel=V.Box(column,"#0B0F16",15,15);
            panel.BorderBrush=V.Brush("#293141");panel.BorderThickness=new Thickness(1);
            return panel;
        }
        static UIElement AppsPanel(List<OpenApp> apps)
        {
            if(apps.Count==0) return V.Text("暂无打开的应用",14,"#A1ADC1");
            var grid=new System.Windows.Controls.Primitives.UniformGrid {Columns=2,VerticalAlignment=VerticalAlignment.Top};
            foreach(var app in apps.Take(8))
            {
                var row=new DockPanel {Margin=new Thickness(0,0,5,5)};
                var source=File.Exists(app.Path) ? Launcher.Icon(app.Path) : null;
                var icon=source==null ? (UIElement)V.Icon("\uE737",14,"#ADD0FF") : new Image {Source=source,Width=18,Height=18};
                var badge=V.Box(icon,"#1A2332",7,4);badge.Width=27;badge.Height=27;badge.Margin=new Thickness(0,0,7,0);
                row.Children.Add(badge);row.Children.Add(V.Text(app.Name,12,"#D6E0F0"));grid.Children.Add(row);
            }
            return grid;
        }
    }
}
