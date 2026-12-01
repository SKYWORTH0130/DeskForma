using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace DeskForma
{
    sealed partial class Studio
    {
        Window guideOverlay;
        SnapGuides guides;

        public Rect[] Neighbors(Tile active)
        {
            return tiles.Where(t=>t.Tile!=active).Select(t=>Grid.Logical(t.Window)).ToArray();
        }
        public void ShowGuides(SnapResult result,DeskTheme theme=null)
        {
            if(!result.X.Matched && !result.Y.Matched)
            {
                if(guideOverlay!=null) guideOverlay.Hide();
                return;
            }
            if(guideOverlay==null)
            {
                guides=new SnapGuides(Grid,theme ?? DeskTheme.For(State.Current.Theme));
                guideOverlay=V.Surface("桌构 · 对齐参考线",true);
                guideOverlay.Topmost=true;
                guideOverlay.Content=guides;
                guideOverlay.Left=Grid.Area.Left; guideOverlay.Top=Grid.Area.Top;
                guideOverlay.Width=Grid.Area.Width; guideOverlay.Height=Grid.Area.Height;
            }
            guides.Update(result);
            if(!guideOverlay.IsVisible) guideOverlay.Show();
        }
        void ClearGuides()
        {
            if(guideOverlay!=null) guideOverlay.Close();
            guideOverlay=null; guides=null;
        }
        public void EndDrag()
        {
            ClearGuides(); Changed();
        }
        void BindDockDrag(Thumb handle)
        {
            Point pointer=new Point(), start=new Point();
            handle.DragStarted+=delegate {
                pointer=V.ScreenPointer(dock);start=new Point(dock.Left,dock.Top);
            };
            handle.DragDelta+=delegate {PlaceDockAt(start+(V.ScreenPointer(dock)-pointer));};
            handle.DragCompleted+=(s,e)=>{
                if(e.Canceled) {PositionDock();return;}
                var area=Grid.Area;
                var layout=State.Current;
                layout.DockX=(dock.Left-area.Left)/Math.Max(1,area.Width-dock.Width);
                layout.DockY=(dock.Top-area.Top)/Math.Max(1,area.Height-dock.Height);
                Changed();
            };
        }
        internal void PlaceDockAt(Point position)
        {
            var area=Grid.Area;
            dock.Left=Math.Max(area.Left,Math.Min(area.Right-dock.Width,position.X));
            dock.Top=Math.Max(area.Top,Math.Min(area.Bottom-dock.Height,position.Y));
        }
        void AlignmentOptions()
        {
            var menu=V.Menu(DeskTheme.For(State.Current.Theme));
            var layout=State.Current;
            V.Item(menu,layout.FreePlacement ? "开启吸附" : "关闭吸附",()=>{layout.FreePlacement=!layout.FreePlacement;Changed();UpdateDock();});
            menu.Items.Add(new Separator());
            foreach(int value in new[]{8,16,24,32})
            {
                int gap=value;
                V.Item(menu,(gap==layout.Gap ? "✓   " : "")+"卡片间距   "+gap+" DIP",()=>{layout.Gap=gap;Changed();UpdateDock();});
            }
            V.Pop(menu);
        }
    }

    sealed partial class TileWindow
    {
        bool cancelAmbientClick;
        void InstallLongPress()
        {
            var hold=new DispatcherTimer {Interval=TimeSpan.FromMilliseconds(550)};
            Point start=new Point();
            bool launcher=Tile.Kind==Kind.AmbientEntry;
            Stylus.SetIsPressAndHoldEnabled(Window,false);
            Window.PreviewMouseLeftButtonDown+=(s,e)=>{
                if(studio.Editing || e.ClickCount!=1 || (!launcher && UsesPointer(e.OriginalSource as DependencyObject))) return;
                if(launcher) cancelAmbientClick=false;
                start=e.GetPosition(Window);hold.Start();
            };
            Window.PreviewMouseMove+=(s,e)=>{
                if(!hold.IsEnabled) return;
                var delta=e.GetPosition(Window)-start;
                if(Math.Abs(delta.X)>SystemParameters.MinimumHorizontalDragDistance ||
                    Math.Abs(delta.Y)>SystemParameters.MinimumVerticalDragDistance)
                {
                    hold.Stop();
                    if(launcher) cancelAmbientClick=true;
                }
            };
            Window.PreviewMouseLeftButtonUp+=(s,e)=>hold.Stop();
            Window.MouseLeave+=(s,e)=>hold.Stop();
            Window.Deactivated+=(s,e)=>hold.Stop();
            Window.Closed+=(s,e)=>hold.Stop();
            hold.Tick+=(s,e)=>{
                hold.Stop();
                if(studio.Editing || !Window.IsVisible) return;
                if(launcher) cancelAmbientClick=true;
                studio.SetEditing(true);
            };
        }
        static bool UsesPointer(DependencyObject source)
        {
            for(var node=source;node!=null;node=node is Visual ? VisualTreeHelper.GetParent(node) : LogicalTreeHelper.GetParent(node))
                if(node is ButtonBase || node is TextBox || node is Thumb || node is ScrollBar) return true;
            return false;
        }
        void BindDrag(System.Windows.Controls.Primitives.Thumb thumb,bool resize)
        {
            Point origin=new Point();
            Rect start=Rect.Empty, initial=Rect.Empty, area=Rect.Empty;
            Rect[] neighbors=null;
            bool moved=false;
            thumb.DragStarted += delegate {
                origin=V.ScreenPointer(Window);
                start=studio.Grid.Logical(Window);
                initial=new Rect(Tile.X,Tile.Y,Tile.Width,Tile.Height);
                area=studio.Grid.Logical(studio.Grid.Area);
                neighbors=studio.Neighbors(Tile);
                moved=false;
            };
            thumb.DragDelta += delegate {
                var delta=(V.ScreenPointer(Window)-origin)/studio.Grid.Scale;
                var minimum=Tile.Kind==Kind.AmbientEntry ? new Size(56,44) : Snapping.DefaultMinimumSize;
                Rect desired=resize
                    ? new Rect(start.X,start.Y,Math.Max(minimum.Width,Math.Min(640,start.Width+delta.X)),Math.Max(minimum.Height,Math.Min(512,start.Height+delta.Y)))
                    : new Rect(start.Location+delta,start.Size);
                bool snap=!studio.State.Current.FreePlacement && (Keyboard.Modifiers & ModifierKeys.Alt)==0;
                var result=Snapping.Move(desired,area,neighbors,studio.State.Current.Gap,resize,snap,minimum);
                var bounds=result.Bounds;
                moved=true;
                Tile.X=bounds.X; Tile.Y=bounds.Y;
                if(resize)
                {
                    Tile.Width=bounds.Width; Tile.Height=bounds.Height;
                    surface.Width=Tile.Width; surface.Height=Tile.Height;
                }
                Place();
                studio.ShowGuides(result,theme);
            };
            thumb.DragCompleted += (sender,e) => {
                if(!moved) return;
                if(e.Canceled)
                {
                    Tile.X=initial.X; Tile.Y=initial.Y; Tile.Width=initial.Width; Tile.Height=initial.Height;
                    Place();
                }
                studio.EndDrag();
                if(resize) Draw();
            };
        }
    }
}
