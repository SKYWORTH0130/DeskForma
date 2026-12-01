using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Threading;

namespace DeskForma
{
    public class DesktopAssignment
    {
        public string Path="", FolderId="";
    }

    sealed class FolderItem
    {
        static readonly HashSet<string> ApplicationExtensions=new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            {".lnk",".url",".exe",".appref-ms"};
        public Entry Entry;
        public bool IsDirectory;
        public bool IsApplication
        {
            get {return !IsDirectory && ApplicationExtensions.Contains(Path.GetExtension(Entry.Target));}
        }
    }

    static class DesktopFolders
    {
        public static string[] Roots()
        {
            return new[]{Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
                Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory)}
                .Where(p=>p.Length>0).Select(Normalize).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        }
        public static string Normalize(string path)
        {
            if(String.IsNullOrWhiteSpace(path)) return "";
            var full=Path.GetFullPath(path);
            return full.Length==Path.GetPathRoot(full).Length ? full : full.TrimEnd('\\','/');
        }
        public static bool IsDirectChild(string path,string[] roots)
        {
            if(String.IsNullOrWhiteSpace(path)) return false;
            try
            {
                if(!Path.IsPathRooted(path)) return false;
                var parent=Path.GetDirectoryName(Normalize(path));
                return parent!=null && roots.Contains(Normalize(parent),StringComparer.OrdinalIgnoreCase);
            }
            catch(ArgumentException) {return false;}
            catch(NotSupportedException) {return false;}
            catch(PathTooLongException) {return false;}
        }
        public static void Assign(Layout layout,string path,Tile tile)
        {
            layout.DesktopAssignments.RemoveAll(a=>String.Equals(a.Path,path,StringComparison.OrdinalIgnoreCase));
            if(tile!=null) layout.DesktopAssignments.Add(new DesktopAssignment {Path=path,FolderId=tile.FolderId});
        }
        public static bool IsOverview(Tile tile)
        {return tile.FolderCategory==FolderCategory.All && String.IsNullOrWhiteSpace(tile.FolderKeywords);}
        public static IEnumerable<FolderItem> Filter(Layout layout,Tile tile,IEnumerable<FolderItem> items)
        {
            if(IsOverview(tile)) return items;
            var folders=layout.Tiles.Where(t=>t.Kind==Kind.Folder && t.FolderMode==FolderMode.Desktop && !IsOverview(t)).ToArray();
            var activeIds=new HashSet<string>(folders.Select(t=>t.FolderId));
            var routes=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
            foreach(var route in layout.DesktopAssignments.Where(a=>activeIds.Contains(a.FolderId))) routes[route.Path]=route.FolderId;
            var rules=folders.Where(t=>t.FolderCategory!=FolderCategory.Unsorted)
                .Select(t=>new {
                    Tile=t,
                    Words=t.FolderKeywords.Split(new[]{',','，',';','；','\r','\n'},StringSplitOptions.RemoveEmptyEntries)
                        .Select(word=>word.Trim()).Where(word=>word.Length>0).ToArray()
                }).ToArray();
            var unsorted=folders.FirstOrDefault(t=>t.FolderCategory==FolderCategory.Unsorted);
            return items.Where(item=>{
                string destination;
                if(routes.TryGetValue(item.Entry.Target,out destination))
                    return destination==tile.FolderId;
                var match=rules.FirstOrDefault(rule=>Matches(rule.Tile.FolderCategory,rule.Words,item));
                return (match==null ? unsorted : match.Tile)==tile;
            });
        }
        static bool Matches(FolderCategory category,string[] words,FolderItem item)
        {
            if(category==FolderCategory.Applications && !item.IsApplication) return false;
            if(category==FolderCategory.Folders && !item.IsDirectory) return false;
            if(category==FolderCategory.Files && (item.IsDirectory || item.IsApplication)) return false;
            return words.Length==0 || words.Any(word=>item.Entry.Name.IndexOf(word,StringComparison.OrdinalIgnoreCase)>=0);
        }
    }

    sealed class FolderSnapshot
    {
        public readonly FolderItem[] Items;
        public readonly bool Available;
        FolderSnapshot(FolderItem[] items,bool available) {Items=items;Available=available;}
        public static FolderSnapshot Read(string directory)
        {
            var items=new List<FolderItem>();
            try
            {
                foreach(var path in Directory.EnumerateFileSystemEntries(directory))
                {
                    FileAttributes attributes;
                    try {attributes=File.GetAttributes(path);}
                    catch(FileNotFoundException) {continue;}
                    catch(DirectoryNotFoundException) {continue;}
                    catch(UnauthorizedAccessException) {continue;}
                    if((attributes&(FileAttributes.Hidden|FileAttributes.System))!=0) continue;
                    bool folder=(attributes&FileAttributes.Directory)!=0;
                    var name=Path.GetFileName(path);
                    var extension=Path.GetExtension(path);
                    if(!folder && (extension.Equals(".lnk",StringComparison.OrdinalIgnoreCase) || extension.Equals(".url",StringComparison.OrdinalIgnoreCase)))
                        name=Path.GetFileNameWithoutExtension(path);
                    items.Add(new FolderItem {Entry=new Entry(name,path),IsDirectory=folder});
                }
                return new FolderSnapshot(items.OrderByDescending(i=>i.IsDirectory)
                    .ThenBy(i=>i.Entry.Name,StringComparer.CurrentCultureIgnoreCase).ThenBy(i=>i.Entry.Target,StringComparer.Ordinal).ToArray(),true);
            }
            catch(IOException) {return new FolderSnapshot(new FolderItem[0],false);}
            catch(UnauthorizedAccessException) {return new FolderSnapshot(new FolderItem[0],false);}
            catch(ArgumentException) {return new FolderSnapshot(new FolderItem[0],false);}
            catch(NotSupportedException) {return new FolderSnapshot(new FolderItem[0],false);}
        }
        public bool Equivalent(FolderSnapshot other)
        {
            return other!=null && Available==other.Available && Items.Length==other.Items.Length &&
                Items.Zip(other.Items,(a,b)=>a.IsDirectory==b.IsDirectory && a.Entry.Target==b.Entry.Target).All(same=>same);
        }
    }

    sealed class LiveFolders : IDisposable
    {
        readonly Dispatcher dispatcher=Dispatcher.CurrentDispatcher;
        readonly DispatcherTimer debounce=new DispatcherTimer {Interval=TimeSpan.FromMilliseconds(350)};
        readonly DispatcherTimer reconcile=new DispatcherTimer {Interval=TimeSpan.FromSeconds(20)};
        readonly Dictionary<string,FolderSnapshot> snapshots=new Dictionary<string,FolderSnapshot>(StringComparer.OrdinalIgnoreCase);
        readonly Dictionary<string,FileSystemWatcher> watchers=new Dictionary<string,FileSystemWatcher>(StringComparer.OrdinalIgnoreCase);
        readonly Action changed;
        readonly Action<string,string> renamed;
        string[] roots=new string[0];
        int generation, eventQueued;
        bool disposed, running, again;

        public LiveFolders(Action changed,Action<string,string> renamed)
        {
            this.changed=changed;this.renamed=renamed;
            debounce.Tick+=delegate {debounce.Stop();Scan();};
            reconcile.Tick+=delegate {Scan();};
        }
        public FolderSnapshot Snapshot(string path)
        {
            FolderSnapshot value;
            return snapshots.TryGetValue(path,out value) ? value : null;
        }
        public void SetRoots(IEnumerable<string> paths)
        {
            var next=paths.Where(p=>!String.IsNullOrWhiteSpace(p)).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
            if(new HashSet<string>(roots,StringComparer.OrdinalIgnoreCase).SetEquals(next)) return;
            generation++;roots=next;
            foreach(var key in watchers.Keys.Where(key=>!next.Contains(key,StringComparer.OrdinalIgnoreCase)).ToArray())
                StopWatching(key);
            foreach(var key in snapshots.Keys.Where(key=>!next.Contains(key,StringComparer.OrdinalIgnoreCase)).ToArray())
                snapshots.Remove(key);
            if(roots.Length==0) {reconcile.Stop();debounce.Stop();return;}
            reconcile.Start();Scan();
        }
        public void Refresh()
        {
            if(disposed || roots.Length==0) return;
            debounce.Stop();debounce.Start();
        }
        void Signal()
        {
            if(Interlocked.Exchange(ref eventQueued,1)!=0) return;
            dispatcher.BeginInvoke(new Action(()=>{Interlocked.Exchange(ref eventQueued,0);Refresh();}));
        }
        void Watch(string path)
        {
            if(watchers.ContainsKey(path) || path.StartsWith("\\\\",StringComparison.Ordinal)) return;
            FileSystemWatcher watcher=null;
            try
            {
                watcher=new FileSystemWatcher(path) {NotifyFilter=NotifyFilters.FileName|NotifyFilters.DirectoryName|NotifyFilters.Attributes};
                watcher.Created+=(s,e)=>Signal();watcher.Deleted+=(s,e)=>Signal();watcher.Changed+=(s,e)=>Signal();
                watcher.Renamed+=(s,e)=>dispatcher.BeginInvoke(new Action(()=>{
                    if(disposed) return;
                    renamed(e.OldFullPath,e.FullPath);Refresh();
                }));
                watcher.Error+=(s,e)=>dispatcher.BeginInvoke(new Action(()=>{
                    FileSystemWatcher current;
                    if(watchers.TryGetValue(path,out current) && current==watcher) {StopWatching(path);Refresh();}
                }));
                watcher.EnableRaisingEvents=true;
                watchers.Add(path,watcher);
                again=true;
            }
            catch(IOException) {if(watcher!=null) watcher.Dispose();}
            catch(ArgumentException) {if(watcher!=null) watcher.Dispose();}
            catch(UnauthorizedAccessException) {if(watcher!=null) watcher.Dispose();}
        }
        void StopWatching(string path)
        { watchers[path].Dispose();watchers.Remove(path); }
        void Scan()
        {
            if(disposed || roots.Length==0) return;
            if(running) {again=true;return;}
            running=true;
            int version=generation;var paths=roots;
            Task.Run(()=>paths.Select(path=>FolderSnapshot.Read(path)).ToArray()).ContinueWith(task=>
                dispatcher.BeginInvoke(new Action(()=>Complete(version,paths,task))),TaskScheduler.Default);
        }
        void Complete(int version,string[] paths,Task<FolderSnapshot[]> task)
        {
            running=false;
            if(disposed) return;
            bool repaint=false;
            if(version==generation && task.Status==TaskStatus.RanToCompletion)
            {
                for(int i=0;i<paths.Length;i++)
                {
                    string path=paths[i];var view=task.Result[i];
                    if(view.Available) Watch(path);
                    else if(watchers.ContainsKey(path)) StopWatching(path);
                    if(view.Equivalent(Snapshot(path))) continue;
                    snapshots[path]=view;repaint=true;
                }
            }
            if(task.IsFaulted) System.Diagnostics.Trace.WriteLine(task.Exception);
            if(repaint) changed();
            if(again || version!=generation) {again=false;Scan();}
        }
        public void Dispose()
        {
            disposed=true;debounce.Stop();reconcile.Stop();
            foreach(var watcher in watchers.Values) watcher.Dispose();
            watchers.Clear();
        }
    }
}
