using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Globalization;

namespace DeskForma
{
    sealed partial class TileWindow
    {
        readonly Studio studio;
        public readonly Tile Tile;
        public readonly Window Window;
        Grid surface;
        DockPanel body;
        TextBlock time, date, remaining, focusLabel;
        DateTime month = new DateTime(DateTime.Today.Year,DateTime.Today.Month,1), lastDay = DateTime.Today;
        string ink, muted;
        static readonly CultureInfo Chinese = CultureInfo.GetCultureInfo("zh-CN");
        public TileWindow(Studio studio, Tile tile)
        {
            this.studio=studio; Tile=tile; Window=V.Surface("桌构 · " + tile.Title);
            Window.ContextMenuOpening += (s,e) => { e.Handled=true; Options(); };
            Window.ContextMenu=V.Menu();
            Window.AllowDrop=tile.Kind==Kind.Folder;
            Window.DragOver += (s,e) => { e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Link : DragDropEffects.None; e.Handled=true; };
            Window.Drop += (s,e) => {
                var paths=e.Data.GetData(DataFormats.FileDrop) as string[];
                if (paths!=null && Tile.Kind==Kind.Folder) { foreach(var path in paths) Tile.Include(path); studio.Changed(); Draw(); }
            };
            Draw(); Place();
        }
        public void Place()
        {
            studio.Grid.Fit(Window, Tile.X,Tile.Y,Tile.Width,Tile.Height);
        }
        public void Draw()
        {
            bool dark = Tile.Kind==Kind.Clock || Tile.Kind==Kind.Folder || Tile.Kind==Kind.Focus;
            if (Tile.Alternate) dark=!dark;
            ink=dark ? V.Paper : V.Ink; muted=dark ? "#CBDACE" : V.Soft;
            string fill=dark ? "#263E36" : "#F3F3E9";
            if (!Tile.Alternate)
            {
                if(Tile.Kind==Kind.Clock) fill="#709083";
                if(Tile.Kind==Kind.Focus) fill="#824C38";
                if(Tile.Kind==Kind.Note) fill="#F2E6C5";
                if(Tile.Kind==Kind.Calendar) fill="#DFEACF";
            }
            surface=new Grid { Width=Tile.Width,Height=Tile.Height };
            var background=V.Box(null,fill,18,0);
            background.Opacity=Math.Max(.25,Math.Min(1,Tile.Opacity/100.0));
            surface.Children.Add(background);
            if (Tile.Kind==Kind.Clock && !Tile.Alternate) surface.Children.Add(new Landscape {Opacity=background.Opacity});
            body=new DockPanel {Margin=new Thickness(16,12,16,11)};
            surface.Children.Add(body);
            switch(Tile.Kind)
            {
                case Kind.Clock: Clock(); break;
                case Kind.Focus: Focus(); break;
                case Kind.Tasks: Tasks(); break;
                case Kind.Note: Note(); break;
                case Kind.Folder: Folder(); break;
                case Kind.Calendar: Calendar(); break;
            }
            if(studio.Editing) Editor();
            var frame=new Viewbox { Stretch=Stretch.Fill, Child=surface };
            Window.Content=frame;
        }
        void Header(UIElement action)
        { V.DockTop(body,V.Header(Tile.Title,Catalog.Symbol(Tile.Kind),ink,action)); }
        void Options()
        {
            var m=V.Menu();
            V.Item(m,"重命名…",() => {
                var name=V.Ask("组件名称",Tile.Title);
                if(!String.IsNullOrWhiteSpace(name)) { Tile.Title=name; Window.Title="桌构 · "+name; studio.Changed(); Draw(); }
            });
            V.Item(m,Tile.Alternate ? "恢复默认配色" : "切换配色",() => { Tile.Alternate=!Tile.Alternate; studio.Changed(); Draw(); });
            foreach(var n in new[]{68,84,96,100})
            {
                var value=n; V.Item(m,"背景透明度 · "+value+"% 不透明",() => {Tile.Opacity=value; studio.Changed(); Draw();});
            }
            V.Item(m,Tile.Locked ? "解锁位置" : "锁定位置",() => { Tile.Locked=!Tile.Locked; studio.Changed(); Draw(); });
            V.Item(m,"复制组件",() => studio.AddTile(Tile.Copy()));
            V.Item(m,"移除组件…",() => studio.Remove(Tile));
            V.Pop(m);
        }
        void Editor()
        {
            var overlay=V.Box(null,"#20203930",18,0);
            overlay.BorderBrush=V.Brush(Tile.Locked ? "#93A49B" : V.Mint); overlay.BorderThickness=new Thickness(2);
            var layer=new Grid(); overlay.Child=layer; surface.Children.Add(overlay);
            var drag=new Thumb {Cursor=Tile.Locked ? Cursors.No : Cursors.SizeAll, Opacity=0, ToolTip="拖动组件"};
            layer.Children.Add(drag);
            var tag=V.Box(V.Text(Tile.Locked ? "已锁定" : "✥  "+Tile.Title,12,V.Mint),"#EE243A30",8,5);
            tag.IsHitTestVisible=false; tag.VerticalAlignment=VerticalAlignment.Top; tag.HorizontalAlignment=HorizontalAlignment.Left; tag.Margin=new Thickness(8);
            layer.Children.Add(tag);
            var menu=V.Button(V.Text("•••",14,V.Mint),Options,"组件设置","#EE243A30"); menu.VerticalAlignment=VerticalAlignment.Top;
            menu.HorizontalAlignment=HorizontalAlignment.Right; menu.Margin=new Thickness(8); layer.Children.Add(menu);
            if(Tile.Locked) return;
            BindDrag(drag,false);
            var resize=new Thumb {Width=30,Height=30,Opacity=0,Cursor=Cursors.SizeNWSE,ToolTip="拖动调整大小",
                HorizontalAlignment=HorizontalAlignment.Right,VerticalAlignment=VerticalAlignment.Bottom};
            var cue=V.Box(V.Text("◢",13,V.Mint),"#EE243A30",7,3); cue.IsHitTestVisible=false;
            cue.VerticalAlignment=VerticalAlignment.Bottom; cue.HorizontalAlignment=HorizontalAlignment.Right; cue.Margin=new Thickness(5);
            layer.Children.Add(cue);layer.Children.Add(resize); BindDrag(resize,true);
        }
        void BindDrag(Thumb thumb,bool resize)
        {
            Point start=new Point(); double x=0,y=0,w=0,h=0;
            thumb.DragStarted += delegate {
                start=Pointer(); x=(Window.Left-studio.Grid.OriginX)/studio.Grid.Scale; y=(Window.Top-studio.Grid.OriginY)/studio.Grid.Scale;
                w=Tile.Width;h=Tile.Height;
            };
            thumb.DragDelta += delegate {
                var delta=(Pointer()-start)/studio.Grid.Scale;
                if(resize)
                {
                    Tile.Width=Math.Max(216,Math.Min(640,Placement.Snap(w+delta.X)));
                    Tile.Height=Math.Max(176,Math.Min(512,Placement.Snap(h+delta.Y)));
                    surface.Width=Tile.Width;surface.Height=Tile.Height;
                }
                else {Tile.X=Placement.Snap(x+delta.X);Tile.Y=Placement.Snap(y+delta.Y);}
                Place();
            };
            thumb.DragCompleted += delegate {
                Tile.X=(Window.Left-studio.Grid.OriginX)/studio.Grid.Scale; Tile.Y=(Window.Top-studio.Grid.OriginY)/studio.Grid.Scale;
                studio.Changed(); if(resize) Draw();
            };
        }
        Point Pointer()
        {
            var p=System.Windows.Forms.Cursor.Position;
            return PresentationSource.FromVisual(Window).CompositionTarget.TransformFromDevice.Transform(new Point(p.X,p.Y));
        }
        void Clock()
        {
            Header(null);
            date=V.Text("",13,ink); date.Margin=new Thickness(2,0,0,1); V.DockBottom(body,date);
            time=V.Text("",62,ink); time.FontFamily=V.Display; time.VerticalAlignment=VerticalAlignment.Bottom;
            body.Children.Add(time);UpdateTime(DateTime.Now,true);
        }
        public void UpdateTime(DateTime now,bool minute)
        {
            if(Tile.Kind==Kind.Clock && minute)
            {
                time.Text=now.ToString("HH:mm");date.Text=now.ToString("M 月 d 日    dddd",Chinese);
            }
            if(Tile.Kind==Kind.Focus && remaining!=null)
            {
                int n=studio.State.Focus.SecondsLeft(now.ToUniversalTime());
                var value=String.Format("{0:00}:{1:00}",n/60,n%60);
                if(remaining.Text!=value) remaining.Text=value;
            }
            if(Tile.Kind==Kind.Calendar && lastDay!=now.Date)
            {
                if(month.Year==lastDay.Year && month.Month==lastDay.Month) month=new DateTime(now.Year,now.Month,1);
                lastDay=now.Date; Draw();
            }
        }
        void Tasks()
        {
            Header(V.ActionIcon("\uE710","添加待办",ink,studio.NewTask));
            var tasks=studio.State.Tasks;
            int done=tasks.Count(t=>t.Done);
            var summary=V.Text(done+" / "+tasks.Count+" 已完成",11,muted);
            V.DockBottom(body,summary);
            var list=new StackPanel();
            foreach(var t in tasks.OrderBy(t=>t.Done))
            {
                var task=t;
                var row=new DockPanel {Margin=new Thickness(0,2,0,2)};
                var check=new CheckBox {IsChecked=t.Done,VerticalAlignment=VerticalAlignment.Center,ToolTip="标记完成",Margin=new Thickness(1,0,8,0)};
                check.Click += delegate {task.Done=check.IsChecked==true;task.Completed=task.Done ? DateTime.Now : DateTime.MinValue;studio.Mutated(Kind.Tasks);};
                row.Children.Add(check);
                var more=V.ActionIcon("\uE712","任务操作",muted,() => studio.TaskOptions(task)); DockPanel.SetDock(more,Dock.Right); row.Children.Add(more);
                var title=V.Text(t.Text,14,t.Done ? muted : ink); if(t.Done) title.TextDecorations=TextDecorations.Strikethrough;
                title.ToolTip=t.Text;
                var details=new StackPanel {VerticalAlignment=VerticalAlignment.Center};
                details.Children.Add(title);
                if(t.Due!=DateTime.MinValue) details.Children.Add(V.Text(t.Due.ToString("M/d")+" 截止",10,muted));
                row.Children.Add(details);list.Children.Add(row);
            }
            if(tasks.Count==0) list.Children.Add(V.Button(V.Text("＋  添加第一项待办",15,ink),studio.NewTask,"添加待办","#187C967C"));
            body.Children.Add(new ScrollViewer {Content=list,VerticalScrollBarVisibility=ScrollBarVisibility.Auto});
        }
        void Note()
        {
            Header(V.ActionIcon("\uE8AB","将便签转为待办",ink,() => {
                var value=V.Ask("从便签添加待办",Tile.Note.Trim()); if(!String.IsNullOrWhiteSpace(value)) studio.AddTask(value);
            }));
            var footer=V.Text("本地自动保存",11,muted);V.DockBottom(body,footer);
            var grid=new Grid();
            var field=V.Input(Tile.Note,true);field.Background=Brushes.Transparent;field.Foreground=V.Brush(ink);
            field.CaretBrush=V.Brush(ink);field.BorderThickness=new Thickness(0);field.Padding=new Thickness(0,3,2,0);
            field.VerticalAlignment=VerticalAlignment.Stretch;field.ToolTip="直接输入便签";
            var prompt=V.Text("记下此刻的想法…",15,muted);prompt.VerticalAlignment=VerticalAlignment.Top;prompt.Margin=new Thickness(2,4,0,0);prompt.IsHitTestVisible=false;
            prompt.Visibility=String.IsNullOrEmpty(Tile.Note) ? Visibility.Visible : Visibility.Collapsed;
            field.TextChanged += delegate { Tile.Note=field.Text; prompt.Visibility=field.Text.Length==0 ? Visibility.Visible : Visibility.Collapsed;studio.Changed(); };
            grid.Children.Add(field);grid.Children.Add(prompt);body.Children.Add(grid);
        }
        void Focus()
        {
            var focus=studio.State.Focus;
            Header(V.ActionIcon("\uE713","计时设置与任务关联",ink,studio.FocusSettings));
            var controls=new DockPanel();
            var reset=V.ActionIcon("\uE72C","重置本轮",ink,() => {
                focus.Reset();studio.Mutated(Kind.Focus);studio.Pulse();
            }); DockPanel.SetDock(reset,Dock.Right);controls.Children.Add(reset);
            var toggle=V.Button(V.Text(focus.Running ? "Ⅱ   暂停" : "▷   "+(focus.Rest ? "开始休息" : (focus.Remaining<focus.Minutes*60 ? "继续专注" : "开始专注")),13,V.Ink),() => {
                studio.Pulse();focus.Toggle(DateTime.UtcNow);studio.Mutated(Kind.Focus);studio.Pulse();
            },"开始、暂停或继续计时","#F1DDC7");
            controls.Children.Add(toggle);V.DockBottom(body,controls);
            var stack=new StackPanel {VerticalAlignment=VerticalAlignment.Center};
            remaining=V.Text("",48,ink);remaining.FontFamily=V.Display;
            var task=studio.State.Tasks.FirstOrDefault(t=>t.Id==focus.TaskId);
            focusLabel=V.Text(focus.Rest ? "休息时间" : task==null ? "专注时间" : task.Text,12,muted);
            stack.Children.Add(focusLabel);stack.Children.Add(remaining);body.Children.Add(stack);UpdateTime(DateTime.Now,true);
        }
        void Calendar()
        {
            var nav=new StackPanel {Orientation=Orientation.Horizontal};
            nav.Children.Add(V.ActionIcon("\uE76B","上个月",ink,() => {if(month.Year>1) month=month.AddMonths(-1);Draw();}));
            nav.Children.Add(V.ActionIcon("\uE76C","下个月",ink,() => {if(month.Year<9999) month=month.AddMonths(1);Draw();}));
            var monthTitle=month.ToString("yyyy · MM");
            if(Tile.Title!=Catalog.Name(Kind.Calendar)) monthTitle=Tile.Title+"  "+monthTitle;
            V.DockTop(body,V.Header(monthTitle,Catalog.Symbol(Tile.Kind),ink,nav));
            var grid=new UniformGrid {Columns=7,Rows=7};
            foreach(var day in "一二三四五六日") grid.Children.Add(Center(day.ToString(),11,muted));
            int offset=((int)month.DayOfWeek+6)%7;
            for(int i=0;i<42;i++)
            {
                int n=i-offset+1;
                if(n<1 || n>DateTime.DaysInMonth(month.Year,month.Month)) {grid.Children.Add(new Border()); continue;}
                var selected=month.AddDays(n-1); bool today=selected==DateTime.Today;
                bool has=studio.State.Events.Any(e=>e.Day.Date==selected) || studio.State.Tasks.Any(t=>t.Due.Date==selected);
                var label=Center(n.ToString(),12,today ? "#FFFFFF" : ink);
                if(has) {label.TextDecorations=TextDecorations.Underline;label.FontWeight=FontWeights.Bold;}
                var b=V.Button(label,() => studio.Day(selected),selected.ToString("M 月 d 日")+(has ? " · 有日程" : ""),today ? "#365E48" : "#00000000");
                b.MinHeight=0;grid.Children.Add(b);
            }
            body.Children.Add(grid);
        }
        static TextBlock Center(string text,double size,string color)
        {
            var label=V.Text(text,size,color);label.HorizontalAlignment=HorizontalAlignment.Center;return label;
        }
    }
}
