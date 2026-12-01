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
            var dialog=V.Dialog("组件设置",440,565,out panel);
            var preview=new DockPanel {Margin=new Thickness(0,0,0,13),Height=62};
            V.DockTop(preview,V.Header(Tile.Title,Catalog.Symbol(Tile.Kind),V.Paper,null));
            var detail=V.Text("外观预览",12,"#C7C3E1");preview.Children.Add(detail);
            var swatch=new Grid {Background=V.Brush("#DCD9F0")};
            var sample=V.Box(null,V.Panel,12,0);
            swatch.Children.Add(sample);
            preview.Margin=new Thickness(10,2,10,13);swatch.Children.Add(preview);
            var frame=V.Box(swatch,"#DCD9F0",12,0);
            frame.SizeChanged+=(s,e)=>frame.Clip=new RectangleGeometry(new Rect(0,0,frame.ActualWidth,frame.ActualHeight),12,12);
            panel.Children.Add(frame);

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
            percentage.MinWidth=48;percentage.TextAlignment=TextAlignment.Right;
            DockPanel.SetDock(percentage,Dock.Right);level.Children.Add(percentage);
            var opacity=V.Slider(25,100,Math.Max(25,Math.Min(100,DeskTheme.For(layout,Tile).CardOpacity(Tile))),"背景不透明度");
            level.Children.Add(opacity);
            V.Field(panel,"背景不透明度",level);
            var follow=new CheckBox {Content="使用主题的不透明度",Foreground=V.Brush(V.Ink),
                IsChecked=!Tile.CustomOpacity && Tile.Opacity==96,Margin=new Thickness(0,6,0,0)};
            panel.Children.Add(follow);

            var locked=new CheckBox {Content="锁定组件位置和尺寸",Foreground=V.Brush(V.Ink),
                IsChecked=Tile.Locked,Margin=new Thickness(0,10,0,0)};
            panel.Children.Add(locked);

            Action update=()=>{
                var selected=DeskTheme.For(themes.SelectedIndex<=0 ? layout.Theme : (ThemeId)themes.SelectedIndex);
                sample.Background=V.Brush(selected.Card);
                int amount=follow.IsChecked==true ? selected.Opacity : (int)opacity.Value;
                opacity.IsEnabled=follow.IsChecked!=true;
                if(follow.IsChecked==true && opacity.Value!=amount) opacity.Value=amount;
                detail.Foreground=V.Brush(selected.Muted);
                preview.Children.RemoveAt(0);
                var header=V.Header(String.IsNullOrWhiteSpace(name.Text) ? Tile.Title : name.Text,Catalog.Symbol(Tile.Kind),selected.Ink,null);
                DockPanel.SetDock(header,Dock.Top);preview.Children.Insert(0,header);
                sample.Opacity=amount/100.0;
                percentage.Text=amount+"%";
            };
            name.TextChanged+=delegate {update();};
            themes.SelectionChanged+=delegate {update();};
            opacity.ValueChanged+=delegate {update();};
            follow.Checked+=delegate {update();};
            follow.Unchecked+=delegate {update();};
            update();

            var actions=V.Actions();panel.Children.Add(actions);
            actions.Children.Add(V.FormButton("取消",dialog.Close,false));
            var save=V.FormButton("保存",()=>{
                if(String.IsNullOrWhiteSpace(name.Text)) {name.Focus();return;}
                Tile.Title=name.Text.Trim();Tile.Alternate=false;Tile.Theme=(ThemeId)themes.SelectedIndex;
                Tile.CustomOpacity=follow.IsChecked!=true;Tile.Opacity=Tile.CustomOpacity ? (int)opacity.Value : 96;
                Tile.Locked=locked.IsChecked==true;Window.Title="桌构 · "+Tile.Title;
                studio.Changed();Draw();dialog.DialogResult=true;
            },true);
            save.IsDefault=true;actions.Children.Add(save);
            dialog.ShowDialog();
        }
    }
}
