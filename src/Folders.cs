using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;

namespace DeskForma
{
    static partial class Launcher
    {
        public static bool Web(string target)
        {
            Uri uri;
            return Uri.TryCreate(target,UriKind.Absolute,out uri) && (uri.Scheme==Uri.UriSchemeHttp || uri.Scheme==Uri.UriSchemeHttps);
        }
        public static void Open(Entry entry)
        {
            try
            {
                if(!Web(entry.Target) && !File.Exists(entry.Target) && !Directory.Exists(entry.Target))
                    throw new FileNotFoundException("找不到原文件，可能已被移动或删除。");
                Process.Start(new ProcessStartInfo(entry.Target){UseShellExecute=true});
            }
            catch(Exception ex) {MessageBox.Show(ex.Message,"无法打开 · "+entry.Name);}
        }
    }

    sealed partial class TileWindow
    {
        const string FolderDrag="DeskForma.FolderEntry";
        const string DesktopDrag="DeskForma.DesktopEntry";
        const string FolderOrigin="DeskForma.FolderOrigin";
        readonly List<Action> folderIconRefresh=new List<Action>();
        Entry draggedEntry;
        double folderOffset;
        ScrollViewer folderScroll;
        Border folderDropHint;
        TextBlock folderDropLabel;
        Button folderOverflow;

