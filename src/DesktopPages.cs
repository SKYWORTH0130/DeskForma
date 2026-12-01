using System;
using System.Diagnostics;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace DeskForma
{
    sealed partial class Studio
    {
        sealed class PageSurface
        {
            public readonly Window Window;
            public readonly double Left;

            public PageSurface(Window window) {Window=window;Left=window.Left;}
        }

        readonly DesktopIcons desktopIcons;
        bool wallpaperPage,pageDragging;
        Window pageGrip;
        Border pageStrip;
        Ellipse workspaceDot,wallpaperDot;
        DispatcherTimer pageTransition;
        PageSurface[] pageSurfaces=new PageSurface[0];
        double pageProgress,dragOrigin,dragProgress,dragLastX,dragSpeed;
        long dragLastTime;
        readonly Stopwatch swipeTime=new Stopwatch();

        double PageTravel {get {return Math.Max(150,Grid.Area.Width*.44);}}

        void ToggleWallpaperPage() {SetWallpaperPage(!wallpaperPage,true);}

        internal void SetWallpaperPage(bool showWallpaper,bool animate)
        {
            if(quitting) return;
            if(!pageDragging && wallpaperPage==showWallpaper && pageTransition==null) return;
            if(Editing) SetEditing(false);
            pageDragging=false;
            PreparePageSurfaces();
            AnimatePage(showWallpaper,animate);
        }

        void PreparePageSurfaces()
        {
            if(pageTransition!=null) {pageTransition.Stop();pageTransition=null;}
            if(pageSurfaces.Length>0 || hidden) return;
            SyncDock();
            var windows=tiles.Select(t=>t.Window).Concat(new[]{dock}).Where(w=>w.IsVisible || w!=dock ||
                (temporaryDock || State.AlwaysShowToolbar)).ToArray();
            pageSurfaces=windows.Select(w=>new PageSurface(w)).ToArray();
            PaintPage(pageProgress);
            foreach(var window in windows) if(!window.IsVisible) window.Show();
            Arrange();
        }

        void PaintPage(double progress)
        {
            pageProgress=Math.Max(0,Math.Min(1,progress));
            double offset=-PageTravel*pageProgress;
            foreach(var surface in pageSurfaces)
            {
                var window=surface.Window;
                var content=window.Content as FrameworkElement;
                if(content==null) continue;
                var left=surface.Left+offset;
                double clipLeft=Math.Max(0,Grid.Area.Left-left);
                double clipRight=Math.Min(window.Width,Grid.Area.Right-left);
                if(clipLeft<=0 && clipRight>=window.Width) content.Clip=null;
                else content.Clip=new RectangleGeometry(new Rect(clipLeft,0,Math.Max(0,clipRight-clipLeft),window.Height));
                window.Left=left;
                content.Opacity=1-pageProgress*pageProgress;
            }
            UpdatePageDots();
        }

        void AnimatePage(bool showWallpaper,bool animate)
        {
            wallpaperPage=showWallpaper;
            var from=pageProgress;
            double target=showWallpaper ? 1 : 0;
            if(!animate || !SystemParameters.ClientAreaAnimation || pageSurfaces.Length==0 || Math.Abs(target-from)<.003)
            {FinishPageTransition();return;}

            var elapsed=Stopwatch.StartNew();
            double duration=150+120*Math.Abs(target-from);
            pageTransition=new DispatcherTimer(DispatcherPriority.Render) {Interval=TimeSpan.FromMilliseconds(16)};
            pageTransition.Tick+=delegate {
                double remaining=1-elapsed.Elapsed.TotalMilliseconds/duration;
                if(remaining<=0) {FinishPageTransition();return;}
                PaintPage(target+(from-target)*remaining*remaining*remaining);
            };
            pageTransition.Start();
        }

        void StopPageTransition()
        {
            if(pageTransition!=null) {pageTransition.Stop();pageTransition=null;}
            pageDragging=false;
            foreach(var surface in pageSurfaces)
            {
                surface.Window.Left=surface.Left;
                var content=surface.Window.Content as FrameworkElement;
                if(content!=null) {content.Opacity=1;content.Clip=null;}
            }
            pageSurfaces=new PageSurface[0];
            pageProgress=wallpaperPage ? 1 : 0;
            UpdatePageDots();
        }

        void FinishPageTransition()
        {
            if(hidden || wallpaperPage)
                foreach(var surface in pageSurfaces) surface.Window.Hide();
            StopPageTransition();
            ApplyPageVisibility();
        }

        void ApplyPageVisibility()
        {
            foreach(var tile in tiles)
            {
                if(hidden || wallpaperPage) tile.Window.Hide();
                else if(!tile.Window.IsVisible) tile.Window.Show();
            }
            SyncDock();Arrange();Pulse();
        }

        internal bool BeginPageDrag(double x)
        {
            if(quitting || Editing || !State.PageGesturesEnabled || pageDragging) return false;
            PreparePageSurfaces();
            pageDragging=true;
            dragOrigin=x;dragLastX=x;dragProgress=pageProgress;dragSpeed=0;dragLastTime=0;
            swipeTime.Restart();
            UpdatePageDots();
            return true;
        }

        internal void UpdatePageDrag(double x)
        {
            if(!pageDragging) return;
            long now=swipeTime.ElapsedMilliseconds;
            if(now-dragLastTime>=12)
            {
                var speed=(x-dragLastX)/(now-dragLastTime);
                dragSpeed=now-dragLastTime<100 ? .35*dragSpeed+.65*speed : speed;
                dragLastX=x;dragLastTime=now;
            }
            PaintPage(dragProgress-(x-dragOrigin)/PageTravel);
        }

        internal void EndPageDrag(double x,bool canceled)
        {
            if(!pageDragging) return;
            double distance=x-dragOrigin;
            double threshold=Math.Max(68,Math.Min(140,Grid.Area.Width*.085));
            bool flick=swipeTime.ElapsedMilliseconds-dragLastTime<95 && Math.Abs(distance)>=32 &&
                Math.Abs(dragSpeed)>=.55 && Math.Sign(distance)==Math.Sign(dragSpeed);
            bool destination=wallpaperPage;
            if(!canceled && (Math.Abs(distance)>=threshold || flick)) destination=distance<0;
            pageDragging=false;swipeTime.Stop();
            AnimatePage(destination,true);
        }

        void TogglePageGrip()
        {
            State.PageGesturesEnabled=!State.PageGesturesEnabled;
            Changed();SyncPageGrip();Arrange();
        }

        void SyncPageGrip()
        {
            if(!State.PageGesturesEnabled)
            {
                if(pageGrip!=null) pageGrip.Hide();
                if(pageDragging) EndPageDrag(dragOrigin,true);
                return;
            }
            if(pageGrip==null) BuildPageGrip();
            PositionPageGrip();
            if(!pageGrip.IsVisible) pageGrip.Show();
            UpdatePageDots();
        }

        void BuildPageGrip()
        {
            pageGrip=V.Surface("DeskForma · 桌面翻页");
            pageGrip.Width=290;pageGrip.Height=26;
            var dots=new StackPanel {Orientation=Orientation.Horizontal,
                HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center,IsHitTestVisible=false};
            workspaceDot=new Ellipse {Width=16,Height=5,Margin=new Thickness(3,0,3,0)};
            wallpaperDot=new Ellipse {Width=16,Height=5,Margin=new Thickness(3,0,3,0)};
            dots.Children.Add(workspaceDot);dots.Children.Add(wallpaperDot);
            pageStrip=new Border {Background=V.Brush("#02000000"),Child=dots,Cursor=Cursors.SizeWE,
                ToolTip="向左滑到纯壁纸页，向右滑回工作桌面"};
            System.Windows.Automation.AutomationProperties.SetName(pageStrip,"桌面横向翻页区");
            pageGrip.Content=pageStrip;
            pageStrip.MouseEnter+=delegate {UpdatePageDots();};
            pageStrip.MouseLeave+=delegate {UpdatePageDots();};

            TouchDevice finger=null;
            pageStrip.MouseLeftButtonDown+=(s,e)=>{
                if(finger!=null || !BeginPageDrag(e.GetPosition(pageGrip).X)) return;
                if(!pageStrip.CaptureMouse()) {EndPageDrag(dragOrigin,true);return;}
                e.Handled=true;
            };
            pageStrip.MouseMove+=(s,e)=>{
                if(Mouse.Captured==pageStrip) UpdatePageDrag(e.GetPosition(pageGrip).X);
            };
            pageStrip.MouseLeftButtonUp+=(s,e)=>{
                if(Mouse.Captured!=pageStrip) return;
                EndPageDrag(e.GetPosition(pageGrip).X,false);
                pageStrip.ReleaseMouseCapture();e.Handled=true;
            };
            pageStrip.LostMouseCapture+=delegate {if(finger==null) EndPageDrag(dragOrigin,true);};

            pageStrip.TouchDown+=(s,e)=>{
                if(finger!=null || !BeginPageDrag(e.GetTouchPoint(pageGrip).Position.X)) return;
                if(!e.TouchDevice.Capture(pageStrip)) {EndPageDrag(dragOrigin,true);return;}
                finger=e.TouchDevice;e.Handled=true;
            };
            pageStrip.TouchMove+=(s,e)=>{
                if(e.TouchDevice!=finger) return;
                UpdatePageDrag(e.GetTouchPoint(pageGrip).Position.X);e.Handled=true;
            };
            pageStrip.TouchUp+=(s,e)=>{
                if(e.TouchDevice!=finger) return;
                EndPageDrag(e.GetTouchPoint(pageGrip).Position.X,false);
                finger=null;e.TouchDevice.Capture(null);e.Handled=true;
            };
            pageStrip.LostTouchCapture+=(s,e)=>{
                if(e.TouchDevice!=finger) return;
                finger=null;EndPageDrag(dragOrigin,true);
            };
        }

        void UpdatePageDots()
        {
            if(pageStrip==null) return;
            bool active=pageStrip.IsMouseOver || pageDragging || pageTransition!=null;
            var theme=DeskTheme.For(State.Current.Theme);
            workspaceDot.Fill=wallpaperDot.Fill=V.Brush(active ? theme.Accent : "#D6E1EC");
            double opacity=active ? .92 : .58*(1-pageProgress);
            workspaceDot.Opacity=opacity*(1-.65*pageProgress);
            wallpaperDot.Opacity=opacity*(.35+.65*pageProgress);
        }

        void PositionPageGrip()
        {
            if(pageGrip==null) return;
            pageGrip.Width=Math.Min(290,Grid.Area.Width);
            pageGrip.Left=Grid.Area.Left+(Grid.Area.Width-pageGrip.Width)/2;
            pageGrip.Top=Grid.Area.Bottom-pageGrip.Height-2;
        }

        void SyncWallpaperIcons()
        {
            if(pageDragging || pageTransition!=null) return;
            if(wallpaperPage) desktopIcons.Hide();
            else desktopIcons.Restore();
        }
    }
}
