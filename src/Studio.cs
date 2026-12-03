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
        [STAThread] public static void Main(string[] args)
        {
            bool first;
            using (var mutex = new Mutex(true, @"Local\DeskForma.Studio.1", out first))
            {
                if (!first)
                {
                    if (!args.Contains("--startup"))
                        MessageBox.Show("桌构已在运行。右键通知区域的桌构图标可以管理桌面。", "DeskForma");
                    return;
                }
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
        Window dock;
        DesktopLayer desktop;
        bool hidden, dirty, quitting, saveFailed, rebuilding, temporaryDock;
        internal event Action<bool> SaveCompleted;
        int lastMinute = -1;
        public Studio(Application app, StateStore store, Workspace state)
        {
            this.app=app;this.store=store;State=state;
            desktopIcons=new DesktopIcons(store.WallpaperRecoveryPath);
            liveFolders=new LiveFolders(LiveFoldersRefreshed,RenameDesktopAssignment);
        }
        public void Start()
        {
            desktopIcons.Recover();
            save.Interval = TimeSpan.FromMilliseconds(450);
            save.Tick += delegate { save.Stop(); Flush(); };
            tick.Tick += delegate { Pulse(); };
            trayIcon = System.Drawing.Icon.ExtractAssociatedIcon(System.Reflection.Assembly.GetEntryAssembly().Location);
            tray = new Forms.NotifyIcon { Visible = true, Icon = trayIcon ?? System.Drawing.SystemIcons.Application, Text = "DeskForma · 桌构" };
            tray.MouseUp+=(s,e)=>{
                if(e.Button==Forms.MouseButtons.Right) app.Dispatcher.BeginInvoke(new Action(OpenTrayMenu));
            };
            tray.MouseDoubleClick+=(s,e)=>{if(e.Button==Forms.MouseButtons.Left) ToggleVisibility();};
            desktop = new DesktopLayer(() => { Arrange(); Pulse(); }, () => SetEditing(!Editing),Ambient,ToggleWallpaperPage);
            SystemEvents.DisplaySettingsChanged += DisplayChanged;
            SystemEvents.UserPreferenceChanged += PreferencesChanged;
            SystemEvents.PowerModeChanged += PowerChanged;
            app.SessionEnding += (s,e) => { if (!Flush()) e.Cancel = true; };
            app.Exit += delegate { Dispose(); };
            Rebuild();
            if(store.OfferAmbientEntry && !State.Current.Tiles.Any(tile=>tile.Kind==Kind.AmbientEntry))
            {
                var launcher=Tile.New(Kind.AmbientEntry,0,0);
                if(PlaceAmbientEntry(launcher)) {State.Current.Tiles.Add(launcher);Rebuild();}
            }
            Changed();
            if (!String.IsNullOrEmpty(store.Notice)) Tell(store.Notice);
            if (!desktop.HotKeyReady) Tell("Ctrl+Alt+D 已被占用。可从托盘编辑。");
            if (State.WelcomePending)
                app.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,new Action(ShowWelcome));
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
            if(pageTransition!=null || pageDragging) FinishPageTransition();
            Grid = new Placement(State.Current);
            foreach (var tile in tiles) tile.Place();
            PositionDock(); Arrange();
            PositionPageGrip();
            if (ambient != null) PositionAmbient(ambient);
        }
        void PositionDock()
        {
            if (dock != null)
            {
                double width=Editing ? 560 : 440;
                Grid.Fit(dock,824-width,-62,width,46);
                var layout=State.Current;
                if(layout.DockX>=0 && layout.DockY>=0)
                {
                    dock.Left=Grid.Area.Left+Math.Min(1,layout.DockX)*Math.Max(0,Grid.Area.Width-dock.Width);
                    dock.Top=Grid.Area.Top+Math.Min(1,layout.DockY)*Math.Max(0,Grid.Area.Height-dock.Height);
                }
            }
        }
        public void Changed() { dirty = true; save.Stop(); save.Start(); PruneNotices(DateTime.UtcNow); }
        internal bool SaveNow() {save.Stop();return Flush();}
        bool Flush()
        {
            if (!dirty) return true;
            try { store.Save(State); dirty = false; saveFailed = false; }
            catch (Exception ex)
            {
                if (!saveFailed) Tell("无法保存桌面：" + ex.Message);
                saveFailed = true; save.Interval = TimeSpan.FromSeconds(5); save.Start();
                if(SaveCompleted!=null) SaveCompleted(false);
                return false;
            }
            save.Interval=TimeSpan.FromMilliseconds(450);
            if(SaveCompleted!=null) SaveCompleted(true);
            return true;
        }
        void Tell(string message,bool ambientNotice=false)
        {
            if(ambientNotice) RecordNotice(message);
            if (tray != null) tray.ShowBalloonTip(5000, "DeskForma · 桌构", message, Forms.ToolTipIcon.Info);
        }
        public void Refresh(Kind kind)
        { foreach (var tile in tiles.Where(w => w.Tile.Kind == kind)) tile.Draw(); }
        public void Mutated(Kind kind) { Changed(); Refresh(kind); }
        void Arrange()
        {
            if (quitting || desktop == null || dock == null) return;
            desktop.Arrange(tiles.Select(t => t.Window).Concat(new[] { dock,pageGrip }.Where(w=>w!=null)));
            SyncWallpaperIcons();
        }
        void Rebuild()
        {
            ClearGuides();
            StopPageTransition();
            rebuilding = true;
            foreach (var tile in tiles) tile.Window.Close();
            tiles.Clear(); if (dock != null) dock.Close();
            rebuilding = false;
            UpdateFolderSources();
            Grid = new Placement(State.Current);
            foreach (var model in State.Current.Tiles)
            {
                var tile = new TileWindow(this,model); tiles.Add(tile);
                WatchClose(tile.Window);
                if (!hidden && !wallpaperPage) tile.Window.Show();
            }
            BuildDock();
            WatchClose(dock);
            SyncDock();
            SyncPageGrip();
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
            var theme=DeskTheme.For(State.Current.Theme);
            var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
            var drag=V.Handle("拖动工具栏",theme,26,26,Cursors.SizeAll);
            BindDockDrag(drag);row.Children.Add(drag);
            row.Children.Add(new FormaMark(18,theme.Accent));
            var brand = V.Text("DeskForma",15,theme.Ink); brand.FontWeight = FontWeights.SemiBold;
            brand.Margin = new Thickness(7,0,13,0); row.Children.Add(brand);
            var name=V.Text(State.Current.Name + "  ⌄",13,theme.Ink);name.MaxWidth=118;
            row.Children.Add(V.Button(name,Layouts,"切换或保存布局"));
            row.Children.Add(V.Button(V.Text("＋ 组件",13,theme.Ink),Library,"打开组件库"));
            if(Editing)
            {
                var mode=State.Current.FreePlacement ? "自由摆放" : "吸附 · "+State.Current.Gap;
                row.Children.Add(V.Button(V.Text(mode,13,theme.Ink),AlignmentOptions,"布局吸附与间距，拖动时按 Alt 临时关闭吸附",theme.Tint));
            }
            var edit=V.Button(V.Text(Editing ? "完成编辑" : "编辑桌面",13,theme.OnAccent),
                () => SetEditing(!Editing),"切换桌面编辑",theme.Accent);
            edit.Margin=new Thickness(7,0,3,0);row.Children.Add(edit);
            row.Children.Add(V.ActionIcon("\uE712","更多选项",theme.Accent,More));
            row.Children.Add(V.ActionIcon("\uE70E","收起工具栏",theme.Accent,ToggleDock));
            var frame = V.Box(row,theme.Dock,16,4);
            frame.BorderBrush=V.Brush(theme.Border);frame.BorderThickness=new Thickness(1);
            dock.Content = new Viewbox { Child = new Border { Width = Editing ? 560 : 440, Height = 46, Child = frame } };
            PositionDock();
        }
        void More()
        {
            var m = V.Menu(DeskTheme.For(State.Current.Theme));
            V.Item(m,"全屏息屏界面",Ambient);
            V.Item(m,"息屏小组件设置…",AmbientSettings);
            V.Item(m,wallpaperPage ? "返回桌面页" : "切换到纯壁纸页",ToggleWallpaperPage);
            V.Item(m,"桌面主题…",ThemePicker);
            V.Item(m,State.AlwaysShowToolbar ? "取消固定工具栏" : "固定工具栏",ToggleDockPin);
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
            var m = V.Menu(DeskTheme.For(State.Current.Theme));
            foreach (var l in State.Layouts)
            {
                var layout = l;
                V.Item(m,(layout == State.Current ? "✓  " : "") + layout.Name,() => SwitchLayout(layout));
            }
            m.Items.Add(new Separator());
            V.Item(m,"将当前布局另存为…",() => {
                var name = V.Ask("保存为新布局",State.Current.Name + " 副本");
                if (String.IsNullOrWhiteSpace(name)) return;
                State.Layouts.Add(State.Current.Copy(name)); State.Active = State.Layouts.Count-1; Changed(); Rebuild();
            }); V.Pop(m);
        }
        internal ContextMenu BuildTrayMenu()
        {
            var menu=V.Menu(DeskTheme.For(State.Current.Theme), compact:true);
            menu.MinWidth=254;
            V.Item(menu,hidden || wallpaperPage ? "显示桌面组件" : "隐藏桌面组件",ToggleVisibility);
            V.Item(menu,Editing ? "完成编辑" : "编辑桌面     Ctrl+Alt+D",()=>SetEditing(!Editing));
            V.Item(menu,dock!=null && dock.IsVisible ? "收起工具栏" : "显示工具栏",ToggleDock);
            V.Item(menu,State.AlwaysShowToolbar ? "取消固定工具栏" : "固定工具栏",ToggleDockPin);
            menu.Items.Add(new Separator());
            V.Item(menu,"切换布局…",Layouts);
            V.Item(menu,(wallpaperPage ? "返回桌面页" : "切换到纯壁纸页")+(desktop!=null && desktop.PageKeyReady ? "    Ctrl+Alt+PgDn" : ""),ToggleWallpaperPage);
            V.Item(menu,State.PageGesturesEnabled ? "关闭底边滑动翻页" : "启用底边滑动翻页",TogglePageGrip);
            V.Item(menu,"桌面主题…",ThemePicker);
            V.Item(menu,"新建收纳文件夹",NewCollection);
            V.Item(menu,"打开收纳总目录",OpenCollections);
            V.Item(menu,"组件库…",Library);
            menu.Items.Add(new Separator());
            V.Item(menu,"快速添加待办…",NewTask);
            V.Item(menu,"全屏息屏     Ctrl+Alt+L",Ambient);
            if(!State.Current.Tiles.Any(t=>t.Kind==Kind.AmbientEntry))
                V.Item(menu,"添加桌面息屏入口",()=>AddTile(Tile.New(Kind.AmbientEntry,0,0)));
            V.Item(menu,"息屏小组件设置…",AmbientSettings);
            menu.Items.Add(new Separator());
            V.Item(menu,"新手引导…",ShowWelcome);
            AddTrayPreferences(menu);
            V.Item(menu,"退出桌构",Quit);
            return menu;
        }
        void SwitchLayout(Layout layout)
        {
            Editing=false;temporaryDock=false;wallpaperPage=false;
            State.Active=State.Layouts.IndexOf(layout);Changed();Rebuild();
        }
        void SyncDock()
        {
            bool visible=!hidden && !wallpaperPage && (Editing || temporaryDock || State.AlwaysShowToolbar);
            if(visible && !dock.IsVisible) dock.Show();
            else if(!visible && dock.IsVisible) dock.Hide();
        }
        internal void ToggleDock()
        {
            if(wallpaperPage) {temporaryDock=true;SetWallpaperPage(false,false);return;}
            if(hidden) {temporaryDock=true;ToggleVisibility();return;}
            if(dock.IsVisible)
            {
                temporaryDock=false;
                if(State.AlwaysShowToolbar) {State.AlwaysShowToolbar=false;Changed();}
                if(Editing) {SetEditing(false);return;}
            }
            else temporaryDock=true;
            SyncDock();Arrange();
        }
        void ToggleDockPin()
        {
            State.AlwaysShowToolbar=!State.AlwaysShowToolbar;temporaryDock=false;
            Changed();SyncDock();Arrange();
        }
        public void SetEditing(bool value)
        {
            Editing = value; hidden = false;temporaryDock=false;wallpaperPage=false; Rebuild();
            if (value)
            {
                dock.Activate();
                desktop.RevealEditor(tiles.Select(t=>t.Window).Concat(new[]{dock}));
            }
        }
        void ToggleVisibility()
        {
            ClearGuides();
            if(wallpaperPage) {hidden=false;SetWallpaperPage(false,false);return;}
            if(pageTransition!=null || pageDragging) FinishPageTransition();
            hidden = !hidden;
            foreach (var t in tiles) { if (hidden) t.Window.Hide(); else t.Window.Show(); }
            SyncDock();
            Arrange(); Pulse();
        }
        public void Library()
        {
            StackPanel body;
            var dialog = V.Dialog("组件库",430,620,out body);
            var details = new [] {"当地时间、日期与轨道表盘","整理应用、文件、文件夹和网页","快速勾选任务，关联专注记录","专注与休息倒计时","自动保存灵感，转换为待办","月历、日期标记与当日日程","可暂停的倒计时与定点闹钟","单击桌面卡片进入全屏息屏"};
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
            if(tile.Kind==Kind.AmbientEntry && PlaceAmbientEntry(tile))
            {
                State.Current.Tiles.Add(tile);Changed();SetEditing(false);
                return;
            }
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
        bool PlaceAmbientEntry(Tile tile)
        {
            var area=Grid.Area;
            double width=tile.Width*Grid.Scale,height=tile.Height*Grid.Scale;
            var occupied=tiles.Select(t=>new Rect(t.Window.Left,t.Window.Top,t.Window.Width,t.Window.Height))
                .Concat(new[]{new Rect(dock.Left,dock.Top,dock.Width,dock.Height)}).ToArray();
            for(double y=Math.Max(Grid.OriginY,area.Top+10);y+height+10<=area.Bottom;y+=24)
                for(double x=area.Right-width-10;x>=area.Left+10;x-=24)
                {
                    var box=new Rect(x-6,y-6,width+12,height+12);
                    if(occupied.Any(r=>r.IntersectsWith(box))) continue;
                    tile.X=(x-Grid.OriginX)/Grid.Scale;tile.Y=(y-Grid.OriginY)/Grid.Scale;
                    return true;
                }
            return false;
        }
        public void Remove(Tile tile)
        {
            var confirm=tile.FolderMode==FolderMode.Collection ?
                "收纳文件会保存在本地。可从托盘的「打开收纳总目录」找到它们。" :
                "“"+tile.Title+"”及它专有的便签内容或快捷入口会从当前布局中移除。";
            if (!V.Confirm("移除组件",confirm,"移除")) return;
            State.Current.DesktopAssignments.RemoveAll(assignment=>assignment.FolderId==tile.FolderId);
            State.Current.Tiles.Remove(tile); Changed(); Rebuild();
        }
        public void NewTask()
        {
            var name = V.Ask("添加待办","");
            if (!String.IsNullOrWhiteSpace(name)) AddTask(name);
        }
        public Todo AddTask(string name,string details="")
        {
            var task=new Todo {Text=name,Details=details};
            State.Tasks.Insert(0,task);Mutated(Kind.Tasks);return task;
        }
        public void Pulse()
        {
            if (quitting) return;
            var now = DateTime.Now;
            var utc = now.ToUniversalTime();
            PruneNotices(utc);
            var reminders = State.TakeReminders(utc);
            if (reminders.Count > 0)
            {
                Tell(String.Join(Environment.NewLine,reminders.Take(3).Select(e => (e.EveryYear ? e.LastNotifiedDay : e.Day).ToString("M/d") + "  " + e.Text))
                    + (reminders.Count > 3 ? " 等 " + reminders.Count + " 项日程" : ""));
                foreach(var reminder in reminders.Take(3))
                    RecordNotice(reminder.Text,()=>State.Events.Contains(reminder));
                Changed();
            }
            var taskReminders=State.TakeTaskReminders(utc);
            if(taskReminders.Count>0)
            {
                Tell("待办提醒 · "+String.Join("、",taskReminders.Take(3).Select(t=>t.Text))
                    +(taskReminders.Count>3 ? " 等 "+taskReminders.Count+" 项" : ""));
                foreach(var reminder in taskReminders.Take(3))
                    RecordNotice("待办提醒 · "+reminder.Text,()=>State.Tasks.Contains(reminder) && !reminder.Done);
                Changed();
            }
            if (State.FinishFocus(utc))
            {
                if (!State.Muted) Tell(State.Focus.Rest ? "专注完成，可以休息了。" : "休息结束，可以开始下一次专注。",true);
                Mutated(Kind.Focus);
            }
            bool minute = lastMinute != (int)(now.Ticks / TimeSpan.TicksPerMinute);
            lastMinute = (int)(now.Ticks / TimeSpan.TicksPerMinute);
            foreach (var t in tiles) t.UpdateTime(now,minute);
            if (ambient != null && minute) UpdateAmbient(now);
            double next = 60 - now.Second - now.Millisecond/1000.0;
            var alerts = new List<string>();
            foreach (var tile in State.Alarms)
            {
                var alarm=tile.Alarm;
                if (alarm.FinishTimer(utc))
                {
                    var message=tile.Title+" · 倒计时结束";
                    alerts.Add(message);
                    if(alerts.Count<=3) RecordNotice(message,()=>State.Alarms.Contains(tile) && alarm.TimerEndUtc==DateTime.MinValue);
                }
                if (alarm.TimerEndUtc!=DateTime.MinValue) next=Math.Min(next,(alarm.TimerEndUtc-utc).TotalSeconds);
                foreach(var entry in alarm.Entries)
                {
                    if(entry.Finish(utc,TimeZoneInfo.Local))
                    {
                        var message=(String.IsNullOrWhiteSpace(entry.Note) ? tile.Title : entry.Note)+" · "+entry.TimeLabel+" 闹钟";
                        alerts.Add(message);
                        var nextRing=entry.EndUtc;
                        if(alerts.Count<=3) RecordNotice(message,()=>State.Alarms.Contains(tile) &&
                            alarm.Entries.Contains(entry) && entry.EndUtc==nextRing);
                    }
                    if(entry.Enabled) next=Math.Min(next,(entry.EndUtc-utc).TotalSeconds);
                }
            }
            if (alerts.Count>0)
            {
                Changed();
                System.Media.SystemSounds.Exclamation.Play();
                if (tray!=null) tray.ShowBalloonTip(5000,"DeskForma · 计时提醒",String.Join(Environment.NewLine,alerts.Take(3)),Forms.ToolTipIcon.Info);
                foreach(var tile in tiles.Where(w=>w.Tile.Kind==Kind.Alarm)) tile.UpdateTime(now,false);
            }
            if (!hidden && !wallpaperPage && ambient==null && desktop.DesktopVisible &&
                tiles.Any(t=>t.Tile.Kind==Kind.Alarm && t.Tile.Alarm.TimerEndUtc!=DateTime.MinValue)) next=Math.Min(next,1);
            foreach(var item in State.Events)
            {
                var alert=item.NextAlert(utc);
                if(alert.HasValue) next=Math.Min(next,(alert.Value-utc).TotalSeconds);
            }
            foreach(var task in State.Tasks.Where(t=>!t.Done && !t.Reminded && t.ReminderUtc!=DateTime.MinValue))
                next=Math.Min(next,(task.ReminderUtc-utc).TotalSeconds);
            if (State.Focus.Running)
            {
                double until = (State.Focus.EndUtc-now.ToUniversalTime()).TotalSeconds;
                next = Math.Min(next,until);
                if (!hidden && !wallpaperPage && ambient==null && desktop.DesktopVisible && tiles.Any(t=>t.Tile.Kind == Kind.Focus)) next = Math.Min(next,1);
                if (ambientFocus!=null) next=Math.Min(next,1);
            }
            if(ambientFocus!=null) ambientFocus(now);
            tick.Interval = TimeSpan.FromMilliseconds(Math.Max(80,next*1000+12)); tick.Start();
        }
        public void Quit() { if (Flush()) { quitting = true; app.Shutdown(); } }
        void Dispose()
        {
            quitting=true; save.Stop(); tick.Stop();
            if (trayMenu != null) trayMenu.IsOpen=false;
            StopPageTransition();
            desktopIcons.Release();
            liveFolders.Dispose();
            Weather.Dispose();
            SystemEvents.DisplaySettingsChanged -= DisplayChanged; SystemEvents.UserPreferenceChanged -= PreferencesChanged; SystemEvents.PowerModeChanged -= PowerChanged;
            if (desktop != null) desktop.Dispose();
            if (tray != null) { tray.Visible=false; tray.Dispose(); }
            if (trayIcon != null) trayIcon.Dispose();
        }
    }
}
