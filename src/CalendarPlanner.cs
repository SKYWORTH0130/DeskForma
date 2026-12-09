using System;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;

namespace DeskForma
{
    sealed partial class Studio
    {
        static readonly string[] EventNames={"日程","生日","纪念日","倒数日"};
        static readonly string[] EventColors={PlannerLook.Blue,PlannerLook.Coral,PlannerLook.Gold,PlannerLook.Green};
        static readonly CultureInfo ChineseCalendar=CultureInfo.GetCultureInfo("zh-CN");
        Window calendarPage;
        Action<DateTime> selectCalendarDay;

        public DateTime Day(DateTime day)
        {
            day=day.Date;
            if(calendarPage!=null) {selectCalendarDay(day);calendarPage.Activate();return day;}
            var month=new DateTime(day.Year,day.Month,1);
            Grid canvas;
            var window=V.PlannerWindow("日历",970,686,out canvas);
            var left=new DockPanel();
            var right=new DockPanel();
            var heading=new DockPanel {Margin=new Thickness(0,0,0,10)};
            var controls=new StackPanel {Orientation=Orientation.Horizontal};
            DockPanel.SetDock(controls,Dock.Right);heading.Children.Add(controls);
            var monthTitle=PlannerLook.Heading("",25);heading.Children.Add(monthTitle);V.DockTop(left,heading);
            var matrix=new UniformGrid {Columns=7,Rows=6};
            var weekdays=new UniformGrid {Columns=7,Rows=1,Height=22};
            foreach(var label in "一二三四五六日")
            {
                var weekday=V.Text(label.ToString(),13,V.Soft);weekday.HorizontalAlignment=HorizontalAlignment.Center;
                weekdays.Children.Add(weekday);
            }
            V.DockTop(left,weekdays);
            var foot=new DockPanel {Margin=new Thickness(0,10,0,0)};
            var jump=PlannerLook.Date("跳到日期",day,false);jump.Width=179;
            DockPanel.SetDock(jump,Dock.Right);foot.Children.Add(jump);
            foot.Children.Add(V.Text("跳到日期",14,V.Soft));V.DockBottom(left,foot);
            left.Children.Add(matrix);
            var tabs=new WrapPanel {Margin=new Thickness(0,0,0,9)};
            V.DockTop(right,tabs);
            var dayRows=new StackPanel();right.Children.Add(PlannerLook.Scroll(dayRows));
            PlannerLook.Split(canvas,PlannerLook.Surface(left),PlannerLook.Surface(right,"#F2F0FA"),1.25,1);

            int view=0;bool syncing=false;
            Action redraw=null;
            Action<DateTime> select=date=>{
                day=date.Date;month=new DateTime(day.Year,day.Month,1);view=0;redraw();
            };
            Action<int> shift=direction=>{
                if(direction<0 && month.Year==1 && month.Month==1 ||
                    direction>0 && month.Year==9999 && month.Month==12) return;
                month=month.AddMonths(direction);
                select(new DateTime(month.Year,month.Month,Math.Min(day.Day,DateTime.DaysInMonth(month.Year,month.Month))));
            };
            controls.Children.Add(V.ActionIcon("\uE76B","上个月",V.Accent,()=>shift(-1)));
            TimeFields.Preset(controls,"今天",()=>select(DateTime.Today));
            controls.Children.Add(V.ActionIcon("\uE76C","下个月",V.Accent,()=>shift(1)));
            jump.SelectedDateChanged+=delegate {if(!syncing && jump.SelectedDate.HasValue) select(jump.SelectedDate.Value);};
            window.PreviewKeyDown+=(s,e)=>{
                if((Keyboard.Modifiers&ModifierKeys.Control)==0) return;
                if(e.Key==Key.Left) {shift(-1);e.Handled=true;}
                else if(e.Key==Key.Right) {shift(1);e.Handled=true;}
            };
            redraw=()=>{
                syncing=true;jump.SelectedDate=day;syncing=false;
                monthTitle.Text=month.ToString("yyyy 年 M 月");
                PaintMonth(matrix,month,day,select);
                tabs.Children.Clear();
                var choices=new[]{"当天","近 30 天","纪念日"};
                for(int i=0;i<choices.Length;i++)
                {
                    int tab=i;bool active=view==tab;
                    var button=V.Button(V.Text(choices[i],14,active ? "#FFFFFF" : V.Ink),()=>{view=tab;redraw();},
                        choices[i],active ? V.Accent : "#FFFFFF");
                    button.Margin=new Thickness(0,0,5,3);button.MinHeight=31;tabs.Children.Add(button);
                }
                var add=V.ActionIcon("\uE710","添加日程",V.Accent,()=>{
                    var item=new Agenda {Day=day,Category=view==2 ? AgendaKind.Anniversary : AgendaKind.Event};
                    if(!EditEvent(item)) return;
                    State.Events.Add(item);SaveCalendar();
                    if(view==0) select(item.Day);else redraw();
                });
                add.Width=30;tabs.Children.Add(add);
                dayRows.Children.Clear();
                if(view==0) PaintDay(dayRows,day,select,redraw);
                else if(view==1) PaintUpcoming(dayRows,select,redraw);
                else PaintMilestones(dayRows,select,redraw);
            };
            calendarPage=window;
            selectCalendarDay=date=>{day=date;month=new DateTime(date.Year,date.Month,1);redraw();};
            window.Closed+=delegate {calendarPage=null;selectCalendarDay=null;};
            redraw();V.ShowPage(window);
            Refresh(Kind.Calendar);return day;
        }

