using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace DeskForma
{
    sealed partial class Studio
    {
        enum TaskView { All, Today, Planned, Important, Done }
        static readonly string[] TaskViews={"全部","今天","计划","重要","已完成"};

        internal void CompleteTask(Todo task,bool completed)
        {
            task.Done=completed;task.Completed=completed ? DateTime.Now : DateTime.MinValue;
            TasksChanged();
        }

        void TasksChanged()
        {
            Mutated(Kind.Tasks);Refresh(Kind.Calendar);Refresh(Kind.Focus);Pulse();
        }

        void LinkFocus(Todo task)
        {
            if(State.Focus.Running || State.Focus.Remaining!=(State.Focus.Rest ? State.Focus.RestMinutes : State.Focus.Minutes)*60)
            {MessageBox.Show("请先结束或重置本轮计时，再更换关联任务。","关联任务");return;}
            State.Focus.TaskId=task.Id;Mutated(Kind.Focus);
        }

        bool DeleteTask(Todo task)
        {
            if(!V.Confirm("删除待办",task.Text,"删除")) return false;
            if(State.Focus.TaskId==task.Id) State.Focus.TaskId="";
            State.Tasks.Remove(task);TasksChanged();return true;
        }

        public void TaskOptions(Todo task)
        {
            var menu=V.Menu();
            V.Item(menu,"打开任务详情…",()=>OpenTasks(task));
            V.Item(menu,task.Important ? "取消重要标记" : "标记为重要",()=>{task.Important=!task.Important;TasksChanged();});
            V.Item(menu,"关联到专注计时",()=>LinkFocus(task));
            V.Item(menu,"删除任务…",()=>DeleteTask(task));
            V.Pop(menu);
        }

        Window tasksPage;
        internal void OpenTasks(Todo selected=null)
        {
            if(tasksPage!=null) {tasksPage.Activate();return;}
            Grid canvas;
            var window=V.PlannerWindow("待办清单",934,680,out canvas);
            var page=new DockPanel();
            var header=new DockPanel {Margin=new Thickness(0,0,0,11)};
            TextBox search;
            var filter=PlannerLook.Search("搜索待办…",out search);
            filter.Width=220;DockPanel.SetDock(filter,Dock.Right);header.Children.Add(filter);
            var tabs=new WrapPanel {Margin=new Thickness(0,0,7,0)};
            header.Children.Add(tabs);V.DockTop(page,header);
            var columns=new Grid();page.Children.Add(columns);canvas.Children.Add(page);
            var left=new DockPanel();
            var rows=new StackPanel();
            var addRow=new DockPanel {Margin=new Thickness(0,0,0,9)};
            TextBox quick;
            var quickInput=PlannerLook.Search("输入待办，回车添加",out quick,"\uE73A");
            Action redraw=null;
            TaskView view=TaskView.All;
            Action add=()=>{
                var title=quick.Text.Trim();
                if(title.Length==0) {quick.Focus();return;}
                selected=AddTask(title);
                if(view==TaskView.Today) selected.Due=DateTime.Today;
                if(view==TaskView.Important) selected.Important=true;
                if(view==TaskView.Done || view==TaskView.Planned) view=TaskView.All;
                search.Clear();quick.Clear();TasksChanged();redraw();quick.Focus();
            };
            var plus=V.ActionIcon("\uE710","添加到清单",V.Accent,add);
            plus.Width=37;DockPanel.SetDock(plus,Dock.Right);addRow.Children.Add(plus);
            addRow.Children.Add(quickInput);V.DockTop(left,addRow);
            quick.PreviewKeyDown+=(s,e)=>{if(e.Key==Key.Enter){e.Handled=true;add();}};
            left.Children.Add(PlannerLook.Scroll(rows));

            var details=new StackPanel();
            PlannerLook.Split(columns,PlannerLook.Surface(left,"#F2F0FA"),PlannerLook.Surface(PlannerLook.Scroll(details)),1.13,1);
            redraw=()=>{
                tabs.Children.Clear();
                for(int i=0;i<TaskViews.Length;i++)
                {
                    var target=(TaskView)i;
                    var active=view==target;
                    var tab=V.Button(V.Text(TaskViews[i],14,active ? "#FFFFFF" : V.Ink),()=>{
                        view=target;redraw();
                    },TaskViews[i],active ? V.Accent : V.Quiet);
                    tab.MinHeight=33;tab.MinWidth=49;tab.Margin=new Thickness(0,0,6,3);tabs.Children.Add(tab);
                }
                var query=search.Text.Trim();
                var visible=State.Tasks.Where(t=>InView(t,view)).Where(t=>query.Length==0 ||
                    t.Text.IndexOf(query,StringComparison.CurrentCultureIgnoreCase)>=0 ||
                    t.Details.IndexOf(query,StringComparison.CurrentCultureIgnoreCase)>=0 ||
                    t.Steps.Any(step=>step.Text.IndexOf(query,StringComparison.CurrentCultureIgnoreCase)>=0))
                    .OrderBy(t=>t.Done).ThenByDescending(t=>t.Important)
                    .ThenBy(t=>t.Due==DateTime.MinValue ? DateTime.MaxValue : t.Due).ToArray();
                if(!visible.Contains(selected)) selected=visible.FirstOrDefault();
                rows.Children.Clear();
                foreach(var task in visible)
                {
                    var row=new DockPanel {Margin=new Thickness(0,0,0,6)};
                    var check=PlannerLook.Check("",task.Done);check.ToolTip="完成待办";
                    System.Windows.Automation.AutomationProperties.SetName(check,"完成待办 "+task.Text);
                    check.Margin=new Thickness(8,0,0,0);
                    check.Click+=delegate {CompleteTask(task,check.IsChecked==true);redraw();};
                    row.Children.Add(check);
                    var content=new StackPanel {Margin=new Thickness(2,4,3,4)};
                    var name=PlannerLook.Heading((task.Important ? "★  " : "")+task.Text,15);
                    if(task.Done) {name.TextDecorations=TextDecorations.Strikethrough;name.Foreground=V.Brush(V.Soft);}
                    content.Children.Add(name);
                    var due=DueLabel(task);
                    if(due.Length>0) content.Children.Add(V.Text(due,13,IsOverdue(task) ? PlannerLook.Coral : V.Soft));
                    var button=V.Button(content,()=>{selected=task;redraw();},task.Text);
                    button.HorizontalContentAlignment=HorizontalAlignment.Stretch;row.Children.Add(button);
                    rows.Children.Add(V.Box(row,task==selected ? "#E9E3F7" : "#FFFFFF",9,0));
                }
                if(visible.Length==0) rows.Children.Add(V.Text(query.Length==0 ? "这里还没有待办" : "没有匹配的待办",13,V.Soft));
                RenderTask(details,selected,redraw);
            };
            search.TextChanged+=delegate {redraw();};
            tasksPage=window;
            window.Closed+=delegate {tasksPage=null;};
            redraw();V.ShowPage(window);
        }

        static bool InView(Todo task,TaskView view)
        {
            switch(view)
            {
                case TaskView.Today:
                    return !task.Done && task.Due!=DateTime.MinValue && task.Due.Date<=DateTime.Today;
                case TaskView.Planned:
                    return !task.Done && (task.Due!=DateTime.MinValue || task.ReminderUtc!=DateTime.MinValue);
                case TaskView.Important:
                    return task.Important && !task.Done;
                case TaskView.Done:
                    return task.Done;
                default:
                    return true;
            }
        }

        static bool IsOverdue(Todo task)
        {return !task.Done && task.Due!=DateTime.MinValue && task.Due.Date<DateTime.Today;}

        static string DueLabel(Todo task)
        {
            if(task.Due==DateTime.MinValue) return "";
            if(IsOverdue(task)) return "逾期 · "+task.Due.ToString("M月d日");
            return task.Due.Date==DateTime.Today ? "今天截止" : task.Due.ToString("M月d日")+"截止";
        }

        void RenderTask(StackPanel panel,Todo task,Action redraw)
        {
            panel.Children.Clear();
            if(task==null) {panel.Children.Add(V.Text("选择一项待办查看详情",14,V.Soft));return;}
            var heading=PlannerLook.Heading(task.Text,22);heading.TextWrapping=TextWrapping.Wrap;panel.Children.Add(heading);
            var actions=new WrapPanel {Margin=new Thickness(0,9,0,6)};
            TimeFields.Preset(actions,"编辑详情",()=>{if(EditTask(task)){TasksChanged();SaveNow();redraw();}});
            TimeFields.Preset(actions,task.Important ? "取消重要" : "设为重要",()=>{
                task.Important=!task.Important;TasksChanged();redraw();
            });
            TimeFields.Preset(actions,"关联专注",()=>LinkFocus(task));
            TimeFields.Preset(actions,"删除",()=>{if(DeleteTask(task)) redraw();});
            panel.Children.Add(actions);
            string due=DueLabel(task);
            if(due.Length>0) panel.Children.Add(V.Text(due,13,IsOverdue(task) ? PlannerLook.Coral : PlannerLook.Blue));
            if(task.ReminderUtc!=DateTime.MinValue)
                panel.Children.Add(V.Text("提醒 · "+task.ReminderUtc.ToLocalTime().ToString("M月d日 HH:mm")+(task.Reminded ? " · 已提醒" : ""),13,V.Soft));
            if(task.Details.Length>0)
            {
                var note=V.Text(task.Details,15,V.Ink);note.TextWrapping=TextWrapping.Wrap;note.Margin=new Thickness(0,12,0,0);
                panel.Children.Add(note);
            }

            var steps=PlannerLook.Heading("步骤  "+task.Steps.Count(step=>step.Done)+" / "+task.Steps.Count);
            steps.Margin=new Thickness(0,17,0,5);panel.Children.Add(steps);
            var stepRows=new StackPanel();panel.Children.Add(stepRows);
            Action updateSteps=()=>steps.Text="步骤  "+task.Steps.Count(s=>s.Done)+" / "+task.Steps.Count;
            Action<TodoStep> placeStep=step=>{
                var row=new DockPanel();
                var del=V.ActionIcon("\uE711","移除步骤",V.Accent,
                    ()=>{task.Steps.Remove(step);stepRows.Children.Remove(row);Changed();updateSteps();});
                DockPanel.SetDock(del,Dock.Right);row.Children.Add(del);
                var check=PlannerLook.Check(step.Text,step.Done);check.ToolTip=step.Text;
                check.Click+=delegate {step.Done=check.IsChecked==true;Changed();updateSteps();};
                row.Children.Add(check);stepRows.Children.Add(row);
            };
            foreach(var step in task.Steps) placeStep(step);
            TextBox input;
            var stepField=PlannerLook.Search("添加一个步骤，回车保存",out input,"\uE710");
            stepField.Margin=new Thickness(0,6,0,0);
            input.PreviewKeyDown+=(s,e)=>{
                if(e.Key!=Key.Enter || String.IsNullOrWhiteSpace(input.Text)) return;
                e.Handled=true;
                var step=new TodoStep {Text=input.Text.Trim()};task.Steps.Add(step);
                placeStep(step);updateSteps();Changed();input.Clear();
            };
            panel.Children.Add(stepField);
        }

        bool EditTask(Todo task)
        {
            StackPanel panel;
            var dialog=V.Dialog("编辑待办",470,610,out panel);
            var title=V.Input(task.Text);V.Field(panel,"任务名称",title);
            var details=V.Input(task.Details,true);details.Height=90;V.Field(panel,"备注",details);
            var due=PlannerLook.Date("任务截止日期",task.Due);V.Field(panel,"截止日期",due);
            var presets=new WrapPanel {Margin=new Thickness(0,6,0,0)};panel.Children.Add(presets);
            TimeFields.Preset(presets,"今天",()=>due.SelectedDate=DateTime.Today);
            TimeFields.Preset(presets,"明天",()=>due.SelectedDate=DateTime.Today.AddDays(1));
            TimeFields.Preset(presets,"清除日期",()=>due.SelectedDate=null);
            var reminder=PlannerLook.Check("接收到点提醒",task.ReminderUtc!=DateTime.MinValue);
            panel.Children.Add(reminder);
            var local=task.ReminderUtc==DateTime.MinValue ? DateTime.Now.AddHours(1) : task.ReminderUtc.ToLocalTime();
            var date=PlannerLook.Date("提醒日期",local);
            var time=new TimeFields((int)local.TimeOfDay.TotalSeconds,false);
            var timing=new StackPanel();
            V.Field(timing,"提醒日期",date);timing.Children.Add(time);panel.Children.Add(timing);
            timing.Visibility=reminder.IsChecked==true ? Visibility.Visible : Visibility.Collapsed;
            reminder.Click+=delegate {timing.Visibility=reminder.IsChecked==true ? Visibility.Visible : Visibility.Collapsed;};
            var actions=V.Actions();panel.Children.Add(actions);
            actions.Children.Add(V.FormButton("取消",dialog.Close,false));
            actions.Children.Add(V.FormButton("保存任务",()=>{
                if(String.IsNullOrWhiteSpace(title.Text)) {title.Focus();return;}
                if(reminder.IsChecked==true && !date.SelectedDate.HasValue) {date.Focus();return;}
                var target=reminder.IsChecked==true ?
                    date.SelectedDate.Value.Date.AddSeconds(time.TotalSeconds).ToUniversalTime() : DateTime.MinValue;
                if(target!=task.ReminderUtc) task.Reminded=false;
                task.Text=title.Text.Trim();task.Details=details.Text;task.Due=due.SelectedDate ?? DateTime.MinValue;
                task.ReminderUtc=target;dialog.DialogResult=true;
            },true));
            return dialog.ShowDialog()==true;
        }
    }
}
