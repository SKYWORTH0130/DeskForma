using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace DeskForma
{
    public enum AmbientWidget { Apps, Notices, Time, Calendar, Weather, Tasks, Note, Focus }

    public class AmbientOptions
    {
        public bool ShowClock=true;
        public AmbientWidget[] Widgets={AmbientWidget.Apps,AmbientWidget.Notices};
    }

    sealed partial class Studio
    {
        static readonly string[] AmbientNames={"正在运行","桌构通知","时钟","日历","天气","待办","便签","专注计时"};
        static readonly string[] AmbientIcons={"\uE737","\uE91C","\uE917","\uE787","\uE9C5","\uE9D5","\uE70B","\uE916"};
        static readonly string[] AmbientExamples={"2 个应用","一条提醒","21:08","12 月 1 日","24° 多云","3 项待办","随手记录","25:00"};

        static AmbientWidget[] AmbientWidgets(AmbientOptions options)
        {return (options.Widgets ?? new AmbientWidget[0]).Where(kind=>Enum.IsDefined(typeof(AmbientWidget),kind)).Distinct().ToArray();}

        void AmbientSettings()
        {
            Grid canvas;
            var dialog=V.PlannerWindow("息屏小组件设置",806,578,out canvas);
            var page=new DockPanel();
            var controls=new StackPanel();
            var header=PlannerLook.Check("保留大时钟和日期",State.AmbientLayout.ShowClock);
            controls.Children.Add(header);
            var available=new StackPanel();
            controls.Children.Add(available);
            var options=AmbientWidgets(State.AmbientLayout).ToList();
            var preview=new StackPanel {VerticalAlignment=VerticalAlignment.Center,HorizontalAlignment=HorizontalAlignment.Center};
            var screen=new Border {Background=V.Brush("#050810"),CornerRadius=new CornerRadius(14),Padding=new Thickness(8),
                Child=new Viewbox {Child=preview,StretchDirection=StretchDirection.DownOnly}};
            var columns=new Grid();
            PlannerLook.Split(columns,PlannerLook.Surface(PlannerLook.Scroll(controls)),screen,1,1.18);

            var footer=V.Actions();footer.Margin=new Thickness(0,12,0,0);V.DockBottom(page,footer);
            footer.Children.Add(V.FormButton("恢复默认",()=>{
                var initial=new AmbientOptions();
                options.Clear();options.AddRange(initial.Widgets);
                header.IsChecked=initial.ShowClock;
                PaintAmbientSettings(available,preview,options,header);
            },false));
            footer.Children.Add(V.FormButton("全屏预览",()=>OpenAmbient(OpenApps.Snapshot(),
                new AmbientOptions {ShowClock=header.IsChecked==true,Widgets=options.ToArray()}),false));
            footer.Children.Add(V.FormButton("保存设置",()=>{
                var previous=State.AmbientLayout;
                State.AmbientLayout=new AmbientOptions {ShowClock=header.IsChecked==true,Widgets=options.ToArray()};
                Changed();
                if(SaveNow()) dialog.DialogResult=true;
                else {State.AmbientLayout=previous;Changed();}
            },true));
            page.Children.Add(columns);canvas.Children.Add(page);
            header.Click+=delegate {PaintAmbientPreview(preview,options,header.IsChecked==true);};
            PaintAmbientSettings(available,preview,options,header);
            dialog.ShowDialog();
        }

        static void PaintAmbientSettings(Panel controls,StackPanel preview,List<AmbientWidget> options,CheckBox header)
        {
            controls.Children.Clear();
            var title=PlannerLook.Heading("小组件",16);
            title.Margin=new Thickness(0,10,0,7);controls.Children.Add(title);
            var available=options.Concat(Enum.GetValues(typeof(AmbientWidget)).Cast<AmbientWidget>()
                .Where(kind=>!options.Contains(kind))).ToArray();
            foreach(var kind in available)
            {
                var label=AmbientNames[(int)kind];
                var row=new DockPanel {MinHeight=34};
                var arrows=new StackPanel {Orientation=Orientation.Horizontal};
                var earlier=V.ActionIcon("\uE70E",label+" 向前",V.Accent,()=>MoveAmbientWidget(options,kind,-1,controls,preview,header));
                var later=V.ActionIcon("\uE70D",label+" 向后",V.Accent,()=>MoveAmbientWidget(options,kind,1,controls,preview,header));
                earlier.IsEnabled=options.IndexOf(kind)>0;
                later.IsEnabled=options.Contains(kind) && options.IndexOf(kind)<options.Count-1;
                earlier.Opacity=earlier.IsEnabled ? 1 : .30;later.Opacity=later.IsEnabled ? 1 : .30;
                arrows.Children.Add(earlier);arrows.Children.Add(later);
                DockPanel.SetDock(arrows,Dock.Right);row.Children.Add(arrows);
                var choose=PlannerLook.Check(label,options.Contains(kind));
                choose.Click+=delegate {
                    if(choose.IsChecked==true) options.Add(kind);else options.Remove(kind);
                    PaintAmbientSettings(controls,preview,options,header);
                };
                row.Children.Add(choose);controls.Children.Add(row);
            }
            PaintAmbientPreview(preview,options,header.IsChecked==true);
        }

        static void MoveAmbientWidget(List<AmbientWidget> options,AmbientWidget kind,int step,Panel controls,StackPanel preview,CheckBox header)
        {
            int index=options.IndexOf(kind),target=index+step;
            if(index<0 || target<0 || target>=options.Count) return;
            options.RemoveAt(index);options.Insert(target,kind);
            PaintAmbientSettings(controls,preview,options,header);
        }

        static void PaintAmbientPreview(StackPanel panel,List<AmbientWidget> options,bool showClock)
        {
            panel.Children.Clear();
            if(showClock)
            {
                var clock=V.Text("21:08",45,"#F2F4FB");
                clock.FontFamily=V.Display;clock.FontWeight=FontWeights.SemiBold;clock.HorizontalAlignment=HorizontalAlignment.Center;
                var day=V.Text("12 月 1 日  星期二",13,"#B2C0D4");day.HorizontalAlignment=HorizontalAlignment.Center;
                day.Margin=new Thickness(0,0,0,14);panel.Children.Add(clock);panel.Children.Add(day);
            }
            if(options.Count!=0)
            {
                panel.Children.Add(AmbientRows(options,83,6,kind=>{
                    var stack=new StackPanel {VerticalAlignment=VerticalAlignment.Center};
                    var icon=V.Icon(AmbientIcons[(int)kind],16,"#AFCDFF");stack.Children.Add(icon);
                    var name=V.Text(AmbientNames[(int)kind],11,"#DDE9F9");name.HorizontalAlignment=HorizontalAlignment.Center;
                    name.Margin=new Thickness(0,6,0,1);stack.Children.Add(name);
                    var example=V.Text(AmbientExamples[(int)kind],10,"#A5B4CA");
                    example.HorizontalAlignment=HorizontalAlignment.Center;stack.Children.Add(example);
                    var square=V.Box(stack,"#121A27",10,4);
                    return square;
                }));
            }
            if(!showClock && options.Count==0) panel.Children.Add(V.Text("无显示内容",13,"#A5B4CA"));
        }
        static StackPanel AmbientRows(IEnumerable<AmbientWidget> widgets,double edge,double gap,Func<AmbientWidget,FrameworkElement> create)
        {
            var rows=new StackPanel {HorizontalAlignment=HorizontalAlignment.Center};
            StackPanel row=null;
            int filled=0;
            foreach(var kind in widgets)
            {
                int span=kind==AmbientWidget.Apps || kind==AmbientWidget.Notices ? 2 : 1;
                if(row==null || filled+span>4)
                {
                    row=new StackPanel {Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Center};
                    rows.Children.Add(row);filled=0;
                }
                var card=create(kind);
                card.Height=edge;card.Width=span*edge+(span-1)*gap;card.Margin=new Thickness(gap/2);
                row.Children.Add(card);filled+=span;
            }
            return rows;
        }
    }
}
