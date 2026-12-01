using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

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
        public void ShowGuides(SnapResult result)
        {
            if(!result.X.Matched && !result.Y.Matched)
            {
                if(guideOverlay!=null) guideOverlay.Hide();
                return;
            }
            if(guideOverlay==null)
            {
                guides=new SnapGuides(Grid);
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
        void AlignmentOptions()
        {
            var menu=V.Menu();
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
        void BindDrag(System.Windows.Controls.Primitives.Thumb thumb,bool resize)
        {
            Point origin=new Point();
            Rect start=Rect.Empty, initial=Rect.Empty, area=Rect.Empty;
            Rect[] neighbors=null;
            bool moved=false;
            thumb.DragStarted += delegate {
                origin=Pointer();
                start=studio.Grid.Logical(Window);
                initial=new Rect(Tile.X,Tile.Y,Tile.Width,Tile.Height);
                area=studio.Grid.Logical(studio.Grid.Area);
                neighbors=studio.Neighbors(Tile);
                moved=false;
            };
            thumb.DragDelta += delegate {
                var delta=(Pointer()-origin)/studio.Grid.Scale;
                Rect desired=resize
                    ? new Rect(start.X,start.Y,Math.Max(216,Math.Min(640,start.Width+delta.X)),Math.Max(176,Math.Min(512,start.Height+delta.Y)))
                    : new Rect(start.Location+delta,start.Size);
                bool snap=!studio.State.Current.FreePlacement && (Keyboard.Modifiers & ModifierKeys.Alt)==0;
                var result=Snapping.Move(desired,area,neighbors,studio.State.Current.Gap,resize,snap);
                var bounds=result.Bounds;
                moved=true;
                Tile.X=bounds.X; Tile.Y=bounds.Y;
                if(resize)
                {
                    Tile.Width=bounds.Width; Tile.Height=bounds.Height;
                    surface.Width=Tile.Width; surface.Height=Tile.Height;
                }
                Place();
                studio.ShowGuides(result);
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
