using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Xml;
using System.Xml.Serialization;

namespace DeskForma
{
    public enum Kind { Clock, Folder, Tasks, Focus, Note, Calendar, Alarm, AmbientEntry }
    public enum ThemeId { Inherit, Night, Fog, Moss, Sand, Glass }
    public enum FolderMode { Shortcuts, Directory, Desktop, Collection }
    public enum FolderCategory { All, Applications, Files, Folders, Unsorted }

    public static class Catalog
    {
        public static readonly string[] Names = { "时钟", "大文件夹", "待办事项", "专注计时", "便签", "日历", "计时器与闹钟", "息屏入口" };
        public static readonly string[] Symbols = { "\uE917", "\uE8B7", "\uE9D5", "\uE916", "\uE70B", "\uE787", "\uEA8F", "\uE7E8" };
        public static string Name(Kind kind) { return Names[(int)kind]; }
        public static string Symbol(Kind kind) { return Symbols[(int)kind]; }
    }

    public class Entry
    {
        public string Name = "", Target = "";
        public Entry() {}
        public Entry(string name, string target) { Name = name; Target = target; }
    }
    public class Tile
    {
        internal const double AmbientEntryWidth=104,AmbientEntryHeight=52;
        public Kind Kind;
        public string Title = "", Note = "";
        public string NoteTitle="", ActiveMemoId="";
        public bool NotePinned;
        public DateTime NoteUpdated;
        public List<Memo> Memos=new List<Memo>();
        public List<Entry> Entries = new List<Entry>();
        public double X, Y, Width = 264, Height = 208;
        public bool Locked, Alternate, CustomOpacity;
        public bool HideClockHeader, HideClockArt, HideEntryNames;
        public bool ShowCalendarLunar, WeatherEnabled, FolderListView;
        public string FolderId=Guid.NewGuid().ToString("N"), FolderPath="", FolderKeywords="";
        public string CollectionId="";
        public FolderMode FolderMode;
        public FolderCategory FolderCategory;
        public double FolderDensity=-1;
        public WeatherCity ClockCity;
        public ThemeId Theme;
        public AlarmState Alarm;
        public int Opacity = 96;
        public double ExactOpacity = -1;
        public void Include(string target)
        {
            if(String.IsNullOrWhiteSpace(target) || Entries.Any(e=>String.Equals(e.Target,target,StringComparison.OrdinalIgnoreCase))) return;
            var name=Launcher.Web(target) ? new Uri(target).Host : Path.GetFileName(target.TrimEnd('\\','/'));
            var extension=Path.GetExtension(name);
            if(String.Equals(extension,".lnk",StringComparison.OrdinalIgnoreCase) || String.Equals(extension,".url",StringComparison.OrdinalIgnoreCase))
                name=Path.GetFileNameWithoutExtension(name);
            Entries.Add(new Entry(String.IsNullOrEmpty(name) ? target : name,target));
        }
        public bool MoveEntry(Entry entry,int index)
        {
            int old=Entries.IndexOf(entry);
            if(old<0) return false;
            int next=Math.Max(0,Math.Min(Entries.Count-1,index));
            if(old==next) return false;
            Entries.RemoveAt(old);Entries.Insert(next,entry);
            return true;
        }
        public Tile Copy()
        {
            var copy = (Tile)MemberwiseClone();
            copy.FolderId=Guid.NewGuid().ToString("N");
            copy.Entries = Entries.Select(e => new Entry(e.Name, e.Target)).ToList();
            copy.Memos=Memos.Select(m=>m.Copy()).ToList();
            if(ClockCity!=null) copy.ClockCity=new WeatherCity {Name=ClockCity.Name,Latitude=ClockCity.Latitude,Longitude=ClockCity.Longitude};
            if (Alarm != null) copy.Alarm = Alarm.CopySettings();
            return copy;
        }
        public static Tile New(Kind kind, double x, double y)
        {
            var tile=new Tile {Kind=kind,Title=Catalog.Name(kind),X=x,Y=y,Alarm=kind==Kind.Alarm ? new AlarmState() : null};
            if(kind==Kind.AmbientEntry) {tile.Width=AmbientEntryWidth;tile.Height=AmbientEntryHeight;}
            return tile;
        }
    }
    public class Layout
    {
        public string Name = "", Monitor = "";
        public int Gap = 16;
        public bool FreePlacement;
        public ThemeId Theme = ThemeId.Night;
        public double DockX = -1, DockY = -1;
        public double CardRadius=19, FolderDensity=50;
        public List<DesktopAssignment> DesktopAssignments=new List<DesktopAssignment>();
        public List<Tile> Tiles = new List<Tile>();
        public Layout Copy(string name)
        {
            var layout=new Layout { Name = name, Monitor = Monitor, Gap = Gap, FreePlacement = FreePlacement, Theme = Theme,
                DockX = DockX, DockY = DockY, CardRadius=CardRadius, FolderDensity=FolderDensity,
                Tiles = Tiles.Select(w => w.Copy()).ToList() };
            var ids=Tiles.Select((tile,index)=>new {tile.FolderId,NewId=layout.Tiles[index].FolderId})
                .GroupBy(pair=>pair.FolderId).ToDictionary(group=>group.Key,group=>group.First().NewId);
            foreach(var assignment in DesktopAssignments.Where(item=>ids.ContainsKey(item.FolderId)))
                layout.DesktopAssignments.Add(new DesktopAssignment {Path=assignment.Path,FolderId=ids[assignment.FolderId]});
            return layout;
        }
    }
    public class Todo
    {
        public string Id = Guid.NewGuid().ToString("N"), Text = "";
        public string Details="";
        public bool Done, Important, Reminded;
        public DateTime Completed, Due, ReminderUtc;
        public List<TodoStep> Steps=new List<TodoStep>();
    }
    public class TodoStep
    {
        public string Text="";
        public bool Done;
    }
    public enum AgendaKind { Event, Birthday, Anniversary, Countdown }
    public partial class Agenda
    {
        public DateTime Day;
        public string Text = "";
        // Negative minutes denote an all-day event, including data from the first schema.
        public int Minute = -1, Lead = -1;
        public bool Notified;
        public AgendaKind Category;
        public bool EveryYear;
        public DateTime LastNotifiedDay;
        public string Details="";
        [XmlIgnore] public DateTime AlertUtc
        {
            get { return AlertFor(Day); }
        }
    }
    public class Session
    {
        public DateTime EndUtc;
        public int Seconds;
        public string TaskId = "", TaskName = "";
    }
    public class FocusState
    {
        public int Minutes = 25, RestMinutes = 5, Remaining = 1500;
        public bool Rest;
        public string TaskId = "";
        public DateTime EndUtc;
        public bool Running { get { return EndUtc != DateTime.MinValue; } }
        public int SecondsLeft(DateTime utc)
        {
            return Running ? Math.Max(0, (int)Math.Ceiling((EndUtc - utc).TotalSeconds)) : Remaining;
        }
        public void Toggle(DateTime utc)
        {
            if (Running) { Remaining = SecondsLeft(utc); EndUtc = DateTime.MinValue; }
            else EndUtc = utc.AddSeconds(Remaining);
        }
        public void Reset()
        {
            EndUtc = DateTime.MinValue;
            Remaining = 60 * (Rest ? RestMinutes : Minutes);
        }
    }

