using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;
using Forms = System.Windows.Forms;

namespace DeskForma
{
    static class Program
    {
        [STAThread] public static void Main()
        {
            bool first;
            using (var mutex = new Mutex(true, @"Local\DeskForma.Studio.1", out first))
            {
                if (!first) { MessageBox.Show("桌构已在运行。右键通知区域的桌构图标可以管理桌面。", "DeskForma"); return; }
                try
                {
                    var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
                    var store = new StateStore(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DeskForma"));
                    var studio = new Studio(app,store,store.Load());
                    studio.Start(); app.Run();
                    GC.KeepAlive(studio);
                }
                catch (Exception ex) { MessageBox.Show(ex.Message, "DeskForma 启动失败", MessageBoxButton.OK, MessageBoxImage.Error); }
            }
        }
    }

    sealed partial class Studio
    {
        readonly Application app;
        readonly StateStore store;
        public readonly Workspace State;
        public Placement Grid;
        public bool Editing;
        readonly List<TileWindow> tiles = new List<TileWindow>();
        readonly DispatcherTimer save = new DispatcherTimer(), tick = new DispatcherTimer();
        Forms.NotifyIcon tray;
        System.Drawing.Icon trayIcon;
        Window dock, ambient;
        TextBlock ambientTime, ambientDate;
        DesktopLayer desktop;
        bool hidden, dirty, quitting, saveFailed, rebuilding;
        int lastMinute = -1;
        public Studio(Application app, StateStore store, Workspace state)
        { this.app = app; this.store = store; State = state; }
        public void Start()
        {
            save.Interval = TimeSpan.FromMilliseconds(450);
            save.Tick += delegate { save.Stop(); Flush(); };
            tick.Tick += delegate { Pulse(); };
            trayIcon = System.Drawing.Icon.ExtractAssociatedIcon(System.Reflection.Assembly.GetEntryAssembly().Location);
            tray = new Forms.NotifyIcon { Visible = true, Icon = trayIcon ?? System.Drawing.SystemIcons.Application, Text = "DeskForma · 桌构" };
            var menu = new Forms.ContextMenuStrip();
            menu.Items.Add("显示 / 隐藏桌面组件", null, (s,e) => ToggleVisibility());
            menu.Items.Add("编辑桌面", null, (s,e) => SetEditing(!Editing));
            menu.Items.Add("组件库", null, (s,e) => Library());
            menu.Items.Add("快速添加待办", null, (s,e) => NewTask());
            menu.Items.Add("环境时钟", null, (s,e) => Ambient());
            menu.Items.Add("退出桌构", null, (s,e) => Quit());
            tray.ContextMenuStrip = menu; tray.DoubleClick += delegate { ToggleVisibility(); };
            desktop = new DesktopLayer(() => { Arrange(); Pulse(); }, () => SetEditing(!Editing));
            SystemEvents.DisplaySettingsChanged += DisplayChanged;
            SystemEvents.UserPreferenceChanged += PreferencesChanged;
            SystemEvents.PowerModeChanged += PowerChanged;
            app.SessionEnding += (s,e) => { if (!Flush()) e.Cancel = true; };
            app.Exit += delegate { Dispose(); };
            Rebuild();
            Changed();
            if (!String.IsNullOrEmpty(store.Notice)) Tell(store.Notice);
            if (!desktop.HotKeyReady) Tell("Ctrl+Alt+D 已被占用。可从桌面工具栏或托盘编辑。");
        }
        void DisplayChanged(object sender, EventArgs e) { app.Dispatcher.BeginInvoke(new Action(Reflow)); }
        void PreferencesChanged(object sender, UserPreferenceChangedEventArgs e)
        { if (e.Category == UserPreferenceCategory.Desktop || e.Category == UserPreferenceCategory.General) DisplayChanged(sender,e); }
        void PowerChanged(object sender, PowerModeChangedEventArgs e)
        { if (e.Mode == PowerModes.Resume) app.Dispatcher.BeginInvoke(new Action(Pulse)); }
        void Reflow()
        {
            if (quitting) return;
            ClearGuides();
            Grid = new Placement(State.Current);
            foreach (var tile in tiles) tile.Place();
            PositionDock(); Arrange();
        }
        void PositionDock()
        {
            if (dock != null)
            {
                double width=Editing ? 560 : 440;
                Grid.Fit(dock,824-width,-62,width,46);
            }
        }
        public void Changed() { dirty = true; save.Stop(); save.Start(); }
        bool Flush()
        {
            if (!dirty) return true;
            try { store.Save(State); dirty = false; saveFailed = false; return true; }
            catch (Exception ex)
            {
                if (!saveFailed) Tell("无法保存桌面：" + ex.Message);
                saveFailed = true; save.Interval = TimeSpan.FromSeconds(5); save.Start(); return false;
            }
        }
        void Tell(string message)
        { if (tray != null) tray.ShowBalloonTip(5000, "DeskForma · 桌构", message, Forms.ToolTipIcon.Info); }
        public void Refresh(Kind kind)
        { foreach (var tile in tiles.Where(w => w.Tile.Kind == kind)) tile.Draw(); }
        public void Mutated(Kind kind) { Changed(); Refresh(kind); }
        void Arrange()
        {
            if (quitting || desktop == null || dock == null) return;
            desktop.Arrange(tiles.Select(t => t.Window).Concat(new[] { dock }));
        }
        void Rebuild()
        {
            ClearGuides();
            rebuilding = true;
            foreach (var tile in tiles) tile.Window.Close();
            tiles.Clear(); if (dock != null) dock.Close();
            rebuilding = false;
            Grid = new Placement(State.Current);
            foreach (var model in State.Current.Tiles)
            {
                var tile = new TileWindow(this,model); tiles.Add(tile);
                WatchClose(tile.Window);
                if (!hidden) tile.Window.Show();
            }
            BuildDock();
            WatchClose(dock);
            if (!hidden) dock.Show();
            Arrange(); Pulse();
        }
        void WatchClose(Window window)
        {
            window.Closing += (s,e) => {
                if (quitting || rebuilding) return;
                e.Cancel=true;
                app.Dispatcher.BeginInvoke(new Action(Quit));
            };
        }
        void BuildDock()
        {
            dock = V.Surface("DeskForma · 桌面工具栏");
            UpdateDock();
        }
        void UpdateDock()
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
            row.Children.Add(new FormaMark(18,V.Mint));
            var brand = V.Text("DeskForma",15,V.Paper); brand.FontWeight = FontWeights.SemiBold;
            brand.Margin = new Thickness(7,0,13,0); row.Children.Add(brand);
            var name=V.Text(State.Current.Name + "  ⌄",13,V.Paper);name.MaxWidth=118;
            row.Children.Add(V.Button(name,Layouts,"切换或保存布局"));
            row.Children.Add(V.Button(V.Text("＋ 组件",13,V.Paper),Library,"打开组件库"));
            if(Editing)
            {
                var mode=State.Current.FreePlacement ? "自由摆放" : "吸附 · "+State.Current.Gap;
                row.Children.Add(V.Button(V.Text(mode,13,V.Mint),AlignmentOptions,"布局吸附与间距，拖动时按 Alt 临时关闭吸附","#34334D"));
            }
            var edit=V.Button(V.Text(Editing ? "完成编辑" : "编辑桌面",13,V.Ink),
                () => SetEditing(!Editing),"切换桌面编辑",V.Mint);
            edit.Margin=new Thickness(7,0,3,0);row.Children.Add(edit);
            row.Children.Add(V.ActionIcon("\uE712","更多选项",V.Paper,More));
            var frame = V.Box(row,"#FA1C1E30",16,4);
            frame.BorderBrush=V.Brush("#545271");frame.BorderThickness=new Thickness(1);
            dock.Content = new Viewbox { Child = new Border { Width = Editing ? 560 : 440, Height = 46, Child = frame } };
            PositionDock();
        }
        void More()
        {
            var m = V.Menu();
            V.Item(m,"环境时钟",Ambient);
            V.Item(m,"专注记录",FocusHistory);
            V.Item(m,State.Muted ? "开启专注通知" : "静音专注通知",() => { State.Muted = !State.Muted; Changed(); });
            foreach (var s in Forms.Screen.AllScreens)
            {
                var screen = s;
                V.Item(m, "移至 " + screen.DeviceName + (screen.Primary ? "（主屏）" : ""), () => {
                    State.Current.Monitor = screen.DeviceName; Changed(); Reflow(); });
            }
            V.Item(m,"隐藏组件",ToggleVisibility); V.Item(m,"退出桌构",Quit); V.Pop(m);
        }
        void Layouts()
        {
            var m = V.Menu();
            foreach (var l in State.Layouts)
            {
                var layout = l;
                V.Item(m,(layout == State.Current ? "✓  " : "") + layout.Name,() => {
                    Editing = false; State.Active = State.Layouts.IndexOf(layout); Changed(); Rebuild(); });
            }
            m.Items.Add(new Separator());
            V.Item(m,"将当前布局另存为…",() => {
                var name = V.Ask("保存为新布局",State.Current.Name + " 副本");
                if (String.IsNullOrWhiteSpace(name)) return;
                State.Layouts.Add(State.Current.Copy(name)); State.Active = State.Layouts.Count-1; Changed(); Rebuild();
            }); V.Pop(m);
        }
        public void SetEditing(bool value)
        {
            Editing = value; hidden = false; Rebuild();
            if (value)
            {
                dock.Activate();
                desktop.RevealEditor(tiles.Select(t=>t.Window).Concat(new[]{dock}));
            }
        }
        void ToggleVisibility()
        {
            ClearGuides();
            hidden = !hidden;
            foreach (var t in tiles) { if (hidden) t.Window.Hide(); else t.Window.Show(); }
            if (hidden) dock.Hide(); else dock.Show();
            Arrange(); Pulse();
        }
        public void Library()
        {
            StackPanel body;
            var dialog = V.Dialog("组件库",430,510,out body);
            var details = new [] {"当地时间、日期与轨道表盘","整理应用、文件、文件夹和网页","快速勾选任务，关联专注记录","专注与休息倒计时","自动保存灵感，转换为待办","月历、日期标记与当日日程"};
            foreach (Kind k in Enum.GetValues(typeof(Kind)))
            {
                var kind = k;
                var row = new DockPanel();
                var chip = V.Box(V.Icon(Catalog.Symbol(k),18,V.Accent),V.Quiet,9,8); chip.Margin = new Thickness(0,0,12,0);
                row.Children.Add(chip);
                var plus = V.ActionIcon("\uE710","添加" + Catalog.Name(k),V.Ink,() => {
                    dialog.Close(); AddTile(Tile.New(kind,0,0)); });
                DockPanel.SetDock(plus,Dock.Right); row.Children.Add(plus);
                var labels = new StackPanel(); labels.Children.Add(V.Text(Catalog.Name(k),16,V.Ink)); labels.Children.Add(V.Text(details[(int)k],12,V.Soft));
                row.Children.Add(labels);
                var card=V.Box(row,"#FFFFFF",11,7);card.Margin=new Thickness(0,0,0,6);card.BorderThickness=new Thickness(1);card.BorderBrush=V.Brush(V.Line);
                body.Children.Add(card);
            }
            dialog.ShowDialog();
        }
        public void AddTile(Tile tile)
        {
            // Try empty grid positions on the selected screen before falling back to a staggered overlay.
            bool placed = false;
            for (double y = 0; y <= (Grid.Area.Bottom-Grid.OriginY)/Grid.Scale-tile.Height && !placed; y += 32)
                for (double x = 824-tile.Width; x >= (Grid.Area.Left-Grid.OriginX)/Grid.Scale; x -= 32)
                {
                    var r = new Rect(x-4,y-4,tile.Width+8,tile.Height+8);
                    if (!State.Current.Tiles.Any(t => r.IntersectsWith(new Rect(t.X,t.Y,t.Width,t.Height))))
                    { tile.X=x; tile.Y=y; placed=true; break; }
                }
            if (!placed) { tile.X += 24; tile.Y += 24; }
            State.Current.Tiles.Add(tile); Changed(); SetEditing(true);
        }
        public void Remove(Tile tile)
        {
            if (!V.Confirm("移除组件","“"+tile.Title+"”及它专有的便签内容或快捷入口会从当前布局中移除。","移除")) return;
            State.Current.Tiles.Remove(tile); Changed(); Rebuild();
        }
        public void NewTask()
        {
            var name = V.Ask("添加待办","");
            if (!String.IsNullOrWhiteSpace(name)) AddTask(name);
        }
        public void AddTask(string name) { State.Tasks.Insert(0,new Todo {Text=name}); Mutated(Kind.Tasks); }
        public void Pulse()
        {
            if (quitting) return;
            var now = DateTime.Now;
            var reminders = State.TakeReminders(now.ToUniversalTime());
            if (reminders.Count > 0)
            {
                Tell(String.Join(Environment.NewLine,reminders.Take(3).Select(e => e.Day.ToString("M/d") + "  " + e.Text))
                    + (reminders.Count > 3 ? " 等 " + reminders.Count + " 项日程" : ""));
                Changed();
            }
            if (State.FinishFocus(now.ToUniversalTime()))
            {
                if (!State.Muted) Tell(State.Focus.Rest ? "专注完成，可以休息了。" : "休息结束，可以开始下一次专注。");
                Mutated(Kind.Focus);
            }
            bool minute = lastMinute != (int)(now.Ticks / TimeSpan.TicksPerMinute);
            lastMinute = (int)(now.Ticks / TimeSpan.TicksPerMinute);
            foreach (var t in tiles) t.UpdateTime(now,minute);
            if (ambient != null && minute) UpdateAmbient(now);
            double next = 60 - now.Second - now.Millisecond/1000.0;
            foreach (var item in State.Events.Where(e => !e.Notified && e.Lead >= 0))
                next = Math.Min(next,(item.AlertUtc-now.ToUniversalTime()).TotalSeconds);
            if (State.Focus.Running)
            {
                double until = (State.Focus.EndUtc-now.ToUniversalTime()).TotalSeconds;
                next = Math.Min(next,until);
                if (!hidden && desktop != null && desktop.DesktopVisible && tiles.Any(t=>t.Tile.Kind == Kind.Focus)) next = Math.Min(next,1);
            }
            tick.Interval = TimeSpan.FromMilliseconds(Math.Max(80,next*1000+12)); tick.Start();
        }
        void UpdateAmbient(DateTime now)
        { ambientTime.Text=now.ToString("HH:mm"); ambientDate.Text=now.ToString("MM 月 dd 日   dddd",System.Globalization.CultureInfo.GetCultureInfo("zh-CN")); }
        void Ambient()
        {
            if (ambient != null) { ambient.Activate(); return; }
            var window = new Window { WindowStyle=WindowStyle.None,ResizeMode=ResizeMode.NoResize,Topmost=true,ShowInTaskbar=false,Background=V.Brush("#141626"),
                WindowStartupLocation=WindowStartupLocation.Manual,Left=Grid.Area.Left,Top=Grid.Area.Top,Width=Grid.Area.Width,Height=Grid.Area.Height,Title="桌构 · 环境时钟",Cursor=Cursors.None };
            DesktopLayer.ToolWindow(window,false);
            ambient = window;
            var stack = new StackPanel { HorizontalAlignment=HorizontalAlignment.Center, VerticalAlignment=VerticalAlignment.Center };
            ambientTime=V.Text("",144,V.Mint); ambientTime.FontFamily=V.Display;
            ambientDate=V.Text("",22,"#BBB8D4"); ambientDate.HorizontalAlignment=HorizontalAlignment.Center;
            stack.Children.Add(ambientTime); stack.Children.Add(ambientDate); window.Content=stack; UpdateAmbient(DateTime.Now);
            var start=Forms.Cursor.Position;
            window.MouseMove += delegate { var p=Forms.Cursor.Position; if (Math.Abs(p.X-start.X)+Math.Abs(p.Y-start.Y)>12) window.Close(); };
            window.KeyDown += delegate { window.Close(); }; window.MouseDown += delegate { window.Close(); };
            window.Closed += delegate { ambient=null; }; window.Show(); window.WindowState=WindowState.Maximized; window.Activate();
        }
        public void Quit() { if (Flush()) { quitting = true; app.Shutdown(); } }
        void Dispose()
        {
            quitting=true; save.Stop(); tick.Stop();
            SystemEvents.DisplaySettingsChanged -= DisplayChanged; SystemEvents.UserPreferenceChanged -= PreferencesChanged; SystemEvents.PowerModeChanged -= PowerChanged;
            if (desktop != null) desktop.Dispose();
            if (tray != null) { tray.Visible=false; tray.ContextMenuStrip.Dispose(); tray.Dispose(); }
            if (trayIcon != null) trayIcon.Dispose();
        }
    }
}
