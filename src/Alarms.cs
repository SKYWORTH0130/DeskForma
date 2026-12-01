using System;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace DeskForma
{
    public class AlarmState
    {
        public int DurationSeconds=300, RemainingSeconds=300, AlarmMinute=420;
        public bool Daily;
        public DateTime TimerEndUtc, AlarmEndUtc;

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
        public void Arm(DateTime utc,TimeZoneInfo zone)
        {
            const int minutesPerDay=24*60;
            var local=TimeZoneInfo.ConvertTimeFromUtc(utc,zone);
            var scheduled=local.Date.AddMinutes(Math.Max(0,Math.Min(minutesPerDay-1,AlarmMinute)));
            for(int day=0;day<2;day++)
            {
                var candidate=scheduled.AddDays(day);
                while(zone.IsInvalidTime(candidate)) candidate=candidate.AddMinutes(1);
                var instant=TimeZoneInfo.ConvertTimeToUtc(candidate,zone);
                if(instant>utc)
                {
                    AlarmEndUtc=instant;
                    return;
                }
            }
        }
        public bool FinishTimer(DateTime utc)
        {
            if(TimerEndUtc==DateTime.MinValue || TimerEndUtc>utc) return false;
            TimerEndUtc=DateTime.MinValue;
            RemainingSeconds=0;
            return true;
        }
        public bool FinishAlarm(DateTime utc,TimeZoneInfo zone)
        {
            if(AlarmEndUtc==DateTime.MinValue || AlarmEndUtc>utc) return false;
            AlarmEndUtc=DateTime.MinValue;
            if(Daily) Arm(utc,zone);
            return true;
        }
        public AlarmState CopySettings()
        {
            return new AlarmState {DurationSeconds=DurationSeconds,RemainingSeconds=DurationSeconds,AlarmMinute=AlarmMinute,Daily=Daily};
        }
    }

    sealed partial class TileWindow
    {
        TextBlock alarmTime, timerAction, alarmStatus;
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
            alarmTime=V.Text("",42,ink);alarmTime.FontFamily=V.Display;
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
            string status=alarm.AlarmEndUtc==DateTime.MinValue ? "闹钟未开启" :
                (alarm.Daily ? "每日闹钟  " : "单次闹钟  ")+alarm.AlarmEndUtc.ToLocalTime().ToString("M/d  HH:mm");
            if(alarmStatus.Text!=status) alarmStatus.Text=status;
        }

        void AlarmSettings()
        {
            var alarm=Tile.Alarm;
            StackPanel panel;
            var dialog=V.Dialog("计时与闹钟设置",414,489,out panel);
            var duration=V.Input(TimeSpan.FromSeconds(alarm.DurationSeconds).ToString(@"hh\:mm\:ss"));
            V.Field(panel,"倒计时时长（小时:分钟:秒）",duration);
            var enabled=new CheckBox {Content="开启闹钟",IsChecked=alarm.AlarmEndUtc!=DateTime.MinValue,
                Foreground=V.Brush(V.Ink),Margin=new Thickness(0,16,0,0)};
            panel.Children.Add(enabled);
            var time=V.Input(String.Format("{0:00}:{1:00}",alarm.AlarmMinute/60,alarm.AlarmMinute%60));
            V.Field(panel,"响铃时间（24 小时制）",time);
            var daily=new CheckBox {Content="每天重复",IsChecked=alarm.Daily,Foreground=V.Brush(V.Ink),Margin=new Thickness(0,10,0,0)};
            panel.Children.Add(daily);
            var issue=V.Text("",12,"#A8384C"); issue.TextWrapping=TextWrapping.Wrap;
            issue.Margin=new Thickness(0,10,0,0);panel.Children.Add(issue);
            var actions=V.Actions();panel.Children.Add(actions);
            actions.Children.Add(V.FormButton("取消",dialog.Close,false));
            actions.Children.Add(V.FormButton("保存",()=>{
                TimeSpan interval,clock;
                if(!TimeSpan.TryParseExact(duration.Text.Trim(),new[]{@"h\:mm\:ss",@"hh\:mm\:ss",@"m\:ss",@"mm\:ss"},CultureInfo.InvariantCulture,out interval) ||
                    interval.TotalSeconds<1 || interval.TotalDays>=1)
                {
                    issue.Text="请输入 00:00:01 到 23:59:59 之间的时长。";
                    duration.Focus();return;
                }
                if(!TimeSpan.TryParseExact(time.Text.Trim(),new[]{@"h\:mm",@"hh\:mm"},CultureInfo.InvariantCulture,out clock) ||
                    clock.TotalHours>=24)
                {
                    issue.Text="请输入 00:00 到 23:59 之间的时间。";
                    time.Focus();return;
                }
                int seconds=(int)interval.TotalSeconds, minute=(int)clock.TotalMinutes;
                if(alarm.DurationSeconds!=seconds)
                {
                    if(alarm.TimerEndUtc!=DateTime.MinValue && !V.Confirm("更改倒计时","保存新的时长会停止当前倒计时。","更改时长")) return;
                    alarm.DurationSeconds=seconds;
                    alarm.ResetTimer();
                }
                bool repeat=daily.IsChecked==true;
                bool schedule=enabled.IsChecked==true &&
                    (alarm.AlarmEndUtc==DateTime.MinValue || alarm.AlarmMinute!=minute || alarm.Daily!=repeat);
                alarm.AlarmMinute=minute;alarm.Daily=repeat;
                if(enabled.IsChecked!=true) alarm.AlarmEndUtc=DateTime.MinValue;
                else if(schedule) alarm.Arm(DateTime.UtcNow,TimeZoneInfo.Local);
                studio.Changed();studio.Pulse();dialog.DialogResult=true;
            },true));
            dialog.ShowDialog();
        }
    }
}
