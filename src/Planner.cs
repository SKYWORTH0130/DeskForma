using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace DeskForma
{
    sealed partial class Studio
    {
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