        void Folder()
        {
            Header(V.ActionIcon("\uE8A7","展开文件夹",theme.Accent,ManageFolder));
            folderIconRefresh.Clear();
            string status;
            var entries=studio.FolderEntries(Tile,out status);
            double pitch=FolderPitch(false);
            folderOverflow=null;
            var columns=Tile.FolderListView ? 1 : Math.Max(2,(int)((Tile.Width-32)/pitch));
            bool adding=Tile.FolderMode==FolderMode.Shortcuts && (studio.Editing || entries.Length==0);
            int rows=Math.Max(1,(int)((Tile.Height-59)/FolderRowHeight));
            if(entries.Length+(adding ? 1 : 0)>columns*rows)
            {
                var more=V.Button(V.Text("展开查看 · "+entries.Length+" 项",11,muted),ManageFolder,"展开全部入口",hover:theme.Tint);
                more.MinHeight=20;more.Padding=new Thickness(2,2,2,2);more.HorizontalAlignment=HorizontalAlignment.Right;
                folderOverflow=more;
                V.DockBottom(body,more);
            }
            if(status.Length>0)
            {
                var empty=V.Text(status,13,muted);empty.VerticalAlignment=VerticalAlignment.Top;
                empty.Margin=new Thickness(2,7,0,0);body.Children.Add(empty);folderScroll=null;
                return;
            }
            var grid=FolderGrid(entries,columns,studio.Editing,theme,Window,ReloadFolder,folderIconRefresh);
            folderScroll=new ScrollViewer {Content=grid,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled};
            V.CompactScrollbars(folderScroll,theme);
            var scroll=folderScroll;
            scroll.Loaded+=delegate {scroll.ScrollToVerticalOffset(folderOffset);};
            scroll.ScrollChanged+=(s,e)=>{if(scroll==folderScroll && e.ViewportHeight>0) folderOffset=e.VerticalOffset;};
            body.Children.Add(scroll);
        }
        double Density {get {return Math.Max(0,Math.Min(100,Tile.FolderDensity<0 ? studio.State.Current.FolderDensity : Tile.FolderDensity))/100;}}
        double FolderPitch(bool gallery) {return gallery ? 92-32*Density : 70-28*Density;}
        double FolderRowHeight {get {return Tile.FolderListView ? 39-10*Density : (Tile.HideEntryNames ? 57 : 69)-20*Density;}}
        void ReloadFolder()
        {
            if(folderScroll!=null) folderOffset=folderScroll.VerticalOffset;
            Draw();
        }
        void RefreshFolderIcons()
        {
            foreach(var refresh in folderIconRefresh) refresh();
            foreach(var refresh in galleryIcons) refresh();
        }
        UniformGrid FolderGrid(Entry[] entries,int columns,bool editable,DeskTheme colors,Window owner,Action refresh,List<Action> iconRefresh)
        {
            var grid=new UniformGrid {Columns=columns,VerticalAlignment=VerticalAlignment.Top};
            bool gallery=owner!=Window;
            bool manual=Tile.FolderMode==FolderMode.Shortcuts;
            foreach(var entry in entries)
            {
                double iconSize=Tile.FolderListView ? 23 : 39-10*Density;
                var glyph=new Grid {Width=iconSize,Height=iconSize};
                var type=Launcher.Web(entry.Target) || entry.Target.EndsWith(".url",StringComparison.OrdinalIgnoreCase) ? "\uE774" : "\uE8B7";
                var fallback=V.Icon(type,25,colors.Accent);
                var icon=new Image {Stretch=System.Windows.Media.Stretch.Uniform};
                glyph.Children.Add(fallback);glyph.Children.Add(icon);
                Action update=()=>{
                    var source=Launcher.Icon(entry.Target);
                    if(icon.Source!=source) icon.Source=source;
                    var visibility=source==null ? Visibility.Visible : Visibility.Collapsed;
                    if(fallback.Visibility!=visibility) fallback.Visibility=visibility;
                };
                update();iconRefresh.Add(update);
                double textWidth=FolderPitch(gallery)-8;
                var item=new DockPanel {LastChildFill=true};
                if(!Tile.FolderListView)
                {item.Width=textWidth;DockPanel.SetDock(glyph,Dock.Top);}
                else
                {glyph.Margin=new Thickness(5,0,8,0);DockPanel.SetDock(glyph,Dock.Left);}
                item.Children.Add(glyph);
                if(Tile.FolderListView || !Tile.HideEntryNames)
                {
                    var displayName=entry.Name;
                    if(!Launcher.Web(entry.Target) && entry.Target.EndsWith(".url",StringComparison.OrdinalIgnoreCase) &&
                        String.Equals(entry.Name,Path.GetFileName(entry.Target),StringComparison.OrdinalIgnoreCase))
                        displayName=Path.GetFileNameWithoutExtension(entry.Name);
                    var label=V.Text(displayName,gallery || Tile.FolderListView ? 12 : 10,colors.Ink);
                    if(!Tile.FolderListView)
                    {
                        label.HorizontalAlignment=HorizontalAlignment.Center;label.MaxWidth=textWidth;
                        label.Margin=new Thickness(0,4,0,0);
                    }
                    item.Children.Add(label);
                }
                bool pinned=manual || Tile.Entries.Contains(entry);
                Action options=pinned ? (Action)(()=>EntryOptions(entry,refresh,colors)) : ()=>LiveEntryOptions(entry,colors);
                var button=V.Button(item,editable && (!PhysicalFolder || pinned) ? options : (Action)(()=>Launcher.Open(entry)),
                    entry.Name+Environment.NewLine+entry.Target,"#00000000",colors.Tint);
                button.Height=FolderRowHeight;
                button.Padding=new Thickness(1);
                button.HorizontalAlignment=HorizontalAlignment.Stretch;
                if(Tile.FolderListView) button.HorizontalContentAlignment=HorizontalAlignment.Stretch;
                button.ContextMenu=V.Menu(colors);
                button.ContextMenuOpening+=(s,e)=>{e.Handled=true;options();};
                var slot=new Border {Child=button,CornerRadius=new CornerRadius(8),BorderThickness=new Thickness(1),Margin=new Thickness(1)};
                if(editable && manual)
                {
                    BindEntryDrag(button,entry);
                    BindEntryDrop(slot,()=>Tile.Entries.IndexOf(entry),colors,refresh);
                }
                else if(PhysicalFolder && !pinned) BindEntryDrag(button,entry,physical:true);
                else if(editable && Tile.FolderMode==FolderMode.Desktop) BindEntryDrag(button,entry,desktopEntry:true);
                grid.Children.Add(slot);
            }
            if(manual && (editable || entries.Length==0))
            {
                var hint=V.Icon("\uE710",19,colors.Accent);
                var add=V.Button(hint,()=>AddEntry(owner,refresh),"添加入口","#00000000",colors.Tint);
                add.Height=FolderRowHeight;
                var slot=new Border {Child=add,CornerRadius=new CornerRadius(8),BorderThickness=new Thickness(1),
                    BorderBrush=V.Brush(colors.Border),Margin=new Thickness(3)};
                if(editable) BindEntryDrop(slot,()=>Tile.Entries.Count-1,colors,refresh);
                grid.Children.Add(slot);
            }
            return grid;
        }
        void BindEntryDrag(Button button,Entry entry,bool desktopEntry=false,bool physical=false)
        {
            Point? start=null;
            button.PreviewMouseLeftButtonDown+=(s,e)=>start=e.GetPosition(button);
            button.PreviewMouseLeftButtonUp+=(s,e)=>start=null;
            button.PreviewMouseMove+=(s,e)=>{
                if(!start.HasValue || e.LeftButton!=MouseButtonState.Pressed) return;
                var delta=e.GetPosition(button)-start.Value;
                if(Math.Abs(delta.X)<SystemParameters.MinimumHorizontalDragDistance &&
                    Math.Abs(delta.Y)<SystemParameters.MinimumVerticalDragDistance) return;
                start=null;e.Handled=true;
                button.ReleaseMouseCapture();
                if(physical || desktopEntry)
                {
                    var files=new DataObject(DataFormats.FileDrop,new[]{entry.Target});
                    if(physical) files.SetData(FolderOrigin,studio.FolderDirectory(Tile));
                    else files.SetData(DesktopDrag,entry.Target);
                    DragDrop.DoDragDrop(button,files,DragDropEffects.Copy|DragDropEffects.Move|DragDropEffects.Link);
                    return;
                }
                draggedEntry=entry;
                var data=new DataObject(FolderDrag,"移动入口");
                try {DragDrop.DoDragDrop(button,data,DragDropEffects.Move);}
                finally {draggedEntry=null;}
            };
        }
        void BindEntryDrop(Border slot,Func<int> index,DeskTheme colors,Action refresh)
        {
            var brush=slot.BorderBrush;
            slot.AllowDrop=true;
            slot.DragOver+=(s,e)=>{
                if(draggedEntry==null || !e.Data.GetDataPresent(FolderDrag)) return;
                slot.BorderBrush=V.Brush(colors.Accent);
                e.Effects=DragDropEffects.Move;e.Handled=true;
            };
            slot.DragLeave+=(s,e)=>slot.BorderBrush=brush;
            slot.Drop+=(s,e)=>{
                if(draggedEntry==null || !e.Data.GetDataPresent(FolderDrag)) return;
                e.Effects=DragDropEffects.Move;e.Handled=true;slot.BorderBrush=brush;
                if(Tile.MoveEntry(draggedEntry,index())) {studio.Changed();refresh();}
            };
        }
        void InstallFolderDrop(UIElement area,Action refresh)
        {
            area.AllowDrop=true;
            area.DragOver+=(s,e)=>{
                if(!HasFolderDrop(e.Data)) return;
                e.Handled=true;
                var mode=DropAction(e.KeyStates,e.AllowedEffects);
                e.Effects=DropEffect(e.Data,e.AllowedEffects,mode);
                if(area==Window) ShowFolderDropHint(e.Effects==DragDropEffects.None ? null : DropText(mode));
            };
            area.DragLeave+=delegate {if(area==Window) ShowFolderDropHint(null);};
            area.Drop+=async (s,e)=>{
                var routed=e.Data.GetData(DesktopDrag) as string;
                var paths=routed==null ? e.Data.GetData(DataFormats.FileDrop) as string[] : new[]{routed};
                if(paths==null) return;
                e.Handled=true;
                ShowFolderDropHint(null);
                var action=DropAction(e.KeyStates,e.AllowedEffects);
                if(DropEffect(e.Data,e.AllowedEffects,action)==DragDropEffects.None)
                {e.Effects=DragDropEffects.None;return;}
                // The widget performs its own file operation. Do not ask the OLE source to delete anything.
                e.Effects=NonDeletingEffect(e.AllowedEffects);
                if(PhysicalFolder)
                {
                    await studio.TransferFolderEntries(paths,studio.FolderDirectory(Tile),action);
                    return;
                }
                if(Tile.FolderMode==FolderMode.Desktop) {studio.RouteDesktopEntries(paths,Tile);return;}
                foreach(var path in paths) Tile.Include(path);
                studio.Changed();refresh();
            };
        }
        static bool HasFolderDrop(IDataObject data)
        {return data.GetDataPresent(DataFormats.FileDrop) || data.GetDataPresent(DesktopDrag);}
        FolderTransfer DropAction(DragDropKeyStates keys,DragDropEffects allowed)
        {
            if((keys&DragDropKeyStates.AltKey)!=0) return FolderTransfer.Link;
            bool moving=(keys&DragDropKeyStates.ControlKey)==0 && ((keys&DragDropKeyStates.ShiftKey)!=0 ||
                Tile.FolderMode==FolderMode.Collection);
            if(moving && (allowed&DragDropEffects.Move)!=0) return FolderTransfer.Move;
            return (allowed&DragDropEffects.Copy)!=0 ? FolderTransfer.Copy : FolderTransfer.Link;
        }
        DragDropEffects DropEffect(IDataObject data,DragDropEffects allowed,FolderTransfer action)
        {
            if(Tile.FolderMode==FolderMode.Desktop && IsOverview) return DragDropEffects.None;
            if(!PhysicalFolder) return NonDeletingEffect(allowed);
            var origin=data.GetData(FolderOrigin) as string;
            if(String.Equals(origin,studio.FolderDirectory(Tile),StringComparison.OrdinalIgnoreCase))
                return DragDropEffects.None;
            var primary=action==FolderTransfer.Move ? DragDropEffects.Move :
                action==FolderTransfer.Copy ? DragDropEffects.Copy : DragDropEffects.Link;
            if((allowed&primary)!=0) return primary;
            return NonDeletingEffect(allowed);
        }
        static DragDropEffects NonDeletingEffect(DragDropEffects allowed)
        {
            if((allowed&DragDropEffects.Copy)!=0) return DragDropEffects.Copy;
            return (allowed&DragDropEffects.Link)!=0 ? DragDropEffects.Link : DragDropEffects.None;
        }
        string DropText(FolderTransfer action)
        {
            if(!PhysicalFolder) return Tile.FolderMode==FolderMode.Desktop ? "松开以归类" : "松开以添加快捷入口";
            if(action==FolderTransfer.Link) return "松开以创建快捷方式";
            return action==FolderTransfer.Move ? "松开以移动到这里" : "松开以复制到这里";
        }
        void ShowFolderDropHint(string message)
        {
            if(folderDropHint!=null && !surface.Children.Contains(folderDropHint)) folderDropHint=null;
            if(message==null)
            {
                if(folderDropHint!=null) surface.Children.Remove(folderDropHint);
                if(folderOverflow!=null) folderOverflow.Visibility=Visibility.Visible;
                folderDropHint=null;folderDropLabel=null;return;
            }
            if(folderDropHint==null)
            {
                folderDropHint=V.Box(null,theme.Tint,CardRadius,8);
                folderDropHint.IsHitTestVisible=false;
                folderDropHint.BorderBrush=V.Brush(theme.Accent);
                folderDropHint.BorderThickness=new Thickness(2);
                folderDropLabel=Center(message,12,theme.OnAccent);
                var pill=V.Box(folderDropLabel,theme.Accent,8,5);
                pill.HorizontalAlignment=HorizontalAlignment.Center;
                pill.VerticalAlignment=VerticalAlignment.Bottom;
                folderDropHint.Child=pill;
                surface.Children.Add(folderDropHint);
                if(folderOverflow!=null) folderOverflow.Visibility=Visibility.Hidden;
            }
            if(folderDropLabel.Text!=message) folderDropLabel.Text=message;
        }
        void EntryOptions(Entry entry,Action refresh,DeskTheme colors)
        {
            var menu=V.Menu(colors);
            V.Item(menu,"打开",()=>Launcher.Open(entry));
            V.Item(menu,"重命名…",()=>{
                var name=V.Ask("入口名称",entry.Name);
                if(!String.IsNullOrWhiteSpace(name)) {entry.Name=name;studio.Changed();refresh();}
            });
            if(Tile.Entries.IndexOf(entry)>0) V.Item(menu,"向前移动",()=>{Tile.MoveEntry(entry,Tile.Entries.IndexOf(entry)-1);studio.Changed();refresh();});
            if(Tile.Entries.IndexOf(entry)<Tile.Entries.Count-1) V.Item(menu,"向后移动",()=>{Tile.MoveEntry(entry,Tile.Entries.IndexOf(entry)+1);studio.Changed();refresh();});
            V.Item(menu,"移除入口",()=>{Tile.Entries.Remove(entry);studio.Changed();refresh();});
            V.Pop(menu);
        }
        void AddEntry(Window owner,Action refresh)
        {
            var menu=V.Menu(theme);
            V.Item(menu,"文件、应用或快捷方式…",()=>{
                var picker=new Microsoft.Win32.OpenFileDialog {Multiselect=true,DereferenceLinks=false,Title="添加应用、文件或快捷方式"};
                if(picker.ShowDialog(owner)!=true) return;
                foreach(var path in picker.FileNames) Tile.Include(path);
                studio.Changed();refresh();
            });
            V.Item(menu,"文件夹…",()=>{
                using(var picker=new System.Windows.Forms.FolderBrowserDialog())
                {
                    if(picker.ShowDialog()!=System.Windows.Forms.DialogResult.OK) return;
                    Tile.Include(picker.SelectedPath);studio.Changed();refresh();
                }
            });
            V.Item(menu,"网页…",()=>{
                string link=V.Ask("网页地址","https://");
                if(link==null) return;
                if(!Launcher.Web(link)) {MessageBox.Show("请输入完整的 http 或 https 地址。","网页入口");return;}
                Tile.Include(link);studio.Changed();refresh();
            });
            V.Pop(menu);
        }
        Window folderPage;
        void ManageFolder()
        {
            if(folderPage!=null) {folderPage.Activate();return;}
            StackPanel panel;
            var win=V.Dialog(Tile.Title,534,450,out panel);
            var bar=new DockPanel {Margin=new Thickness(0,0,0,9)};
            var controls=new StackPanel {Orientation=Orientation.Horizontal};
            if(PhysicalFolder) controls.Children.Add(V.ActionIcon("\uE838","在资源管理器中打开目录",V.Accent,OpenFolderSource));
            Action refresh=null;
            var view=V.ActionIcon(Tile.FolderListView ? "\uE8A9" : "\uE8FD","切换图标或列表视图",V.Accent,()=>{
                Tile.FolderListView=!Tile.FolderListView;studio.Changed();ReloadFolder();refresh();
            });
            controls.Children.Add(view);
            controls.Children.Add(V.ActionIcon("\uE713","文件夹来源与图标密度",V.Accent,FolderSourceSettings));
            var names=new CheckBox {Content="显示图标名称",IsChecked=!Tile.HideEntryNames,VerticalAlignment=VerticalAlignment.Center,
                Foreground=V.Brush(V.Ink),Margin=new Thickness(0,0,12,0)};
            controls.Children.Add(names);
            var glyph=V.ActionIcon("\uE72C","刷新图标",V.Accent,()=>{
                string status;
                foreach(var entry in studio.FolderEntries(Tile,out status)) Launcher.InvalidateIcon(entry.Target);
                RefreshFolderIcons();
                if(Tile.FolderMode!=FolderMode.Shortcuts) studio.RescanFolders();
            });
            controls.Children.Add(glyph);
            DockPanel.SetDock(controls,Dock.Right);bar.Children.Add(controls);
            var label=V.Text("",13,V.Soft);
            bar.Children.Add(label);panel.Children.Add(bar);
            var stage=V.Box(null,theme.Card,12,10);
            stage.BorderThickness=new Thickness(1);stage.BorderBrush=V.Brush(theme.Border);panel.Children.Add(stage);
            refresh=()=>{
                string status;
                var entries=studio.FolderEntries(Tile,out status);
                label.Text=Tile.FolderMode==FolderMode.Shortcuts ? "拖动图标排序" : SourceNames[(int)Tile.FolderMode]+" · "+entries.Length+" 项";
                view.Content=V.Icon(Tile.FolderListView ? "\uE8A9" : "\uE8FD",14,V.Accent);
                names.IsEnabled=!Tile.FolderListView;
                galleryIcons.Clear();
                stage.Child=status.Length>0 ? (UIElement)V.Text(status,13,theme.Ink) :
                    FolderGrid(entries,Tile.FolderListView ? 1 : Math.Max(3,(int)(468/FolderPitch(true))),true,
                        theme,win,()=>{ReloadFolder();refresh();},galleryIcons);
            };
            names.Click+=delegate {Tile.HideEntryNames=names.IsChecked!=true;studio.Changed();ReloadFolder();refresh();};
            InstallFolderDrop(win,()=>{ReloadFolder();refresh();});
            refreshFolderGallery=refresh;
            refresh();
            folderPage=win;
            EventHandler closePage=(s,e)=>win.Close();
            Window.Closed+=closePage;
            win.Closed+=delegate {Window.Closed-=closePage;galleryIcons.Clear();refreshFolderGallery=null;folderPage=null;};
            V.ShowPage(win);
        }
        readonly List<Action> galleryIcons=new List<Action>();
    }
}
