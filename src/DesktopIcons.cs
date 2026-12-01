using System;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Threading;

namespace DeskForma
{
    sealed class DesktopIcons
    {
        delegate bool VisitWindow(IntPtr window,IntPtr state);
        [DllImport("user32")] static extern bool EnumWindows(VisitWindow visit,IntPtr state);
        [DllImport("user32",CharSet=CharSet.Unicode)] static extern int GetClassName(IntPtr window,StringBuilder name,int length);
        [DllImport("user32",CharSet=CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr parent,IntPtr after,string type,string title);
        [DllImport("user32")] static extern uint GetWindowThreadProcessId(IntPtr window,out uint process);
        [DllImport("user32",EntryPoint="GetWindowLongW")] static extern int GetWindowLong(IntPtr window,int index);
        [DllImport("user32")] static extern bool ShowWindowAsync(IntPtr window,int command);

        readonly string recoveryPath;
        readonly DispatcherTimer verify;
        IntPtr owned;
        uint owner;
        bool restoring;
        int checks;

        internal DesktopIcons(string path)
        {
            recoveryPath=path;
            verify=new DispatcherTimer {Interval=TimeSpan.FromMilliseconds(100)};
            verify.Tick+=delegate {
                if(Visible(owned)) Forget();
                else if(++checks>=30) verify.Stop();
            };
        }

        static IntPtr View()
        {
            IntPtr view=IntPtr.Zero;
            EnumWindows((window,state)=>{
                var name=new StringBuilder(32);
                GetClassName(window,name,name.Capacity);
                var type=name.ToString();
                if(type!="Progman" && type!="WorkerW") return true;
                var def=FindWindowEx(window,IntPtr.Zero,"SHELLDLL_DefView",null);
                if(def==IntPtr.Zero) return true;
                view=FindWindowEx(def,IntPtr.Zero,"SysListView32","FolderView");
                if(view==IntPtr.Zero) view=FindWindowEx(def,IntPtr.Zero,"SysListView32",null);
                return view==IntPtr.Zero;
            },IntPtr.Zero);
            return view;
        }

        static bool Visible(IntPtr window) {return (GetWindowLong(window,-16)&0x10000000)!=0;}
        static uint Owner(IntPtr window) {uint process;GetWindowThreadProcessId(window,out process);return process;}

        internal static bool? CurrentVisibility()
        {
            var view=View();
            return view==IntPtr.Zero ? (bool?)null : Visible(view);
        }

        internal void Recover()
        {
            try
            {
                if(!File.Exists(recoveryPath)) return;
                var parts=File.ReadAllText(recoveryPath).Split(':');
                long handle;
                if(parts.Length==2 && long.TryParse(parts[0],NumberStyles.Integer,CultureInfo.InvariantCulture,out handle) &&
                    uint.TryParse(parts[1],NumberStyles.Integer,CultureInfo.InvariantCulture,out owner))
                    owned=new IntPtr(handle);
                Restore();
            }
            catch(IOException) {}
            catch(UnauthorizedAccessException) {}
        }

        internal bool Hide()
        {
            var view=View();
            if(view==IntPtr.Zero) return false;
            if(view==owned && Owner(view)==owner && !restoring) return true;
            if(!Visible(view) && !(restoring && view==owned)) return true;
            var process=Owner(view);
            if(process==0) return false;
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(recoveryPath));
                File.WriteAllText(recoveryPath,view.ToInt64().ToString(CultureInfo.InvariantCulture)+":"+
                    process.ToString(CultureInfo.InvariantCulture));
            }
            catch(IOException) {return false;}
            catch(UnauthorizedAccessException) {return false;}
            owned=view;owner=process;restoring=false;
            verify.Stop();
            if(ShowWindowAsync(view,0)) return true;
            Forget();return false;
        }

        internal void Restore()
        {
            if(owned==IntPtr.Zero) return;
            var view=View();
            if(view!=owned || Owner(view)!=owner) {Forget();return;}
            // Queue the restore after any pending hide, then keep the marker until Explorer has shown the view.
            if(!restoring)
            {
                restoring=ShowWindowAsync(view,8);
                if(restoring) {checks=0;verify.Start();}
            }
            else if(Visible(view)) Forget();
        }

        internal void Release()
        {
            Restore();
            verify.Stop();
            for(int i=0;owned!=IntPtr.Zero && i<20;i++)
            {
                if(Visible(owned)) {Forget();break;}
                Thread.Sleep(10);
            }
        }

        void Forget()
        {
            verify.Stop();
            owned=IntPtr.Zero;owner=0;restoring=false;
            try {File.Delete(recoveryPath);}
            catch(IOException) {}
            catch(UnauthorizedAccessException) {}
        }
    }
}
