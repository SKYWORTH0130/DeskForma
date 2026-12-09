using System;
using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Threading;
using Microsoft.Win32;

namespace DeskForma
{
    sealed partial class Studio
    {
        const string StartupKey=@"Software\Microsoft\Windows\CurrentVersion\Run";
        const string StartupName="DeskForma";
        const string GitHubProfile="https://github.com/SKYWORTH0130";
        static string StartupCommand { get { return "\""+Assembly.GetEntryAssembly().Location+"\" --startup"; } }
        ContextMenu trayMenu;
        delegate IntPtr MouseHook(int code, IntPtr message, IntPtr data);
        [DllImport("user32", SetLastError=true)]
        static extern IntPtr SetWindowsHookEx(int kind, MouseHook callback, IntPtr module, uint thread);
        [DllImport("user32")] static extern bool UnhookWindowsHookEx(IntPtr hook);
        [DllImport("user32")] static extern IntPtr CallNextHookEx(IntPtr hook,int code,IntPtr message,IntPtr data);
        [DllImport("user32")] static extern bool GetWindowRect(IntPtr window,out MenuBounds bounds);
        [DllImport("user32")] static extern bool SetForegroundWindow(IntPtr window);
        [DllImport("kernel32", CharSet=CharSet.Unicode)] static extern IntPtr GetModuleHandle(string name);
        [StructLayout(LayoutKind.Sequential)]
        struct MenuBounds { public int Left,Top,Right,Bottom; }

        void OpenTrayMenu()
        {
            if (trayMenu!=null) trayMenu.IsOpen=false;
            var menu=BuildTrayMenu();
            trayMenu=menu;
            IntPtr hook=IntPtr.Zero, window=IntPtr.Zero;
            MouseHook onMouse=(code,message,data)=>{
                long kind=message.ToInt64();
                if(code>=0 && (kind==0x201 || kind==0x204 || kind==0x207 || kind==0x20B))
                {
                    MenuBounds bounds;
                    if(GetWindowRect(window,out bounds))
                    {
                        int x=Marshal.ReadInt32(data), y=Marshal.ReadInt32(data,4);
                        if(x<bounds.Left || x>=bounds.Right || y<bounds.Top || y>=bounds.Bottom)
                            app.Dispatcher.BeginInvoke(DispatcherPriority.Input,new Action(()=>menu.IsOpen=false));
                    }
                }
                return CallNextHookEx(IntPtr.Zero,code,message,data);
            };
            menu.Opened+=(s,e)=>{
                var source=PresentationSource.FromVisual(menu) as HwndSource;
                if(source==null) return;
                window=source.Handle;
                SetForegroundWindow(window);
                hook=SetWindowsHookEx(14,onMouse,GetModuleHandle(null),0);
            };
            menu.Closed+=(s,e)=>{
                if(hook!=IntPtr.Zero) UnhookWindowsHookEx(hook);
                GC.KeepAlive(onMouse);
                if(trayMenu==menu) trayMenu=null;
            };
            V.Pop(menu);
        }

        void AddTrayPreferences(ContextMenu menu)
        {
            bool enabled=false;
            try
            {
                using(var key=Registry.CurrentUser.OpenSubKey(StartupKey))
                    enabled=key!=null && String.Equals(key.GetValue(StartupName) as string,StartupCommand,StringComparison.OrdinalIgnoreCase);
            }
            catch(UnauthorizedAccessException) { }
            catch(System.Security.SecurityException) { }
            V.Item(menu,enabled ? "✓  开机自启动" : "     开机自启动",()=>SetStartup(!enabled));
            V.Item(menu,"GitHub · SKYWORTH0130",()=>OpenGitHub(GitHubProfile));
            var version=Assembly.GetEntryAssembly().GetName().Version.ToString(3);
            V.Item(menu,"查看新版本 · v"+version+" ↗",()=>OpenGitHub(GitHubProfile+"/DeskForma/releases"));
        }

        void SetStartup(bool enabled)
        {
            try
            {
                using(var key=Registry.CurrentUser.CreateSubKey(StartupKey))
                {
                    if(enabled)
                    {
                        string command=StartupCommand;
                        if(command.Length>260)
                        {
                            Tell("程序路径过长。请将 DeskForma 移到路径较短的目录，再开启自启动。");
                            return;
                        }
                        key.SetValue(StartupName,command,RegistryValueKind.String);
                    }
                    else key.DeleteValue(StartupName,false);
                }
                Tell(enabled ? "桌构将在下次登录 Windows 时启动。" : "已关闭桌构开机自启动。");
            }
            catch(Exception ex)
            {
                Tell("无法修改开机自启动："+ex.Message);
            }
        }

        void OpenGitHub(string url)
        {
            try { Process.Start(new ProcessStartInfo(url){UseShellExecute=true}); }
            catch(Exception ex) { Tell("无法打开 GitHub："+ex.Message); }
        }
    }
}
