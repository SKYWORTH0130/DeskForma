using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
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
            var copy=s.Current.Copy("Test");var folderCopy=copy.Tiles.Single(t=>t.Kind==Kind.Folder);
            folderCopy.Entries[0].Name="Changed";copy.Tiles[0].X=123;
            Check(s.Current.Tiles[0].X!=123 && s.Current.Tiles.Single(t=>t.Kind==Kind.Folder).Entries[0].Name!="Changed","Layout copies are independent");
            s.Tasks.Add(new Todo {Text="准备提案"}); s.Focus.TaskId=s.Tasks[0].Id;
            var utc=new DateTime(2026,1,2,3,0,0,DateTimeKind.Utc);
            s.Focus.Toggle(utc);s.Focus.Toggle(utc.AddMinutes(3));Check(s.Focus.Remaining==1320 && !s.Focus.Running,"Pause uses elapsed wall time");
            s.Focus.Toggle(utc.AddHours(1));store.Save(s);
            var restored=store.Load();Check(restored.Focus.SecondsLeft(utc.AddHours(1).AddMinutes(2))==1200,"Running focus survives restart");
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
            File.WriteAllText(path,File.ReadAllText(path).Replace("<Version>1</Version>","<Version>2</Version>"));
            bool newer=false;try{store.Load();}catch(NotSupportedException){newer=true;}
            Check(newer,"Newer data version is protected");
            Check(Launcher.Web("https://example.com") && !Launcher.Web("javascript:alert(1)"),"Web entries accept HTTP(S)");
            Check(Placement.Snap(13)==16 && Placement.Snap(-13)==-16,"Grid snapping across the origin");
            var agenda=new Agenda {Day=new DateTime(2026,4,7),Minute=600,Lead=15};
            s.Events.Add(agenda);
            Check(s.TakeReminders(agenda.AlertUtc.AddSeconds(-1)).Count==0 && s.TakeReminders(agenda.AlertUtc).Single()==agenda,"Timed reminder respects advance interval");
            Check(s.TakeReminders(agenda.AlertUtc.AddDays(1)).Count==0,"Delivered reminders do not replay");
        }
        static void Desktop(string folder)
        {
            var app=new Application {ShutdownMode=ShutdownMode.OnExplicitShutdown};
            var state=Workspace.FirstRun();var studio=new Studio(app,new StateStore(folder),state);
            studio.Start();Pump(700);
            var windows=app.Windows.Cast<Window>().ToList();
            Check(windows.Count==7 && windows.All(w=>w.IsLoaded && w.IsVisible && !w.Topmost),"Six live WPF widgets and desktop toolbar");
            var zorder=new System.Collections.Generic.List<IntPtr>();
            EnumWindows((handle,unused)=>{if(IsWindowVisible(handle)) zorder.Add(handle);return true;},IntPtr.Zero);
            int shell=zorder.FindIndex(h=>FindWindowEx(h,IntPtr.Zero,"SHELLDLL_DefView",null)!=IntPtr.Zero);
            var handles=windows.Select(w=>new WindowInteropHelper(w).Handle).ToArray();
            Check(shell>=0 && handles.All(h=>zorder.IndexOf(h)>=0 && zorder.IndexOf(h)<shell && (GetWindowLong(h,-20)&8)==0),"Native windows sit above Explorer's icon host outside the topmost band");
            Check(windows.All(w=>w.Left>=studio.Grid.Area.Left-1 && w.Top>=studio.Grid.Area.Top-1 && w.Left+w.Width<=studio.Grid.Area.Right+1 && w.Top+w.Height<=studio.Grid.Area.Bottom+1),"All surfaces inside monitor work area");
            var target=Path.Combine(folder,"reference.txt");
            File.WriteAllText(target,"keep this file");
            var folderTile=state.Current.Tiles.Single(t=>t.Kind==Kind.Folder);
            folderTile.Include(target);folderTile.Include(target);
            Check(folderTile.Entries.Count(e=>e.Target==target)==1 && File.ReadAllText(target)=="keep this file","Folder references deduplicate without modifying the original");
            folderTile.Entries.RemoveAt(folderTile.Entries.Count-1);
            var taskButton=Find<Button>(windows.Single(w=>w.Title.EndsWith("待办事项"))).First(b=>b.ToolTip.ToString()=="添加待办");
            Check(taskButton.IsEnabled,"Task creation control is enabled");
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
            studio.SetEditing(true);Pump(150);
            Check(app.Windows.Cast<Window>().Count(w=>Find<System.Windows.Controls.Primitives.Thumb>(w).Any())==6,"Edit handles appear on every widget");
            studio.SetEditing(false);Pump(150);
            Preview(app,studio);
            var proc=Process.GetCurrentProcess();var cpu=proc.TotalProcessorTime;var sw=Stopwatch.StartNew();Pump(10000);proc.Refresh();
            Console.WriteLine("Idle sample: "+sw.Elapsed.TotalSeconds.ToString("F1")+" s; CPU "+(proc.TotalProcessorTime-cpu).TotalMilliseconds.ToString("F1")+" ms; working set "+(proc.WorkingSet64/1048576.0).ToString("F1")+" MiB; private "+(proc.PrivateMemorySize64/1048576.0).ToString("F1")+" MiB.");
            studio.Quit();Pump(10);
            Check(new StateStore(folder).Load().Tasks.Count==2,"Exit flushes latest data");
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
        static void Preview(Application app,Studio studio)
        {
            // Render our own content only; the user's desktop and unrelated windows are never captured.
            var visual=new DrawingVisual();
            using(var dc=visual.RenderOpen())
            {
                dc.DrawRectangle(V.Brush("#D3DCD2"),null,new Rect(0,0,872,540));
                foreach(var w in app.Windows.Cast<Window>())
                {
                    var content=(FrameworkElement)w.Content;
                    var tile=studio.State.Current.Tiles.FirstOrDefault(t=>"桌构 · "+t.Title==w.Title);
                    var dst=tile==null ? new Rect(398,12,450,44) : new Rect(24+tile.X,80+tile.Y,tile.Width,tile.Height);
                    dc.DrawRectangle(new VisualBrush(content){Stretch=Stretch.Fill},null,dst);
                }
            }
            var bmp=new RenderTargetBitmap(872,540,96,96,PixelFormats.Pbgra32);bmp.Render(visual);
            var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(bmp));
            var path=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"preview.png");
            using(var file=File.Create(path)) encoder.Save(file);
            Check(new FileInfo(path).Length>10000,"Actual component visual preview rendered");
        }
    }
}
