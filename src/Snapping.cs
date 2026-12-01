using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Media;

namespace DeskForma
{
    struct SnapMatch
    {
        public double Position, Distance, Guide;
        public int Priority;
        public Rect Other, Opposite;
        public bool IsGap, Matched;
        public double Gap;
    }

    sealed class SnapResult
    {
        public Rect Bounds;
        public SnapMatch X, Y;
    }

    static class Snapping
    {
        const double Reach = 10;
        internal static readonly Size DefaultMinimumSize=new Size(216,176);
        public static SnapResult Move(Rect desired, Rect workArea, Rect[] neighbors, int gap, bool resize, bool enabled,
            Size? minimumSize=null)
        {
            var bounds = Constrain(desired,workArea,resize);
            if (!enabled) return new SnapResult { Bounds = bounds };
            Size minimum=minimumSize ?? DefaultMinimumSize;
            var x = Match(bounds, workArea, neighbors, gap, resize, true,minimum.Width);
            bounds = Apply(bounds,x.Position,resize,true);
            var y = Match(bounds, workArea, neighbors, gap, resize, false,minimum.Height);
            var snapped = Apply(bounds,y.Position,resize,false);
            return new SnapResult { Bounds = snapped, X = x, Y = y };
        }

        static SnapMatch Match(Rect moving, Rect area, Rect[] neighbors, int gap, bool resize, bool horizontal,double minimum)
        {
            double start = Start(moving,horizontal), end = End(moving,horizontal);
            double length = end - start, anchor = resize ? end : start;
            double min = resize ? start + Math.Min(minimum,End(area,horizontal)-start) : Start(area,horizontal);
            double max = resize ? Math.Min(End(area,horizontal),start + (horizontal ? 640 : 512)) : End(area,horizontal)-length;

            var best = new SnapMatch { Position = Clamp(Placement.Snap(anchor),min,max), Distance = Reach + 1 };
            Action<double,int,Rect,bool,double,double,Rect> offer = (position,priority,other,isGap,spacing,guide,opposite) =>
            {
                double distance = Math.Abs(position-anchor);
                if (position < min || position > max || distance > Reach) return;
                if (distance > best.Distance || (distance == best.Distance && priority <= best.Priority)) return;
                best = new SnapMatch { Position=position, Distance=distance, Priority=priority,
                    Other=other, Opposite=opposite, IsGap=isGap, Matched=true, Gap=spacing, Guide=guide };
            };
            offer(min,1,Rect.Empty,false,0,min,Rect.Empty);
            offer(max,1,Rect.Empty,false,0,End(area,horizontal),Rect.Empty);
            foreach (var other in neighbors)
            {
                double first = Start(other,horizontal), last = End(other,horizontal);
                double mid = (first + last)/2;
                double perpendicularGap = Math.Max(Start(other,!horizontal)-End(moving,!horizontal),Start(moving,!horizontal)-End(other,!horizontal));
                if (perpendicularGap <= Math.Max(64,gap*2))
                {
                    offer(first,2,other,false,0,first,Rect.Empty);
                    offer(last - (resize ? 0 : length),2,other,false,0,last,Rect.Empty);
                    if (!resize) offer(mid-length/2,2,other,false,0,mid,Rect.Empty);
                }
                if (perpendicularGap >= 0) continue;
                offer(first-gap-(resize ? 0 : length),3,other,true,gap,0,Rect.Empty);
                if (!resize) offer(last+gap,3,other,true,gap,0,Rect.Empty);
            }
            if (!resize)
            {
                var near = neighbors.Where(n => Start(n,!horizontal)<End(moving,!horizontal) && End(n,!horizontal)>Start(moving,!horizontal));
                Rect? before = near.Where(n => End(n,horizontal)<=start+Reach).OrderByDescending(n=>End(n,horizontal)).Cast<Rect?>().FirstOrDefault();
                Rect? after = near.Where(n => Start(n,horizontal)>=end-Reach).OrderBy(n=>Start(n,horizontal)).Cast<Rect?>().FirstOrDefault();
                if (before.HasValue && after.HasValue)
                {
                    double spacing=(Start(after.Value,horizontal)-End(before.Value,horizontal)-length)/2;
                    if (spacing>=gap/2.0)
                        offer(End(before.Value,horizontal)+spacing,4,before.Value,true,spacing,0,after.Value);
                }
            }
            return best;
        }

