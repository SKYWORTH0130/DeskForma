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
        DeskTheme theme;
        DeskTheme draftTheme;
        double? draftOpacity;
        bool? draftClockHeader, draftClockArt;
        Border cardBackground;
        Orbit cardArt;
        static readonly CultureInfo Chinese = CultureInfo.GetCultureInfo("zh-CN");
        public TileWindow(Studio studio, Tile tile)
        {
            this.studio=studio; Tile=tile; Window=V.Surface("桌构 · " + tile.Title);
            Window.ContextMenuOpening += (s,e) => { e.Handled=true; Options(); };
            Window.ContextMenu=V.Menu();
            InstallLongPress();
            if(tile.Kind==Kind.Folder) InstallFolderDrop(Window,()=>Draw());
            Draw(); Place();
        }
        public void Place()
        {
            studio.Grid.Fit(Window, Tile.X,Tile.Y,Tile.Width,Tile.Height);
        }
        public void Draw()
        {
            theme=draftTheme ?? DeskTheme.For(studio.State.Current,Tile);
            ink=theme.Ink; muted=theme.Muted;
            surface=new Grid { Width=Tile.Width,Height=Tile.Height,Background=Brushes.Transparent };
            cardBackground=V.Box(null,theme.Card,19,0);
            surface.Children.Add(cardBackground);
            cardArt=Tile.Kind==Kind.Clock && !(draftClockArt ?? Tile.HideClockArt) ? new Orbit(theme.Accent) : null;
            if(cardArt!=null) surface.Children.Add(cardArt);
            UpdateCardOpacity();
            var rim=V.Box(null,"#00000000",19,0);
            rim.IsHitTestVisible=false;rim.BorderBrush=V.Brush(theme.Border);rim.BorderThickness=new Thickness(1);
            surface.Children.Add(rim);
            body=new DockPanel {Margin=new Thickness(16,13,16,13)};
            surface.Children.Add(body);
            switch(Tile.Kind)
            {
                case Kind.Clock: Clock(); break;
                case Kind.Focus: Focus(); break;
                case Kind.Tasks: Tasks(); break;
                case Kind.Note: Note(); break;
                case Kind.Folder: Folder(); break;
                case Kind.Calendar: Calendar(); break;
                case Kind.Alarm: AlarmCard(); break;
            }
            if(studio.Editing) Editor();
            var frame=new Viewbox { Stretch=Stretch.Fill, Child=surface };
            Window.Content=frame;
        }
        void UpdateCardOpacity()
        {
            double amount=Math.Max(0,Math.Min(1,(draftOpacity ?? theme.CardOpacity(Tile))/100.0));
            cardBackground.Opacity=amount;
            if(cardArt!=null) cardArt.Opacity=amount;
        }
        internal void PreviewAppearance(DeskTheme selected,double opacity,bool? hideHeader=null,bool? hideArt=null)
        {
            bool changeClock=draftClockHeader!=hideHeader || draftClockArt!=hideArt;
            draftTheme=selected;draftOpacity=opacity;
            draftClockHeader=hideHeader;draftClockArt=hideArt;
            if(theme!=selected || changeClock) Draw(); else UpdateCardOpacity();
        }
        internal void ClearAppearancePreview()
        {
            bool changeClock=(draftClockHeader ?? Tile.HideClockHeader)!=Tile.HideClockHeader || (draftClockArt ?? Tile.HideClockArt)!=Tile.HideClockArt;
            draftTheme=null;draftOpacity=null;draftClockHeader=null;draftClockArt=null;
            if(theme!=DeskTheme.For(studio.State.Current,Tile) || changeClock) Draw(); else UpdateCardOpacity();
        }
        void Header(UIElement action)
        { V.DockTop(body,V.Header(Tile.Title,Catalog.Symbol(Tile.Kind),ink,studio.Editing ? null : action,theme)); }
        void Options()
        {
            var m=V.Menu(theme);
            V.Item(m,"组件设置…",Settings);
            if(Tile.Kind==Kind.Clock) V.Item(m,"天气设置…",ClockWeatherSettings);
            if(Tile.Kind==Kind.Folder) V.Item(m,"展开文件夹…",ManageFolder);
            V.Item(m,Tile.Locked ? "解锁位置" : "锁定位置",() => { Tile.Locked=!Tile.Locked; studio.Changed(); Draw(); });
            V.Item(m,"复制组件",() => studio.AddTile(Tile.Copy()));
            m.Items.Add(new Separator());
            V.Item(m,"移除组件…",() => studio.Remove(Tile));
            V.Pop(m);
        }
        void Editor()
        {
            var overlay=new Border {CornerRadius=new CornerRadius(19)};
            overlay.BorderBrush=V.Brush(Tile.Locked ? theme.Muted : theme.Accent); overlay.BorderThickness=new Thickness(1.5);
            var layer=new Grid(); overlay.Child=layer; surface.Children.Add(overlay);
            if(Tile.Kind!=Kind.Folder)
            {
                var drag=new Thumb {Cursor=Tile.Locked ? Cursors.No : Cursors.SizeAll,Opacity=0,ToolTip="拖动组件"};
                layer.Children.Add(drag);
                if(!Tile.Locked) BindDrag(drag,false);
            }
            var menu=V.Button(V.Icon(Tile.Locked ? "\uE72E" : "\uE713",13,theme.Accent),Settings,"组件设置",theme.Tint,theme.Tint);
            menu.VerticalAlignment=VerticalAlignment.Top;menu.HorizontalAlignment=HorizontalAlignment.Right;
            menu.Width=32;menu.Margin=new Thickness(10);layer.Children.Add(menu);
            if(Tile.Locked) return;
            var grip=V.Handle("拖动组件",theme,32,12,Cursors.SizeAll);
            grip.HorizontalAlignment=HorizontalAlignment.Center;grip.VerticalAlignment=VerticalAlignment.Top;
            layer.Children.Add(grip);BindDrag(grip,false);
            var resize=V.Handle("拖动调整大小",theme,20,20,Cursors.SizeNWSE,true);
            resize.HorizontalAlignment=HorizontalAlignment.Right;resize.VerticalAlignment=VerticalAlignment.Bottom;
            resize.Margin=new Thickness(0,0,3,3);layer.Children.Add(resize);BindDrag(resize,true);
        }
        void Clock()
        {
            if(!(draftClockHeader ?? Tile.HideClockHeader)) Header(null);
            var readout=new StackPanel {VerticalAlignment=VerticalAlignment.Bottom,Margin=new Thickness(2,0,0,0)};
            time=V.Text("",60,ink);time.FontFamily=V.Display;
            readout.Children.Add(time);
            weatherLine=null;
            if(Tile.WeatherEnabled && Tile.ClockCity!=null)
            {
                weatherLine=V.Text("",13,ink);
                var weather=V.Button(weatherLine,ClockWeatherSettings,"设置时钟天气",hover:theme.Tint);
                weather.MinHeight=20;weather.Padding=new Thickness(0,1,4,1);
                weather.HorizontalAlignment=HorizontalAlignment.Left;
                weather.HorizontalContentAlignment=HorizontalAlignment.Left;
                weather.MaxWidth=Math.Max(80,Tile.Width-34);
                weather.Margin=new Thickness(0,5,0,0);
                readout.Children.Add(weather);
            }
            date=V.Text("",12,muted);date.Margin=new Thickness(0,3,0,0);
            readout.Children.Add(date);
            body.Children.Add(readout);UpdateTime(DateTime.Now,true);
        }
        public void UpdateTime(DateTime now,bool minute)
        {
            if(Tile.Kind==Kind.Alarm) UpdateAlarmCard(now.ToUniversalTime());
            if(Tile.Kind==Kind.Folder && minute && Window.IsVisible) RefreshFolderIcons();
            if(Tile.Kind==Kind.Clock && minute)
            {
                time.Text=now.ToString("HH:mm");date.Text=now.ToString("M 月 d 日    dddd",Chinese);
                if(Window.IsVisible || weatherLine!=null) UpdateClockWeather(now);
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
            var summary=new DockPanel {Margin=new Thickness(0,5,0,0)};
            var count=V.Text(done+" / "+tasks.Count+" 已完成",11,muted);count.Margin=new Thickness(0,0,10,0);
            summary.Children.Add(count);
            var track=new ProgressBar {Height=3,Maximum=Math.Max(1,tasks.Count),Value=done,Foreground=V.Brush(theme.Accent),
                Background=V.Brush(theme.Tint),BorderThickness=new Thickness(0)};
            summary.Children.Add(track); V.DockBottom(body,summary);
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
            if(tasks.Count==0) list.Children.Add(V.Button(V.Text("＋  添加第一项待办",14,ink),studio.NewTask,"添加待办",theme.Tint));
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
            var toggle=V.Button(V.Text(focus.Running ? "Ⅱ   暂停" : "▷   "+(focus.Rest ? "开始休息" : (focus.Remaining<focus.Minutes*60 ? "继续专注" : "开始专注")),13,theme.OnAccent),() => {
                studio.Pulse();focus.Toggle(DateTime.UtcNow);studio.Mutated(Kind.Focus);studio.Pulse();
            },"开始、暂停或继续计时",theme.Accent);
            controls.Children.Add(toggle);V.DockBottom(body,controls);
            var stack=new StackPanel {VerticalAlignment=VerticalAlignment.Center};
            remaining=V.Text("",43,ink);remaining.FontFamily=V.TimerDigits;
            var task=studio.State.Tasks.FirstOrDefault(t=>t.Id==focus.TaskId);
            focusLabel=V.Text(focus.Rest ? "休息时间" : task==null ? "专注时间" : task.Text,12,muted);
            stack.Children.Add(focusLabel);stack.Children.Add(remaining);body.Children.Add(stack);UpdateTime(DateTime.Now,true);
        }
        void Calendar()
        {
            var nav=new StackPanel {Orientation=Orientation.Horizontal};
            nav.Children.Add(V.ActionIcon("\uE76B","上个月",theme.Accent,() => {if(month>DateTime.MinValue.Date) month=month.AddMonths(-1);Draw();}));
            var todayMonth=new DateTime(DateTime.Today.Year,DateTime.Today.Month,1);
            if(month!=todayMonth) nav.Children.Add(V.ActionIcon("\uE787","回到今天",theme.Accent,()=>{month=todayMonth;Draw();}));
            nav.Children.Add(V.ActionIcon("\uE76C","下个月",theme.Accent,() => {if(month.Year<9999 || month.Month<12) month=month.AddMonths(1);Draw();}));
            var monthTitle=month.ToString("yyyy · MM");
            if(Tile.Title!=Catalog.Name(Kind.Calendar)) monthTitle=Tile.Title+"  "+monthTitle;
            var header=V.Header(monthTitle,Catalog.Symbol(Tile.Kind),ink,studio.Editing ? null : nav,theme);
            header.Margin=new Thickness(0,0,0,3);V.DockTop(body,header);
            int offset=((int)month.DayOfWeek+6)%7;
            int days=DateTime.DaysInMonth(month.Year,month.Month);
            int weeks=(offset+days+6)/7;
            var calendar=new DockPanel();
            var weekdays=new UniformGrid {Columns=7,Rows=1,Height=14};
            foreach(var day in "一二三四五六日") weekdays.Children.Add(Center(day.ToString(),10,muted));
            V.DockTop(calendar,weekdays);
            var grid=new UniformGrid {Columns=7,Rows=weeks};
            var events=studio.State.Events.Where(e=>e.Day.Date>=month && e.Day.Date<=month.AddDays(days-1)).Select(e=>e.Day.Date)
                .Concat(studio.State.Tasks.Where(t=>t.Due.Date>=month && t.Due.Date<=month.AddDays(days-1)).Select(t=>t.Due.Date));
            var marked=new System.Collections.Generic.HashSet<DateTime>(events);
            for(int i=0;i<weeks*7;i++)
            {
                int n=i-offset+1;
                if(n<1 || n>days) {grid.Children.Add(new Border()); continue;}
                var selected=month.AddDays(n-1); bool today=selected==DateTime.Today;
                bool has=marked.Contains(selected);
                var lunar=LunarDate.For(selected);
                var label=Center(n.ToString(),12,today ? theme.OnAccent : ink);
                if(has) {label.TextDecorations=TextDecorations.Underline;label.FontWeight=FontWeights.Bold;}
                var stack=new StackPanel();stack.Children.Add(label);
                if(Tile.ShowCalendarLunar && lunar.ShortLabel.Length>0) stack.Children.Add(Center(lunar.ShortLabel,9,today ? theme.OnAccent :
                    lunar.Festival.Length>0 ? theme.Accent : muted));
                var b=V.Button(new Viewbox {Child=stack,StretchDirection=StretchDirection.DownOnly},() => {
                    var viewed=studio.Day(selected);
                    month=new DateTime(viewed.Year,viewed.Month,1);Draw();
                },selected.ToString("M 月 d 日")+"  "+(Tile.ShowCalendarLunar ? lunar.Description+
                    (lunar.Festival.Length>0 ? " · "+lunar.Festival : "") : "")+(has ? " · 有日程或待办" : ""),
                    today ? theme.Accent : "#00000000",theme.Tint);
                b.MinHeight=0;b.Padding=new Thickness(1,0,1,0);grid.Children.Add(b);
            }
            calendar.Children.Add(grid);body.Children.Add(calendar);
        }
        static TextBlock Center(string text,double size,string color)
        {
            var label=V.Text(text,size,color);label.HorizontalAlignment=HorizontalAlignment.Center;return label;
        }
    }
}
