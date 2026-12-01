using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace DeskForma
{
    static class Launcher
    {
        [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
        struct FileInfo
        {
            public IntPtr Icon;
            public int IconIndex;
            public uint Attributes;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst=260)] public string DisplayName;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst=80)] public string TypeName;
        }
        [DllImport("shell32", CharSet=CharSet.Unicode)] static extern IntPtr SHGetFileInfo(string path,uint attr,out FileInfo info,uint size,uint flags);
        [DllImport("user32")] static extern bool DestroyIcon(IntPtr icon);
        public static bool Web(string target)
        {
            Uri uri;
            return Uri.TryCreate(target,UriKind.Absolute,out uri) && (uri.Scheme==Uri.UriSchemeHttp || uri.Scheme==Uri.UriSchemeHttps);
        }
        public static ImageSource Icon(string path)
        {
            if(Web(path) || String.IsNullOrWhiteSpace(path)) return null;
            FileInfo info;
            if(SHGetFileInfo(path,0,out info,(uint)Marshal.SizeOf(typeof(FileInfo)),0x100)==IntPtr.Zero || info.Icon==IntPtr.Zero) return null;
            try
            {
                var image=Imaging.CreateBitmapSourceFromHIcon(info.Icon,Int32Rect.Empty,BitmapSizeOptions.FromEmptyOptions());
                image.Freeze();return image;
            }
            finally {DestroyIcon(info.Icon);}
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
        void Folder()
        {
            Header(V.ActionIcon("\uE8A7","展开与整理入口",ink,ManageFolder));
            var footer=V.Button(V.Text(Tile.Entries.Count+" 个入口  ·  展开整理  ↗",11,muted),ManageFolder,"展开大文件夹");
            footer.HorizontalAlignment=HorizontalAlignment.Left;V.DockBottom(body,footer);
            int cols=Math.Max(3,(int)((Tile.Width-32)/56));
            int rows=Math.Max(1,(int)((Tile.Height-80)/62));
            var grid=new UniformGrid {Rows=rows,Columns=cols,VerticalAlignment=VerticalAlignment.Top};
            foreach(var e in Tile.Entries.Take(rows*cols))
            {
                var entry=e;
                var stack=new StackPanel {Width=46};
                var img=Launcher.Icon(e.Target);
                UIElement glyph=img==null ? (UIElement)V.Icon(Launcher.Web(e.Target) ? "\uE774" : "\uE8B7",22,ink)
                    : new Image {Source=img,Width=25,Height=25};
                var icon=V.Box(glyph,theme.Tint,9,4);icon.Width=34;icon.Height=34;stack.Children.Add(icon);
                var label=Center(e.Name,10,ink); label.MaxWidth=46; label.Margin=new Thickness(0,3,0,1); stack.Children.Add(label);
                grid.Children.Add(V.Button(stack,() => Launcher.Open(entry),entry.Name+Environment.NewLine+entry.Target));
            }
            if(Tile.Entries.Count==0) grid.Children.Add(V.ActionIcon("\uE710","添加入口",ink,ManageFolder));
            body.Children.Add(grid);
        }
        void ManageFolder()
        {
            StackPanel bodyPanel;
            var win=V.Dialog(Tile.Title,530,480,out bodyPanel);
            var tools=new WrapPanel();
            var rows=new StackPanel();
            Action refresh=null;
            refresh=delegate {
                rows.Children.Clear();
                foreach(var e in Tile.Entries)
                {
                    var entry=e;
                    var row=new DockPanel {Margin=new Thickness(0,3,0,3)};
                    var actions=new StackPanel {Orientation=Orientation.Horizontal};
                    actions.Children.Add(V.ActionIcon("\uE70E","向上移动",V.Ink,() => {
                        int index=Tile.Entries.IndexOf(entry);
                        if(index>0) {Tile.Entries.RemoveAt(index);Tile.Entries.Insert(index-1,entry);studio.Changed();refresh();}
                    }));
                    actions.Children.Add(V.ActionIcon("\uE70F","重命名入口",V.Ink,() => {
                        var name=V.Ask("入口名称",entry.Name);
                        if(!String.IsNullOrWhiteSpace(name)) {entry.Name=name;studio.Changed();refresh();}
                    }));
                    actions.Children.Add(V.ActionIcon("\uE711","移除入口，保留原文件",V.Ink,() => {Tile.Entries.Remove(entry);studio.Changed();refresh();}));
                    DockPanel.SetDock(actions,Dock.Right);row.Children.Add(actions);
                    var label=V.Text(entry.Name,14,V.Ink);label.Margin=new Thickness(6,0,0,0);
                    var btn=V.Button(label,() => Launcher.Open(entry),entry.Target,V.Quiet);
                    btn.HorizontalContentAlignment=HorizontalAlignment.Left;row.Children.Add(btn);rows.Children.Add(row);
                }
            };
            tools.Children.Add(V.LineButton("＋ 文件 / 应用",() => {
                var dlg=new Microsoft.Win32.OpenFileDialog {Multiselect=true,DereferenceLinks=false,Title="添加应用、文件或快捷方式"};
                if(dlg.ShowDialog(win)==true) {foreach(var path in dlg.FileNames) Tile.Include(path);studio.Changed();refresh();}
            }));
            tools.Children.Add(V.LineButton("＋ 文件夹",() => {
                using(var dlg=new System.Windows.Forms.FolderBrowserDialog())
                    if(dlg.ShowDialog()==System.Windows.Forms.DialogResult.OK) {Tile.Include(dlg.SelectedPath);studio.Changed();refresh();}
            }));
            tools.Children.Add(V.LineButton("＋ 网页",() => {
                var link=V.Ask("网页地址","https://"); if(link==null) return;
                if(!Launcher.Web(link)) {MessageBox.Show("请输入完整的 http 或 https 地址。","网页入口");return;}
                Tile.Include(link);studio.Changed();refresh();
            }));
            bodyPanel.Children.Add(tools);bodyPanel.Children.Add(rows);refresh();
            win.AllowDrop=true;
            win.Drop+=(s,e) => {var paths=e.Data.GetData(DataFormats.FileDrop) as string[]; if(paths!=null){foreach(var path in paths) Tile.Include(path);studio.Changed();refresh();}};
            win.ShowDialog();Draw();
        }
    }
}
