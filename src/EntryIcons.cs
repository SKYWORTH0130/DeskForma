using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace DeskForma
{
    static partial class Launcher
    {
        [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
        struct FileInfo
        {
            public IntPtr Icon;
            public int IconIndex;
            public uint Attributes;
            [MarshalAs(UnmanagedType.ByValTStr,SizeConst=260)] public string DisplayName;
            [MarshalAs(UnmanagedType.ByValTStr,SizeConst=80)] public string TypeName;
        }

        [ComImport,Guid("000214F9-0000-0000-C000-000000000046"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface ShellLink
        {
            void GetPath([MarshalAs(UnmanagedType.LPWStr)] StringBuilder path,int capacity,IntPtr findData,uint flags);
            void GetIDList(out IntPtr id);
            void SetIDList(IntPtr id);
            void GetDescription([MarshalAs(UnmanagedType.LPWStr)] StringBuilder text,int capacity);
            void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string text);
            void GetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] StringBuilder directory,int capacity);
            void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string directory);
            void GetArguments([MarshalAs(UnmanagedType.LPWStr)] StringBuilder args,int capacity);
            void SetArguments([MarshalAs(UnmanagedType.LPWStr)] string args);
            void GetHotkey(out short key);
            void SetHotkey(short key);
            void GetShowCmd(out int command);
            void SetShowCmd(int command);
            void GetIconLocation([MarshalAs(UnmanagedType.LPWStr)] StringBuilder location,int capacity,out int index);
        }

        [DllImport("shell32",CharSet=CharSet.Unicode)] static extern IntPtr SHGetFileInfo(string path,uint attributes,out FileInfo info,uint size,uint flags);
        [DllImport("shell32",CharSet=CharSet.Unicode)] static extern uint ExtractIconEx(string path,int index,out IntPtr large,IntPtr small,uint count);
        [DllImport("comctl32")] static extern IntPtr ImageList_GetIcon(IntPtr imageList,int index,uint flags);
        [DllImport("user32")] static extern bool DestroyIcon(IntPtr icon);

        class CachedIcon
        {
            public DateTime ReferenceStamp, ImageStamp, CustomStamp;
            public string ImagePath, CustomPath;
            public ImageSource Image;
        }
        static readonly Dictionary<string,CachedIcon> Icons=new Dictionary<string,CachedIcon>(StringComparer.OrdinalIgnoreCase);
        static bool LocalPath(string path)
        {
            return !String.IsNullOrWhiteSpace(path) && path.Length>=3 && Char.IsLetter(path[0]) &&
                path[1]==':' && (path[2]=='\\' || path[2]=='/');
        }
        static DateTime Stamp(string path)
        {
            if(!LocalPath(path)) return DateTime.MinValue;
            try {return File.GetLastWriteTimeUtc(path);}
            catch(IOException) {return DateTime.MinValue;}
            catch(ArgumentException) {return DateTime.MinValue;}
            catch(UnauthorizedAccessException) {return DateTime.MinValue;}
        }

        public static void InvalidateIcon(string target) { if(!String.IsNullOrEmpty(target)) Icons.Remove(target); }
        public static ImageSource Icon(string path)
        {
            if(!LocalPath(path)) return null;
            DateTime sourceStamp=Stamp(path);
            CachedIcon cached;
            if(Icons.TryGetValue(path,out cached) && cached.ReferenceStamp==sourceStamp && cached.ImageStamp==Stamp(cached.ImagePath)
                && cached.CustomStamp==Stamp(cached.CustomPath)) return cached.Image;
            string actual=path, iconFile="";
            int iconIndex=0;
            string extension=Path.GetExtension(path);
            if(String.Equals(extension,".lnk",StringComparison.OrdinalIgnoreCase))
                ReadShellLink(path,out actual,out iconFile,out iconIndex);
            if(String.Equals(extension,".url",StringComparison.OrdinalIgnoreCase))
                ReadInternetShortcut(path,out iconFile,out iconIndex);
            iconFile=NormalizeResource(path,iconFile);
            actual=NormalizeResource(path,actual);
            var icon=ExtractResource(iconFile,iconIndex);
            string dependency=iconFile;
            if(icon==IntPtr.Zero)
            {
                dependency=actual;
                if(LocalPath(actual) && File.Exists(actual) &&
                    (String.Equals(Path.GetExtension(actual),".exe",StringComparison.OrdinalIgnoreCase) ||
                     String.Equals(Path.GetExtension(actual),".ico",StringComparison.OrdinalIgnoreCase)))
                     icon=ExtractResource(actual,0);
                if(icon==IntPtr.Zero) icon=ShellIcon(actual);
                if(icon==IntPtr.Zero && !String.Equals(path,actual,StringComparison.OrdinalIgnoreCase)) icon=ShellIcon(path);
            }
            ImageSource bitmap=null;
            if(icon!=IntPtr.Zero)
            {
                try
                {
                    bitmap=Imaging.CreateBitmapSourceFromHIcon(icon,Int32Rect.Empty,BitmapSizeOptions.FromEmptyOptions());
                    bitmap.Freeze();
                }
                finally {DestroyIcon(icon);}
            }
            if(Icons.Count>=512) Icons.Clear();
            Icons[path]=new CachedIcon {ReferenceStamp=sourceStamp,ImageStamp=Stamp(dependency),ImagePath=dependency,
                CustomPath=iconFile,CustomStamp=Stamp(iconFile),Image=bitmap};
            return bitmap;
        }
        static string NormalizeResource(string reference,string value)
        {
            if(String.IsNullOrWhiteSpace(value)) return "";
            var path=Environment.ExpandEnvironmentVariables(value.Trim().Trim('"'));
            if(path.StartsWith("@",StringComparison.Ordinal)) path=path.Substring(1);
            if(path.StartsWith("\\\\",StringComparison.Ordinal) || path.IndexOfAny(Path.GetInvalidPathChars())>=0) return "";
            Uri uri;
            if(Uri.TryCreate(path,UriKind.Absolute,out uri) && uri.IsFile) path=uri.LocalPath;
            if(!Path.IsPathRooted(path) && !path.Contains(":")) path=Path.Combine(Path.GetDirectoryName(reference),path);
            return LocalPath(path) ? path : "";
        }
        static IntPtr ShellIcon(string path)
        {
            if(!LocalPath(path) || (!File.Exists(path) && !Directory.Exists(path))) return IntPtr.Zero;
            FileInfo info;
            // Request the base image list entry. Explorer's shortcut badge is a separate overlay.
            var list=SHGetFileInfo(path,0,out info,(uint)Marshal.SizeOf(typeof(FileInfo)),0x4000);
            return list==IntPtr.Zero ? IntPtr.Zero : ImageList_GetIcon(list,info.IconIndex,1);
        }
        static IntPtr ExtractResource(string path,int index)
        {
            if(!LocalPath(path) || !File.Exists(path)) return IntPtr.Zero;
            IntPtr icon;
            ExtractIconEx(path,index,out icon,IntPtr.Zero,1);
            return icon;
        }
        static void ReadShellLink(string file,out string target,out string icon,out int index)
        {
            target="";icon="";index=0;
            if(!File.Exists(file)) return;
            object instance=null;
            try
            {
                instance=Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("00021401-0000-0000-C000-000000000046")));
                ((IPersistFile)instance).Load(file,0);
                var link=(ShellLink)instance;
                var value=new StringBuilder(1024);
                link.GetIconLocation(value,value.Capacity,out index);
                icon=value.ToString();value.Clear();
                link.GetPath(value,value.Capacity,IntPtr.Zero,4);
                target=value.ToString();
            }
            catch(COMException) {}
            finally {if(instance!=null) Marshal.FinalReleaseComObject(instance);}
        }
        static void ReadInternetShortcut(string path,out string icon,out int index)
        {
            icon="";index=0;
            try
            {
                if(!File.Exists(path) || new System.IO.FileInfo(path).Length>65536) return;
                bool section=false;
                foreach(var line in File.ReadLines(path))
                {
                    string text=line.Trim();
                    if(text.StartsWith("[",StringComparison.Ordinal))
                    {
                        section=String.Equals(text,"[InternetShortcut]",StringComparison.OrdinalIgnoreCase);continue;
                    }
                    if(!section) continue;
                    if(text.StartsWith("IconFile=",StringComparison.OrdinalIgnoreCase)) icon=text.Substring(9);
                    if(text.StartsWith("IconIndex=",StringComparison.OrdinalIgnoreCase)) Int32.TryParse(text.Substring(10),out index);
                }
            }
            catch(IOException) {}
            catch(UnauthorizedAccessException) {}
        }
    }
}