        void PaintMonth(UniformGrid matrix,DateTime month,DateTime day,Action<DateTime> select)
        {
            matrix.Children.Clear();
            int offset=((int)month.DayOfWeek+6)%7;
            var terms=CalendarHighlights.SolarTerms(month.Year).ToDictionary(t=>t.Date,t=>t.Name);
            var taskDates=new System.Collections.Generic.HashSet<DateTime>(State.Tasks.Where(t=>!t.Done && t.Due!=DateTime.MinValue).Select(t=>t.Due.Date));
            for(int i=0;i<42;i++)
            {
                long ticks=month.Ticks+(i-offset)*TimeSpan.TicksPerDay;
                if(ticks<0 || ticks>DateTime.MaxValue.Ticks) {matrix.Children.Add(new Border());continue;}
                var date=new DateTime(ticks);
                bool selected=date==day, today=date==DateTime.Today, outside=date.Month!=month.Month;
                var lunar=LunarDate.For(date);
                string term;terms.TryGetValue(date,out term);
                var festivals=CalendarHighlights.Festivals(date,lunar).ToArray();
                string secondary=festivals.FirstOrDefault() ?? term ?? lunar.ShortLabel;
                bool special=festivals.Length>0 || !String.IsNullOrEmpty(term);
                bool hasEvent=State.Events.Any(item=>item.OccursOn(date)),hasTask=taskDates.Contains(date);
                var content=new StackPanel {VerticalAlignment=VerticalAlignment.Center};
                var number=V.Text(date.Day.ToString(),20,selected ? "#FFFFFF" : today ? V.Accent : outside ? "#686B82" : V.Ink);
                number.HorizontalAlignment=HorizontalAlignment.Center;
                number.FontWeight=selected || today ? FontWeights.Bold : FontWeights.Medium;
                content.Children.Add(number);
                var label=V.Text(secondary,12,selected ? "#FFFFFF" : special ? PlannerLook.Coral : V.Soft);
                label.HorizontalAlignment=HorizontalAlignment.Center;label.MaxWidth=52;content.Children.Add(label);
                var marks=new StackPanel {Orientation=Orientation.Horizontal,Height=7,HorizontalAlignment=HorizontalAlignment.Center};
                if(hasEvent) marks.Children.Add(DayDot(selected ? "#FFFFFF" : PlannerLook.Coral));
                if(hasTask) marks.Children.Add(DayDot(selected ? "#D8C9FF" : V.Accent));
                content.Children.Add(marks);
                var hint=date.ToString("yyyy 年 M 月 d 日")+" "+(festivals.Length>0 ? String.Join(" · ",festivals) : secondary)
                    +(hasEvent ? " · 有日程" : "")+(hasTask ? " · 有到期待办" : "");
                var button=V.Button(new Viewbox {Child=content,StretchDirection=System.Windows.Controls.StretchDirection.DownOnly},
                    ()=>select(date),hint,selected ? V.Accent : today ? "#ECE6FA" : outside ? "#F5F5FA" : "#FFFFFF",V.Quiet);
                button.MinHeight=0;button.Margin=new Thickness(1);button.Padding=new Thickness(0,1,0,1);
                matrix.Children.Add(button);
            }
        }

