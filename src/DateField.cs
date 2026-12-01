using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;

namespace DeskForma
{
    sealed class DateField : Grid
    {
        readonly Button trigger;
        readonly TextBlock value, validation;
        readonly Popup popup;
        readonly TextBox year, month;
        readonly UniformGrid days;
        DateTime? selected;
        DateTime visibleMonth;

        public DateTime? SelectedDate
        {
            get {return selected;}
            set
            {
                var date=value.HasValue ? (DateTime?)value.Value.Date : null;
                if(selected==date) return;
                selected=date;UpdateValue();
                if(SelectedDateChanged!=null) SelectedDateChanged(this,EventArgs.Empty);
            }
        }

        public event EventHandler SelectedDateChanged;

        public DateField(string name,DateTime initial,bool allowEmpty)
        {
            selected=initial==DateTime.MinValue ? (DateTime?)null : initial.Date;
            var field=new DockPanel();
            var icon=V.Icon("\uE787",16,V.Accent);icon.Margin=new Thickness(0,0,8,0);
            field.Children.Add(icon);
            var arrow=V.Icon("\uE70D",11,V.Accent);
            arrow.Margin=new Thickness(8,0,0,0);DockPanel.SetDock(arrow,Dock.Right);field.Children.Add(arrow);
            value=V.Text("",14,V.Ink);
            value.FontWeight=FontWeights.SemiBold;field.Children.Add(value);
            trigger=V.Button(field,Open,name,"#F1EDF9","#E4DBF5");
            trigger.HorizontalContentAlignment=HorizontalAlignment.Stretch;
            trigger.Padding=new Thickness(11,5,11,5);trigger.MinHeight=38;Children.Add(trigger);
            System.Windows.Automation.AutomationProperties.SetName(this,name);

            var content=new StackPanel();
            var top=new DockPanel {Margin=new Thickness(0,0,0,10)};
            var next=V.ActionIcon("\uE76C","日期下个月",V.Accent,()=>Shift(1));
            DockPanel.SetDock(next,Dock.Right);top.Children.Add(next);
            top.Children.Add(V.ActionIcon("\uE76B","日期上个月",V.Accent,()=>Shift(-1)));
            var fields=new StackPanel {Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Center};
            year=NumberField("年份",68,4);month=NumberField("月份",43,2);
            fields.Children.Add(year);fields.Children.Add(Between("年"));
            fields.Children.Add(month);fields.Children.Add(Between("月"));
            fields.Children.Add(V.ActionIcon("\uE73E","定位到输入的月份",V.Accent,ApplyMonth));
            top.Children.Add(fields);content.Children.Add(top);
            validation=V.Text("请输入有效的年份和月份",12,PlannerLook.Coral);
            validation.Visibility=Visibility.Collapsed;validation.Margin=new Thickness(0,0,0,7);
            content.Children.Add(validation);
            var weekdays=new UniformGrid {Columns=7,Rows=1,Height=24};
            foreach(var day in "一二三四五六日")
            {
                var label=V.Text(day.ToString(),12,V.Soft);label.HorizontalAlignment=HorizontalAlignment.Center;
                weekdays.Children.Add(label);
            }
            content.Children.Add(weekdays);
            days=new UniformGrid {Columns=7,Rows=6};content.Children.Add(days);
            var footer=new DockPanel {Margin=new Thickness(0,9,0,0)};
            var today=V.FormButton("今天",()=>Pick(DateTime.Today),false);
            today.Margin=new Thickness(0);DockPanel.SetDock(today,Dock.Right);footer.Children.Add(today);
            if(allowEmpty)
            {
                var clear=V.Button(V.Text("清除日期",13,V.Accent),()=>Pick(null),"清除所选日期");
                clear.HorizontalAlignment=HorizontalAlignment.Left;footer.Children.Add(clear);
            }
            content.Children.Add(footer);
            var panel=PlannerLook.Surface(content);
            panel.Width=348;panel.SnapsToDevicePixels=true;panel.UseLayoutRounding=true;
            V.SetTextRendering(panel);
            popup=new Popup {Child=panel,PlacementTarget=trigger,Placement=PlacementMode.Bottom,
                VerticalOffset=5,AllowsTransparency=true,StaysOpen=false};
            popup.Opened+=delegate {year.Focus();year.SelectAll();};
            Children.Add(popup);
            panel.PreviewKeyDown+=(s,e)=>{
                if(e.Key==Key.Escape) {e.Handled=true;popup.IsOpen=false;trigger.Focus();}
            };
            UpdateValue();
        }

