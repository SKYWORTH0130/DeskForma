using System;
using System.Collections.Generic;
using System.Linq;
using System.Xml.Serialization;
using System.Windows;
using System.Windows.Controls;

namespace DeskForma
{
    public class AlarmState
    {
        public int DurationSeconds=300, RemainingSeconds=300;
        public DateTime TimerEndUtc;
        public List<AlarmEntry> Entries=new List<AlarmEntry>();
        [XmlElement("AlarmMinute")] public int LegacyMinute=420;
        [XmlElement("Daily")] public bool LegacyDaily;
        [XmlElement("AlarmEndUtc")] public DateTime LegacyEndUtc;
        public bool ShouldSerializeLegacyMinute() {return false;}
        public bool ShouldSerializeLegacyDaily() {return false;}
        public bool ShouldSerializeLegacyEndUtc() {return false;}
        public void MigrateAlarm()
        {
            if(LegacyEndUtc!=DateTime.MinValue || LegacyMinute!=420 || LegacyDaily)
                Entries.Add(new AlarmEntry {Minute=LegacyMinute,Daily=LegacyDaily,EndUtc=LegacyEndUtc});
        }

        public int Remaining(DateTime utc)
        {
            if (TimerEndUtc==DateTime.MinValue) return RemainingSeconds;
            return (int)Math.Max(0,Math.Min(DurationSeconds,Math.Ceiling((TimerEndUtc-utc).TotalSeconds)));
        }
        public void ToggleTimer(DateTime utc)
        {
            if(TimerEndUtc!=DateTime.MinValue)
            {
                RemainingSeconds=Remaining(utc);
                TimerEndUtc=DateTime.MinValue;
            }
            else TimerEndUtc=utc.AddSeconds(RemainingSeconds>0 ? RemainingSeconds : DurationSeconds);
        }
        public void ResetTimer()
        {
            TimerEndUtc=DateTime.MinValue;
            RemainingSeconds=DurationSeconds;
        }
        public bool FinishTimer(DateTime utc)
        {
            if(TimerEndUtc==DateTime.MinValue || TimerEndUtc>utc) return false;
            TimerEndUtc=DateTime.MinValue;
            RemainingSeconds=0;
            return true;
        }
        public AlarmState CopySettings()
        {
            return new AlarmState {DurationSeconds=DurationSeconds,RemainingSeconds=DurationSeconds,
                Entries=Entries.Select(alarm=>new AlarmEntry {Minute=alarm.Minute,Daily=alarm.Daily,Note=alarm.Note}).ToList()};
        }
    }

    public class AlarmEntry
    {
        public int Minute=420;
        public bool Daily;
        public string Note="";
        public DateTime EndUtc;
        [XmlIgnore] public bool Enabled {get {return EndUtc!=DateTime.MinValue;}}
        public void Arm(DateTime utc,TimeZoneInfo zone)
        {
            const int minutesPerDay=24*60;
            var local=TimeZoneInfo.ConvertTimeFromUtc(utc,zone);
            var scheduled=local.Date.AddMinutes(Math.Max(0,Math.Min(minutesPerDay-1,Minute)));
            for(int day=0;day<2;day++)
            {
                var candidate=scheduled.AddDays(day);
                while(zone.IsInvalidTime(candidate)) candidate=candidate.AddMinutes(1);
                var instant=TimeZoneInfo.ConvertTimeToUtc(candidate,zone);
                if(instant>utc)
                {
                    EndUtc=instant;
                    return;
                }
            }
        }
        public bool Finish(DateTime utc,TimeZoneInfo zone)
        {
            if(!Enabled || EndUtc>utc) return false;
            EndUtc=DateTime.MinValue;
            if(Daily) Arm(utc,zone);
            return true;
        }
        [XmlIgnore] public string TimeLabel {get { return String.Format("{0:00}:{1:00}",Minute/60,Minute%60); }}
    }

