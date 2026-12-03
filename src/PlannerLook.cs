using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;

namespace DeskForma
{
    static class PlannerLook
    {
        public const string Blue="#416897", Coral="#9B4C36", Gold="#946315", Green="#38755E";
        static ControlTemplate checkbox;

        public static TextBlock Heading(string text,double size=16)
        {
            var label=V.Text(text,size,V.Ink);
            label.FontFamily=V.Display;label.FontWeight=FontWeights.SemiBold;return label;
        }
        public static Border Surface(UIElement child,string fill="#FFFFFF",double padding=12)
        {
            var card=V.Box(child,fill,13,padding);
            card.BorderBrush=V.Brush(V.Line);card.BorderThickness=new Thickness(1);return card;
        }
        public static ScrollViewer Scroll(FrameworkElement child)
        {
            var scroll=new ScrollViewer {Content=child,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled};
            V.CompactScrollbars(scroll,DeskTheme.For(ThemeId.Fog));
            return scroll;
        }
        public static void Split(Grid grid,UIElement left,UIElement right,double leftWeight,double rightWeight)
        {
            grid.ColumnDefinitions.Add(new ColumnDefinition {Width=new GridLength(leftWeight,GridUnitType.Star)});
            grid.ColumnDefinitions.Add(new ColumnDefinition {Width=new GridLength(12)});
            grid.ColumnDefinitions.Add(new ColumnDefinition {Width=new GridLength(rightWeight,GridUnitType.Star)});
            grid.Children.Add(left);Grid.SetColumn(right,2);grid.Children.Add(right);
        }
        public static Grid Search(string hint,out TextBox input,string symbol="\uE721")
        {
            var grid=new Grid();
            var field=V.Input("");input=field;field.MinHeight=36;field.Padding=new Thickness(32,0,9,0);
            field.VerticalContentAlignment=VerticalAlignment.Center;
            System.Windows.Automation.AutomationProperties.SetName(field,hint);
            grid.Children.Add(field);
            var icon=V.Icon(symbol,13,V.Accent);icon.Margin=new Thickness(10,0,0,0);
            icon.HorizontalAlignment=HorizontalAlignment.Left;icon.IsHitTestVisible=false;grid.Children.Add(icon);
            var prompt=V.Text(hint,13,V.Soft);prompt.Margin=new Thickness(32,0,9,0);
            prompt.IsHitTestVisible=false;grid.Children.Add(prompt);
            Action updatePrompt=()=>prompt.Visibility=field.Text.Length==0 && !field.IsKeyboardFocusWithin
                ? Visibility.Visible : Visibility.Collapsed;
            field.TextChanged+=delegate {updatePrompt();};
            field.IsKeyboardFocusWithinChanged+=delegate {updatePrompt();};
            return grid;
        }
        public static CheckBox Check(string label,bool on)
        {
            if(checkbox==null) checkbox=(ControlTemplate)XamlReader.Parse(@"<ControlTemplate TargetType='CheckBox'
                xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'
                xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'>
                <DockPanel Background='Transparent' MinHeight='20'>
                    <Border x:Name='Box' Width='15' Height='15' CornerRadius='4' BorderThickness='1'
                        BorderBrush='#A29ABD' Background='White' Margin='0,0,6,0'>
                        <Path x:Name='Mark' Width='9' Height='7' Stretch='Uniform' Stroke='White'
                            StrokeThickness='1.6' Data='M0,3 L3,6 8,1' Visibility='Collapsed'/>
                    </Border>
                    <ContentPresenter VerticalAlignment='Center'/>
                </DockPanel>
                <ControlTemplate.Triggers>
                    <Trigger Property='IsChecked' Value='True'>
                        <Setter TargetName='Box' Property='Background' Value='#5142A9'/>
                        <Setter TargetName='Box' Property='BorderBrush' Value='#5142A9'/>
                        <Setter TargetName='Mark' Property='Visibility' Value='Visible'/>
                    </Trigger>
                    <Trigger Property='IsMouseOver' Value='True'>
                        <Setter TargetName='Box' Property='BorderBrush' Value='#5142A9'/>
                    </Trigger>
                </ControlTemplate.Triggers>
                </ControlTemplate>");
            return new CheckBox {Content=label,IsChecked=on,Foreground=V.Brush(V.Ink),VerticalAlignment=VerticalAlignment.Center,
                Margin=new Thickness(0,5,8,5),Template=checkbox};
        }
        public static DateField Date(string name,DateTime date,bool allowEmpty=true)
        {
            return new DateField(name,date,allowEmpty);
        }
    }
}
