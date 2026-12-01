using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace DeskForma
{
    sealed partial class Studio
    {
        readonly LiveFolders liveFolders;
        internal string[] DesktopRoots=DesktopFolders.Roots();

        internal void UpdateFolderSources()
        {
            liveFolders.SetRoots(State.Current.Tiles.Where(tile=>tile.Kind==Kind.Folder).SelectMany(FolderRoots));
        }
        IEnumerable<string> FolderRoots(Tile tile)
        {
            if(tile.FolderMode==FolderMode.Desktop) return DesktopRoots;
            var path=FolderDirectory(tile);
            return path.Length>0 ? new[]{path} : new string[0];
        }
        internal string FolderDirectory(Tile tile)
        {
            if(tile.FolderMode==FolderMode.Collection) return FolderStorage.PathFor(store.CollectionRoot,tile);
            return tile.FolderMode==FolderMode.Directory ? tile.FolderPath : "";
        }
        internal bool PrepareCollection(Tile tile)
        {
            Guid id;
            if(!Guid.TryParseExact(tile.CollectionId,"N",out id)) tile.CollectionId=Guid.NewGuid().ToString("N");
            try {Directory.CreateDirectory(FolderStorage.PathFor(store.CollectionRoot,tile));return true;}
            catch(IOException ex) {Tell("无法建立收纳目录 · "+ex.Message);return false;}
            catch(UnauthorizedAccessException ex) {Tell("无法建立收纳目录 · "+ex.Message);return false;}
        }
        void NewCollection()
        {
            var tile=Tile.New(Kind.Folder,0,0);
            tile.Title="桌面收纳";tile.FolderMode=FolderMode.Collection;
            if(PrepareCollection(tile)) AddTile(tile);
        }
        void OpenCollections()
        {
            try
            {
                Directory.CreateDirectory(store.CollectionRoot);
                Launcher.Open(new Entry("桌构收纳目录",store.CollectionRoot));
            }
            catch(IOException ex) {Tell("无法打开收纳目录 · "+ex.Message);}
            catch(UnauthorizedAccessException ex) {Tell("无法打开收纳目录 · "+ex.Message);}
        }
        internal async Task TransferFolderEntries(string[] paths,string destination,FolderTransfer action)
        {
            try
            {
                var result=await FolderStorage.Transfer(paths,destination,action);
                if(quitting) return;
                if(result.Moved.Count>0)
                {
                    var moved=new HashSet<string>(result.Moved,StringComparer.OrdinalIgnoreCase);
                    bool changed=false;
                    foreach(var tile in State.Layouts.SelectMany(layout=>layout.Tiles).Where(t=>t.FolderMode==FolderMode.Collection))
                        changed=tile.Entries.RemoveAll(entry=>moved.Contains(entry.Target))>0 || changed;
                    if(changed) Changed();
                }
                RescanFolders();
                if(result.Failures.Count>0)
                {
                    var detail=String.Join(Environment.NewLine,result.Failures.Take(5));
                    MessageBox.Show("完成 "+result.Completed+" 项，未完成 "+result.Failures.Count+" 项。"+
                        Environment.NewLine+Environment.NewLine+detail,"桌构 · 文件操作",MessageBoxButton.OK,MessageBoxImage.Warning);
                }
            }
            catch(Exception ex) {if(!quitting) Tell("文件操作失败 · "+ex.Message);}
        }
        internal Entry[] FolderEntries(Tile tile,out string status)
        {
            status="";
            if(tile.FolderMode==FolderMode.Shortcuts) return tile.Entries.ToArray();
            var views=FolderRoots(tile).Select(liveFolders.Snapshot).ToArray();
            var available=views.Where(view=>view!=null && view.Available).ToArray();
            if(available.Length==0)
            {
                if(tile.FolderMode==FolderMode.Collection && tile.Entries.Count>0) return tile.Entries.ToArray();
                status=views.Any(view=>view==null) ? "正在读取文件…" : "暂时无法访问目录";
                return new Entry[0];
            }
            var items=available.SelectMany(view=>view.Items)
                .GroupBy(item=>item.Entry.Target,StringComparer.OrdinalIgnoreCase).Select(group=>group.First()).ToArray();
            if(tile.FolderMode==FolderMode.Desktop) items=DesktopFolders.Filter(State.Current,tile,items).ToArray();
            if(tile.FolderMode==FolderMode.Collection)
            {
                var collected=items.Select(item=>item.Entry).ToArray();
                var targets=new HashSet<string>(collected.Select(item=>item.Target),StringComparer.OrdinalIgnoreCase);
                var combined=collected.Concat(tile.Entries.Where(entry=>!targets.Contains(entry.Target))).ToArray();
                if(combined.Length==0) status="把桌面图标拖到这里";
                return combined;
            }
            if(items.Length==0) status=tile.FolderMode==FolderMode.Desktop ? "没有匹配的桌面入口" : "这个目录是空的";
            return items.Select(item=>item.Entry).ToArray();
        }
        internal void LiveFoldersRefreshed()
        {
            if(quitting) return;
            foreach(var tile in tiles.Where(w=>w.Tile.Kind==Kind.Folder && w.Tile.FolderMode!=FolderMode.Shortcuts)) tile.RefreshLiveFolder();
        }
        internal void RescanFolders() {liveFolders.Refresh();}
        internal void RouteDesktopEntries(IEnumerable<string> paths,Tile target)
        {
            bool changed=false;
            foreach(var path in paths)
            {
                if(!DesktopFolders.IsDirectChild(path,DesktopRoots)) continue;
                DesktopFolders.Assign(State.Current,DesktopFolders.Normalize(path),target);changed=true;
            }
            if(changed) {Changed();LiveFoldersRefreshed();}
        }
        void RenameDesktopAssignment(string before,string after)
        {
            if(!DesktopFolders.IsDirectChild(before,DesktopRoots) || !DesktopFolders.IsDirectChild(after,DesktopRoots)) return;
            bool changed=false;
            foreach(var layout in State.Layouts)
            {
                var route=layout.DesktopAssignments.FirstOrDefault(item=>String.Equals(item.Path,before,StringComparison.OrdinalIgnoreCase));
                if(route==null) continue;
                if(!String.Equals(before,after,StringComparison.OrdinalIgnoreCase))
                    layout.DesktopAssignments.RemoveAll(item=>String.Equals(item.Path,after,StringComparison.OrdinalIgnoreCase));
                route.Path=after;changed=true;
            }
            if(changed) Changed();
        }
    }

    sealed partial class TileWindow
    {
        Action refreshFolderGallery;
        internal void RefreshLiveFolder()
        {
            ReloadFolder();
            if(refreshFolderGallery!=null) refreshFolderGallery();
        }
        static readonly string[] SourceNames={"手动入口","映射已有目录","实时分类 Windows 桌面","真实收纳"};
        bool PhysicalFolder {get {return Tile.FolderMode==FolderMode.Collection || Tile.FolderMode==FolderMode.Directory;}}
        static readonly string[] CategoryNames={"全部","应用与快捷方式","普通文件","文件夹","未分类"};
        bool IsOverview
        {get {return DesktopFolders.IsOverview(Tile);}}

        void EnableCollection()
        {
            if(!studio.PrepareCollection(Tile)) return;
            Tile.FolderMode=FolderMode.Collection;
            studio.Changed();studio.UpdateFolderSources();studio.LiveFoldersRefreshed();
        }

        void FolderSourceSettings()
        {
            StackPanel panel;
            var dialog=V.Dialog("文件夹来源",448,545,out panel);
            var source=V.Select("来源");
            foreach(var name in SourceNames) source.Items.Add(name);
            source.SelectedIndex=(int)Tile.FolderMode;
            V.Field(panel,"来源",source);

            var directoryPanel=new StackPanel();
            var path=V.Input(Tile.FolderPath);
            V.Field(directoryPanel,"真实目录",path);
            directoryPanel.Children.Add(V.LineButton("选择文件夹…",()=>{
                using(var picker=new System.Windows.Forms.FolderBrowserDialog())
                {
                    picker.ShowNewFolderButton=false;picker.SelectedPath=path.Text;
                    if(picker.ShowDialog()==System.Windows.Forms.DialogResult.OK) path.Text=picker.SelectedPath;
                }
            }));
            panel.Children.Add(directoryPanel);

            var categoryPanel=new StackPanel();
            var category=V.Select("显示类型");
            foreach(var name in CategoryNames) category.Items.Add(name);
            category.SelectedIndex=(int)Tile.FolderCategory;
            V.Field(categoryPanel,"显示类型",category);
            var keywords=V.Input(Tile.FolderKeywords);
            V.Field(categoryPanel,"名称包含（选填，以逗号分隔）",keywords);
            var seed=SettingToggle("将这张卡已有的桌面入口归入本卡",Tile.FolderMode!=FolderMode.Desktop);
            categoryPanel.Children.Add(seed);panel.Children.Add(categoryPanel);
            var tip=V.Text("",12,V.Soft);tip.TextWrapping=TextWrapping.Wrap;tip.Margin=new Thickness(0,8,0,0);panel.Children.Add(tip);

            Action show=()=>{
                directoryPanel.Visibility=source.SelectedIndex==(int)FolderMode.Directory ? Visibility.Visible : Visibility.Collapsed;
                categoryPanel.Visibility=source.SelectedIndex==(int)FolderMode.Desktop ? Visibility.Visible : Visibility.Collapsed;
                keywords.IsEnabled=category.SelectedIndex!=(int)FolderCategory.Unsorted;
                if(source.SelectedIndex==(int)FolderMode.Desktop)
                    tip.Text="按布局中的卡片顺序匹配规则。拖到分类卡可指定归类，Windows 原文件留在桌面。";
                else if(source.SelectedIndex==(int)FolderMode.Directory)
                    tip.Text="实时显示选定目录。拖入默认复制，按住 Shift 则移动。";
                else if(source.SelectedIndex==(int)FolderMode.Collection)
                    tip.Text="拖入时将文件移动到收纳目录，桌面原位消失。已有手动入口仍可用。";
                else tip.Text="手动添加的入口可排序，也可以随时切回此模式。";
            };
            source.SelectionChanged+=delegate {show();};category.SelectionChanged+=delegate {show();};show();

            var inherit=SettingToggle("跟随桌面图标密度",Tile.FolderDensity<0);
            panel.Children.Add(inherit);
            var density=V.Slider(0,100,Tile.FolderDensity<0 ? studio.State.Current.FolderDensity : Tile.FolderDensity,"文件夹显示密度",true);
            V.Field(panel,"图标密度 · 舒展到紧凑",density);
            Action densityState=()=>density.IsEnabled=inherit.IsChecked!=true;
            inherit.Checked+=delegate {densityState();};inherit.Unchecked+=delegate {densityState();};densityState();

            var actions=V.Actions();panel.Children.Add(actions);
            actions.Children.Add(V.FormButton("取消",dialog.Close,false));
            actions.Children.Add(V.FormButton("保存",()=>{
                var mode=(FolderMode)source.SelectedIndex;
                if(mode==FolderMode.Collection && !studio.PrepareCollection(Tile)) return;
                string normalized=Tile.FolderPath;
                if(mode==FolderMode.Directory)
                {
                    try
                    {
                        string value=path.Text.Trim();
                        if(!Path.IsPathRooted(value) || Path.GetPathRoot(value).Length<3)
                            throw new ArgumentException();
                        normalized=DesktopFolders.Normalize(value);
                    }
                    catch(ArgumentException) {tip.Text="请输入完整目录路径，或点「选择文件夹」。";return;}
                    catch(NotSupportedException) {tip.Text="无法使用这个目录路径。";return;}
                    catch(PathTooLongException) {tip.Text="这个目录路径太长。";return;}
                }
                Tile.FolderMode=mode;Tile.FolderPath=normalized;
                Tile.FolderCategory=(FolderCategory)category.SelectedIndex;Tile.FolderKeywords=keywords.Text.Trim();
                Tile.FolderDensity=inherit.IsChecked==true ? -1 : density.Value;
                studio.UpdateFolderSources();
                if(mode==FolderMode.Desktop && !IsOverview && seed.IsChecked==true)
                    studio.RouteDesktopEntries(Tile.Entries.Select(entry=>entry.Target),Tile);
                studio.Changed();studio.LiveFoldersRefreshed();
                if(mode==FolderMode.Shortcuts) RefreshLiveFolder();
                dialog.DialogResult=true;
            },true));
            dialog.ShowDialog();
        }

        void LiveEntryOptions(Entry entry,DeskTheme colors)
        {
            var menu=V.Menu(colors);
            V.Item(menu,"打开",()=>Launcher.Open(entry));
            if(PhysicalFolder)
            {
                var directory=studio.FolderDirectory(Tile);
                V.Item(menu,"打开所在目录",()=>Launcher.Open(new Entry(Tile.Title,directory)));
                V.Item(menu,"复制文件路径",()=>{
                    try {Clipboard.SetText(entry.Target);}
                    catch(System.Runtime.InteropServices.ExternalException) {MessageBox.Show("剪贴板正在使用，请稍后重试。","桌构");}
                });
                var desktop=studio.DesktopRoots.FirstOrDefault();
                if(desktop!=null && !String.Equals(directory,desktop,StringComparison.OrdinalIgnoreCase))
                    V.Item(menu,"移回桌面",async ()=>await studio.TransferFolderEntries(new[]{entry.Target},desktop,FolderTransfer.Move));
            }
            if(Tile.FolderMode==FolderMode.Desktop)
            {
                foreach(var tile in studio.State.Current.Tiles.Where(tile=>tile!=Tile && tile.Kind==Kind.Folder &&
                    tile.FolderMode==FolderMode.Desktop && !DesktopFolders.IsOverview(tile)))
                {
                    var destination=tile;
                    V.Item(menu,"归到「"+destination.Title+"」",()=>studio.RouteDesktopEntries(new[]{entry.Target},destination));
                }
                if(studio.State.Current.DesktopAssignments.Any(item=>String.Equals(item.Path,entry.Target,StringComparison.OrdinalIgnoreCase)))
                    V.Item(menu,"恢复自动归类",()=>studio.RouteDesktopEntries(new[]{entry.Target},null));
            }
            V.Pop(menu);
        }
        void OpenFolderSource()
        {
            var directory=PhysicalFolder ? studio.FolderDirectory(Tile) : studio.DesktopRoots.FirstOrDefault();
            if(!String.IsNullOrWhiteSpace(directory)) Launcher.Open(new Entry(Tile.Title,directory));
        }
    }
}