    sealed partial class TileWindow
    {
        TextBlock alarmTime, timerAction, alarmStatus;
        Action refreshAlarmRows;
        void AlarmCard()
        {
            if(Tile.Alarm==null) Tile.Alarm=new AlarmState();
            var alarm=Tile.Alarm;
            Header(V.ActionIcon("\uE713","配置计时器和闹钟",ink,AlarmSettings));
            var buttons=new DockPanel();
            var reset=V.ActionIcon("\uE72C","重置倒计时",ink,()=>{
                alarm.ResetTimer();studio.Changed();studio.Pulse();
            });
            DockPanel.SetDock(reset,Dock.Right);buttons.Children.Add(reset);
            timerAction=V.Text("",13,theme.OnAccent);
            buttons.Children.Add(V.Button(timerAction,()=>{
                studio.Pulse();alarm.ToggleTimer(DateTime.UtcNow);studio.Changed();studio.Pulse();
            },"开始、暂停或继续倒计时",theme.Accent));
            V.DockBottom(body,buttons);

            alarmStatus=V.Text("",12,ink);
            var status=V.Button(alarmStatus,AlarmSettings,"闹钟设置",theme.Tint);
            status.Margin=new Thickness(0,0,0,7);
            V.DockBottom(body,status);
            alarmTime=V.Text("",36,ink);alarmTime.FontFamily=V.TimerDigits;
            body.Children.Add(alarmTime);
            UpdateAlarmCard(DateTime.UtcNow);
        }

        void UpdateAlarmCard(DateTime utc)
        {
            if(alarmTime==null) return;
            var alarm=Tile.Alarm;
            int left=alarm.Remaining(utc);
            string text=TimeSpan.FromSeconds(left).ToString(left>=3600 ? @"hh\:mm\:ss" : @"mm\:ss");
            if(alarmTime.Text!=text) alarmTime.Text=text;
            string action=alarm.TimerEndUtc!=DateTime.MinValue ? "Ⅱ  暂停" : left>0 && left<alarm.DurationSeconds ? "▷  继续" : "▷  开始倒计时";
            if(timerAction.Text!=action) timerAction.Text=action;
            var next=alarm.Entries.Where(entry=>entry.Enabled).OrderBy(entry=>entry.EndUtc).FirstOrDefault();
            string status=next==null ? (alarm.Entries.Count==0 ? "＋  添加闹钟" : "闹钟均已关闭") :
                "下次  "+next.EndUtc.ToLocalTime().ToString("M/d  HH:mm")+"  ·  "+alarm.Entries.Count+" 个闹钟";
            if(alarmStatus.Text!=status)
            {
                alarmStatus.Text=status;
                if(refreshAlarmRows!=null) refreshAlarmRows();
            }
        }

