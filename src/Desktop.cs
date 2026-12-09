using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using Forms = System.Windows.Forms;

namespace DeskForma
{
    // All shell handles are read-only. We change the order of our own windows only.
    sealed class DesktopLayer : IDisposable
    {
        delegate void ForegroundEvent(IntPtr hook, uint ev, IntPtr window, int obj, int child, uint thread, uint time);
        delegate bool EnumProc(IntPtr window, IntPtr unused);
        [DllImport("user32")] static extern IntPtr SetWinEventHook(uint first, uint last, IntPtr module, ForegroundEvent callback, uint process, uint thread, uint flags);
        [DllImport("user32")] static extern bool UnhookWinEvent(IntPtr hook);
        [DllImport("user32")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32")] static extern uint GetWindowThreadProcessId(IntPtr window, out uint pid);
        [DllImport("user32", CharSet=CharSet.Unicode)] static extern int GetClassName(IntPtr w, StringBuilder name, int max);
        [DllImport("user32", CharSet=CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string cls, string name);
        [DllImport("user32")] static extern bool EnumWindows(EnumProc cb, IntPtr p);
        [DllImport("user32")] static extern bool IsWindowVisible(IntPtr w);
        [DllImport("user32",EntryPoint="GetWindowLongW")] static extern int GetWindowLong(IntPtr w,int index);
        [DllImport("user32",EntryPoint="SetWindowLongW")] static extern int SetWindowLong(IntPtr w,int index,int value);
        [DllImport("user32")] static extern bool SetWindowPos(IntPtr w, IntPtr after, int x,int y,int cx,int cy,uint flags);
        [DllImport("user32")] static extern bool RegisterHotKey(IntPtr w,int id,uint mods,uint key);
        [DllImport("user32")] static extern bool UnregisterHotKey(IntPtr w,int id);
        readonly ForegroundEvent callback;
        readonly uint pid = (uint)System.Diagnostics.Process.GetCurrentProcess().Id;
        readonly Action update;
        readonly Dispatcher dispatcher;
        readonly HwndSource signals;
        IntPtr hook;
        bool pending, disposed;
        public bool HotKeyReady { get; private set; }
        public bool AmbientKeyReady { get; private set; }
        public bool PageKeyReady { get; private set; }
        public bool DesktopVisible { get; private set; }
        public static void ToolWindow(Window window,bool clickThrough)
        {
            window.SourceInitialized += delegate {
                var hwnd=new WindowInteropHelper(window).Handle;
                const int extendedStyle=-20, toolWindow=0x80, appWindow=0x40000;
                const int transparent=0x20, noActivate=0x8000000;
                var style=(GetWindowLong(hwnd,extendedStyle) | toolWindow) & ~appWindow;
                if(clickThrough) style |= transparent | noActivate;
                SetWindowLong(hwnd,extendedStyle,style);
            };
        }
        static string Class(IntPtr w)
        {
            var name = new StringBuilder(80); GetClassName(w, name, name.Capacity); return name.ToString();
        }
        public DesktopLayer(Action update, Action shortcut,Action ambient,Action page)
        {
            this.update = update;
            dispatcher = Dispatcher.CurrentDispatcher;
            callback = (h,e,w,o,c,t,m) => Queue();
            hook = SetWinEventHook(3,3,IntPtr.Zero,callback,0,0,0);
            var p = new HwndSourceParameters("DeskForma.Commands") { ParentWindow = new IntPtr(-3), WindowStyle = 0 };
            signals = new HwndSource(p);
            signals.AddHook(delegate(IntPtr w,int msg,IntPtr wp,IntPtr lp,ref bool handled) {
                if (msg == 0x312 && wp.ToInt32() == 1) { handled = true; dispatcher.BeginInvoke(shortcut); }
                if (msg == 0x312 && wp.ToInt32() == 2) { handled = true; dispatcher.BeginInvoke(ambient); }
                if (msg == 0x312 && wp.ToInt32() == 3) { handled = true; dispatcher.BeginInvoke(page); }
                return IntPtr.Zero;
            });
            HotKeyReady = RegisterHotKey(signals.Handle,1,0x4003,0x44); // Ctrl+Alt+D
            AmbientKeyReady = RegisterHotKey(signals.Handle,2,0x4003,0x4C); // Ctrl+Alt+L
            PageKeyReady = RegisterHotKey(signals.Handle,3,0x4003,0x22); // Ctrl+Alt+PageDown
        }
        public void Queue()
        {
            if (pending || disposed) return;
            pending = true;
            dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() => { pending = false; if (!disposed) update(); }));
        }
        public void RevealEditor(IEnumerable<Window> windows)
        {
            foreach (var window in windows)
                SetWindowPos(new WindowInteropHelper(window).Handle,IntPtr.Zero,0,0,0,0,0x0013 | 0x0200);
        }
        public static void FillMonitor(Window window,Forms.Screen screen)
        {
            var bounds=screen.Bounds;
            SetWindowPos(new WindowInteropHelper(window).Handle,new IntPtr(-1),bounds.X,bounds.Y,bounds.Width,bounds.Height,0x10);
        }
        public void Arrange(IEnumerable<Window> windows)
        {
            var fg = GetForegroundWindow();
            string cls = Class(fg);
            uint owner; GetWindowThreadProcessId(fg, out owner);
            DesktopVisible = owner == pid || cls == "Progman" || cls == "WorkerW";
            if (owner == pid) return;
            var surfaces = windows.Where(w => w.IsVisible).ToArray();
            var ours = new HashSet<IntPtr>(surfaces.Select(w => new WindowInteropHelper(w).Handle));
            IntPtr previous = IntPtr.Zero;
            bool found = false;
            bool foregroundPassed = false;
            EnumWindows(delegate(IntPtr w, IntPtr p) {
                if (!IsWindowVisible(w) || ours.Contains(w)) return true;
                string name = Class(w);
                if ((name == "WorkerW" || name == "Progman") && FindWindowEx(w,IntPtr.Zero,"SHELLDLL_DefView",null) != IntPtr.Zero)
                { found = true; return false; }
                if ((GetWindowLong(w,-20) & 8) == 0) previous = w;
                if(w==fg) foregroundPassed=true;
                return true;
            }, IntPtr.Zero);
            if (!found) previous = DesktopVisible ? IntPtr.Zero : new IntPtr(1);
            if (found && !DesktopVisible && !foregroundPassed)
                previous = fg!=IntPtr.Zero && IsWindowVisible(fg) && (GetWindowLong(fg,-20)&8)==0
                    ? fg : new IntPtr(1);
            foreach (var window in surfaces)
            {
                if (DesktopVisible && window.WindowState == WindowState.Minimized) window.WindowState = WindowState.Normal;
                SetWindowPos(new WindowInteropHelper(window).Handle, previous, 0,0,0,0,0x0013 | 0x0200);
            }
        }
        public void Dispose()
        {
            disposed = true;
            if (hook != IntPtr.Zero) UnhookWinEvent(hook);
            if (HotKeyReady) UnregisterHotKey(signals.Handle,1);
            if (AmbientKeyReady) UnregisterHotKey(signals.Handle,2);
            if (PageKeyReady) UnregisterHotKey(signals.Handle,3);
            signals.Dispose();
        }
    }

