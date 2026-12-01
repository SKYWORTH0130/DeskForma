using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace DeskForma
{
    sealed class DeskTheme
    {
        public readonly ThemeId Id;
        public readonly string Name, Card, Dock, Ink, Muted, Accent, OnAccent, Border, Tint;
        public readonly int Opacity;
        public DeskTheme(ThemeId id,string name,string card,string dock,string ink,string muted,string accent,
            string onAccent,string border,string tint,int opacity = 96)
        {
            Id=id; Name=name; Card=card; Dock=dock; Ink=ink; Muted=muted; Accent=accent;
            OnAccent=onAccent; Border=border; Tint=tint; Opacity=opacity;
        }
        public double CardOpacity(Tile tile)
        {
            if(tile.Opacity==96 && !tile.CustomOpacity) return Opacity;
            return tile.ExactOpacity>=0 ? tile.ExactOpacity : tile.Opacity;
        }

        public static readonly DeskTheme[] All =
        {
            new DeskTheme(ThemeId.Night,"夜幕","#202235","#1C1E30","#F4F4FC","#BCBBD5","#BDB5FF","#202238","#464760","#25A399FF"),
            new DeskTheme(ThemeId.Fog,"雾白","#F7F8FA","#F5F6F8","#27354B","#526078","#3F5C87","#FFFFFF","#C6D0DD","#18415F90"),
            new DeskTheme(ThemeId.Moss,"苔原","#203431","#1D302E","#EFF8F1","#B6CCBE","#BFE2B3","#193422","#4A685D","#28A9DBB4"),
            new DeskTheme(ThemeId.Sand,"暖砂","#F5EADB","#F8ECDE","#49372B","#6E5345","#895033","#FFF7EE","#CDB29C","#1A9D623C"),
            new DeskTheme(ThemeId.Glass,"墨玻璃","#151C26","#181F29","#F2F6FC","#C8D3E0","#AED6F2","#152D40","#7896AD","#32B1D6F4",68)
        };
        public static DeskTheme For(ThemeId id) { return All.FirstOrDefault(t=>t.Id==id) ?? All[0]; }
        public static DeskTheme For(Layout layout,Tile tile)
        {
            return For(tile.Theme!=ThemeId.Inherit ? tile.Theme : tile.Alternate ? ThemeId.Fog : layout.Theme);
        }
    }

    sealed partial class Studio
    {
        public void ThemePicker()
        {
            StackPanel panel;
            var dialog=V.Dialog("桌面主题",468,527,out panel);
            var tip=V.Text("应用到当前布局中跟随桌面的组件。",13,V.Soft);
            tip.Margin=new Thickness(0,0,0,8);panel.Children.Add(tip);
            panel.Children.Add(V.LineButton("圆角与图标密度…",LayoutAppearance));
            foreach(var theme in DeskTheme.All)
            {
                var row=new DockPanel {Width=374};
                var colors=new StackPanel {Orientation=Orientation.Horizontal};
                foreach(var color in new[]{theme.Accent,theme.Border})
                {
                    var dot=V.Box(null,color,4,0);dot.Width=11;dot.Height=11;dot.Margin=new Thickness(3,0,0,0);colors.Children.Add(dot);
                }
                DockPanel.SetDock(colors,Dock.Right);row.Children.Add(colors);
                var label=V.Text(theme.Name+(theme.Id==State.Current.Theme ? "   ✓" : ""),14,theme.Ink);
                label.FontWeight=FontWeights.SemiBold;row.Children.Add(label);
                var button=V.Button(row,()=>{
                    ApplyTheme(theme.Id);dialog.Close();
                },theme.Name,theme.Card);
                button.MinHeight=46;button.Margin=new Thickness(0,3,0,3);
                panel.Children.Add(button);
            }
            dialog.ShowDialog();
        }
        internal void ApplyTheme(ThemeId theme)
        {
            State.Current.Theme=theme;
            foreach(var tile in tiles) tile.Draw();
            UpdateDock();Changed();
        }
        void LayoutAppearance()
        {
            StackPanel panel;
            var dialog=V.Dialog("圆角与图标密度",446,462,out panel);
            var layout=State.Current;
            var theme=DeskTheme.For(layout.Theme);
            var sample=V.Box(null,theme.Card,layout.CardRadius,12);
            sample.Width=264;sample.Height=93;sample.BorderBrush=V.Brush(theme.Border);sample.BorderThickness=new Thickness(1);
            panel.Children.Add(sample);
            var radius=V.Slider(0,36,layout.CardRadius,"卡片圆角",true);
            var density=V.Slider(0,100,layout.FolderDensity,"图标密度",true);
            var radiusValue=V.Text("",13,V.Accent);
            var densityValue=V.Text("",13,V.Accent);
            V.Field(panel,"卡片圆角",radius);panel.Children.Add(radiusValue);
            V.Field(panel,"文件夹默认密度",density);panel.Children.Add(densityValue);
            Action preview=()=>{
                radiusValue.Text=radius.Value.ToString("0.#")+" DIP";
                densityValue.Text=density.Value.ToString("0")+"%   舒展 → 紧凑";
                sample.CornerRadius=new CornerRadius(radius.Value);
                int columns=(int)(232/(70-28*density.Value/100));
                var icons=new System.Windows.Controls.Primitives.UniformGrid {Columns=columns,Rows=1};
                for(int i=0;i<columns;i++)
                    icons.Children.Add(V.Icon(i%2==0 ? "\uE8B7" : "\uE7F4",39-10*density.Value/100,theme.Accent));
                sample.Child=icons;
            };
            radius.ValueChanged+=delegate {preview();};density.ValueChanged+=delegate {preview();};preview();
            var actions=V.Actions();panel.Children.Add(actions);
            actions.Children.Add(V.FormButton("取消",dialog.Close,false));
            actions.Children.Add(V.FormButton("应用",()=>{
                layout.CardRadius=radius.Value;layout.FolderDensity=density.Value;
                foreach(var tile in tiles) tile.Draw();
                Changed();dialog.DialogResult=true;
            },true));
            dialog.ShowDialog();
        }
    }
}
