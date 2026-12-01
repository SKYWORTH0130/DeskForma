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
            Check(s.WelcomePending,"A new workspace offers the welcome guide");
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
            Check(restored.WelcomePending,"An unfinished welcome remains available on restart");
            s.WelcomePending=false;
            Check(restored.Current.Gap==24 && restored.Current.FreePlacement,"Alignment preferences survive restart");
            Check(restored.FinishFocus(utc.AddDays(1)) && restored.Focus.Rest && restored.Focus.Remaining==300,"Resume after sleep enters rest");
            Check(!restored.FinishFocus(utc.AddDays(1)) && restored.Sessions.Single().TaskName=="准备提案","Exactly one linked session recorded");
            restored.Focus.Toggle(utc.AddDays(1));restored.FinishFocus(utc.AddDays(2));
            Check(!restored.Focus.Rest && restored.Sessions.Count==1,"Rest completion returns to focus without duplicate history");
            s.Current.Tiles.Single(t=>t.Kind==Kind.Note).Note="一行文字\n第二行 ✨";s.Events.Add(new Agenda {Day=DateTime.Today,Text="日程"});
            store.Save(s);var saved=store.Load();
            Check(!saved.WelcomePending,"A dismissed welcome stays closed on restart");
            Check(saved.Current.Tiles.Single(t=>t.Kind==Kind.Note).Note.EndsWith("✨") && saved.Events[0].Text=="日程","Unicode note and calendar round trip");
            File.WriteAllText(Path.Combine(folder,"workspace.xml"),"<broken");var recovered=new StateStore(folder);var old=recovered.Load();
            Check(old.Tasks.Single().Text=="准备提案" && recovered.Notice.Length>0,"Corrupt primary recovers previous snapshot");
            recovered.Save(old);Check(Directory.GetFiles(folder,"*.damaged-*").Length==1 && File.Exists(Path.Combine(folder,"workspace.xml.bak")),"Recovery retains corrupt original and healthy backup");
            var path=Path.Combine(folder,"workspace.xml");
            File.WriteAllText(path,File.ReadAllText(path).Replace("<Version>"+Workspace.CurrentVersion+"</Version>",
                "<Version>"+(Workspace.CurrentVersion+1)+"</Version>"));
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
            var highlights=CalendarHighlights.UpcomingFestivals(december).ToArray();
            Check(CalendarHighlights.NextTerm(december).Name=="大雪" &&
                CalendarHighlights.NextTerm(december).Date==new DateTime(2026,12,7) &&
                highlights.Select(h=>h.Name).SequenceEqual(new[]{"平安夜","圣诞节","元旦"}) &&
                highlights.Select(h=>h.Distance(december)).SequenceEqual(new[]{"还有 23 天","还有 24 天","还有 31 天"}),
                "Holiday countdowns include Christmas and cross the year boundary");
            var mothersDay=new DateTime(2026,5,10);
            var fathersDay=new DateTime(2026,6,21);
            Check(CalendarHighlights.Festivals(mothersDay,LunarDate.For(mothersDay)).Contains("母亲节") &&
                CalendarHighlights.Festivals(fathersDay,LunarDate.For(fathersDay)).Contains("父亲节") &&
                !CalendarHighlights.Festivals(mothersDay.AddDays(7),LunarDate.For(mothersDay.AddDays(7))).Contains("母亲节"),
                "Mother's Day and Father's Day follow their Sunday rules");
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
            CheckLiveFolderModel(folder);
            CheckCollectionStorage(folder);
            TestPlannerModels(store);
            var settings=Workspace.FirstRun();
            settings.AmbientLayout.ShowClock=false;
            settings.AmbientLayout.Widgets=new[]{AmbientWidget.Calendar,AmbientWidget.Tasks,AmbientWidget.Time};
            store.Save(settings);
            var ambient=store.Load().AmbientLayout;
            Check(!ambient.ShowClock && ambient.Widgets.SequenceEqual(settings.AmbientLayout.Widgets),
                "Independent ambient widget selection and order survive restart");
            settings.Version=11;
            var oldEntry=Tile.New(Kind.AmbientEntry,42,67);
            oldEntry.Width=183;oldEntry.Height=176;
            settings.Current.Tiles.Add(oldEntry);
            store.Save(settings);
            var compactEntry=store.Load().Current.Tiles.Single(t=>t.Kind==Kind.AmbientEntry);
            Check(compactEntry.X==42 && compactEntry.Y==67 && compactEntry.Width==104 && compactEntry.Height==52,
                "An oversized launcher migrates to the compact design in the same position");
        }
        static void TestPlannerModels(StateStore store)
        {
            var state=Workspace.FirstRun();
            var date=new DateTime(2027,2,28);
            var annual=new Agenda {Day=new DateTime(2024,2,29),Category=AgendaKind.Birthday,EveryYear=true,Text="生日",Lead=0};
            state.Events.Add(annual);
            Check(annual.OccursOn(date) && !annual.OccursOn(date.AddDays(-1)) && annual.Upcoming(date.AddDays(1))==new DateTime(2028,2,29),
                "Annual dates use the last day of February in non-leap years");
            var trigger=date.AddHours(9).ToUniversalTime();
            Check(state.TakeReminders(trigger.AddMinutes(-1)).Count==0 && state.TakeReminders(trigger).Single()==annual &&
                state.TakeReminders(trigger.AddMinutes(1)).Count==0 && annual.NextAlert(trigger).Value.ToLocalTime().Date==new DateTime(2028,2,29),
                "Annual all-day reminders fire at nine without repeating in the same year");
            var task=new Todo {Text="任务",Important=true,Details="备注",Due=date,ReminderUtc=trigger};
            task.Steps.Add(new TodoStep {Text="整理",Done=true});state.Tasks.Add(task);
            Check(state.TakeTaskReminders(trigger.AddSeconds(-1)).Count==0 && state.TakeTaskReminders(trigger).Single()==task &&
                state.TakeTaskReminders(trigger).Count==0,"Task reminders deliver only once");
            var note=state.Current.Tiles.Single(t=>t.Kind==Kind.Note);
            note.Note="保留的旧便签";
            var memo=new Memo {Title="工作纪要",Body="第二条便签",Pinned=true,Updated=date};
            note.Memos.Add(memo);note.ActiveMemoId=memo.Id;
            var copy=note.Copy();copy.Memos[0].Body="修改副本";
            Check(note.Memos[0].Body=="第二条便签","Duplicated note cards have independent notebook records");
            store.Save(state);
            var after=store.Load();var loaded=after.Current.Tiles.Single(t=>t.Kind==Kind.Note);
            Check(loaded.Note=="保留的旧便签" && loaded.Memos.Single().Id==loaded.ActiveMemoId &&
                loaded.Memos[0].Pinned && after.Tasks.Single().Steps[0].Done && after.Tasks[0].Reminded &&
                after.Events.Single().LastNotifiedDay==date,"Notebook, task details and annual reminders survive restart");
        }
        static void CheckCollectionStorage(string folder)
        {
            var fixture=Path.Combine(folder,"collection-check");
            var desktop=Directory.CreateDirectory(Path.Combine(fixture,"desktop")).FullName;
            var store=new StateStore(fixture);
            var state=store.Load();
            var card=state.Current.Tiles.Single(t=>t.Kind==Kind.Folder);
            card.FolderMode=FolderMode.Collection;card.CollectionId=Guid.NewGuid().ToString("N");
            var target=Directory.CreateDirectory(FolderStorage.PathFor(store.CollectionRoot,card)).FullName;
            var document=Path.Combine(desktop,"记录.txt");
            var child=Directory.CreateDirectory(Path.Combine(desktop,"素材")).FullName;
            File.WriteAllText(document,"original");
            File.WriteAllText(Path.Combine(child,"inside.txt"),"asset");
            try
            {
                var moved=FolderStorage.Transfer(new[]{document,child},target,FolderTransfer.Move).GetAwaiter().GetResult();
                Check(moved.Completed==2 && !File.Exists(document) && !Directory.Exists(child) &&
                    File.ReadAllText(Path.Combine(target,"记录.txt"))=="original" &&
                    File.ReadAllText(Path.Combine(target,"素材","inside.txt"))=="asset",
                    "Collection moves a real file and directory out of the desktop source");
                File.WriteAllText(document,"same name");
                var duplicate=FolderStorage.Transfer(new[]{document},target,FolderTransfer.Move).GetAwaiter().GetResult();
                Check(duplicate.Completed==1 && !File.Exists(document) &&
                    Directory.GetFiles(target,"*.txt").Select(File.ReadAllText).OrderBy(x=>x).SequenceEqual(new[]{"original","same name"}),
                    "Same-name collection drop keeps both files");
                Directory.CreateDirectory(child);
                File.WriteAllText(Path.Combine(child,"other.txt"),"more");
                var duplicateFolder=FolderStorage.Transfer(new[]{child},target,FolderTransfer.Move).GetAwaiter().GetResult();
                Check(duplicateFolder.Completed==1 && !Directory.Exists(child) && Directory.GetDirectories(target).Length==2,
                    "Same-name collection drop keeps directories separate");
                var restored=FolderStorage.Transfer(new[]{Path.Combine(target,"记录.txt")},desktop,FolderTransfer.Move).GetAwaiter().GetResult();
                Check(restored.Completed==1 && File.ReadAllText(document)=="original" && !File.Exists(Path.Combine(target,"记录.txt")),
                    "Collected files can be moved back to the desktop");
                var copied=FolderStorage.Transfer(new[]{document},target,FolderTransfer.Copy).GetAwaiter().GetResult();
                var linked=FolderStorage.Transfer(new[]{document},target,FolderTransfer.Link).GetAwaiter().GetResult();
                Check(copied.Completed==1 && linked.Completed==1 && File.Exists(document) &&
                    File.Exists(Path.Combine(target,"记录.txt")) && File.Exists(Path.Combine(target,"记录.txt.lnk")),
                    "Copy and link modifiers keep the desktop original");
                var denied=FolderStorage.Transfer(new[]{fixture},target,FolderTransfer.Move).GetAwaiter().GetResult();
                Check(denied.Failures.Count==1 && Directory.Exists(fixture),"Collection rejects moving an ancestor into its descendant");
                store.Save(state);
                var reloaded=store.Load().Current.Tiles.Single(t=>t.Kind==Kind.Folder);
                Check(reloaded.FolderMode==FolderMode.Collection && FolderStorage.PathFor(store.CollectionRoot,reloaded)==target &&
                    FolderStorage.PathFor(store.CollectionRoot,reloaded.Copy())==target,"Collection storage is preserved by restart and layout copies");
            }
            finally
            {
                foreach(var file in Directory.EnumerateFiles(fixture,"*",SearchOption.AllDirectories)) File.Delete(file);
                foreach(var sub in Directory.EnumerateDirectories(fixture,"*",SearchOption.AllDirectories).OrderByDescending(d=>d.Length))
                    Directory.Delete(sub);
                Directory.Delete(fixture);
            }
        }
        static void CheckLiveFolderModel(string folder)
        {
            var root=Path.Combine(folder,"folder-watch");
            Directory.CreateDirectory(root);
            try
            {
                string path=Path.Combine(root,"Steam.lnk"), renamed=Path.Combine(root,"Timer.lnk");
                var games=Tile.New(Kind.Folder,0,0);games.FolderMode=FolderMode.Desktop;
                games.FolderCategory=FolderCategory.Applications;games.FolderKeywords="steam, epic";
                var other=Tile.New(Kind.Folder,0,0);other.FolderMode=FolderMode.Desktop;other.FolderCategory=FolderCategory.Unsorted;
                var layout=new Layout {CardRadius=8.5,FolderDensity=87};layout.Tiles.AddRange(new[]{games,other});
                string oldName=null,newName=null;
                int updates=0;
                using(var service=new LiveFolders(()=>updates++,(oldPath,newPath)=>{oldName=oldPath;newName=newPath;}))
                {
                    service.SetRoots(new[]{root});
                    Until(()=>service.Snapshot(root)!=null);
                    Check(FolderSnapshot.Read(root+"-missing").Available==false && service.Snapshot(root).Available,
                        "Live folders distinguish an empty directory from an inaccessible one");
                    File.WriteAllText(path,"shortcut fixture");
                    Check(Until(()=>service.Snapshot(root).Items.Any(i=>i.Entry.Target==path)),
                        "File watcher publishes newly added files without reopening the card");
                    var items=service.Snapshot(root).Items;
                    Check(DesktopFolders.Filter(layout,games,items).Single().Entry.Target==path &&
                        !DesktopFolders.Filter(layout,other,items).Any(),"Desktop rules place shortcuts in the first matching category");
                    DesktopFolders.Assign(layout,path,other);
                    Check(!DesktopFolders.Filter(layout,games,items).Any() &&
                        DesktopFolders.Filter(layout,other,items).Single().Entry.Target==path && File.Exists(path),
                        "Manual desktop reassignment takes precedence without moving files");
                    var copy=layout.Copy("复制");
                    Check(copy.CardRadius==8.5 && copy.FolderDensity==87 &&
                        copy.DesktopAssignments.Single().FolderId==copy.Tiles[1].FolderId &&
                        copy.Tiles[1].FolderId!=other.FolderId,"Copied layouts retain density and remap manual assignments");
                    File.Move(path,renamed);
                    Check(Until(()=>newName==renamed && oldName==path &&
                        service.Snapshot(root).Items.Single().Entry.Target==renamed),"Live snapshot publishes renames and their original path");
                    File.Delete(renamed);
                    Check(Until(()=>service.Snapshot(root).Items.Length==0) && updates>=4,"Live snapshot removes deleted entries and preserves the source directory");
                }
            }
            finally
            {
                foreach(var file in Directory.EnumerateFiles(root)) File.Delete(file);
                Directory.Delete(root);
            }
        }
        static bool Until(Func<bool> ready)
        {
            var deadline=DateTime.UtcNow.AddSeconds(4);
            while(!ready() && DateTime.UtcNow<deadline) Pump(60);
            return ready();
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
                Check(reading.Hours.Length==6 && reading.Days.Length==5 && reading.FeelsLike.HasValue,
                    "Live forecast includes hourly, five-day and current detail");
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
            var state=Workspace.FirstRun();state.PageGesturesEnabled=false;
            var studio=new Studio(app,new StateStore(folder),state);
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
            TestWeatherClock(app,studio);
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
            TestNotebook(app,studio,windows.Single(w=>w.Title.EndsWith("便签")),folder);
            studio.AddTask("梳理本周的工作安排"); studio.AddTask("整理参考资料");
            Pump(120);
            var taskWindow=windows.Single(w=>w.Title.EndsWith("待办事项"));
            var box=Find<CheckBox>(taskWindow).First();box.IsChecked=true;box.RaiseEvent(new RoutedEventArgs(CheckBox.ClickEvent));
            Check(state.Tasks.Count(t=>t.Done)==1,"Task completion interaction");
            TestTaskPlanner(app,studio,taskWindow,folder);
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
            TestLiveFolderCard(app,studio,folder);
            TestCollectionDrop(app,studio,folder);
            TestWallpaperPage(app,studio);
            TestAmbient(app,studio,folder);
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
        static void TestCollectionDrop(Application app,Studio studio,string folder)
        {
            var tile=studio.State.Current.Tiles.Single(model=>model.Kind==Kind.Folder);
            var widget=app.Windows.Cast<Window>().Single(w=>w.Title.EndsWith(tile.Title));
            tile.CollectionId="";tile.FolderMode=FolderMode.Collection;
            if(!studio.PrepareCollection(tile)) throw new IOException("Test collection could not start.");
            var destination=studio.FolderDirectory(tile);
            var desktop=Directory.CreateDirectory(Path.Combine(folder,"drag-fixture")).FullName;
            try
            {
                studio.UpdateFolderSources();studio.Refresh(Kind.Folder);
                Check(Until(()=>Find<Button>(widget).Any(b=>(b.ToolTip as string ?? "").StartsWith("记事本"))),
                    "Existing pinned items remain when the card switches to real collection");
                var shortcut=Path.Combine(desktop,"项目资料.url");
                File.WriteAllText(shortcut,"[InternetShortcut]\nURL=https://example.com\n");
                var preview=FolderDragEvent(widget,shortcut,0,DragDrop.DragOverEvent);
                widget.RaiseEvent(preview);
                Check(preview.Handled && preview.Effects==DragDropEffects.Move &&
                    Find<TextBlock>(widget).Any(t=>t.Text=="松开以移动到这里"),"Desktop file drop previews the move on the collection card");
                widget.UpdateLayout();RecordWindow(widget,"collection-drop-preview.png");
                var drop=FolderDragEvent(widget,shortcut,0,DragDrop.DropEvent);
                widget.RaiseEvent(drop);
                Check(drop.Handled && Until(()=>!File.Exists(shortcut) &&
                    File.Exists(Path.Combine(destination,"项目资料.url")) &&
                    Find<Button>(widget).Any(b=>(b.ToolTip as string ?? "").StartsWith("项目资料"))),
                    "The card's file drop removes the desktop shortcut and displays the real collected item");
                var copy=Path.Combine(desktop,"留在桌面.txt");File.WriteAllText(copy,"copy me");
                widget.RaiseEvent(FolderDragEvent(widget,copy,DragDropKeyStates.ControlKey,DragDrop.DropEvent));
                Check(Until(()=>File.Exists(Path.Combine(destination,"留在桌面.txt"))) && File.Exists(copy),
                    "Control while dropping into the card copies and keeps the desktop item");
                tile.FolderListView=true;studio.Refresh(Kind.Folder);widget.UpdateLayout();
                Check(Find<System.Windows.Controls.Primitives.UniformGrid>(widget).Single().Columns==1 &&
                    Find<TextBlock>(widget).Any(t=>t.Text=="项目资料"),"Collection list view shows names and packs items into one column");
                RecordWindow(widget,"collection-list-preview.png");
            }
            finally
            {
                tile.FolderMode=FolderMode.Shortcuts;tile.FolderListView=false;tile.CollectionId="";
                studio.UpdateFolderSources();studio.Refresh(Kind.Folder);
                foreach(var path in Directory.EnumerateFiles(destination)) File.Delete(path);
                foreach(var path in Directory.EnumerateFiles(desktop)) File.Delete(path);
                Directory.Delete(destination);Directory.Delete(desktop);
                Directory.Delete(Path.GetDirectoryName(destination));
            }
        }
        static DragEventArgs FolderDragEvent(Window target,string path,DragDropKeyStates keys,RoutedEvent eventType)
        {
            var data=new DataObject(DataFormats.FileDrop,new[]{path});
            var constructor=typeof(DragEventArgs).GetConstructor(BindingFlags.Instance|BindingFlags.NonPublic,null,
                new[]{typeof(IDataObject),typeof(DragDropKeyStates),typeof(DragDropEffects),typeof(DependencyObject),typeof(Point)},null);
            var args=(DragEventArgs)constructor.Invoke(new object[]{data,keys,DragDropEffects.Copy|DragDropEffects.Move|DragDropEffects.Link,
                target,new Point(50,60)});
            args.RoutedEvent=eventType;
            return args;
        }
        static void TestWallpaperPage(Application app,Studio studio)
        {
            var layout=studio.State.Current;
            var positions=layout.Tiles.Select(t=>new Point(t.X,t.Y)).ToArray();
            studio.SetEditing(false);
            var windows=app.Windows.Cast<Window>().Where(w=>w.Title.StartsWith("桌构 · ") && w.IsVisible).ToArray();
            var left=windows.Select(w=>w.Left).ToArray();
            var icons=DesktopIcons.CurrentVisibility();
            Check(icons.HasValue,"Windows desktop icon view is detected separately from the wallpaper host");
            var enable=studio.BuildTrayMenu().Items.OfType<MenuItem>().Single(item=>Equals(item.Header,"启用底边滑动翻页"));
            enable.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            var grip=app.Windows.Cast<Window>().Single(w=>w.Title=="DeskForma · 桌面翻页");
            Check(grip.IsVisible && grip.Top+grip.Height<studio.Grid.Area.Bottom &&
                (GetWindowLong(new WindowInteropHelper(grip).Handle,-20)&0x40080)==0x80,
                "Desktop swipe zone stays inside the work area and out of Alt+Tab");
            try
            {
                Check(studio.BeginPageDrag(140),"The visible swipe zone can begin a drag");
                studio.UpdatePageDrag(102);
                Check(windows.Select((w,i)=>w.Left<left[i]-20 && w.IsVisible).All(test=>test),
                    "All desktop cards follow the drag together before release");
                studio.EndPageDrag(102,true);
                Check(Until(()=>windows.Select((w,i)=>w.Left==left[i] && w.IsVisible).All(test=>test)),
                    "Canceling a swipe settles on the original desktop page");

                studio.BeginPageDrag(250);studio.UpdatePageDrag(25);
                studio.EndPageDrag(25,false);
                Check(windows.Length==layout.Tiles.Count && Until(()=>windows.All(w=>!w.IsVisible) && DesktopIcons.CurrentVisibility()==false),
                    "A committed left swipe hides both DeskForma cards and native desktop icons");

                studio.BeginPageDrag(25);studio.UpdatePageDrag(250);
                Check(windows.All(w=>w.IsVisible && ((FrameworkElement)w.Content).Opacity>0),
                    "Cards follow a returning swipe from the wallpaper page");
                studio.EndPageDrag(250,false);
                Check(Until(()=>windows.Select((w,i)=>w.IsVisible && w.Left==left[i] &&
                    ((FrameworkElement)w.Content).Opacity==1).All(test=>test) && DesktopIcons.CurrentVisibility()==icons) &&
                    layout.Tiles.Select(t=>new Point(t.X,t.Y)).SequenceEqual(positions),
                    "Returning restores native icon visibility and original card coordinates");

                studio.SetWallpaperPage(true,false);
                studio.SetWallpaperPage(false,false);
                Check(Until(()=>DesktopIcons.CurrentVisibility()==icons),
                    "Rapid page changes leave native desktop icons in their original state");
            }
            finally {studio.SetWallpaperPage(false,false);Pump(180);}
            var disable=studio.BuildTrayMenu().Items.OfType<MenuItem>().Single(item=>Equals(item.Header,"关闭底边滑动翻页"));
            disable.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            Check(!grip.IsVisible && !studio.State.PageGesturesEnabled,"The tray can remove the swipe handle");
        }
        static void TestLiveFolderCard(Application app,Studio studio,string folder)
        {
            var tile=studio.State.Current.Tiles.Single(model=>model.Kind==Kind.Folder);
            var widget=app.Windows.Cast<Window>().Single(window=>window.Title.EndsWith(tile.Title));
            var source=Path.Combine(folder,"live-fixture");
            Directory.CreateDirectory(source);
            double radius=studio.State.Current.CardRadius;
            try
            {
                tile.FolderMode=FolderMode.Directory;tile.FolderPath=source;
                studio.UpdateFolderSources();studio.Refresh(Kind.Folder);
                var path=Path.Combine(source,"项目方案.txt");
                File.WriteAllText(path,"reference");
                Check(Until(()=>Find<Button>(widget).Any(b=>(b.ToolTip as string ?? "").StartsWith("项目方案.txt"))),
                    "A bound folder card updates its grid from a real directory");
                tile.FolderDensity=0;studio.Refresh(Kind.Folder);Pump(80);
                var relaxed=Find<System.Windows.Controls.Primitives.UniformGrid>(widget).Single().Columns;
                studio.State.Current.CardRadius=8.75;tile.FolderDensity=100;studio.Refresh(Kind.Folder);Pump(80);
                var compact=Find<System.Windows.Controls.Primitives.UniformGrid>(widget).Single().Columns;
                Check(compact>relaxed && Find<Border>(widget).Any(b=>b.CornerRadius.TopLeft==8.75),
                    "Density fits more columns and fractional radius reaches the actual card");
                for(int i=0;i<22;i++) File.WriteAllText(Path.Combine(source,"资料 "+i+".txt"),"sample");
                Check(Until(()=>Find<Button>(widget).Any(b=>Equals(b.ToolTip,"展开全部入口"))),
                    "Overflow offers an explicit way to open all live items");
                RecordWindow(widget,"live-folder-preview.png");
            }
            finally
            {
                tile.FolderMode=FolderMode.Shortcuts;tile.FolderDensity=-1;tile.FolderPath="";
                studio.State.Current.CardRadius=radius;studio.UpdateFolderSources();studio.Refresh(Kind.Folder);
                foreach(var file in Directory.EnumerateFiles(source)) File.Delete(file);
                Directory.Delete(source);
            }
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
            var lunar=LunarDate.For(today);
            var secondary=CalendarHighlights.Festivals(today,lunar).FirstOrDefault() ?? lunar.ShortLabel;
            Check(Find<TextBlock>(button).Any(t=>t.Text==secondary),"Month cells include their lunar or holiday labels");
            calendar.ShowCalendarLunar=false;studio.Refresh(Kind.Calendar);Pump(80);
            button=Find<Button>(widget).Single(b=> (b.ToolTip as string ?? "").StartsWith(today.ToString("M 月 d 日")+"  "));
            RecordWindow(widget,"calendar-preview.png");
            Exception trouble=null;
            var milestone=new Agenda {Day=today.AddDays(1),Category=AgendaKind.Birthday,EveryYear=true,Text="演示生日"};
            studio.State.Events.Add(milestone);
            var timer=new DispatcherTimer {Interval=TimeSpan.FromMilliseconds(190)};
            timer.Tick+=delegate {
                timer.Stop();
                var dialog=app.Windows.Cast<Window>().FirstOrDefault(w=>w.IsVisible && w.Title.StartsWith("日历"));
                if(dialog==null) return;
                try
                {
                    Check(Find<TextBlock>(dialog).Any(t=>t.Text==LunarDate.For(today).Description),"Date details show the full lunar date");
                    Check(Find<TextBlock>(dialog).Any(t=>t.Text=="节日倒计时") &&
                        Find<Button>(dialog).Any(b=>Equals(b.ToolTip,"查看所选年份的二十四节气")),
                        "Calendar details offer festival countdowns and the annual solar-term view");
                    Check(Find<System.Windows.Controls.Primitives.UniformGrid>(dialog).Any(grid=>grid.Rows==6 && grid.Columns==7),
                        "Calendar opens a full month alongside the selected day's details");
                    var next=Find<Button>(dialog).Single(b=>Equals(b.ToolTip,"后一天"));
                    next.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Pump(70);
                    Check(Find<TextBlock>(dialog).Any(t=>t.Text==LunarDate.For(today.AddDays(1)).Description) &&
                        Find<TextBlock>(dialog).Any(t=>t.Text=="演示生日"),"Selecting a day refreshes its lunar date and events in place");
                    Find<Button>(dialog).Single(b=>Equals(b.ToolTip,"纪念日")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    dialog.UpdateLayout();
                    Check(Find<TextBlock>(dialog).Any(t=>t.Text.Contains("还有 1 天")),"Calendar milestones show the next occurrence as a countdown");
                    InspectPlanner(app,"日程详情",()=>Click(Find<Button>(dialog).Single(b=>Equals(b.ToolTip,"添加日程"))),form=>{
                        var title=Find<TextBox>(form).Single(t=>{
                            var label=System.Windows.Automation.AutomationProperties.GetLabeledBy(t) as TextBlock;
                            return label!=null && label.Text=="名称";
                        });
                        title.Text="项目发布";
                        Find<ComboBox>(form).Single(c=>System.Windows.Automation.AutomationProperties.GetName(c)=="类型").SelectedIndex=(int)AgendaKind.Countdown;
                        Click(Find<Button>(form).Single(b=>Equals(b.ToolTip,"保存日程")));
                    });
                    Check(studio.State.Events.Any(e=>e.Text=="项目发布" && e.Category==AgendaKind.Countdown &&
                        !e.EveryYear && e.Day==today.AddDays(1)),"Calendar editor creates a dated personal countdown");
                    Find<Button>(dialog).Single(b=>Equals(b.ToolTip,"当天")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    dialog.UpdateLayout();
                    TestDateJump(dialog);
                    RecordWindow(dialog,"date-preview.png");
                }
                catch(Exception ex) {trouble=ex;}
                finally {dialog.Close();}
            };
            timer.Start();
            try {button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));}
            finally {timer.Stop();studio.State.Events.Remove(milestone);studio.State.Events.RemoveAll(e=>e.Text=="项目发布");}
            if(trouble!=null) throw trouble;
        }
        static void TestDateJump(Window dialog)
        {
            Check(TextOptions.GetTextFormattingMode(dialog)==TextFormattingMode.Display &&
                TextOptions.GetTextRenderingMode(dialog)==TextRenderingMode.Grayscale,"Planner uses pixel-aligned typography on transparent windows");
            var field=Find<DateField>(dialog).Single();
            var trigger=Find<Button>(field).Single(b=>Equals(b.ToolTip,"跳到日期"));
            Click(trigger);Pump(110);
            var popup=field.Children.OfType<System.Windows.Controls.Primitives.Popup>().Single();
            Check(popup.IsOpen,"Calendar jump opens the branded date popover");
            var panel=(FrameworkElement)popup.Child;
            var inputs=Find<TextBox>(panel).ToArray();
            inputs.Single(t=>System.Windows.Automation.AutomationProperties.GetName(t)=="年份").Text="2026";
            inputs.Single(t=>System.Windows.Automation.AutomationProperties.GetName(t)=="月份").Text="12";
            Click(Find<Button>(panel).Single(b=>Equals(b.ToolTip,"定位到输入的月份")));
            panel.UpdateLayout();
            RecordVisual(panel,"date-jump-preview.png");
            Click(Find<Button>(panel).Single(b=>Equals(b.ToolTip,"2026 年 12 月 25 日")));
            dialog.UpdateLayout();
            Check(!popup.IsOpen && field.SelectedDate==new DateTime(2026,12,25) &&
                Find<TextBlock>(dialog).Any(t=>t.Text=="12 月 25 日  星期五") &&
                Find<TextBlock>(dialog).Count(t=>t.Text=="圣诞节")>=2,
                "Choosing Christmas in the date popover updates the month and holiday detail");
        }
        static void TestNotebook(Application app,Studio studio,Window card,string folder)
        {
            var model=studio.State.Current.Tiles.Single(t=>t.Kind==Kind.Note);
            var oldBody=model.Note;
            var open=Find<Button>(card).Single(b=>Equals(b.ToolTip,"打开我的便签"));
            InspectPlanner(app,"我的便签",()=>Click(open),window=>{
                var title=Find<TextBox>(window).Single(t=>System.Windows.Automation.AutomationProperties.GetName(t)=="便签标题");
                var body=Find<TextBox>(window).Single(t=>System.Windows.Automation.AutomationProperties.GetName(t)=="便签正文");
                Check(body.Text==oldBody,"The full notebook opens the existing inline note");
                Click(Find<Button>(window).Single(b=>Equals(b.ToolTip,"新建便签")));
                title.Text="项目记录";body.Text="遇到的三个问题\n先整理需求，再验证数据。";
                Click(Find<Button>(window).Single(b=>Equals(b.ToolTip,"置顶")));
                Click(Find<Button>(window).Single(b=>Equals(b.ToolTip,"显示到卡片")));
                Click(Find<Button>(window).Single(b=>Equals(b.ToolTip,"保存便签")));
                var disk=new StateStore(folder).Load().Current.Tiles.Single(t=>t.Kind==Kind.Note);
                Check(disk.Note==oldBody && disk.Memos.Single().Body==body.Text && disk.Memos[0].Pinned &&
                    disk.ActiveMemoId==disk.Memos[0].Id && Find<TextBlock>(window).Any(t=>t.Text=="已保存在本机"),
                    "Explicit notebook save keeps the old note and persists the new pinned card note");
                window.UpdateLayout();RecordWindow(window,"notebook-preview.png");
            });
            Check(Find<TextBox>(card).Single().Text==model.Memos.Single().Body,"The selected notebook entry appears on the desktop card");
        }
        static void TestTaskPlanner(Application app,Studio studio,Window card,string folder)
        {
            var task=studio.State.Tasks.Single(t=>!t.Done);
            card.UpdateLayout();
            var open=Find<Button>(card).Single(b=>Equals(b.ToolTip,"打开待办清单"));
            InspectPlanner(app,"待办清单",()=>Click(open),window=>{
                Check(window.ShowInTaskbar && (GetWindowLong(new WindowInteropHelper(window).Handle,-20)&0x40080)==0x40000,
                    "Standalone task pages can be switched back to");
                Click(Find<Button>(window).Single(b=>Equals(b.ToolTip,task.Text)));
                var editor=Find<Button>(window).Single(b=>Equals(b.ToolTip,"编辑详情"));
                InspectPlanner(app,"编辑待办",()=>Click(editor),form=>{
                    Check(form.Owner==window && !form.ShowInTaskbar &&
                        (GetWindowLong(new WindowInteropHelper(form).Handle,-20)&0x40080)==0,
                        "Nested editors stay with their switchable parent without a duplicate entry");
                    Find<TextBox>(form).Single(t=>t.AcceptsReturn).Text="先收集资料，再整理成三点。";
                    Click(Find<Button>(form).Single(b=>Equals(b.ToolTip,"明天")));
                    var check=Find<CheckBox>(form).Single(c=>Equals(c.Content,"接收到点提醒"));
                    check.IsChecked=true;check.RaiseEvent(new RoutedEventArgs(CheckBox.ClickEvent));
                    Find<DateField>(form).Single(p=>System.Windows.Automation.AutomationProperties.GetName(p)=="提醒日期").SelectedDate=DateTime.Today.AddDays(1);
                    Click(Find<Button>(form).Single(b=>Equals(b.ToolTip,"保存任务")));
                });
                Click(Find<Button>(window).Single(b=>Equals(b.ToolTip,"设为重要")));
                window.UpdateLayout();
                var step=Find<TextBox>(window).Single(t=>System.Windows.Automation.AutomationProperties.GetName(t)=="添加一个步骤，回车保存");
                step.Text="列出资料清单";
                step.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice,PresentationSource.FromVisual(step),0,Key.Enter)
                    {RoutedEvent=UIElement.PreviewKeyDownEvent});
                studio.SaveNow();
                Click(Find<Button>(window).Single(b=>Equals(b.ToolTip,"计划")));
                window.UpdateLayout();
                var disk=new StateStore(folder).Load().Tasks.Single(t=>t.Id==task.Id);
                Check(disk.Due.Date==DateTime.Today.AddDays(1) && disk.Important && disk.Details.Length>0 &&
                    disk.ReminderUtc>DateTime.UtcNow && disk.Steps.Single().Text=="列出资料清单",
                    "Task page saves notes, date, reminder, importance and a checklist step");
                Check(Find<Button>(window).Any(b=>Equals(b.ToolTip,task.Text)),"Planned view includes tasks with a date or reminder");
                window.UpdateLayout();RecordWindow(window,"tasks-preview.png");
            });
        }
        static void Click(Button button) {button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));}
        static void InspectPlanner(Application app,string title,Action open,Action<Window> inspect)
        {
            Exception trouble=null;
            var timer=new DispatcherTimer {Interval=TimeSpan.FromMilliseconds(190)};
            timer.Tick+=delegate {
                timer.Stop();
                var dialog=app.Windows.Cast<Window>().FirstOrDefault(w=>w.IsVisible && w.Title.StartsWith(title));
                if(dialog==null) {trouble=new Exception("Missing planner window "+title);return;}
                try {inspect(dialog);}
                catch(Exception ex) {trouble=ex;}
                finally {if(dialog.IsVisible) dialog.Close();}
            };
            timer.Start();
            try {open();} finally {timer.Stop();}
            if(trouble!=null) throw trouble;
        }
        static void TestWeatherClock(Application app,Studio studio)
        {
            var tile=Tile.New(Kind.Clock,0,0);
            tile.Height=176;
            tile.Theme=ThemeId.Glass;
            tile.WeatherEnabled=true;
            tile.ClockCity=new WeatherCity {Name="深圳",Latitude=22.54,Longitude=114.06};
            var widget=new TileWindow(studio,tile);
            widget.Window.Show();
            var reading=new WeatherReading {Temperature=24,Low=20,High=26,Code=61,Day=false,FetchedUtc=DateTime.UtcNow,
                FeelsLike=23,Humidity=84,Wind=12,
                Hours=Enumerable.Range(0,6).Select(i=>new WeatherHour {Time="2026-12-01T"+(10+i)+":00",Temperature=22+i,RainChance=70-i*10}).ToArray(),
                Days=Enumerable.Range(1,5).Select(i=>new WeatherDay {Date="2026-12-0"+i,Low=19+i,High=25+i,Code=i<=2 ? 61 : 0}).ToArray()};
            widget.ShowClockWeather(reading,DateTime.Now);
            Pump(90);
            Check(Find<TextBlock>(widget.Window).Any(t=>t.Text=="深圳  24°  雨  20°–26°"),
                "Weather is shown on the clock card alongside the time");
            RecordWindow(widget.Window,"weather-clock-preview.png");
            var open=Find<Button>(widget.Window).Single(b=>Equals(b.ToolTip,"打开天气预报"));
            Exception trouble=null;
            var timer=new DispatcherTimer {Interval=TimeSpan.FromMilliseconds(180)};
            timer.Tick+=delegate {
                timer.Stop();
                var dialog=app.Windows.Cast<Window>().FirstOrDefault(w=>w.IsVisible && w.Title.StartsWith("天气预报"));
                if(dialog==null) {trouble=new InvalidOperationException("Forecast dialog did not open");return;}
                try
                {
                    widget.ShowClockWeather(reading,DateTime.Now);
                    var labels=Find<TextBlock>(dialog).Select(t=>t.Text).ToArray();
                    Check(labels.Contains("13:00") && labels.Contains("70%") && labels.Contains("12/5") &&
                        labels.Any(t=>t.Contains("湿度 84%")), "Clock action opens hourly, daily and current weather details");
                    dialog.UpdateLayout();
                    RecordWindow(dialog,"weather-forecast-preview.png");
                }
                catch(Exception ex) {trouble=ex;}
                finally {dialog.Close();}
            };
            timer.Start();
            try {open.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));} finally {timer.Stop();}
            widget.Window.Close();
            if(trouble!=null) throw trouble;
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
        static void TestAmbient(Application app,Studio studio,string folder)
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
            var wideCards=Find<Border>(ambient).Where(b=>b.Width>b.Height && b.Height==206).ToArray();
            Check(wideCards.Length==2 && wideCards.All(b=>b.Width>=400) &&
                Find<TextBlock>(ambient).Any(t=>t.FontSize==158),"Ambient keeps the large clock and wide app and notification cards");
            Check((GetWindowLong(handle,-20)&0x40080)==0x80,"Full-screen ambient mode stays out of Alt+Tab");
            RecordWindow(ambient,"ambient-preview.png");
            ambient.RaiseEvent(new System.Windows.Input.MouseButtonEventArgs(System.Windows.Input.Mouse.PrimaryDevice,0,System.Windows.Input.MouseButton.Left)
                {RoutedEvent=System.Windows.Input.Mouse.PreviewMouseDownEvent});
            Check(!app.Windows.Cast<Window>().Any(w=>w.Title.EndsWith("全屏息屏界面")),"Click closes the ambient window");
            studio.Ambient();Pump(120);
            Check(app.Windows.Cast<Window>().Any(w=>w.IsVisible && w.Title.EndsWith("全屏息屏界面")),"Production ambient path opens using the live desktop app inventory");
            studio.Ambient();
            var launch=studio.BuildTrayMenu().Items.OfType<MenuItem>().Single(item=>Equals(item.Header,"息屏小组件设置…"));
            var originalPositions=studio.State.Current.Tiles.Select(t=>new Point(t.X,t.Y)).ToArray();
            InspectPlanner(app,"息屏小组件设置",()=>launch.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent)),dialog=>{
                var style=GetWindowLong(new WindowInteropHelper(dialog).Handle,-20);
                Check(dialog.ShowInTaskbar && (style&0x40080)==0x40000,"Ambient settings have an Alt+Tab application entry");
                foreach(var name in new[]{"保留大时钟和日期","正在运行","桌构通知","日历","待办","专注计时"})
                {
                    var box=Find<CheckBox>(dialog).Single(c=>Equals(c.Content,name));
                    box.IsChecked=box.IsChecked!=true;box.RaiseEvent(new RoutedEventArgs(CheckBox.ClickEvent));
                    dialog.UpdateLayout();
                }
                Click(Find<Button>(dialog).Single(b=>Equals(b.ToolTip,"专注计时 向前")));
                dialog.UpdateLayout();RecordWindow(dialog,"ambient-settings-preview.png");
                Click(Find<Button>(dialog).Single(b=>Equals(b.ToolTip,"全屏预览")));
                Pump(100);
                var preview=app.Windows.Cast<Window>().Single(w=>w.IsVisible && w.Title.EndsWith("全屏息屏界面"));
                try
                {
                    Check(studio.State.AmbientLayout.ShowClock && studio.State.AmbientLayout.Widgets.Contains(AmbientWidget.Apps) &&
                        Find<TextBlock>(preview).Any(t=>t.Text=="专注计时") && !Find<TextBlock>(preview).Any(t=>t.Text=="正在运行"),
                        "Full-screen preview uses the draft without saving it");
                }
                finally {preview.Close();}
                Click(Find<Button>(dialog).Single(b=>Equals(b.ToolTip,"保存设置")));
            });
            var stored=new StateStore(folder).Load().AmbientLayout;
            Check(!stored.ShowClock && stored.Widgets.SequenceEqual(new[]{AmbientWidget.Calendar,AmbientWidget.Focus,AmbientWidget.Tasks}) &&
                studio.State.Current.Tiles.Select(t=>new Point(t.X,t.Y)).SequenceEqual(originalPositions),
                "Ambient settings persist independently of the desktop layout");
            studio.OpenAmbient(sample);Pump(180);
            ambient=app.Windows.Cast<Window>().Single(w=>w.Title.EndsWith("全屏息屏界面"));
            try
            {
                var squares=Find<Border>(ambient).Where(b=>b.Width==206 && b.Height==206).ToArray();
                Check(squares.Length==3 && squares.Select(b=>System.Windows.Automation.AutomationProperties.GetName(b))
                    .SequenceEqual(new[]{"日历","专注计时","待办"}) &&
                    !Find<TextBlock>(ambient).Any(t=>t.Text=="正在运行" || t.Text=="桌构通知"),
                    "Ambient uses only the configured square widgets in the saved order");
                RecordWindow(ambient,"ambient-custom-preview.png");
            }
            finally {ambient.Close();}
            var add=studio.BuildTrayMenu().Items.OfType<MenuItem>().Single(i=>Equals(i.Header,"添加桌面息屏入口"));
            add.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));Pump(120);
            var launcher=app.Windows.Cast<Window>().Single(w=>w.Title.EndsWith("息屏入口"));
            var launchButton=Find<Button>(launcher).Single(b=>Equals(b.ToolTip,"进入全屏息屏"));
            Check(!studio.Editing && launchButton.IsEnabled && launcher.Width>launcher.Height &&
                (GetWindowLong(new WindowInteropHelper(launcher).Handle,-20)&0x40080)==0x80,
                "Desktop launcher is a compact single control outside Alt+Tab");
            Check(app.Windows.Cast<Window>().Where(w=>w.IsVisible && w.Title.StartsWith("桌构 · ") && w!=launcher)
                .All(w=>!new Rect(w.Left,w.Top,w.Width,w.Height).IntersectsWith(new Rect(launcher.Left,launcher.Top,launcher.Width,launcher.Height))),
                "Adding the launcher finds a spot without covering other widgets");
            RecordWindow(launcher,"ambient-entry-preview.png");
            Click(launchButton);Pump(120);
            ambient=app.Windows.Cast<Window>().Single(w=>w.Title.EndsWith("全屏息屏界面"));
            try
            {
                Check(Find<TextBlock>(ambient).Any(t=>t.Text=="专注计时") &&
                    Find<TextBlock>(ambient).Any(t=>t.Text=="待办"),"The desktop widget opens the configured full-screen ambient layout in one click");
            }
            finally {ambient.Close();}
            TestLauncherEditing(app,studio,launcher,launchButton,folder);
        }
        static void TestLauncherEditing(Application app,Studio studio,Window launcher,Button button,string folder)
        {
            button.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice,0,MouseButton.Left)
                {RoutedEvent=Mouse.PreviewMouseDownEvent});
            Pump(650);
            Check(studio.Editing,"Holding the launcher button itself enters desktop edit mode");
            Click(button);
            Check(!app.Windows.Cast<Window>().Any(w=>w.Title.EndsWith("全屏息屏界面")),
                "Completing a recognized long press cannot also open the ambient screen");
            var editing=app.Windows.Cast<Window>().Single(w=>w.Title==launcher.Title);
            editing.UpdateLayout();
            var handle=Find<System.Windows.Controls.Primitives.Thumb>(editing)
                .Single(t=>Equals(t.ToolTip,"拖动调整大小"));
            var center=handle.TranslatePoint(new Point(handle.ActualWidth/2,handle.ActualHeight/2),editing);
            var hit=editing.InputHitTest(center) as DependencyObject;
            while(hit!=null && hit!=handle) hit=VisualTreeHelper.GetParent(hit);
            Check(hit==handle && !Find<Button>(editing).Any(b=>Equals(b.ToolTip,"组件设置")),
                "The resized launcher leaves its handle reachable and moves settings to the context menu");
            var tile=studio.State.Current.Tiles.Single(t=>t.Kind==Kind.AmbientEntry);
            var start=System.Windows.Forms.Cursor.Position;
            try
            {
                var point=editing.PointToScreen(center);
                var position=new System.Drawing.Point((int)point.X,(int)point.Y);
                System.Windows.Forms.Cursor.Position=position;
                handle.RaiseEvent(new System.Windows.Controls.Primitives.DragStartedEventArgs(0,0)
                    {RoutedEvent=System.Windows.Controls.Primitives.Thumb.DragStartedEvent});
                System.Windows.Forms.Cursor.Position=new System.Drawing.Point(position.X-37,position.Y-11);
                handle.RaiseEvent(new System.Windows.Controls.Primitives.DragDeltaEventArgs(-37,-11)
                    {RoutedEvent=System.Windows.Controls.Primitives.Thumb.DragDeltaEvent});
                handle.RaiseEvent(new System.Windows.Controls.Primitives.DragCompletedEventArgs(-37,-11,false)
                    {RoutedEvent=System.Windows.Controls.Primitives.Thumb.DragCompletedEvent});
            }
            finally {System.Windows.Forms.Cursor.Position=start;}
            studio.SaveNow();
            var loaded=new StateStore(folder).Load().Current.Tiles.Single(t=>t.Kind==Kind.AmbientEntry);
            Check(tile.Width>=56 && tile.Width<104 && tile.Height>=44 && loaded.Width==tile.Width && loaded.Height==tile.Height,
                "Dragging the resize handle shrinks the launcher with snapping enabled and saves its size");
            editing.UpdateLayout();
            RecordWindow(editing,"ambient-entry-editor-preview.png");
            studio.SetEditing(false);Pump(100);
        }
        static void RecordWindow(Window window,string file)
        {
            RecordVisual((FrameworkElement)window.Content,file);
        }
        static void RecordVisual(FrameworkElement content,string file)
        {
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
                    Check(dialog.ShowInTaskbar && (GetWindowLong(new WindowInteropHelper(dialog).Handle,-20)&0x40080)==0x40000 &&
                        field.Template!=null && field.VerticalScrollBarVisibility==ScrollBarVisibility.Hidden,"Styled dialog with one-line input and Alt+Tab access: "+title);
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