    public class Workspace
    {
        public const int CurrentVersion = 12;
        public int Version = CurrentVersion, Active;
        public bool Muted;
        public bool AlwaysShowToolbar;
        public bool WelcomePending;
        public bool PageGesturesEnabled=true;
        public AmbientOptions AmbientLayout=new AmbientOptions();
        public List<Layout> Layouts = new List<Layout>();
        public List<Todo> Tasks = new List<Todo>();
        public List<Agenda> Events = new List<Agenda>();
        public List<Session> Sessions = new List<Session>();
        public FocusState Focus = new FocusState();
        [XmlIgnore] public Layout Current { get { return Layouts[Active]; } }
        [XmlIgnore] public IEnumerable<Tile> Alarms
        {
            get { return Layouts.SelectMany(layout=>layout.Tiles).Where(tile=>tile.Kind==Kind.Alarm && tile.Alarm!=null); }
        }
        public List<Agenda> TakeReminders(DateTime utc)
        {
            return Events.Where(item=>item.TakeAlert(utc)).ToList();
        }
        public List<Todo> TakeTaskReminders(DateTime utc)
        {
            var due=Tasks.Where(task=>!task.Done && !task.Reminded && task.ReminderUtc!=DateTime.MinValue &&
                task.ReminderUtc<=utc).ToList();
            foreach(var task in due) task.Reminded=true;
            return due;
        }
        public bool FinishFocus(DateTime utc)
        {
            if (!Focus.Running || Focus.SecondsLeft(utc) > 0) return false;
            if (!Focus.Rest)
            {
                var task = Tasks.FirstOrDefault(t => t.Id == Focus.TaskId);
                Sessions.Add(new Session { EndUtc = Focus.EndUtc, Seconds = Focus.Minutes * 60,
                    TaskId = Focus.TaskId, TaskName = task == null ? "" : task.Text });
            }
            Focus.Rest = !Focus.Rest;
            Focus.Reset();
            return true;
        }
        public static Workspace FirstRun()
        {
            var state = new Workspace();
            var layout = new Layout { Name = "日常桌面" };
            var clock = Tile.New(Kind.Clock, 0, 0);
            var tasks = Tile.New(Kind.Tasks, 280, 0);
            var folder = Tile.New(Kind.Folder, 560, 0);
            folder.Title = "常用工具";
            folder.Entries.Add(new Entry("资源管理器", Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe")));
            folder.Entries.Add(new Entry("记事本", Path.Combine(Environment.SystemDirectory, "notepad.exe")));
            folder.Entries.Add(new Entry("计算器", Path.Combine(Environment.SystemDirectory, "calc.exe")));
            folder.Entries.Add(new Entry("文档", Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments)));
            var focus = Tile.New(Kind.Focus, 0, 224);
            var note = Tile.New(Kind.Note, 280, 224);
            var calendar = Tile.New(Kind.Calendar, 560, 224);
            layout.Tiles.AddRange(new[] { clock, tasks, folder, focus, note, calendar });
            state.Layouts.Add(layout);
            var quiet = new Layout { Name = "极简桌面" };
            quiet.Tiles.Add(Tile.New(Kind.Clock, 560, 0));
            state.Layouts.Add(quiet);
            return state;
        }
    }
    public class StateStore
    {
        static readonly XmlSerializer Serializer = new XmlSerializer(typeof(Workspace));
        readonly string path;
        internal string CollectionRoot {get {return Path.Combine(Path.GetDirectoryName(path),"Collections");}}
        internal string WallpaperRecoveryPath {get {return Path.Combine(Path.GetDirectoryName(path),"wallpaper-icons.state");}}
        internal bool OfferAmbientEntry {get;private set;}
        public string Notice = "";
        bool recovered;
        public StateStore(string folder) { path = Path.Combine(folder, "workspace.xml"); }
        Workspace Read(string file)
        {
            using (var xml = XmlReader.Create(file, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null }))
            {
                var state = (Workspace)Serializer.Deserialize(xml);
                if (state.Version < 1 || state.Version > Workspace.CurrentVersion)
                    throw new NotSupportedException("此数据版本需要更新的 DeskForma。");
                if (state.Layouts.Count == 0 || state.Active < 0 || state.Active >= state.Layouts.Count)
                    throw new InvalidDataException("布局索引无效。");
                if(state.Version<3)
                    foreach(var tile in state.Alarms) tile.Alarm.MigrateAlarm();
                if(state.Version<8) state.PageGesturesEnabled=true;
                OfferAmbientEntry=state.Version<11;
                if(state.Version<12)
                    foreach(var tile in state.Layouts.SelectMany(layout=>layout.Tiles)
                        .Where(tile=>tile.Kind==Kind.AmbientEntry && !tile.Locked && tile.Height>=88))
                    {
                        tile.Width=Math.Min(tile.Width,Tile.AmbientEntryWidth);
                        tile.Height=Tile.AmbientEntryHeight;
                    }
                state.Version = Workspace.CurrentVersion;
                return state;
            }
        }
        public Workspace Load()
        {
            if (File.Exists(path))
            {
                try { return Read(path); }
                catch (NotSupportedException) { throw; }
                catch (InvalidOperationException) { recovered = true; }
                catch (InvalidDataException) { recovered = true; }
                catch (XmlException) { recovered = true; }
            }
            if (File.Exists(path + ".bak"))
            {
                var backup = Read(path + ".bak");
                Notice = "已从上一次的本地备份恢复桌面。";
                return backup;
            }
            if (recovered) Notice = "数据文件无法读取。原文件会保存在数据目录，已打开初始布局。";
            var initial=Workspace.FirstRun();
            initial.WelcomePending=!recovered;
            return initial;
        }
        public void Save(Workspace state)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            string temp = path + ".tmp";
            using (var stream = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                Serializer.Serialize(stream, state);
                stream.Flush(true);
            }
            if (File.Exists(path))
            {
                string backup = recovered ? path + ".damaged-" + Guid.NewGuid().ToString("N") : path + ".bak";
                File.Replace(temp, path, backup);
            }
            else File.Move(temp, path);
            recovered = false;
        }
    }
}