        static Border DayDot(string color)
        {
            return new Border {Width=4,Height=4,CornerRadius=new CornerRadius(2),Margin=new Thickness(2,2,2,0),Background=V.Brush(color)};
        }

        void PaintDay(StackPanel panel,DateTime day,Action<DateTime> select,Action redraw)
        {
            var summary=new DockPanel();
            var navigation=new StackPanel {Orientation=Orientation.Horizontal};
            navigation.Children.Add(V.ActionIcon("\uE76B","前一天",V.Accent,
                ()=>{if(day>DateTime.MinValue.Date) select(day.AddDays(-1));}));
            navigation.Children.Add(V.ActionIcon("\uE76C","后一天",V.Accent,
                ()=>{if(day<DateTime.MaxValue.Date) select(day.AddDays(1));}));
            DockPanel.SetDock(navigation,Dock.Right);summary.Children.Add(navigation);
            summary.Children.Add(PlannerLook.Heading(day.ToString("M 月 d 日  dddd",ChineseCalendar),21));
            panel.Children.Add(summary);
            var lunar=LunarDate.For(day);
            var term=CalendarHighlights.SolarTerms(day.Year).FirstOrDefault(t=>t.Date==day);
            if(lunar.Description.Length>0) panel.Children.Add(V.Text(lunar.Description,14,V.Soft));
            var labels=CalendarHighlights.Festivals(day,lunar);
            if(term!=null) labels=labels.Concat(new[]{term.Name});
            string special=String.Join(" · ",labels.Distinct());
            if(special.Length>0) panel.Children.Add(V.Text(special,14,PlannerLook.Coral));

            var entries=State.Events.Where(item=>item.OccursOn(day)).OrderBy(item=>item.Minute).ToArray();
            var tasks=State.Tasks.Where(t=>t.Due==day).OrderBy(t=>t.Done).ToArray();
            Section(panel,"当天安排");
            if(entries.Length+tasks.Length==0) panel.Children.Add(V.Text("当天没有安排",13,V.Soft));
            foreach(var item in entries) panel.Children.Add(CalendarEntry(item,day,false,redraw));
            foreach(var task in tasks)
            {
                var row=new DockPanel();
                var check=PlannerLook.Check("",task.Done);
                check.ToolTip="完成到期待办";
                System.Windows.Automation.AutomationProperties.SetName(check,"完成待办 "+task.Text);
                check.Click+=delegate {CompleteTask(task,check.IsChecked==true);redraw();};
                row.Children.Add(check);
                var title=V.Button(V.Text("待办 · "+task.Text,13,V.Ink),()=>{OpenTasks(task);redraw();},task.Text);
                title.HorizontalContentAlignment=HorizontalAlignment.Left;row.Children.Add(title);
                panel.Children.Add(CalendarTile(row));
            }
            Section(panel,"节日倒计时");
            var today=DateTime.Today;
            foreach(var highlight in CalendarHighlights.UpcomingFestivals(today))
                panel.Children.Add(HighlightRow(highlight.Name,highlight.Date,highlight.Distance(today),select));
            var next=CalendarHighlights.NextTerm(today);
            if(next!=null) panel.Children.Add(HighlightRow("下一节气 · "+next.Name,next.Date,next.Distance(today),select));
            panel.Children.Add(V.LineButton("查看所选年份的二十四节气",()=>ShowSolarTerms(day.Year)));
        }

