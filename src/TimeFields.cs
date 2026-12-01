using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace DeskForma
{
    sealed class NumberStep : StackPanel
    {
        readonly TextBox field;
        readonly int minimum, maximum;
        int last;
        public int Value
        {
            get
            {
                int number;
                return Int32.TryParse(field.Text,out number) ? Math.Max(minimum,Math.Min(maximum,number)) : last;
            }
            set
            {
                last=Math.Max(minimum,Math.Min(maximum,value));
                field.Text=last.ToString("00");
            }
        }
        public NumberStep(string unit,int min,int max,int value)
        {
            minimum=min;maximum=max;
            var line=new StackPanel {Orientation=Orientation.Horizontal};
            var decrease=V.Button(V.Text("−",17,V.Accent),()=>Value--,"减少"+unit,V.Quiet);
            decrease.Width=27;decrease.Margin=new Thickness(0,0,3,0);
            line.Children.Add(decrease);
            field=V.Input("");field.Width=52;field.Padding=new Thickness(6);field.TextAlignment=TextAlignment.Center;
            field.FontFamily=V.TimerDigits;field.FontSize=15;field.VerticalContentAlignment=VerticalAlignment.Center;
            field.MaxLength=3;field.PreviewTextInput+=(s,e)=>{int number;e.Handled=!Int32.TryParse(e.Text,out number);};
            System.Windows.Automation.AutomationProperties.SetName(field,unit);
            field.LostKeyboardFocus+=(s,e)=>Value=Value;
            field.PreviewKeyDown+=(s,e)=>{
                if(e.Key!=Key.Up && e.Key!=Key.Down) return;
                Value+=e.Key==Key.Up ? 1 : -1;e.Handled=true;
            };
            field.PreviewMouseWheel+=(s,e)=>{
                if(!field.IsKeyboardFocused) return;
                Value+=e.Delta>0 ? 1 : -1;e.Handled=true;
            };
            line.Children.Add(field);
            var increase=V.Button(V.Text("+",17,V.Accent),()=>Value++,"增加"+unit,V.Quiet);
            increase.Width=27;increase.Margin=new Thickness(3,0,0,0);
            line.Children.Add(increase);Children.Add(line);
            var label=V.Text(unit,11,V.Soft);
            label.HorizontalAlignment=HorizontalAlignment.Center;label.Margin=new Thickness(0,4,0,0);Children.Add(label);
            Value=value;
        }
    }

    sealed class TimeFields : StackPanel
    {
        readonly NumberStep hours,minutes,seconds;
        public int TotalSeconds
        {
            get {return hours.Value*3600+minutes.Value*60+(seconds==null ? 0 : seconds.Value);}
            set
            {
                hours.Value=value/3600;minutes.Value=value/60%60;
                if(seconds!=null) seconds.Value=value%60;
            }
        }
        public TimeFields(int initial,bool duration)
        {
            Orientation=Orientation.Horizontal;
            hours=new NumberStep(duration ? "小时" : "时",0,23,0);
            minutes=new NumberStep(duration ? "分钟" : "分",0,59,0) {Margin=new Thickness(9,0,0,0)};
            Children.Add(hours);Children.Add(minutes);
            if(duration)
            {
                seconds=new NumberStep("秒",0,59,0) {Margin=new Thickness(9,0,0,0)};
                Children.Add(seconds);
            }
            TotalSeconds=initial;
        }
        public static void Preset(Panel row,string title,Action action)
        {
            var button=V.Button(V.Text(title,12,V.Accent),action,title,V.Quiet);
            button.MinWidth=47;button.Margin=new Thickness(0,0,6,0);row.Children.Add(button);
        }
    }
}
