using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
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
        readonly List<Action> folderIconRefresh=new List<Action>();
        Entry draggedEntry;
        double folderOffset;
        ScrollViewer folderScroll;

        void Folder()
        {
            Header(V.ActionIcon("\uE8A7","展开文件夹",theme.Accent,ManageFolder));
            folderIconRefresh.Clear();
            var columns=Math.Max(2,(int)((Tile.Width-32)/55));
            var grid=FolderGrid(columns,studio.Editing,theme,Window,ReloadFolder,folderIconRefresh);
            folderScroll=new ScrollViewer {Content=grid,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled};
            V.CompactScrollbars(folderScroll,theme);
            var scroll=folderScroll;
            scroll.Loaded+=delegate {scroll.ScrollToVerticalOffset(folderOffset);};
            scroll.ScrollChanged+=(s,e)=>{if(scroll==folderScroll && e.ViewportHeight>0) folderOffset=e.VerticalOffset;};
            body.Children.Add(scroll);
        }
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
        UniformGrid FolderGrid(int columns,bool editable,DeskTheme colors,Window owner,Action refresh,List<Action> iconRefresh)
        {
            var grid=new UniformGrid {Columns=columns,VerticalAlignment=VerticalAlignment.Top};
            bool gallery=owner!=Window;
            foreach(var entry in Tile.Entries)
            {
                var glyph=new Grid {Width=34,Height=34};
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
                double textWidth=gallery ? 73 : 48;
                var stack=new StackPanel {Width=textWidth};
                stack.Children.Add(glyph);
                if(!Tile.HideEntryNames)
                {
                    var displayName=entry.Name;
                    if(!Launcher.Web(entry.Target) && entry.Target.EndsWith(".url",StringComparison.OrdinalIgnoreCase) &&
                        String.Equals(entry.Name,Path.GetFileName(entry.Target),StringComparison.OrdinalIgnoreCase))
                        displayName=Path.GetFileNameWithoutExtension(entry.Name);
                    var label=Center(displayName,gallery ? 11 : 10,colors.Ink);
                    label.MaxWidth=textWidth;label.Margin=new Thickness(0,4,0,0);
                    stack.Children.Add(label);
                }
                Action options=()=>EntryOptions(entry,refresh,colors);
                var button=V.Button(stack,editable ? options : (Action)(()=>Launcher.Open(entry)),
                    entry.Name+Environment.NewLine+entry.Target,"#00000000",colors.Tint);
                button.Height=Tile.HideEntryNames ? 49 : 59;
                button.Padding=new Thickness(1);
                button.HorizontalAlignment=HorizontalAlignment.Stretch;
                button.ContextMenu=V.Menu(colors);
                button.ContextMenuOpening+=(s,e)=>{e.Handled=true;options();};
                var slot=new Border {Child=button,CornerRadius=new CornerRadius(8),BorderThickness=new Thickness(1),Margin=new Thickness(1)};
                if(editable)
                {
                    BindEntryDrag(button,entry);
                    BindEntryDrop(slot,()=>Tile.Entries.IndexOf(entry),colors,refresh);
                }
                grid.Children.Add(slot);
            }
            if(editable || Tile.Entries.Count==0)
            {
                var hint=V.Icon("\uE710",19,colors.Accent);
                var add=V.Button(hint,()=>AddEntry(owner,refresh),"添加入口","#00000000",colors.Tint);
                add.Height=Tile.HideEntryNames ? 49 : 59;
                var slot=new Border {Child=add,CornerRadius=new CornerRadius(8),BorderThickness=new Thickness(1),
                    BorderBrush=V.Brush(colors.Border),Margin=new Thickness(3)};
                if(editable) BindEntryDrop(slot,()=>Tile.Entries.Count-1,colors,refresh);
                grid.Children.Add(slot);
            }
            return grid;
        }
        void BindEntryDrag(Button button,Entry entry)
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
                draggedEntry=entry;
                try {DragDrop.DoDragDrop(button,new DataObject(FolderDrag,"移动入口"),DragDropEffects.Move);}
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
                if(!e.Data.GetDataPresent(DataFormats.FileDrop)) return;
                // Prefer linking, but accept copied paths from sources that don't offer the Link effect.
                e.Effects=(e.AllowedEffects & DragDropEffects.Link)!=0 ? DragDropEffects.Link :
                    (e.AllowedEffects & DragDropEffects.Copy)!=0 ? DragDropEffects.Copy : DragDropEffects.None;
                e.Handled=true;
            };
            area.Drop+=(s,e)=>{
                var paths=e.Data.GetData(DataFormats.FileDrop) as string[];
                if(paths==null) return;
                e.Handled=true;
                foreach(var path in paths) Tile.Include(path);
                studio.Changed();refresh();
            };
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
        void ManageFolder()
        {
            StackPanel panel;
            var win=V.Dialog(Tile.Title,534,450,out panel);
            var bar=new DockPanel {Margin=new Thickness(0,0,0,9)};
            var controls=new StackPanel {Orientation=Orientation.Horizontal};
            var names=new CheckBox {Content="显示图标名称",IsChecked=!Tile.HideEntryNames,VerticalAlignment=VerticalAlignment.Center,
                Foreground=V.Brush(V.Ink),Margin=new Thickness(0,0,12,0)};
            controls.Children.Add(names);
            var glyph=V.ActionIcon("\uE72C","刷新图标",V.Accent,()=>{
                foreach(var entry in Tile.Entries) Launcher.InvalidateIcon(entry.Target);
                RefreshFolderIcons();
            });
            controls.Children.Add(glyph);
            DockPanel.SetDock(controls,Dock.Right);bar.Children.Add(controls);
            bar.Children.Add(V.Text("拖动图标排序",13,V.Soft));panel.Children.Add(bar);
            var stage=V.Box(null,theme.Card,12,10);
            stage.BorderThickness=new Thickness(1);stage.BorderBrush=V.Brush(theme.Border);panel.Children.Add(stage);
            Action refresh=null;
            refresh=()=>{
                ReloadFolder();
                galleryIcons.Clear();
                stage.Child=FolderGrid(5,true,theme,win,refresh,galleryIcons);
            };
            names.Click+=delegate {Tile.HideEntryNames=names.IsChecked!=true;studio.Changed();refresh();};
            InstallFolderDrop(win,refresh);
            refresh();
            try {win.ShowDialog();} finally {galleryIcons.Clear();}
        }
        readonly List<Action> galleryIcons=new List<Action>();
    }
}
