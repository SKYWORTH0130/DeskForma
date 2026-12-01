using System;
using System.Windows;
using System.Windows.Controls;

namespace DeskForma
{
    sealed partial class Studio
    {
        Window welcome;

        void ShowWelcome()
        {
            if (quitting) return;
            if (welcome!=null) { welcome.Activate(); return; }
            StackPanel body;
            var area=SystemParameters.WorkArea;
            var dialog=V.Dialog("开始使用桌构",Math.Min(526,area.Width-24),Math.Min(540,area.Height-24),out body);
            welcome=dialog;

            AddWelcomeStep(body,"\uE70F","编辑桌面",
                "按 Ctrl+Alt+D，或长按任意卡片的空白处进入编辑。拖动卡片上沿可移动，拖右下角可调整大小。");
            AddWelcomeStep(body,"\uE8B7","收起桌面文件",
                "右键大文件夹，选「启用真实收纳」，再把桌面文件、文件夹或快捷方式拖进去。默认会移动原件，可右键收纳项选「移回桌面」。");
            AddWelcomeStep(body,"\uE76B","滑到纯壁纸页",
                "按住桌面底部中央的小栏向左拖，松手进入纯壁纸页。想回到组件页时，按住同一个小栏向右拖。");
            AddWelcomeStep(body,"\uE753","设置时钟天气",
                "右键时钟卡片，打开「天气设置」，开启「在时钟显示天气」。在「显示城市」中选择城市，也可以先搜索，最后点「保存」。");

            var done=V.LineButton("开始使用",dialog.Close);
            done.HorizontalAlignment=HorizontalAlignment.Right;
            done.MinWidth=104;
            body.Children.Add(done);
            dialog.Closed+=(s,e)=>{
                welcome=null;
                if (!quitting && State.WelcomePending)
                {
                    State.WelcomePending=false;
                    Changed();
                }
            };
            dialog.Show();
        }

        static void AddWelcomeStep(StackPanel body,string glyph,string title,string description)
        {
            var row=new DockPanel();
            var icon=V.Box(V.Icon(glyph,16,V.Accent),V.Quiet,8,8);
            icon.VerticalAlignment=VerticalAlignment.Top;
            icon.Margin=new Thickness(0,0,12,0);
            row.Children.Add(icon);
            var content=new StackPanel();
            var heading=V.Text(title,16,V.Ink);
            heading.FontWeight=FontWeights.SemiBold;
            var detail=V.Text(description,14,V.Soft);
            detail.TextWrapping=TextWrapping.Wrap;
            detail.Margin=new Thickness(0,4,0,0);
            content.Children.Add(heading);
            content.Children.Add(detail);
            row.Children.Add(content);
            var card=V.Box(row,"#FFFFFF",12,11);
            card.Margin=new Thickness(0,0,0,8);
            card.BorderBrush=V.Brush(V.Line);
            card.BorderThickness=new Thickness(1);
            body.Children.Add(card);
        }
    }
}
