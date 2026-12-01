using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace DeskForma
{
    sealed partial class Studio
    {
        public void TaskOptions(Todo task)
        {
            var menu=V.Menu();
            V.Item(menu,"编辑任务…",() => {
                var text=V.Ask("编辑任务",task.Text);
                if(!String.IsNullOrWhiteSpace(text)) {task.Text=text;Mutated(Kind.Tasks);Refresh(Kind.Focus);}
            });
            V.Item(menu,"设置截止日期…",() => {
                StackPanel panel;
                var win=V.Dialog("任务截止日期",340,260,out panel);
                var date=new DatePicker {SelectedDate=task.Due==DateTime.MinValue ? DateTime.Today : task.Due};
                panel.Children.Add(date);
                panel.Children.Add(V.LineButton("保存到日历",() => {
                    if(!date.SelectedDate.HasValue) return;
                    task.Due=date.SelectedDate.Value.Date;win.DialogResult=true;
                }));
                panel.Children.Add(V.LineButton("清除截止日期",() => {task.Due=DateTime.MinValue;win.DialogResult=true;}));
                if(win.ShowDialog()==true) {Mutated(Kind.Tasks);Refresh(Kind.Calendar);}
            });
            V.Item(menu,"关联到专注计时",() => {
                if(State.Focus.Running || State.Focus.Remaining!=(State.Focus.Rest ? State.Focus.RestMinutes : State.Focus.Minutes)*60)
                {MessageBox.Show("请先结束或重置本轮计时，再更换关联任务。","关联任务");return;}
                State.Focus.TaskId=task.Id;Mutated(Kind.Focus);
            });
            V.Item(menu,"删除任务…",() => {
                if(!V.Confirm("删除任务",task.Text,"删除")) return;
                if(State.Focus.TaskId==task.Id) State.Focus.TaskId="";
                State.Tasks.Remove(task);Mutated(Kind.Tasks);Refresh(Kind.Focus);Refresh(Kind.Calendar);
            });
            V.Pop(menu);
        }
        public DateTime Day(DateTime day)
        {
            StackPanel body;
            var win=V.Dialog("日期详情",470,620,out body);
            var summary=new StackPanel();
            var solar=V.Text("",22,V.Ink);solar.FontWeight=FontWeights.SemiBold;summary.Children.Add(solar);
            var lunar=V.Text("",13,V.Soft);lunar.Margin=new Thickness(0,4,0,0);summary.Children.Add(lunar);
            var festival=V.Text("",13,V.Accent);festival.Margin=new Thickness(0,3,0,0);summary.Children.Add(festival);
            var termToday=V.Text("",13,V.Accent);termToday.Margin=new Thickness(0,3,0,0);summary.Children.Add(termToday);
            var nav=new StackPanel {Orientation=Orientation.Horizontal,Margin=new Thickness(0,10,0,8)};
            var rows=new StackPanel();body.Children.Add(rows);
            Action refresh=null;
            TimeFields.Preset(nav,"前一天",()=>{if(day.Date>DateTime.MinValue.Date) day=day.AddDays(-1);refresh();});
            TimeFields.Preset(nav,"今天",()=>{day=DateTime.Today;refresh();});
            TimeFields.Preset(nav,"后一天",()=>{if(day.Date<DateTime.MaxValue.Date) day=day.AddDays(1);refresh();});
            body.Children.Insert(0,nav);
            body.Children.Insert(0,V.Box(summary,V.Quiet,12,13));
            var upcoming=new StackPanel {Margin=new Thickness(0,10,0,3)};
            refresh=delegate {
                var details=LunarDate.For(day);
                solar.Text=day.ToString("yyyy 年 M 月 d 日  dddd",System.Globalization.CultureInfo.GetCultureInfo("zh-CN"));
                lunar.Text=details.Description;
                lunar.Visibility=lunar.Text.Length>0 ? Visibility.Visible : Visibility.Collapsed;
                festival.Text=details.Festival;
                festival.Visibility=festival.Text.Length>0 ? Visibility.Visible : Visibility.Collapsed;
                var term=CalendarHighlights.SolarTerms(day.Year).FirstOrDefault(t=>t.Date==day.Date);
                termToday.Text=term==null ? "" : "节气 · "+term.Name;
                termToday.Visibility=term==null ? Visibility.Collapsed : Visibility.Visible;
                rows.Children.Clear();
                var entries=State.Events.Where(e=>e.Day.Date==day.Date).OrderBy(e=>e.Minute).ToArray();
                var due=State.Tasks.Where(t=>t.Due==day.Date).OrderBy(t=>t.Done).ToList();
                if(entries.Length==0 && due.Count==0) rows.Children.Add(V.Text("当天没有日程",14,V.Soft));
                foreach(var task in due)
                {
                    var check=new CheckBox {Content="到期 · "+task.Text,IsChecked=task.Done,Margin=new Thickness(0,6,0,6)};
                    var item=task;
                    check.Click+=delegate {item.Done=check.IsChecked==true;item.Completed=item.Done ? DateTime.Now : DateTime.MinValue;Mutated(Kind.Tasks);};
                    rows.Children.Add(check);
                }
                foreach(var ev in entries)
                {
                    var item=ev;
                    var row=new DockPanel {Margin=new Thickness(0,4,0,4)};
                    var del=V.ActionIcon("\uE711","删除日程",V.Ink,() => {
                        if(V.Confirm("删除日程",item.Text,"删除"))
                        {State.Events.Remove(item);Changed();refresh();}
                    });DockPanel.SetDock(del,Dock.Right);row.Children.Add(del);
                    string when=ev.Minute<0 ? "全天" : String.Format("{0:00}:{1:00}",ev.Minute/60,ev.Minute%60);
                    row.Children.Add(V.Button(V.Text(when+"   "+ev.Text,14,V.Ink),() => {
                        if(EditEvent(item)) {Changed();Pulse();refresh();}
                    },"编辑日程",V.Quiet));rows.Children.Add(row);
                }
            };
            body.Children.Add(V.LineButton("＋ 添加日程",() => {
                var item=new Agenda {Day=day.Date};
                if(EditEvent(item)) {State.Events.Add(item);Changed();Pulse();refresh();}
            }));
            var upcomingTitle=V.Text("节日倒计时",15,V.Ink);upcomingTitle.FontWeight=FontWeights.SemiBold;
            upcoming.Children.Add(upcomingTitle);
            var today=DateTime.Today;
            foreach(var highlight in CalendarHighlights.UpcomingFestivals(today))
            {
                var item=highlight;
                var row=V.Button(V.Text(item.Name+"   "+item.Date.ToString("M/d")+"   "+item.Distance(today),13,V.Ink),
                    ()=>{day=item.Date;refresh();},"查看"+item.Name,V.Quiet);
                row.HorizontalContentAlignment=HorizontalAlignment.Left;row.Margin=new Thickness(0,4,0,0);
                upcoming.Children.Add(row);
            }
            var next=CalendarHighlights.NextTerm(today);
            if(next!=null)
            {
                var nextRow=V.Button(V.Text("下一节气   "+next.Name+"   "+next.Date.ToString("M/d")+"   "+next.Distance(today),13,V.Accent),
                    ()=>{day=next.Date;refresh();},"查看下一节气");
                nextRow.HorizontalContentAlignment=HorizontalAlignment.Left;nextRow.Margin=new Thickness(0,5,0,0);
                upcoming.Children.Add(nextRow);
            }
            var termsLink=V.LineButton("查看所选年份的二十四节气",()=>ShowSolarTerms(day.Year));
            upcoming.Children.Add(termsLink);body.Children.Add(upcoming);
            refresh();win.ShowDialog();Refresh(Kind.Calendar);
            return day;
        }
        void ShowSolarTerms(int year)
        {
            StackPanel panel;
            var win=V.Dialog(year+" 年节气",390,520,out panel);
            var terms=CalendarHighlights.SolarTerms(year).ToArray();
            if(terms.Length==0) panel.Children.Add(V.Text("内置节气数据覆盖 2026–2028 年。",14,V.Soft));
            foreach(var term in terms)
            {
                var label=V.Text(term.Date.ToString("M 月 d 日")+"     "+term.Name,14,V.Ink);
                label.Margin=new Thickness(8,6,8,6);panel.Children.Add(label);
            }
            win.ShowDialog();
        }
        bool EditEvent(Agenda item)
        {
            StackPanel panel;var win=V.Dialog("日程详情",380,410,out panel);
            var name=V.Input(item.Text);
            var time=V.Input(item.Minute<0 ? "" : String.Format("{0:00}:{1:00}",item.Minute/60,item.Minute%60));
            V.Field(panel,"日程名称",name);
            V.Field(panel,"开始时间（HH:mm，留空为全天）",time);
            var reminder=V.Select("系统通知");
            foreach(var lead in new[]{-1,0,5,15,30})
            {
                var option=new ComboBoxItem {Tag=lead,Content=lead<0 ? "关闭提醒" : lead==0 ? "开始时提醒" : "提前 "+lead+" 分钟"};
                reminder.Items.Add(option);if(lead==item.Lead) reminder.SelectedItem=option;
            }
            V.Field(panel,"系统通知",reminder);
            var actions=V.Actions();panel.Children.Add(actions);
            actions.Children.Add(V.FormButton("取消",win.Close,false));
            actions.Children.Add(V.FormButton("保存日程",() => {
                if(String.IsNullOrWhiteSpace(name.Text)) {name.Focus();return;}
                TimeSpan start;
                string value=time.Text.Trim();int minute=-1;
                if(value.Length!=0)
                {
                    if(!TimeSpan.TryParseExact(value,new[]{@"h\:mm",@"hh\:mm"},System.Globalization.CultureInfo.InvariantCulture,out start)
                       || start.TotalHours>=24)
                    {MessageBox.Show("请输入 00:00 到 23:59 之间的时间。","日程详情");return;}
                    minute=(int)start.TotalMinutes;
                }
                int lead=(int)((ComboBoxItem)reminder.SelectedItem).Tag;
                if(minute<0 && lead>=0) {MessageBox.Show("请先填写提醒对应的开始时间。","日程详情");return;}
                if(minute!=item.Minute || lead!=item.Lead) item.Notified=false;
                item.Text=name.Text.Trim();item.Minute=minute;item.Lead=lead;win.DialogResult=true;
            },true));
            return win.ShowDialog()==true;
        }
        public void FocusSettings()
        {
            StackPanel body;var win=V.Dialog("专注设置",390,420,out body);
            var focus=State.Focus;
            var mins=new NumberStep("专注分钟",1,180,focus.Minutes);
            var rest=new NumberStep("休息分钟",1,60,focus.RestMinutes) {Margin=new Thickness(14,0,0,0)};
            var presets=new WrapPanel {Margin=new Thickness(0,3,0,10)};
            TimeFields.Preset(presets,"25 / 5 分钟",()=>{mins.Value=25;rest.Value=5;});
            TimeFields.Preset(presets,"50 / 10 分钟",()=>{mins.Value=50;rest.Value=10;});
            body.Children.Add(presets);
            var lengths=new StackPanel {Orientation=Orientation.Horizontal};
            lengths.Children.Add(mins);lengths.Children.Add(rest);
            V.Field(body,"专注与休息时长",lengths);
            var tasks=V.Select("关联任务");
            tasks.Items.Add(new ComboBoxItem {Content="自由专注",Tag=""});
            foreach(var t in State.Tasks.Where(t=>!t.Done || t.Id==focus.TaskId)) tasks.Items.Add(new ComboBoxItem {Content=t.Text,Tag=t.Id});
            tasks.SelectedIndex=0;
            foreach(ComboBoxItem item in tasks.Items) if((string)item.Tag==focus.TaskId) tasks.SelectedItem=item;
            V.Field(body,"关联任务",tasks);
            var actions=V.Actions();body.Children.Add(actions);
            actions.Children.Add(V.FormButton("专注记录",FocusHistory,false));
            actions.Children.Add(V.FormButton("保存设置",() => {
                int m=mins.Value,r=rest.Value;
                string task=(string)((ComboBoxItem)tasks.SelectedItem).Tag;
                if(m!=focus.Minutes || r!=focus.RestMinutes || task!=focus.TaskId)
                {
                    if((focus.Running || focus.Remaining!=(focus.Rest ? focus.RestMinutes : focus.Minutes)*60)
                       && !V.Confirm("重置本轮计时","保存新设置会重置本轮计时。","重置并保存")) return;
                    focus.Minutes=m;focus.RestMinutes=r;focus.TaskId=task;focus.Reset();Mutated(Kind.Focus);Pulse();
                }
                win.Close();
            },true));
            win.ShowDialog();
        }
        public void FocusHistory()
        {
            StackPanel body;var win=V.Dialog("专注记录",420,420,out body);
            int minutes=State.Sessions.Where(s=>s.EndUtc.ToLocalTime().Date==DateTime.Today).Sum(s=>s.Seconds/60);
            var total=V.Text("今天  "+minutes+" 分钟",24,V.Ink);total.Margin=new Thickness(0,0,0,12);body.Children.Add(total);
            if(State.Sessions.Count==0) body.Children.Add(V.Text("完成一轮专注后，记录会保存在这里。",14,V.Soft));
            foreach(var session in State.Sessions.AsEnumerable().Reverse())
            {
                var text=String.Format("{0:MM/dd HH:mm}     {1} 分钟     {2}",session.EndUtc.ToLocalTime(),session.Seconds/60,
                    String.IsNullOrEmpty(session.TaskName) ? "自由专注" : session.TaskName);
                var line=V.Text(text,14,V.Ink);line.Margin=new Thickness(0,5,0,5);line.ToolTip=text;body.Children.Add(line);
            }
            win.ShowDialog();
        }
    }
}