        static Rect Constrain(Rect desired, Rect area, bool resize)
        {
            double x = Clamp(desired.X,area.Left,area.Right-desired.Width);
            double y = Clamp(desired.Y,area.Top,area.Bottom-desired.Height);
            if (resize)
            {
                x = desired.X; y = desired.Y;
                return new Rect(x,y,Math.Min(desired.Width,area.Right-x),Math.Min(desired.Height,area.Bottom-y));
            }
            return new Rect(x,y,Math.Min(desired.Width,area.Width),Math.Min(desired.Height,area.Height));
        }
        static double Clamp(double n,double min,double max) { return Math.Max(min,Math.Min(n,max)); }
        internal static double Start(Rect r,bool horizontal) { return horizontal ? r.Left : r.Top; }
        internal static double End(Rect r,bool horizontal) { return horizontal ? r.Right : r.Bottom; }
        static Rect Apply(Rect r,double position,bool resize,bool horizontal)
        {
            if (horizontal) return resize ? new Rect(r.X,r.Y,position-r.X,r.Height) : new Rect(position,r.Y,r.Width,r.Height);
            return resize ? new Rect(r.X,r.Y,r.Width,position-r.Y) : new Rect(r.X,position,r.Width,r.Height);
        }
    }

    sealed class SnapGuides : FrameworkElement
    {
        readonly Placement placement;
        readonly DeskTheme theme;
        SnapResult result;
        public SnapGuides(Placement placement,DeskTheme theme) { this.placement=placement; this.theme=theme; IsHitTestVisible=false; }
        public void Update(SnapResult value) { result=value; InvalidateVisual(); }
        Point At(double x,double y)
        { return new Point(placement.OriginX-placement.Area.Left+x*placement.Scale,placement.OriginY-placement.Area.Top+y*placement.Scale); }

        protected override void OnRender(DrawingContext context)
        {
            if(result==null) return;
            DrawMatch(context,result.X,true);
            DrawMatch(context,result.Y,false);
        }
        void DrawMatch(DrawingContext context,SnapMatch match,bool horizontal)
        {
            if(!match.Matched) return;
            if(match.IsGap)
            {
                DrawGap(context,horizontal,match.Other,match.Gap);
                if(!match.Opposite.IsEmpty) DrawGap(context,horizontal,match.Opposite,match.Gap);
                return;
            }
            Point point=horizontal ? At(match.Guide,0) : At(0,match.Guide);
            var a=horizontal ? new Point(point.X,0) : new Point(0,point.Y);
            var b=horizontal ? new Point(point.X,ActualHeight) : new Point(ActualWidth,point.Y);
            context.DrawLine(new Pen(V.Brush("#99232642"),3),a,b);
            context.DrawLine(new Pen(V.Brush(theme.Accent),1),a,b);
        }
        void DrawGap(DrawingContext context,bool horizontal,Rect other,double gap)
        {
            var bounds=result.Bounds;
            double start=Snapping.Start(bounds,horizontal), end=Snapping.End(bounds,horizontal);
            bool before=Snapping.End(other,horizontal)<=start;
            double a1=before ? Snapping.End(other,horizontal) : end;
            double a2=before ? start : Snapping.Start(other,horizontal);
            double center=(Math.Max(Snapping.Start(bounds,!horizontal),Snapping.Start(other,!horizontal))+
                Math.Min(Snapping.End(bounds,!horizontal),Snapping.End(other,!horizontal)))/2;
            Point p=horizontal ? At(a1,center) : At(center,a1);
            Point q=horizontal ? At(a2,center) : At(center,a2);
            context.DrawLine(new Pen(V.Brush("#BB232642"),3),p,q);
            context.DrawLine(new Pen(V.Brush(theme.Accent),1),p,q);
            context.DrawEllipse(V.Brush(theme.Accent),null,p,2.5,2.5);
            context.DrawEllipse(V.Brush(theme.Accent),null,q,2.5,2.5);
            var label=new FormattedText(gap.ToString("0.#"),System.Globalization.CultureInfo.CurrentCulture,
                FlowDirection.LeftToRight,new Typeface(V.UI,FontStyles.Normal,FontWeights.SemiBold,FontStretches.Normal),11,V.Brush(theme.OnAccent),
                VisualTreeHelper.GetDpi(this).PixelsPerDip);
            var location=new Point((p.X+q.X-label.Width)/2+(horizontal ? 0 : 7),(p.Y+q.Y-label.Height)/2-(horizontal ? 13 : 0));
            context.DrawRoundedRectangle(V.Brush(theme.Accent),null,new Rect(location.X-4,location.Y-2,label.Width+8,label.Height+4),4,4);
            context.DrawText(label,location);
        }
    }
}