        void PaintUpcoming(StackPanel panel,Action<DateTime> select,Action redraw)
        {
            var now=DateTime.Today;
            for(int i=0;i<30;i++)
            {
                var date=now.AddDays(i);
                var entries=State.Events.Where(item=>item.OccursOn(date)).OrderBy(item=>item.Minute).ToArray();
                var tasks=State.Tasks.Where(t=>!t.Done && t.Due==date).ToArray();
                if(entries.Length+tasks.Length==0) continue;
                var dayButton=V.Button(PlannerLook.Heading(date.ToString("M 月 d 日  dddd",ChineseCalendar)),
                    ()=>select(date),"查看"+date.ToString("M 月 d 日"));
                dayButton.HorizontalContentAlignment=HorizontalAlignment.Left;panel.Children.Add(dayButton);
                foreach(var item in entries) panel.Children.Add(CalendarEntry(item,date,false,redraw));
                foreach(var task in tasks)
                {
                    var link=V.Button(V.Text("待办 · "+task.Text,13,V.Ink),()=>{OpenTasks(task);redraw();},task.Text);
                    link.HorizontalContentAlignment=HorizontalAlignment.Left;panel.Children.Add(CalendarTile(link));
                }
            }
            if(panel.Children.Count==0) panel.Children.Add(V.Text("未来 30 天没有日程或到期待办",13,V.Soft));
        }

        void PaintMilestones(StackPanel panel,Action<DateTime> select,Action redraw)
        {
            var today=DateTime.Today;
            var items=State.Events.Where(item=>item.Category!=AgendaKind.Event)
                .Select(item=>new {Item=item,Next=item.Upcoming(today)}).OrderBy(item=>item.Next ?? DateTime.MaxValue).ToArray();
            foreach(var entry in items)
                panel.Children.Add(CalendarEntry(entry.Item,entry.Next ?? entry.Item.Day,true,redraw));
            if(items.Length==0) panel.Children.Add(V.Text("添加生日、纪念日或倒数日",13,V.Soft));
            Section(panel,"即将到来的节日");
            foreach(var highlight in CalendarHighlights.UpcomingFestivals(today))
                panel.Children.Add(HighlightRow(highlight.Name,highlight.Date,highlight.Distance(today),select));
        }

        Border CalendarEntry(Agenda item,DateTime occurrence,bool distance,Action redraw)
        {
            var stack=new StackPanel {Margin=new Thickness(2,3,2,3)};
            var style=EventColors[(int)item.Category];
            var name=PlannerLook.Heading(item.Text,15);stack.Children.Add(name);
            var start=item.Minute<0 ? "全天" : String.Format("{0:00}:{1:00}",item.Minute/60,item.Minute%60);
            var info=EventNames[(int)item.Category]+" · "+start;
            if(distance)
            {
                int days=(occurrence-DateTime.Today).Days;
                info=EventNames[(int)item.Category]+" · "+occurrence.ToString("M月d日")+" · "+
                    (days==0 ? "今天" : days>0 ? "还有 "+days+" 天" : "已过 "+(-days)+" 天");
            }
            stack.Children.Add(V.Text(info,13,style));
            if(item.Details.Length>0) stack.Children.Add(V.Text(item.Details.Replace('\n',' '),12,V.Soft));
            var row=new DockPanel();
            var delete=V.ActionIcon("\uE74D","删除日程",V.Soft,()=>{
                if(!V.Confirm("删除"+EventNames[(int)item.Category],item.Text,"删除")) return;
                State.Events.Remove(item);SaveCalendar();redraw();
            });
            DockPanel.SetDock(delete,Dock.Right);row.Children.Add(delete);
            var button=V.Button(stack,()=>{if(EditEvent(item)) {SaveCalendar();redraw();}},"编辑日程");
            button.HorizontalContentAlignment=HorizontalAlignment.Stretch;row.Children.Add(button);
            return CalendarTile(row);
        }

        static Border CalendarTile(UIElement child)
        {
            var card=V.Box(child,"#FFFFFF",9,3);card.Margin=new Thickness(0,4,0,0);return card;
        }

        static Button HighlightRow(string name,DateTime date,string distance,Action<DateTime> select)
        {
            var row=new DockPanel();
            var tag=V.Text(distance,12,PlannerLook.Coral);DockPanel.SetDock(tag,Dock.Right);row.Children.Add(tag);
            var label=V.Text(name+"   "+date.ToString("M/d"),14,V.Ink);row.Children.Add(label);
            var button=V.Button(row,()=>select(date),"查看"+name,"#FFFFFF");
            button.HorizontalContentAlignment=HorizontalAlignment.Stretch;button.Margin=new Thickness(0,4,0,0);
            return button;
        }