        void AlarmSettings()
        {
            var alarm=Tile.Alarm;
            StackPanel panel;
            var dialog=V.Dialog("计时与闹钟设置",468,584,out panel);
            var duration=new TimeFields(alarm.DurationSeconds,true);
            V.Field(panel,"倒计时时长",duration);
            var presets=new WrapPanel {Margin=new Thickness(0,9,0,0)};
            foreach(int minutes in new[]{1,5,10,25})
            {
                int value=minutes;
                TimeFields.Preset(presets,value+" 分钟",()=>duration.TotalSeconds=value*60);
            }
            panel.Children.Add(presets);
            var issue=V.Text("",12,"#A8384C");issue.Margin=new Thickness(0,4,0,0);
            var apply=V.LineButton("应用倒计时时长",()=>{
                int seconds=duration.TotalSeconds;
                if(seconds==0) {issue.Foreground=V.Brush("#A8384C");issue.Text="至少设置 1 秒。";return;}
                if(alarm.DurationSeconds!=seconds)
                {
                    if(alarm.TimerEndUtc!=DateTime.MinValue && !V.Confirm("更改倒计时","保存新的时长会停止当前倒计时。","更改时长")) return;
                    alarm.DurationSeconds=seconds;
                    alarm.ResetTimer();
                    studio.Changed();studio.Pulse();
                }
                issue.Foreground=V.Brush(V.Accent);issue.Text="时长已应用";
            });
            panel.Children.Add(apply);panel.Children.Add(issue);

            var rows=new StackPanel();
            Action refresh=null;
            refresh=()=>{
                rows.Children.Clear();
                foreach(var entry in alarm.Entries.OrderBy(item=>item.Minute))
                {
                    var row=new DockPanel();
                    var remove=V.ActionIcon("\uE74D","删除闹钟",V.Soft,()=>{
                        if(!V.Confirm("删除闹钟",entry.TimeLabel+"   "+entry.Note,"删除")) return;
                        alarm.Entries.Remove(entry);studio.Changed();studio.Pulse();refresh();
                    });
                    DockPanel.SetDock(remove,Dock.Right);row.Children.Add(remove);
                    var toggle=V.Button(V.Text(entry.Enabled ? "已开启" : "已关闭",12,V.Accent),()=>{
                        if(entry.Enabled) entry.EndUtc=DateTime.MinValue;
                        else entry.Arm(DateTime.UtcNow,TimeZoneInfo.Local);
                        studio.Changed();studio.Pulse();refresh();
                    },"切换闹钟 "+entry.TimeLabel,entry.Enabled ? V.Quiet : "#00000000");
                    DockPanel.SetDock(toggle,Dock.Right);row.Children.Add(toggle);
                    var details=new StackPanel();
                    var time=V.Text(entry.TimeLabel,17,V.Ink);time.FontFamily=V.TimerDigits;details.Children.Add(time);
                    details.Children.Add(V.Text((entry.Daily ? "每天" : "单次")+
                        (String.IsNullOrWhiteSpace(entry.Note) ? "" : " · "+entry.Note),12,V.Soft));
                    var edit=V.Button(details,()=>{if(EditAlarm(entry,false)) refresh();},"编辑闹钟 "+entry.TimeLabel,V.Quiet);
                    edit.HorizontalContentAlignment=HorizontalAlignment.Left;row.Children.Add(edit);
                    var shell=V.Box(row,"#FFFFFF",10,5);shell.Margin=new Thickness(0,0,0,6);rows.Children.Add(shell);
                }
                if(alarm.Entries.Count==0) rows.Children.Add(V.Text("还没有闹钟",13,V.Soft));
            };
            var add=V.LineButton("＋ 添加闹钟",()=>{
                var soon=DateTime.Now.AddMinutes(5);
                var entry=new AlarmEntry {Minute=soon.Hour*60+soon.Minute};
                if(EditAlarm(entry,true)) refresh();
            });
            V.Field(panel,"闹钟",rows);panel.Children.Add(add);refresh();
            refreshAlarmRows=refresh;
            try {dialog.ShowDialog();}
            finally {refreshAlarmRows=null;}
        }

        bool EditAlarm(AlarmEntry entry,bool isNew)
        {
            StackPanel panel;
            var window=V.Dialog(isNew ? "添加闹钟" : "编辑闹钟",402,398,out panel);
            var clock=new TimeFields(entry.Minute*60,false);
            V.Field(panel,"响铃时间（24 小时制）",clock);
            var note=V.Input(entry.Note);note.MaxLength=100;
            V.Field(panel,"备注（可选）",note);
            var daily=new CheckBox {Content="每天重复",IsChecked=entry.Daily,
                Foreground=V.Brush(V.Ink),Margin=new Thickness(0,10,0,0)};
            panel.Children.Add(daily);
            var actions=V.Actions();panel.Children.Add(actions);
            actions.Children.Add(V.FormButton("取消",window.Close,false));
            actions.Children.Add(V.FormButton(isNew ? "添加并开启" : "保存",()=>{
                int minute=clock.TotalSeconds/60;
                bool repeat=daily.IsChecked==true;
                bool reschedule=isNew || (entry.Enabled && (entry.Minute!=minute || entry.Daily!=repeat));
                entry.Note=note.Text.Trim();entry.Minute=minute;entry.Daily=repeat;
                if(reschedule) entry.Arm(DateTime.UtcNow,TimeZoneInfo.Local);
                if(isNew) Tile.Alarm.Entries.Add(entry);
                studio.Changed();studio.Pulse();window.DialogResult=true;
            },true));
            return window.ShowDialog()==true;
        }
    }
}
