using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace DeskForma
{
    sealed partial class TileWindow
    {
        void Settings()
        {
            StackPanel panel;
            double height=Tile.Kind==Kind.Clock ? 630 : Tile.Kind==Kind.Folder ? 595 : 565;
            var dialog=V.Dialog("组件设置",440,height,out panel);
            var position=studio.Grid.Beside(new Rect(Window.Left,Window.Top,Window.Width,Window.Height),new Size(dialog.Width,dialog.Height));
            dialog.WindowStartupLocation=WindowStartupLocation.Manual;dialog.Left=position.X;dialog.Top=position.Y;
            var swatch=new Grid {Height=76};
            var sample=V.Box(null,V.Panel,12,0);
            sample.Margin=new Thickness(8);sample.BorderThickness=new Thickness(1);
            swatch.Children.Add(sample);
            var title=V.Text("",15,V.Paper);title.FontWeight=FontWeights.SemiBold;
            var detail=V.Text("",12,V.Paper);
            var text=new StackPanel {VerticalAlignment=VerticalAlignment.Center};
            text.Children.Add(title);text.Children.Add(detail);
            var row=new DockPanel {Margin=new Thickness(20,0,20,0)};
            var icon=V.Box(null,V.Wash,8,7);
            icon.Width=34;icon.Height=34;icon.Margin=new Thickness(0,0,11,0);
            row.Children.Add(icon);row.Children.Add(text);swatch.Children.Add(row);
            var frame=V.Box(swatch,"#E6E6F2",12,0);
            frame.SizeChanged+=(s,e)=>frame.Clip=new RectangleGeometry(new Rect(0,0,frame.ActualWidth,frame.ActualHeight),12,12);
            V.Field(panel,"外观预览",frame);

            var name=V.Input(Tile.Title);
            V.Field(panel,"组件名称",name);
            var themes=V.Select("配色");
            var layout=studio.State.Current;
            themes.Items.Add("跟随桌面（"+DeskTheme.For(layout.Theme).Name+"）");
            foreach(var choice in DeskTheme.All) themes.Items.Add(choice.Name);
            var source=Tile.Theme==ThemeId.Inherit && Tile.Alternate ? ThemeId.Fog : Tile.Theme;
            themes.SelectedIndex=Enum.IsDefined(typeof(ThemeId),source) ? (int)source : 0;
            V.Field(panel,"配色",themes);

            var level=new DockPanel();
            var percentage=V.Text("",13,V.Accent);
            percentage.MinWidth=56;percentage.TextAlignment=TextAlignment.Right;
            DockPanel.SetDock(percentage,Dock.Right);level.Children.Add(percentage);
            var opacity=V.Slider(0,100,Math.Max(0,Math.Min(100,DeskTheme.For(layout,Tile).CardOpacity(Tile))),"背景不透明度",true);
            level.Children.Add(opacity);
            V.Field(panel,"背景不透明度",level);
            var follow=new CheckBox {Content="使用主题的不透明度",Foreground=V.Brush(V.Ink),
                IsChecked=!Tile.CustomOpacity && Tile.Opacity==96,Margin=new Thickness(0,6,0,0)};
            panel.Children.Add(follow);

            var locked=new CheckBox {Content="锁定组件位置和尺寸",Foreground=V.Brush(V.Ink),
                IsChecked=Tile.Locked,Margin=new Thickness(0,10,0,0)};
            panel.Children.Add(locked);
            var hideClock=SettingToggle("隐藏时钟标题和图标",Tile.HideClockHeader);
            var hideArt=SettingToggle("隐藏轨道装饰",Tile.HideClockArt);
            var hideNames=SettingToggle("隐藏文件夹图标名称",Tile.HideEntryNames);
            var showLunar=SettingToggle("在桌面月历显示农历与节日",Tile.ShowCalendarLunar);
            if(Tile.Kind==Kind.Clock)
            {
                panel.Children.Add(hideClock);panel.Children.Add(hideArt);
                panel.Children.Add(V.LineButton("天气设置…",ClockWeatherSettings));
            }
            if(Tile.Kind==Kind.Calendar) panel.Children.Add(showLunar);
            if(Tile.Kind==Kind.Folder)
            {
                panel.Children.Add(hideNames);
                panel.Children.Add(V.LineButton("文件夹来源与图标密度…",FolderSourceSettings));
            }

            DeskTheme previous=null;
            Action update=()=>{
                var selected=DeskTheme.For(themes.SelectedIndex<=0 ? layout.Theme : (ThemeId)themes.SelectedIndex);
                double amount=follow.IsChecked==true ? selected.Opacity : opacity.Value;
                opacity.IsEnabled=follow.IsChecked!=true;
                if(follow.IsChecked==true && opacity.Value!=amount) opacity.Value=amount;
                if(previous!=selected)
                {
                    bool light=selected.Id==ThemeId.Fog || selected.Id==ThemeId.Sand;
                    frame.Background=new LinearGradientBrush(V.Brush(light ? "#E0DCCF" : "#374250").Color,
                        V.Brush(light ? "#F9F9FE" : "#56566D").Color,22);
                    sample.Background=V.Brush(selected.Card);sample.BorderBrush=V.Brush(selected.Border);
                    title.Foreground=V.Brush(selected.Ink);detail.Foreground=V.Brush(selected.Muted);
                    icon.Background=V.Brush(selected.Tint);icon.Child=V.Icon(Catalog.Symbol(Tile.Kind),17,selected.Accent);
                    detail.Text=selected.Name;previous=selected;
                }
                title.Text=String.IsNullOrWhiteSpace(name.Text) ? Tile.Title : name.Text.Trim();
                sample.Opacity=amount/100.0;
                percentage.Text=amount.ToString("0.#")+"%";
                if(Tile.Kind==Kind.Clock) PreviewAppearance(selected,amount,hideClock.IsChecked==true,hideArt.IsChecked==true);
                else PreviewAppearance(selected,amount);
            };
            name.TextChanged+=delegate {update();};
            themes.SelectionChanged+=delegate {update();};
            opacity.ValueChanged+=delegate {update();};
            follow.Checked+=delegate {update();};
            follow.Unchecked+=delegate {update();};
            hideClock.Click+=delegate {update();};hideArt.Click+=delegate {update();};
            update();

            var actions=V.Actions();panel.Children.Add(actions);
            actions.Children.Add(V.FormButton("取消",dialog.Close,false));
            var save=V.FormButton("保存",()=>{
                if(String.IsNullOrWhiteSpace(name.Text)) {name.Focus();return;}
                Tile.Title=name.Text.Trim();Tile.Alternate=false;Tile.Theme=(ThemeId)themes.SelectedIndex;
                Tile.CustomOpacity=follow.IsChecked!=true;
                Tile.ExactOpacity=Tile.CustomOpacity ? opacity.Value : -1;
                Tile.Opacity=Tile.CustomOpacity ? (int)Math.Round(opacity.Value) : 96;
                Tile.Locked=locked.IsChecked==true;Window.Title="桌构 · "+Tile.Title;
                Tile.HideClockHeader=hideClock.IsChecked==true;Tile.HideClockArt=hideArt.IsChecked==true;
                Tile.HideEntryNames=hideNames.IsChecked==true;
                Tile.ShowCalendarLunar=showLunar.IsChecked==true;
                studio.Changed();dialog.DialogResult=true;
            },true);
            save.IsDefault=true;actions.Children.Add(save);
            bool saved;
            try {saved=dialog.ShowDialog()==true;}
            finally {ClearAppearancePreview();}
            if(saved) Draw();
        }
        static CheckBox SettingToggle(string label,bool value)
        {
            return new CheckBox {Content=label,IsChecked=value,Foreground=V.Brush(V.Ink),Margin=new Thickness(0,8,0,0)};
        }
    }
}