        static void Section(Panel panel,string title)
        {
            var label=PlannerLook.Heading(title);label.Margin=new Thickness(0,13,0,4);panel.Children.Add(label);
        }

        void SaveCalendar() {Mutated(Kind.Calendar);Pulse();SaveNow();}

        bool EditEvent(Agenda item)
        {
            StackPanel panel;
            var dialog=V.Dialog("日程详情",462,646,out panel);
            var name=V.Input(item.Text);V.Field(panel,"名称",name);
            var category=V.Select("类型");
            foreach(var label in EventNames) category.Items.Add(label);
            category.SelectedIndex=(int)item.Category;V.Field(panel,"类型",category);
            var date=PlannerLook.Date("日程日期",item.Day,false);V.Field(panel,"日期",date);
            var yearly=PlannerLook.Check("每年重复（公历）",item.EveryYear);panel.Children.Add(yearly);
            category.SelectionChanged+=delegate {
                if(item.Text.Length==0) yearly.IsChecked=category.SelectedIndex==1 || category.SelectedIndex==2;
            };
            if(item.Text.Length==0 && (item.Category==AgendaKind.Birthday || item.Category==AgendaKind.Anniversary))
                yearly.IsChecked=true;
            var allDay=PlannerLook.Check("全天",item.Minute<0);panel.Children.Add(allDay);
            var time=new TimeFields((item.Minute<0 ? 9*60 : item.Minute)*60,false);
            time.Visibility=allDay.IsChecked==true ? Visibility.Collapsed : Visibility.Visible;
            allDay.Click+=delegate {time.Visibility=allDay.IsChecked==true ? Visibility.Collapsed : Visibility.Visible;};
            panel.Children.Add(time);
            var reminder=V.Select("系统通知");
            var leads=new[]{-1,0,5,15,30,60};
            foreach(var lead in leads)
                reminder.Items.Add(lead<0 ? "关闭提醒" : lead==0 ? "当天 / 开始时提醒" : "提前 "+lead+" 分钟");
            reminder.SelectedIndex=Math.Max(0,Array.IndexOf(leads,item.Lead));
            V.Field(panel,"通知（全天事项从 09:00 计算）",reminder);
            var notes=V.Input(item.Details,true);notes.Height=66;V.Field(panel,"备注",notes);
            var actions=V.Actions();panel.Children.Add(actions);
            actions.Children.Add(V.FormButton("取消",dialog.Close,false));
            actions.Children.Add(V.FormButton("保存日程",()=>{
                if(String.IsNullOrWhiteSpace(name.Text)) {name.Focus();return;}
                if(!date.SelectedDate.HasValue) {date.Focus();return;}
                var changedDay=date.SelectedDate.Value.Date;
                int minute=allDay.IsChecked==true ? -1 : time.TotalSeconds/60;
                int lead=leads[reminder.SelectedIndex];
                bool repeats=yearly.IsChecked==true;
                if(changedDay!=item.Day || minute!=item.Minute || lead!=item.Lead || repeats!=item.EveryYear)
                {item.Notified=false;item.LastNotifiedDay=DateTime.MinValue;}
                item.Day=changedDay;item.Minute=minute;item.Lead=lead;item.EveryYear=repeats;
                item.Text=name.Text.Trim();item.Category=(AgendaKind)category.SelectedIndex;item.Details=notes.Text;
                dialog.DialogResult=true;
            },true));
            dialog.ContentRendered+=delegate {name.Focus();};
            return dialog.ShowDialog()==true;
        }

        void ShowSolarTerms(int year)
        {
            StackPanel panel;var dialog=V.Dialog(year+" 年节气",390,520,out panel);
            var terms=CalendarHighlights.SolarTerms(year).ToArray();
            if(terms.Length==0) panel.Children.Add(V.Text("内置节气数据覆盖 2026–2028 年。",14,V.Soft));
            foreach(var term in terms)
            {
                var label=V.Text(term.Date.ToString("M 月 d 日")+"     "+term.Name,14,V.Ink);
                label.Margin=new Thickness(8,6,8,6);panel.Children.Add(label);
            }
            dialog.ShowDialog();
        }
    }
}
