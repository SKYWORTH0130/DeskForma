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
                if(MessageBox.Show(task.Text,"删除任务？",MessageBoxButton.OKCancel)!=MessageBoxResult.OK) return;
                if(State.Focus.TaskId==task.Id) State.Focus.TaskId="";
                State.Tasks.Remove(task);Mutated(Kind.Tasks);Refresh(Kind.Focus);Refresh(Kind.Calendar);
            });
            V.Pop(menu);
        }
        public void Day(DateTime day)
        {
            StackPanel body;
            var win=V.Dialog(day.ToString("yyyy 年 M 月 d 日"),420,370,out body);
            var rows=new StackPanel();body.Children.Add(rows);
            Action refresh=null;
            refresh=delegate {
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
                        if(MessageBox.Show(item.Text,"删除日程？",MessageBoxButton.OKCancel)==MessageBoxResult.OK)
                        {State.Events.Remove(item);Changed();refresh();}
                    });DockPanel.SetDock(del,Dock.Right);row.Children.Add(del);
                    string when=ev.Minute<0 ? "全天" : String.Format("{0:00}:{1:00}",ev.Minute/60,ev.Minute%60);
                    row.Children.Add(V.Button(V.Text(when+"   "+ev.Text,14,V.Ink),() => {
                        if(EditEvent(item)) {Changed();Pulse();refresh();}
                    },"编辑日程","#E4EAD9"));rows.Children.Add(row);
                }
            };
            body.Children.Add(V.LineButton("＋ 添加日程",() => {
                var item=new Agenda {Day=day.Date};
                if(EditEvent(item)) {State.Events.Add(item);Changed();Pulse();refresh();}
            }));refresh();win.ShowDialog();Refresh(Kind.Calendar);
        }
        bool EditEvent(Agenda item)
        {
            StackPanel panel;var win=V.Dialog("日程详情",380,410,out panel);
            var name=V.Input(item.Text);
            var time=V.Input(item.Minute<0 ? "" : String.Format("{0:00}:{1:00}",item.Minute/60,item.Minute%60));
            panel.Children.Add(V.Text("日程名称",13,V.Soft));panel.Children.Add(name);
            panel.Children.Add(V.Text("开始时间（HH:mm，留空为全天）",13,V.Soft));panel.Children.Add(time);
            var reminder=new ComboBox {MinHeight=30,Margin=new Thickness(0,4,0,8)};
            foreach(var lead in new[]{-1,0,5,15,30})
            {
                var option=new ComboBoxItem {Tag=lead,Content=lead<0 ? "关闭提醒" : lead==0 ? "开始时提醒" : "提前 "+lead+" 分钟"};
                reminder.Items.Add(option);if(lead==item.Lead) reminder.SelectedItem=option;
            }
            panel.Children.Add(V.Text("系统通知",13,V.Soft));panel.Children.Add(reminder);
            panel.Children.Add(V.LineButton("保存日程",() => {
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
            }));
            return win.ShowDialog()==true;
        }
        public void FocusSettings()
        {
            StackPanel body;var win=V.Dialog("专注设置",390,420,out body);
            var focus=State.Focus;
            var mins=V.Input(focus.Minutes.ToString());
            var rest=V.Input(focus.RestMinutes.ToString());
            body.Children.Add(V.Text("专注时长（分钟）",13,V.Soft));body.Children.Add(mins);
            body.Children.Add(V.Text("休息时长（分钟）",13,V.Soft));body.Children.Add(rest);
            body.Children.Add(V.Text("关联任务",13,V.Soft));
            var tasks=new ComboBox {Margin=new Thickness(0,4,0,8),MinHeight=30};
            tasks.Items.Add(new ComboBoxItem {Content="自由专注",Tag=""});
            foreach(var t in State.Tasks.Where(t=>!t.Done || t.Id==focus.TaskId)) tasks.Items.Add(new ComboBoxItem {Content=t.Text,Tag=t.Id});
            tasks.SelectedIndex=0;
            foreach(ComboBoxItem item in tasks.Items) if((string)item.Tag==focus.TaskId) tasks.SelectedItem=item;
            body.Children.Add(tasks);
            body.Children.Add(V.LineButton("保存设置",() => {
                int m,r;
                if(!int.TryParse(mins.Text,out m) || !int.TryParse(rest.Text,out r) || m<1 || m>180 || r<1 || r>60)
                {MessageBox.Show("专注时长可设为 1–180 分钟，休息可设为 1–60 分钟。","专注设置");return;}
                string task=(string)((ComboBoxItem)tasks.SelectedItem).Tag;
                if(m!=focus.Minutes || r!=focus.RestMinutes || task!=focus.TaskId)
                {
                    if((focus.Running || focus.Remaining!=(focus.Rest ? focus.RestMinutes : focus.Minutes)*60)
                       && MessageBox.Show("保存新设置会重置本轮计时，继续吗？","专注设置",MessageBoxButton.OKCancel)!=MessageBoxResult.OK) return;
                    focus.Minutes=m;focus.RestMinutes=r;focus.TaskId=task;focus.Reset();Mutated(Kind.Focus);Pulse();
                }
                win.Close();
            }));
            body.Children.Add(V.LineButton("查看专注记录",FocusHistory));win.ShowDialog();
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
