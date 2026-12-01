using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Interop;
using System.Windows.Threading;

namespace DeskForma
{
    static class Checks
    {
        static int passed;
        delegate bool EnumProc(IntPtr hwnd,IntPtr data);
        [DllImport("user32")] static extern bool EnumWindows(EnumProc proc,IntPtr data);
        [DllImport("user32",CharSet=CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr parent,IntPtr after,string cls,string name);
        [DllImport("user32")] static extern bool IsWindowVisible(IntPtr hwnd);
        [DllImport("user32",EntryPoint="GetWindowLongW")] static extern int GetWindowLong(IntPtr hwnd,int index);
        [StructLayout(LayoutKind.Sequential)] struct NativeRect { public int Left,Top,Right,Bottom; }
        [DllImport("user32")] static extern bool GetWindowRect(IntPtr hwnd,out NativeRect rect);
        static void Check(bool condition,string title)
        {
            if(!condition) throw new Exception(title);
            Console.WriteLine("PASS  "+title);passed++;
        }
        [STAThread] public static int Main(string[] args)
        {
            string folder=Path.Combine(Path.GetTempPath(),"DeskForma-check-"+Guid.NewGuid().ToString("N"));
            try
            {
                Models(folder);
                if(args.Contains("--weather-live")) TestLiveWeather();
                if(args.Contains("--desktop")) Desktop(Path.Combine(folder,"desktop"));
                Console.WriteLine(passed+" checks passed.");return 0;
            }
            catch(Exception ex) {Console.Error.WriteLine(ex);return 1;}
            finally
            {
                if(Directory.Exists(folder))
                {
                    foreach(var file in Directory.EnumerateFiles(folder,"*",SearchOption.AllDirectories)) File.Delete(file);
                    var child=Path.Combine(folder,"desktop");if(Directory.Exists(child)) Directory.Delete(child);
                    Directory.Delete(folder);
                }
            }
        }
        static void Models(string folder)
        {
            var store=new StateStore(folder);var s=store.Load();
            Check(s.Current.Tiles.Select(t=>t.Kind).Distinct().Count()==6,"Six built-in widget types");
            s.Current.Gap=24;s.Current.FreePlacement=true;
            var copy=s.Current.Copy("Test");var folderCopy=copy.Tiles.Single(t=>t.Kind==Kind.Folder);
            Check(copy.Gap==24 && copy.FreePlacement,"Duplicated layouts retain alignment preferences");
            folderCopy.Entries[0].Name="Changed";copy.Tiles[0].X=123;
            Check(s.Current.Tiles[0].X!=123 && s.Current.Tiles.Single(t=>t.Kind==Kind.Folder).Entries[0].Name!="Changed","Layout copies are independent");
            s.Tasks.Add(new Todo {Text="准备提案"}); s.Focus.TaskId=s.Tasks[0].Id;
            var utc=new DateTime(2026,1,2,3,0,0,DateTimeKind.Utc);
            s.Focus.Toggle(utc);s.Focus.Toggle(utc.AddMinutes(3));Check(s.Focus.Remaining==1320 && !s.Focus.Running,"Pause uses elapsed wall time");
            s.Focus.Toggle(utc.AddHours(1));store.Save(s);
            var restored=store.Load();Check(restored.Focus.SecondsLeft(utc.AddHours(1).AddMinutes(2))==1200,"Running focus survives restart");
            Check(restored.Current.Gap==24 && restored.Current.FreePlacement,"Alignment preferences survive restart");
            Check(restored.FinishFocus(utc.AddDays(1)) && restored.Focus.Rest && restored.Focus.Remaining==300,"Resume after sleep enters rest");
            Check(!restored.FinishFocus(utc.AddDays(1)) && restored.Sessions.Single().TaskName=="准备提案","Exactly one linked session recorded");
            restored.Focus.Toggle(utc.AddDays(1));restored.FinishFocus(utc.AddDays(2));
            Check(!restored.Focus.Rest && restored.Sessions.Count==1,"Rest completion returns to focus without duplicate history");
            s.Current.Tiles.Single(t=>t.Kind==Kind.Note).Note="一行文字\n第二行 ✨";s.Events.Add(new Agenda {Day=DateTime.Today,Text="日程"});
            store.Save(s);var saved=store.Load();
            Check(saved.Current.Tiles.Single(t=>t.Kind==Kind.Note).Note.EndsWith("✨") && saved.Events[0].Text=="日程","Unicode note and calendar round trip");
            File.WriteAllText(Path.Combine(folder,"workspace.xml"),"<broken");var recovered=new StateStore(folder);var old=recovered.Load();
            Check(old.Tasks.Single().Text=="准备提案" && recovered.Notice.Length>0,"Corrupt primary recovers previous snapshot");
            recovered.Save(old);Check(Directory.GetFiles(folder,"*.damaged-*").Length==1 && File.Exists(Path.Combine(folder,"workspace.xml.bak")),"Recovery retains corrupt original and healthy backup");
            var path=Path.Combine(folder,"workspace.xml");
            File.WriteAllText(path,File.ReadAllText(path).Replace("<Version>5</Version>","<Version>6</Version>"));
            bool newer=false;try{store.Load();}catch(NotSupportedException){newer=true;}
            Check(newer,"Newer data version is protected");
            Check(Launcher.Web("https://example.com") && !Launcher.Web("javascript:alert(1)"),"Web entries accept HTTP(S)");
            Check(Placement.Snap(13)==16 && Placement.Snap(-13)==-16,"Grid snapping across the origin");
            var area=new Rect(-400,-100,1600,900);
            var left=new Rect(0,0,264,208);
            var near=new Rect(276,5,264,208);
            var snapped=Snapping.Move(near,area,new[]{left},16,false,true);
            Check(snapped.Bounds.X==280 && snapped.Bounds.Y==0 && snapped.X.IsGap && snapped.Y.Matched,"Drag aligns neighboring edges and keeps 16 DIP spacing");
            Check(Snapping.Move(new Rect(279,5,264,208),area,new[]{left},16,false,false).Bounds.Location==new Point(279,5),"Free positioning preserves unsnapped coordinates");
            var other=new Rect(592,0,264,208);
            var equal=Snapping.Move(new Rect(293,0,264,208),area,new[]{left,other},16,false,true);
            Check(equal.Bounds.X==296 && equal.X.Gap==32,"Moving between cards balances both gaps");
            var resized=Snapping.Move(new Rect(280,0,267,205),area,new[]{new Rect(280,224,264,208)},16,true,true);
            Check(resized.Bounds.Width==264 && resized.Bounds.Height==208 && resized.X.Matched && resized.Y.IsGap,"Resize snaps both moving edges");
            var centered=Snapping.Move(new Rect(281,26,240,160),area,new[]{left},16,false,true);
            Check(centered.Bounds.Y==24 && centered.Y.Guide==104,"Different-sized cards align along a shared center");
            Check(area.Contains(Snapping.Move(new Rect(-500,-600,264,208),area,new Rect[0],16,false,true).Bounds),"Snap stays within the monitor work area");
            var agenda=new Agenda {Day=new DateTime(2026,4,7),Minute=600,Lead=15};
            s.Events.Add(agenda);
            Check(s.TakeReminders(agenda.AlertUtc.AddSeconds(-1)).Count==0 && s.TakeReminders(agenda.AlertUtc).Single()==agenda,"Timed reminder respects advance interval");
            Check(s.TakeReminders(agenda.AlertUtc.AddDays(1)).Count==0,"Delivered reminders do not replay");

            var alarmTile=Tile.New(Kind.Alarm,0,0);
            s.Layouts[1].Tiles.Add(alarmTile);
            var alarm=alarmTile.Alarm;
            alarm.ToggleTimer(utc);alarm.ToggleTimer(utc.AddSeconds(120));
            Check(alarm.Remaining(utc.AddDays(2))==180,"Paused timer remains paused across sleep");
            var first=new AlarmEntry {Minute=8*60,Note="晨间整理"};
            var second=new AlarmEntry {Minute=8*60+5,Note="喝水"};
            alarm.Entries.Add(first);alarm.Entries.Add(second);
            first.Arm(utc,TimeZoneInfo.Utc);second.Arm(utc,TimeZoneInfo.Utc);
            Check(first.EndUtc==utc.Date.AddHours(8),"One-time alarm schedules the next local HH:mm");
            Check(first.Finish(utc.Date.AddHours(8),TimeZoneInfo.Utc) && !first.Finish(utc.Date.AddHours(9),TimeZoneInfo.Utc) &&
                second.Enabled,"One-time alarm is consumed independently of other alarms");
            first.Daily=true;first.Arm(utc,TimeZoneInfo.Utc);
            Check(first.Finish(utc.AddDays(2),TimeZoneInfo.Utc) && first.EndUtc==utc.Date.AddDays(2).AddHours(8),
                "Daily alarm advances to the next local occurrence after missed days");
            alarm.ToggleTimer(utc);
            File.Delete(path);
            s.Current.Theme=ThemeId.Moss;s.AlwaysShowToolbar=true;s.Current.DockX=.36;s.Current.DockY=.5;
            var precise=s.Current.Tiles[1];precise.CustomOpacity=true;precise.Opacity=38;precise.ExactOpacity=38.42;
            store.Save(s);
            var again=store.Load();
            var pending=again.Alarms.Single().Alarm;
            Check(pending.Remaining(utc.AddMinutes(2))==60 && pending.FinishTimer(utc.AddMinutes(3)) && !pending.FinishTimer(utc.AddMinutes(4)),
                "An inactive-layout countdown survives restart and finishes once");
            Check(pending.Entries.Count==2 && pending.Entries[1].Note=="喝水" && pending.Entries.All(entry=>entry.Enabled),
                "Multiple active alarms and labels survive restart");
            var duplicate=alarmTile.Copy().Alarm;
            Check(duplicate.Entries.Count==2 && duplicate.Entries.All(entry=>!entry.Enabled) && duplicate.TimerEndUtc==DateTime.MinValue,
                "Duplicating an alarm card copies settings without copying active alarms");
            var legacy=s.Current.Tiles[0]; legacy.Alternate=true;
            Check(again.Current.Theme==ThemeId.Moss && again.AlwaysShowToolbar && DeskTheme.For(s.Current,legacy).Id==ThemeId.Fog &&
                DeskTheme.For(s.Current,s.Current.Tiles[1]).Id==ThemeId.Moss,"Themes and toolbar preferences persist; legacy light cards keep their appearance");
            Check(DeskTheme.For(ThemeId.Glass).CardOpacity(legacy)==68,"Glass palette uses its own opacity by default");
            Check(again.Current.DockX==.36 && again.Current.DockY==.5 && again.Current.Copy("工具栏").DockX==.36 &&
                DeskTheme.For(again.Current.Theme).CardOpacity(again.Current.Tiles[1])==38.42,"Dock position and fractional opacity survive restart");
            var icons=s.Current.Tiles.Single(t=>t.Kind==Kind.Folder);
            var item=icons.Entries[0];
            Check(icons.MoveEntry(item,icons.Entries.Count-1) && icons.Entries.Last()==item &&
                icons.MoveEntry(item,0) && icons.Entries[0]==item,"Folder entry drops support moving in both directions");
            icons.HideEntryNames=true;legacy.HideClockHeader=true;legacy.HideClockArt=true;
            store.Save(s);
            var prefs=store.Load().Current.Tiles;
            Check(prefs.Single(t=>t.Kind==Kind.Folder).HideEntryNames && prefs.Single(t=>t.Kind==Kind.Clock).HideClockHeader &&
                prefs.Single(t=>t.Kind==Kind.Clock).HideClockArt,"Folder labels and clock display toggles persist");
            Check(LunarDate.For(new DateTime(2024,2,10)).Festival=="春节" && LunarDate.For(new DateTime(2024,2,9)).Festival=="除夕",
                "Lunar calendar marks Spring Festival and the previous New Year's Eve");
            var leap=LunarDate.For(new DateTime(2025,7,25));
            Check(leap.Month=="闰六月" && leap.Day=="初一" && LunarDate.For(new DateTime(1800,1,1)).Description=="",
                "Lunar month numbers account for leap months and dates outside the supported range");
            var december=new DateTime(2026,12,1);
            Check(CalendarHighlights.NextTerm(december).Name=="大雪" &&
                CalendarHighlights.NextTerm(december).Date==new DateTime(2026,12,7) &&
                CalendarHighlights.UpcomingFestivals(december).First().Distance(december)=="还有 31 天",
                "Solar terms and festival countdowns use calendar dates across the year boundary");
            var forecast=WeatherService.ParseWeather("{\"current\":{\"temperature_2m\":24.4,\"weather_code\":61,\"is_day\":0},\"daily\":{\"temperature_2m_max\":[26],\"temperature_2m_min\":[20]}}");
            Check(forecast.Condition=="雨" && !forecast.Day && forecast.Degrees=="24°" && forecast.High==26,
                "Forecast parsing preserves weather, day/night, and daily range");
            using(var weather=new WeatherService())
                Check(weather.Search("深圳市").GetAwaiter().GetResult().Single().Name=="深圳",
                    "Common city search resolves locally without a network request");
            TestShortcutIcons(folder);
            File.WriteAllText(path,"<Workspace><Version>1</Version><Layouts><Layout><Name>旧版</Name><Tiles><Tile><Kind>Clock</Kind><Alternate>true</Alternate></Tile></Tiles></Layout></Layouts></Workspace>");
            var migrated=store.Load();
            Check(migrated.Version==Workspace.CurrentVersion && migrated.Current.Name=="旧版" &&
                DeskTheme.For(migrated.Current,migrated.Current.Tiles.Single()).Id==ThemeId.Fog && !migrated.AlwaysShowToolbar,
                "Version-one layout migrates with light cards and the new toolbar default");
            File.WriteAllText(path,"<Workspace><Version>2</Version><Layouts><Layout><Tiles><Tile><Kind>Alarm</Kind><Alarm><DurationSeconds>90</DurationSeconds><AlarmMinute>525</AlarmMinute><Daily>true</Daily><AlarmEndUtc>2026-01-02T08:45:00Z</AlarmEndUtc></Alarm></Tile></Tiles></Layout></Layouts></Workspace>");
            var upgraded=store.Load().Alarms.Single().Alarm;
            Check(upgraded.DurationSeconds==90 && upgraded.Entries.Single().Minute==525 && upgraded.Entries[0].Daily &&
                upgraded.Entries[0].Enabled,"Version-two single alarm carries its schedule into the new list");
        }
        static void TestLiveWeather()
        {
            using(var service=new WeatherService())
            {
                var pending=service.Search("Shenzhen");
                var deadline=DateTime.UtcNow.AddSeconds(12);
                while(!pending.IsCompleted && DateTime.UtcNow<deadline) Pump(100);
                Check(pending.IsCompleted && pending.GetAwaiter().GetResult().Any(),"Live online city lookup works through DeskForma");
                var city=service.Search("深圳").GetAwaiter().GetResult().Single();
                bool updated=false,failed;
                service.Read(city,()=>updated=true,out failed);
                deadline=DateTime.UtcNow.AddSeconds(12);
                while(!updated && DateTime.UtcNow<deadline) Pump(100);
                var reading=service.Read(city,()=>{},out failed);
                Check(updated && !failed && reading!=null,"Live weather arrives on the desktop dispatcher");
            }
        }
        static void TestShortcutIcons(string folder)
        {
            var notepad=Path.Combine(Environment.SystemDirectory,"notepad.exe");
            var calc=Path.Combine(Environment.SystemDirectory,"calc.exe");
            string shortcut=Path.Combine(folder,"test editor.lnk");
            var shellType=Type.GetTypeFromProgID("WScript.Shell",true);
            var shell=Activator.CreateInstance(shellType);
            object link=null;
            try
            {
                link=shellType.InvokeMember("CreateShortcut",BindingFlags.InvokeMethod,null,shell,new object[]{shortcut});
                var linkType=link.GetType();
                linkType.InvokeMember("TargetPath",BindingFlags.SetProperty,null,link,new object[]{notepad});
                linkType.InvokeMember("Save",BindingFlags.InvokeMethod,null,link,new object[0]);
            }
            finally
            {
                if(link!=null) Marshal.FinalReleaseComObject(link);
                Marshal.FinalReleaseComObject(shell);
            }
            var app=Launcher.Icon(notepad) as BitmapSource;
            var shortcutIcon=Launcher.Icon(shortcut) as BitmapSource;
            Check(app!=null && shortcutIcon!=null && Pixels(app).SequenceEqual(Pixels(shortcutIcon)),
                "Windows shortcut uses the target icon without an arrow overlay");
            string url=Path.Combine(folder,"music.url");
            File.WriteAllText(url,"[InternetShortcut]\nURL=https://example.com\nIconFile="+notepad+"\nIconIndex=0\n");
            var initial=Launcher.Icon(url) as BitmapSource;
            Check(initial!=null && Pixels(app).SequenceEqual(Pixels(initial)),"Internet shortcut uses its configured local icon");
            File.WriteAllText(url,"[InternetShortcut]\nURL=https://example.com\nIconFile="+calc+"\nIconIndex=0\n");
            File.SetLastWriteTimeUtc(url,DateTime.UtcNow.AddSeconds(2));
            var changed=Launcher.Icon(url) as BitmapSource;
            Check(changed!=null && !Pixels(initial).SequenceEqual(Pixels(changed)),"Edited shortcut metadata invalidates the live icon");
        }
        static byte[] Pixels(BitmapSource source)
        {
            var bitmap=new FormatConvertedBitmap(source,PixelFormats.Bgra32,null,0);
            int stride=bitmap.PixelWidth*4;
            var data=new byte[stride*bitmap.PixelHeight];
            bitmap.CopyPixels(data,stride,0);
            return data;
        }
        static void Desktop(string folder)
        {
            var app=new Application {ShutdownMode=ShutdownMode.OnExplicitShutdown};
            var state=Workspace.FirstRun();var studio=new Studio(app,new StateStore(folder),state);
            studio.Start();Pump(700);
            var windows=app.Windows.Cast<Window>().Where(w=>w.IsVisible).ToList();
            Check(windows.Count==6 && windows.All(w=>w.IsLoaded && !w.Topmost),"Widgets stay visible while the toolbar is collapsed by default");
            studio.ToggleDock();Pump(120);
            var dock=app.Windows.Cast<Window>().Single(w=>w.Title.EndsWith("桌面工具栏"));
            Check(dock.IsVisible,"Temporary toolbar can be shown without entering edit mode");
            var grip=Find<System.Windows.Controls.Primitives.Thumb>(dock).Single(t=>Equals(t.ToolTip,"拖动工具栏"));
            var position=new Point(studio.Grid.Area.Left+44,studio.Grid.Area.Top+120);
            studio.PlaceDockAt(position);
            grip.RaiseEvent(new System.Windows.Controls.Primitives.DragCompletedEventArgs(0,0,false)
                {RoutedEvent=System.Windows.Controls.Primitives.Thumb.DragCompletedEvent});
            Check(dock.Left==position.X && dock.Top==position.Y && state.Current.DockY>0,"Toolbar handle stores the moved toolbar position");
            studio.ToggleDock();Pump(80);
            Check(!dock.IsVisible && windows.All(w=>w.IsVisible),"Collapsing the toolbar leaves widgets visible");
            var zorder=new System.Collections.Generic.List<IntPtr>();
            EnumWindows((handle,unused)=>{if(IsWindowVisible(handle)) zorder.Add(handle);return true;},IntPtr.Zero);
            int shell=zorder.FindIndex(h=>FindWindowEx(h,IntPtr.Zero,"SHELLDLL_DefView",null)!=IntPtr.Zero);
            var handles=windows.Select(w=>new WindowInteropHelper(w).Handle).ToArray();
            Check(handles.All(h=>(GetWindowLong(h,-20)&0x40080)==0x80),"Widget and toolbar HWNDs use native Alt+Tab exclusion");
            Check(shell>=0 && handles.All(h=>zorder.IndexOf(h)>=0 && zorder.IndexOf(h)<shell && (GetWindowLong(h,-20)&8)==0),"Native windows sit above Explorer's icon host outside the topmost band");
            Check(windows.All(w=>w.Left>=studio.Grid.Area.Left-1 && w.Top>=studio.Grid.Area.Top-1 && w.Left+w.Width<=studio.Grid.Area.Right+1 && w.Top+w.Height<=studio.Grid.Area.Bottom+1),"All surfaces inside monitor work area");
            var tray=studio.BuildTrayMenu();
            Check(tray.Template!=null && tray.Background==V.Brush(DeskTheme.For(state.Current.Theme).Dock) &&
                tray.Items.OfType<MenuItem>().Any(i=>i.Header.ToString().StartsWith("编辑桌面")),"Tray uses the styled command menu");
            V.Pop(tray);Pump(120);Check(tray.IsOpen && tray.ActualHeight>100,"Tray menu shows its styled rows");tray.IsOpen=false;
            var menu=V.Menu();bool invoked=false;
            V.Item(menu,"组件设置…",()=>invoked=true);menu.Items.Add(new Separator());
            var item=(MenuItem)menu.Items[0];
            V.Pop(menu);Pump(100);
            Check(item.IsVisible && item.ActualHeight>=24 && menu.Template!=null,"Custom context menu presents actionable rows");
            item.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));menu.IsOpen=false;
            Check(invoked,"Styled context menu preserves command routing");
            var target=Path.Combine(folder,"reference.txt");
            File.WriteAllText(target,"keep this file");
            var folderTile=state.Current.Tiles.Single(t=>t.Kind==Kind.Folder);
            folderTile.Include(target);folderTile.Include(target);
            Check(folderTile.Entries.Count(e=>e.Target==target)==1 && File.ReadAllText(target)=="keep this file","Folder references deduplicate without modifying the original");
            folderTile.Entries.RemoveAt(folderTile.Entries.Count-1);
            var monthCard=windows.Single(w=>w.Title.EndsWith("日历"));
            TestCalendar(app,studio,monthCard);
            TestWeatherClock(studio);
            for(int i=1;i<=12;i++) folderTile.Entries.Add(new Entry("演示入口 "+i,"https://example.com/"+i));
            studio.Refresh(Kind.Folder);Pump(120);
            var folderWindow=windows.Single(w=>w.Title.EndsWith("常用工具"));
            TestFolderGallery(app,folderWindow,folderTile);
            var taskButton=Find<Button>(windows.Single(w=>w.Title.EndsWith("待办事项"))).First(b=>b.ToolTip.ToString()=="添加待办");
            Check(taskButton.IsEnabled,"Task creation control is enabled");
            PresentDialog(app,"添加待办",()=>taskButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)),"task-dialog.png");
            var note=Find<TextBox>(windows.Single(w=>w.Title.EndsWith("便签"))).Single();
            note.Text="灵感整理\n把项目拆成三个可以交付的小步骤。";Pump(600);
            Check(new StateStore(folder).Load().Current.Tiles.Single(t=>t.Kind==Kind.Note).Note==note.Text,"Typing in widget autosaves to disk");
            studio.AddTask("梳理本周的工作安排"); studio.AddTask("整理参考资料");
            Pump(120);
            var taskWindow=windows.Single(w=>w.Title.EndsWith("待办事项"));
            var box=Find<CheckBox>(taskWindow).First();box.IsChecked=true;box.RaiseEvent(new RoutedEventArgs(CheckBox.ClickEvent));
            Check(state.Tasks.Count(t=>t.Done)==1,"Task completion interaction");
            var focusWindow=windows.Single(w=>w.Title.EndsWith("专注计时"));
            var start=Find<Button>(focusWindow).First(b=>b.ToolTip.ToString()=="开始、暂停或继续计时");
            start.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Check(state.Focus.Running,"Focus starts from widget");
            state.Focus.EndUtc=DateTime.UtcNow.AddSeconds(-1);studio.Pulse();
            Check(state.Sessions.Count==1 && state.Focus.Rest,"Focus completion during UI lifecycle");
            state.Focus.Rest=false;state.Focus.Reset();studio.Refresh(Kind.Focus);
            Pump(100);
            TestFocusSettings(app,focusWindow,state.Focus);
            var clockBefore=windows.Single(w=>w.Title.EndsWith("时钟"));
            TestLongPress(studio,clockBefore);
            Check(app.Windows.Cast<Window>().Single(w=>w.Title.EndsWith("桌面工具栏")).IsVisible,"Entering edit mode restores the toolbar");
            Check(app.Windows.Cast<Window>().Where(w=>w.Title.StartsWith("桌构 · ")).Count(w=>Find<System.Windows.Controls.Primitives.Thumb>(w).Any())==6,
                "Edit handles appear on every widget independently of the dock");
            studio.ApplyTheme(ThemeId.Sand);Pump(100);
            var clock=app.Windows.Cast<Window>().Single(w=>w.Title.EndsWith("时钟"));
            var editingFolder=app.Windows.Cast<Window>().Single(w=>w.Title.EndsWith("常用工具"));
            var scroll=Find<ScrollViewer>(editingFolder).Single();
            scroll.ScrollToBottom();Pump(100);
            var add=Find<Button>(editingFolder).Single(b=>Equals(b.ToolTip,"添加入口"));
            Point center=add.TranslatePoint(new Point(add.ActualWidth/2,add.ActualHeight/2),editingFolder);
            var hit=editingFolder.InputHitTest(center) as DependencyObject;
            while(hit!=null && hit!=add) hit=VisualTreeHelper.GetParent(hit);
            Check(hit==add && editingFolder.AllowDrop && scroll.ScrollableHeight>0,
                "The edit overlay leaves the overflow folder's add button and drop target reachable");
            Check(Find<Border>(clock).Any(b=>b.BorderBrush==V.Brush(DeskTheme.For(ThemeId.Sand).Accent)) &&
                !Find<TextBlock>(clock).Any(t=>t.Text=="拖动移动"),"Edit outline follows the live theme with no text over the card");
            Preview(app,studio,"editor-preview.png");
            var setting=Find<Button>(clock).Single(b=>Equals(b.ToolTip,"组件设置"));
            PresentDialog(app,"组件设置",()=>setting.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)),"settings-dialog.png",dialog=>{
                Find<CheckBox>(dialog).First(c=>Equals(c.Content,"使用主题的不透明度")).IsChecked=false;
                Find<Slider>(dialog).Single(s=>s.Maximum==100).Value=37.25;
                Check(Find<Border>(clock).Any(b=>Math.Abs(b.Opacity-.3725)<.000001),"Fractional opacity previews on the desktop before saving");
                foreach(var toggle in Find<CheckBox>(dialog).Where(c=>Equals(c.Content,"隐藏时钟标题和图标") || Equals(c.Content,"隐藏轨道装饰")))
                {
                    toggle.IsChecked=true;toggle.RaiseEvent(new RoutedEventArgs(CheckBox.ClickEvent));
                }
                Pump(80);
                Check(!Find<TextBlock>(clock).Any(t=>t.Text=="时钟") && !Find<Orbit>(clock).Any(),
                    "Clock header and artwork can be hidden independently in the live preview");
            });
            Check(!Find<Border>(clock).Any(b=>Math.Abs(b.Opacity-.3725)<.000001),"Closing settings restores the pre-preview look");
            var snap=Snapping.Move(new Rect(276,4,264,208),new Rect(-20,-50,1000,700),new[]{new Rect(0,0,264,208)},16,false,true);
            studio.ShowGuides(snap);Pump(100);
            var overlay=app.Windows.Cast<Window>().Single(w=>w.Title.EndsWith("对齐参考线"));
            Check((GetWindowLong(new WindowInteropHelper(overlay).Handle,-20)&0x80000A0)==0x80000A0,"Alignment guides are click-through and excluded from switching");
            studio.EndDrag();
            studio.SetEditing(false);Pump(150);
            Check(!app.Windows.Cast<Window>().Single(w=>w.Title.EndsWith("桌面工具栏")).IsVisible,"Finishing edit mode collapses the toolbar again");
            Preview(app,studio);
            studio.ApplyTheme(ThemeId.Moss);Pump(100);
            var themed=app.Windows.Cast<Window>().Single(w=>w.Title.EndsWith("待办事项"));
            Check(Find<Border>(themed).Any(b=>b.Background==V.Brush(DeskTheme.For(ThemeId.Moss).Card)),"Layout theme updates loaded card backgrounds");
            Preview(app,studio,"theme-preview.png");
            TestAmbient(app,studio);
            var alarmTile=Tile.New(Kind.Alarm,0,0);
            studio.AddTile(alarmTile);studio.SetEditing(false);Pump(120);
            var alarmWindow=app.Windows.Cast<Window>().Single(w=>w.Title.EndsWith("计时器与闹钟"));
            TestAlarmSettings(app,alarmWindow,alarmTile.Alarm);
            var countdown=Find<Button>(alarmWindow).Single(b=>Equals(b.ToolTip,"开始、暂停或继续倒计时"));
            countdown.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Check(alarmTile.Alarm.TimerEndUtc>DateTime.UtcNow,"Countdown starts from the new widget");
            Pump(100);RecordWindow(alarmWindow,"timer-preview.png");
            alarmTile.Alarm.TimerEndUtc=DateTime.UtcNow.AddSeconds(-1);studio.Pulse();
            Check(alarmTile.Alarm.TimerEndUtc==DateTime.MinValue && alarmTile.Alarm.RemainingSeconds==0,"Countdown widget delivers its elapsed state");
            var proc=Process.GetCurrentProcess();var cpu=proc.TotalProcessorTime;var sw=Stopwatch.StartNew();Pump(10000);proc.Refresh();
            Console.WriteLine("Idle sample: "+sw.Elapsed.TotalSeconds.ToString("F1")+" s; CPU "+(proc.TotalProcessorTime-cpu).TotalMilliseconds.ToString("F1")+" ms; working set "+(proc.WorkingSet64/1048576.0).ToString("F1")+" MiB; private "+(proc.PrivateMemorySize64/1048576.0).ToString("F1")+" MiB.");
            studio.Quit();Pump(10);
            Check(new StateStore(folder).Load().Tasks.Count==2,"Exit flushes latest data");
        }
        static void TestFocusSettings(Application app,Window widget,FocusState focus)
        {
            var open=Find<Button>(widget).Single(b=>Equals(b.ToolTip,"计时设置与任务关联"));
            var timer=new DispatcherTimer {Interval=TimeSpan.FromMilliseconds(180)};
            timer.Tick+=delegate {
                timer.Stop();
                var dialog=app.Windows.Cast<Window>().FirstOrDefault(w=>w.IsVisible && w.Title.StartsWith("专注设置"));
                if(dialog==null) return;
                try
                {
                    Find<Button>(dialog).Single(b=>Equals(b.ToolTip,"50 / 10 分钟")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    var controls=Find<NumberStep>(dialog).ToArray();
                    controls[0].Value++;
                    Find<Button>(dialog).Single(b=>Equals(b.ToolTip,"保存设置")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                }
                finally {if(dialog.IsVisible) dialog.Close();}
            };
            timer.Start();
            try {open.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));} finally {timer.Stop();}
            Check(focus.Minutes==51 && focus.RestMinutes==10,"Focus preset and numeric steppers update durations");
        }
        static void TestLongPress(Studio studio,Window clock)
        {
            Action<RoutedEvent> press=message=>clock.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice,0,MouseButton.Left)
                {RoutedEvent=message});
            press(UIElement.PreviewMouseLeftButtonDownEvent);press(UIElement.PreviewMouseLeftButtonUpEvent);
            Pump(620);
            Check(!studio.Editing,"A short click does not enter edit mode");
            press(UIElement.PreviewMouseLeftButtonDownEvent);
            Pump(640);
            Check(studio.Editing,"Holding a card enters edit mode through the normal path");
            Pump(120);
        }
        static void TestCalendar(Application app,Studio studio,Window widget)
        {
            Pump(80);
            var today=DateTime.Today;
            var button=Find<Button>(widget).Single(b=> (b.ToolTip as string ?? "").StartsWith(today.ToString("M 月 d 日")+"  "));
            Check(!Find<TextBlock>(button).Any(t=>t.Text==LunarDate.For(today).ShortLabel),"Desktop calendar defaults to a clean Gregorian grid");
            var calendar=studio.State.Current.Tiles.Single(t=>t.Kind==Kind.Calendar);
            calendar.ShowCalendarLunar=true;studio.Refresh(Kind.Calendar);Pump(80);
            button=Find<Button>(widget).Single(b=> (b.ToolTip as string ?? "").StartsWith(today.ToString("M 月 d 日")+"  "));
            Check(Find<TextBlock>(button).Any(t=>t.Text==LunarDate.For(today).ShortLabel),"Month cells include their lunar labels");
            calendar.ShowCalendarLunar=false;studio.Refresh(Kind.Calendar);Pump(80);
            button=Find<Button>(widget).Single(b=> (b.ToolTip as string ?? "").StartsWith(today.ToString("M 月 d 日")+"  "));
            RecordWindow(widget,"calendar-preview.png");
            Exception trouble=null;
            var timer=new DispatcherTimer {Interval=TimeSpan.FromMilliseconds(190)};
            timer.Tick+=delegate {
                timer.Stop();
                var dialog=app.Windows.Cast<Window>().FirstOrDefault(w=>w.IsVisible && w.Title.StartsWith("日期详情"));
                if(dialog==null) return;
                try
                {
                    Check(Find<TextBlock>(dialog).Any(t=>t.Text==LunarDate.For(today).Description),"Date details show the full lunar date");
                    Check(Find<TextBlock>(dialog).Any(t=>t.Text=="节日倒计时") &&
                        Find<Button>(dialog).Any(b=>Equals(b.ToolTip,"查看所选年份的二十四节气")),
                        "Calendar details offer festival countdowns and the annual solar-term view");
                    var next=Find<Button>(dialog).Single(b=>Equals(b.ToolTip,"后一天"));
                    next.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Pump(70);
                    Check(Find<TextBlock>(dialog).Any(t=>t.Text==LunarDate.For(today.AddDays(1)).Description),"Date details can navigate to the next day");
                    RecordWindow(dialog,"date-preview.png");
                }
                catch(Exception ex) {trouble=ex;}
                finally {dialog.Close();}
            };
            timer.Start();
            try {button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));} finally {timer.Stop();}
            if(trouble!=null) throw trouble;
        }
        static void TestWeatherClock(Studio studio)
        {
            var tile=Tile.New(Kind.Clock,0,0);
            tile.Height=176;
            tile.Theme=ThemeId.Glass;
            tile.WeatherEnabled=true;
            tile.ClockCity=new WeatherCity {Name="深圳",Latitude=22.54,Longitude=114.06};
            var widget=new TileWindow(studio,tile);
            widget.Window.Show();
            widget.ShowClockWeather(new WeatherReading {Temperature=24,Low=20,High=26,Code=61,Day=false,FetchedUtc=DateTime.UtcNow},DateTime.Now);
            Pump(90);
            Check(Find<TextBlock>(widget.Window).Any(t=>t.Text=="深圳  24°  雨  20°–26°"),
                "Weather is shown on the clock card alongside the time");
            RecordWindow(widget.Window,"weather-clock-preview.png");
            widget.Window.Close();
        }
        static void TestFolderGallery(Application app,Window widget,Tile folder)
        {
            var opener=Find<Button>(widget).Single(b=>Equals(b.ToolTip,"展开文件夹"));
            Check(Find<ScrollViewer>(widget).Single().ScrollableHeight>0 &&
                Find<Button>(widget).Any(b=>(b.ToolTip as string ?? "").StartsWith("演示入口 12")),
                "Folder card keeps later entries in its scrollable icon grid");
            Exception trouble=null;
            var timer=new DispatcherTimer {Interval=TimeSpan.FromMilliseconds(195)};
            timer.Tick+=delegate {
                timer.Stop();
                var dialog=app.Windows.Cast<Window>().FirstOrDefault(w=>w.IsVisible && w.Title.StartsWith(folder.Title));
                if(dialog==null) return;
                try
                {
                    RecordWindow(dialog,"folder-preview.png");
                    Check(Find<Border>(dialog).Count(b=>b.AllowDrop)>=folder.Entries.Count,
                        "Folder gallery gives every icon a direct reorder target");
                    var toggle=Find<CheckBox>(dialog).Single(c=>Equals(c.Content,"显示图标名称"));
                    toggle.IsChecked=false;toggle.RaiseEvent(new RoutedEventArgs(CheckBox.ClickEvent));Pump(120);
                    Check(folder.HideEntryNames && !Find<TextBlock>(widget).Any(t=>t.Text=="记事本"),
                        "Gallery name toggle immediately switches the desktop card to icon-only mode");
                }
                catch(Exception ex) {trouble=ex;}
                finally {dialog.Close();}
            };
            timer.Start();
            try {opener.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));} finally {timer.Stop();}
            if(trouble!=null) throw trouble;
        }
        static void TestAlarmSettings(Application app,Window widget,AlarmState alarm)
        {
            var open=Find<Button>(widget).Single(b=>Equals(b.ToolTip,"配置计时器和闹钟"));
            var timer=new DispatcherTimer {Interval=TimeSpan.FromMilliseconds(210)};
            var tomorrow=DateTime.Now.AddMinutes(20);
            Exception trouble=null;
            timer.Tick+=delegate {
                timer.Stop();
                var dialog=app.Windows.Cast<Window>().FirstOrDefault(w=>w.IsVisible && w.Title.StartsWith("计时与闹钟设置"));
                if(dialog==null) return;
                try
                {
                    Find<TimeFields>(dialog).Single().TotalSeconds=150;
                    Find<Button>(dialog).Single(b=>Equals(b.ToolTip,"应用倒计时时长")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    AddAlarmThroughEditor(app,dialog,(tomorrow.Hour*60+tomorrow.Minute)*60,"喝水",true);
                    AddAlarmThroughEditor(app,dialog,(tomorrow.Hour*60+tomorrow.Minute)*60+60,"走动一下",false);
                    Pump(100);RecordWindow(dialog,"alarm-settings.png");
                }
                catch(Exception ex) {trouble=ex;}
                finally {if(dialog.IsVisible) dialog.Close();}
            };
            timer.Start();
            try {open.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));} finally {timer.Stop();}
            if(trouble!=null) throw trouble;
            Check(alarm.DurationSeconds==150 && alarm.Entries.Count==2 && alarm.Entries[0].Daily && !alarm.Entries[1].Daily &&
                alarm.Entries[0].Note=="喝水" && alarm.Entries.All(entry=>entry.EndUtc>DateTime.UtcNow),
                "Time steppers save a duration and two independent named alarms");
        }
        static void AddAlarmThroughEditor(Application app,Window manager,int seconds,string note,bool daily)
        {
            Exception trouble=null;
            var timer=new DispatcherTimer {Interval=TimeSpan.FromMilliseconds(145)};
            timer.Tick+=delegate {
                timer.Stop();
                var editor=app.Windows.Cast<Window>().FirstOrDefault(w=>w.IsVisible && w.Title.StartsWith("添加闹钟"));
                if(editor==null) return;
                try
                {
                    Find<TimeFields>(editor).Single().TotalSeconds=seconds%(24*3600);
                    Find<TextBox>(editor).Last().Text=note;
                    Find<CheckBox>(editor).Single().IsChecked=daily;
                    Find<Button>(editor).Single(b=>Equals(b.ToolTip,"添加并开启")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                }
                catch(Exception ex) {trouble=ex;}
                finally {if(editor.IsVisible) editor.Close();}
            };
            timer.Start();
            try {Find<Button>(manager).Single(b=>Equals(b.ToolTip,"＋ 添加闹钟")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));}
            finally {timer.Stop();}
            if(trouble!=null) throw trouble;
        }
        static void TestAmbient(Application app,Studio studio)
        {
            // Preview uses fixtures. Running app names and any external window contents are excluded from saved images.
            var sample=new List<OpenApp> {
                new OpenApp {Name="资源管理器",Path=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),"explorer.exe")},
                new OpenApp {Name="记事本",Path=Path.Combine(Environment.SystemDirectory,"notepad.exe")}
            };
            studio.OpenAmbient(sample);Pump(240);
            var ambient=app.Windows.Cast<Window>().Single(w=>w.Title.EndsWith("全屏息屏界面"));
            var handle=new WindowInteropHelper(ambient).Handle;
            var bounds=System.Windows.Forms.Screen.FromHandle(handle).Bounds;
            NativeRect actual;
            Check(GetWindowRect(handle,out actual) && actual.Left==bounds.Left && actual.Top==bounds.Top &&
                actual.Right==bounds.Right && actual.Bottom==bounds.Bottom,"Ambient covers the complete monitor including the taskbar");
            Check(Find<TextBlock>(ambient).Any(t=>t.Text=="记事本") && Find<TextBlock>(ambient).Any(t=>t.Text.StartsWith("专注完成")),
                "Ambient shows taskbar app labels and recent DeskForma notifications");
            RecordWindow(ambient,"ambient-preview.png");
            ambient.RaiseEvent(new System.Windows.Input.MouseButtonEventArgs(System.Windows.Input.Mouse.PrimaryDevice,0,System.Windows.Input.MouseButton.Left)
                {RoutedEvent=System.Windows.Input.Mouse.PreviewMouseDownEvent});
            Check(!app.Windows.Cast<Window>().Any(w=>w.Title.EndsWith("全屏息屏界面")),"Click closes the ambient window");
            studio.Ambient();Pump(120);
            Check(app.Windows.Cast<Window>().Any(w=>w.IsVisible && w.Title.EndsWith("全屏息屏界面")),"Production ambient path opens using the live desktop app inventory");
            studio.Ambient();
        }
        static void RecordWindow(Window window,string file)
        {
            var content=(FrameworkElement)window.Content;
            var bmp=new RenderTargetBitmap((int)content.ActualWidth,(int)content.ActualHeight,96,96,PixelFormats.Pbgra32);
            bmp.Render(content);WritePreview(bmp,file);
        }
        static void PresentDialog(Application app,string title,Action open,string file,Action<Window> inspect=null)
        {
            Exception trouble=null;
            var timer=new DispatcherTimer {Interval=TimeSpan.FromMilliseconds(250)};
            timer.Tick+=delegate {
                timer.Stop();
                var dialog=app.Windows.Cast<Window>().FirstOrDefault(w=>w.IsVisible && w.Title.StartsWith(title));
                if(dialog==null) {trouble=new InvalidOperationException("Dialog did not open: "+title);return;}
                try
                {
                    var field=Find<TextBox>(dialog).Single();
                    Check((GetWindowLong(new WindowInteropHelper(dialog).Handle,-20)&0x40080)==0x80 &&
                        field.Template!=null && field.VerticalScrollBarVisibility==ScrollBarVisibility.Hidden,"Styled dialog with one-line input and window switch exclusion: "+title);
                    var bmp=new RenderTargetBitmap((int)dialog.Width,(int)dialog.Height,96,96,PixelFormats.Pbgra32);
                    bmp.Render((FrameworkElement)dialog.Content);
                    WritePreview(bmp,file);
                    var selector=Find<ComboBox>(dialog).FirstOrDefault();
                    if(selector!=null)
                    {
                        selector.IsDropDownOpen=true;Pump(100);
                        var popup=(System.Windows.Controls.Primitives.Popup)selector.Template.FindName("PART_Popup",selector);
                        Check(popup.IsOpen && ((FrameworkElement)popup.Child).ActualWidth>=selector.ActualWidth-1,"Settings dropdown opens at the full field width");
                        selector.IsDropDownOpen=false;
                    }
                    if(inspect!=null) inspect(dialog);
                }
                catch(Exception ex) {trouble=ex;}
                finally {dialog.Close();}
            };
            timer.Start();
            try {open();} finally {timer.Stop();}
            if(trouble!=null) throw trouble;
        }
        static System.Collections.Generic.IEnumerable<T> Find<T>(DependencyObject root) where T:DependencyObject
        {
            if(root is T) yield return (T)root;
            for(int i=0;i<VisualTreeHelper.GetChildrenCount(root);i++)
                foreach(var v in Find<T>(VisualTreeHelper.GetChild(root,i))) yield return v;
        }
        static void Pump(int ms)
        {
            if(Dispatcher.CurrentDispatcher.HasShutdownStarted) return;
            var frame=new DispatcherFrame();var timer=new DispatcherTimer {Interval=TimeSpan.FromMilliseconds(ms)};
            timer.Tick+=delegate {timer.Stop();frame.Continue=false;};timer.Start();Dispatcher.PushFrame(frame);
        }
        static void Preview(Application app,Studio studio,string file="preview.png")
        {
            // Render our own content only; the user's desktop and unrelated windows are never captured.
            var visual=new DrawingVisual();
            using(var dc=visual.RenderOpen())
            {
                var background=new LinearGradientBrush((Color)ColorConverter.ConvertFromString("#464067"),(Color)ColorConverter.ConvertFromString("#151824"),35);
                dc.DrawRectangle(background,null,new Rect(0,0,872,540));
                foreach(var w in app.Windows.Cast<Window>().Where(w=>w.IsVisible))
                {
                    var content=(FrameworkElement)w.Content;
                    var tile=studio.State.Current.Tiles.FirstOrDefault(t=>"桌构 · "+t.Title==w.Title);
                    double dockWidth=studio.Editing ? 560 : 440;
                    var dst=tile==null ? new Rect(848-dockWidth,12,dockWidth,46) : new Rect(24+tile.X,80+tile.Y,tile.Width,tile.Height);
                    dc.DrawRectangle(new VisualBrush(content){Stretch=Stretch.Fill},null,dst);
                }
            }
            var bmp=new RenderTargetBitmap(872,540,96,96,PixelFormats.Pbgra32);bmp.Render(visual);
            var path=WritePreview(bmp,file);
            Check(new FileInfo(path).Length>10000,"Actual component visual preview rendered");
        }
        static string WritePreview(BitmapSource bmp,string filename)
        {
            var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(bmp));
            var path=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,filename);
            using(var file=File.Create(path)) encoder.Save(file);
            return path;
        }
    }
}