    class Placement
    {
        public Rect Area;
        public double Scale, OriginX, OriginY;
        public Placement(Layout layout)
        {
            var screen = Forms.Screen.AllScreens.FirstOrDefault(s => s.DeviceName == layout.Monitor) ?? Forms.Screen.PrimaryScreen;
            var r = screen.WorkingArea;
            var dpi = System.Windows.Media.VisualTreeHelper.GetDpi(new System.Windows.Controls.Border());
            Area = new Rect(r.X / dpi.DpiScaleX, r.Y / dpi.DpiScaleY, r.Width / dpi.DpiScaleX, r.Height / dpi.DpiScaleY);
            Scale = Math.Min(1, Math.Min((Area.Width - 24) / 824, (Area.Height - 32) / 510));
            Scale = Math.Max(.2, Scale);
            OriginX = Area.Right - (824 * Scale) - Math.Min(32, Area.Width * .025);
            OriginY = Area.Top + 80 * Scale;
        }
        public void Fit(Window w, double x, double y, double width, double height)
        {
            w.Width = Math.Min(Area.Width,width * Scale); w.Height = Math.Min(Area.Height,height * Scale);
            w.Left = Math.Max(Area.Left, Math.Min(Area.Right - w.Width, OriginX + x * Scale));
            w.Top = Math.Max(Area.Top, Math.Min(Area.Bottom - w.Height, OriginY + y * Scale));
        }
        public static double Snap(double n) { return Math.Round(n / 8) * 8; }
        public Point Beside(Rect target,Size size)
        {
            const double gap=14;
            var candidates=new[]{
                new Point(target.Left,target.Bottom+gap),new Point(target.Left,target.Top-size.Height-gap),
                new Point(target.Left-size.Width-gap,target.Top),new Point(target.Right+gap,target.Top)
            };
            return candidates.Select(p=>new Point(
                Math.Max(Area.Left,Math.Min(p.X,Area.Right-size.Width)),
                Math.Max(Area.Top,Math.Min(p.Y,Area.Bottom-size.Height))))
                .OrderBy(p=>{
                    var overlap=Rect.Intersect(target,new Rect(p,size));
                    return overlap.IsEmpty ? 0 : overlap.Width*overlap.Height;
                }).First();
        }
        public Rect Logical(Rect screen)
        {
            return new Rect((screen.X-OriginX)/Scale,(screen.Y-OriginY)/Scale,screen.Width/Scale,screen.Height/Scale);
        }
        public Rect Logical(Window window)
        {
            return Logical(new Rect(window.Left,window.Top,window.Width,window.Height));
        }
    }
}