        void UpdateValue()
        {
            value.Text=selected.HasValue ? selected.Value.ToString("yyyy年M月d日",CultureInfo.InvariantCulture) : "选择日期";
        }

        void Open()
        {
            if(popup.IsOpen) {popup.IsOpen=false;return;}
            var date=selected ?? DateTime.Today;
            RenderMonth(new DateTime(date.Year,date.Month,1));
            popup.IsOpen=true;
        }

        TextBox NumberField(string name,double width,int length)
        {
            var box=V.Input("");box.Width=width;box.Height=34;box.FontSize=14;
            box.Padding=new Thickness(4,5,4,2);box.TextAlignment=TextAlignment.Center;box.MaxLength=length;
            System.Windows.Automation.AutomationProperties.SetName(box,name);
            box.PreviewKeyDown+=(s,e)=>{if(e.Key==Key.Enter){e.Handled=true;ApplyMonth();}};
            return box;
        }

        static TextBlock Between(string name)
        {
            var text=V.Text(name,13,V.Soft);text.Margin=new Thickness(4,0,5,0);return text;
        }

        void Shift(int delta)
        {
            if(delta<0 && visibleMonth==DateTime.MinValue.Date ||
                delta>0 && visibleMonth.Year==9999 && visibleMonth.Month==12) return;
            RenderMonth(visibleMonth.AddMonths(delta));
        }

        void ApplyMonth()
        {
            int y,m;
            if(!Int32.TryParse(year.Text,out y) || y<1 || y>9999 ||
                !Int32.TryParse(month.Text,out m) || m<1 || m>12)
            {
                validation.Visibility=Visibility.Visible;return;
            }
            RenderMonth(new DateTime(y,m,1));
        }

        void RenderMonth(DateTime date)
        {
            visibleMonth=date;
            year.Text=date.Year.ToString(CultureInfo.InvariantCulture);
            month.Text=date.Month.ToString(CultureInfo.InvariantCulture);
            validation.Visibility=Visibility.Collapsed;
            days.Children.Clear();
            int offset=((int)date.DayOfWeek+6)%7;
            int daysInMonth=DateTime.DaysInMonth(date.Year,date.Month);
            for(int i=0;i<42;i++)
            {
                int day=i-offset+1;
                if(day<1 || day>daysInMonth) {days.Children.Add(new Border {Height=32});continue;}
                var value=date.AddDays(day-1);
                bool active=value==selected,today=value==DateTime.Today;
                var label=V.Text(day.ToString(),14,active ? "#FFFFFF" : today ? V.Accent : V.Ink);
                label.FontWeight=active || today ? FontWeights.SemiBold : FontWeights.Normal;
                var button=V.Button(label,()=>Pick(value),value.ToString("yyyy 年 M 月 d 日",CultureInfo.InvariantCulture),
                    active ? V.Accent : today ? "#EEE7FA" : "#00000000",active ? "#22000000" : V.Quiet);
                button.Height=32;button.Margin=new Thickness(1);button.Padding=new Thickness(0);
                days.Children.Add(button);
            }
        }

        void Pick(DateTime? date)
        {
            popup.IsOpen=false;
            SelectedDate=date;trigger.Focus();
        }
    }
}
