using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Markup;
using System.Linq;

namespace DeskForma
{
    static class V
    {
        public const string Ink = "#202238", Paper = "#F4F4FC", Mint = "#BDB5FF", Soft = "#5B5D76";
        public const string Panel = "#202235", Accent = "#5142A9", Line = "#DAD9EC", Quiet = "#EAE8F7", Wash = "#18A399FF";
        public static readonly FontFamily UI = new FontFamily("Segoe UI Variable Text, Segoe UI, Microsoft YaHei UI");
        public static readonly FontFamily Display = new FontFamily("Segoe UI Variable Display, Segoe UI, Microsoft YaHei UI");
        public static readonly FontFamily TimerDigits = new FontFamily("Cascadia Mono, Consolas");
        static readonly Dictionary<string,SolidColorBrush> palette = new Dictionary<string,SolidColorBrush>();
        static ControlTemplate buttonTemplate;
        public static void SetTextRendering(DependencyObject scope)
        {
            TextOptions.SetTextFormattingMode(scope,TextFormattingMode.Display);
            TextOptions.SetTextRenderingMode(scope,TextRenderingMode.Grayscale);
        }
        public static SolidColorBrush Brush(string color)
        {
            SolidColorBrush brush;
            if (!palette.TryGetValue(color,out brush))
            {
                brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(color));
                brush.Freeze(); palette.Add(color,brush);
            }
            return brush;
        }
        public static TextBlock Text(string value, double size, string ink)
        {
            return new TextBlock { Text = value, FontFamily = UI, FontSize = size, Foreground = Brush(ink),
                VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
        }
        public static FrameworkElement Icon(string symbol, double size, string ink)
        {
            if(symbol=="\uE917" || symbol=="\uE8B7")
            {
                var drawing=symbol=="\uE917" ? "M 10,2 A 8,8 0 1 1 9.99,2 Z M 10,5 L 10,10 13,12"
                    : "M 2,6 L 2,17 18,17 18,6 10,6 8,3 2,3 Z";
                return new Path {Data=Geometry.Parse(drawing),Stroke=Brush(ink),StrokeThickness=1.35,
                    Stretch=Stretch.Uniform,Width=size,Height=size,HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center};
            }
            var text = Text(symbol, size, ink);
            text.FontFamily = new FontFamily("Segoe MDL2 Assets"); text.HorizontalAlignment = HorizontalAlignment.Center;
            return text;
        }
        public static Border Box(UIElement child, string fill, double radius, double pad)
        {
            return new Border { Child = child, Background = Brush(fill), CornerRadius = new CornerRadius(radius), Padding = new Thickness(pad) };
        }
        static ControlTemplate ButtonTemplate()
        {
            if (buttonTemplate != null) return buttonTemplate;
            var frame = new FrameworkElementFactory(typeof(Border));
            frame.SetValue(Border.CornerRadiusProperty, new CornerRadius(9));
            frame.SetBinding(Border.BackgroundProperty, new System.Windows.Data.Binding("Background") {
                RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent) });
            var label = new FrameworkElementFactory(typeof(ContentPresenter));
            label.SetBinding(FrameworkElement.MarginProperty,new System.Windows.Data.Binding("Padding") {
                RelativeSource=new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent) });
            label.SetBinding(FrameworkElement.HorizontalAlignmentProperty,new System.Windows.Data.Binding("HorizontalContentAlignment") {
                RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent) });
            label.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            var layers=new FrameworkElementFactory(typeof(Grid));
            var highlight=new FrameworkElementFactory(typeof(Border),"Highlight");
            highlight.SetValue(Border.CornerRadiusProperty,new CornerRadius(9));
            highlight.SetValue(UIElement.OpacityProperty,0.0);
            highlight.SetBinding(Border.BackgroundProperty,new System.Windows.Data.Binding("Tag") {
                RelativeSource=new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent) });
            layers.AppendChild(highlight);layers.AppendChild(label);frame.AppendChild(layers);
            var template = new ControlTemplate(typeof(Button)) { VisualTree = frame };
            var hover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
            hover.Setters.Add(new Setter(UIElement.OpacityProperty,1.0,"Highlight"));
            template.Triggers.Add(hover);
            var pressed = new Trigger { Property = System.Windows.Controls.Primitives.ButtonBase.IsPressedProperty, Value = true };
            pressed.Setters.Add(new Setter(UIElement.OpacityProperty,.75)); template.Triggers.Add(pressed);
            buttonTemplate = template;
            return template;
        }
        public static Button Button(object content, Action click, string hint, string fill = "#00000000",string hover = "#33878A9D")
        {
            var button = new Button { Content = content, Background = Brush(fill), Template = ButtonTemplate(), Cursor = Cursors.Hand,
                ToolTip = hint, FontFamily = UI, MinHeight = 26, Padding=new Thickness(6,3,6,3),
                HorizontalContentAlignment=HorizontalAlignment.Center,Tag=Brush(hover) };
            System.Windows.Automation.AutomationProperties.SetName(button, hint);
            button.Click += delegate { click(); }; return button;
        }
        public static Button ActionIcon(string symbol, string hint, string ink, Action click)
        {
            return Button(Icon(symbol, 14, ink), click, hint);
        }
        public static Point ScreenPointer(Window window)
        {
            var position=System.Windows.Forms.Cursor.Position;
            return PresentationSource.FromVisual(window).CompositionTarget.TransformFromDevice.Transform(new Point(position.X,position.Y));
        }
        public static Thumb Handle(string label,DeskTheme theme,double width,double height,Cursor cursor,bool corner=false)
        {
            var frame=new FrameworkElementFactory(typeof(Border));
            frame.SetValue(Border.CornerRadiusProperty,new CornerRadius(6));
            frame.SetValue(Border.BackgroundProperty,Brush("#00000000"));
            var glyph=new FrameworkElementFactory(typeof(Path));
            glyph.SetValue(Path.DataProperty,Geometry.Parse(corner ? "M 1,8 L 8,1 M 5,8 L 8,5" : "M 0,0 L 11,0 M 0,4 L 11,4"));
            glyph.SetValue(Path.StrokeProperty,Brush(theme.Accent));
            glyph.SetValue(Path.StrokeThicknessProperty,1.5);
            glyph.SetValue(FrameworkElement.HorizontalAlignmentProperty,HorizontalAlignment.Center);
            glyph.SetValue(FrameworkElement.VerticalAlignmentProperty,VerticalAlignment.Center);
            frame.AppendChild(glyph);
            var template=new ControlTemplate(typeof(Thumb)) {VisualTree=frame};
            var hover=new Trigger {Property=UIElement.IsMouseOverProperty,Value=true};
            hover.Setters.Add(new Setter(Control.BackgroundProperty,Brush(theme.Tint)));
            frame.SetBinding(Border.BackgroundProperty,new System.Windows.Data.Binding("Background") {
                RelativeSource=new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent) });
            template.Triggers.Add(hover);
            var handle=new Thumb {Width=width,Height=height,Template=template,Background=Brush("#00000000"),Cursor=cursor,ToolTip=label};
            System.Windows.Automation.AutomationProperties.SetName(handle,label);
            return handle;
        }
        public static void DockTop(DockPanel dock, UIElement child)
        {
            DockPanel.SetDock(child, Dock.Top); dock.Children.Add(child);
        }
        public static void DockBottom(DockPanel dock, UIElement child)
        {
            DockPanel.SetDock(child, Dock.Bottom); dock.Children.Add(child);
        }
        static ControlTemplate compactScrollbar;
        public static void CompactScrollbars(FrameworkElement container,DeskTheme theme)
        {
            if(compactScrollbar==null) compactScrollbar=Template<ControlTemplate>(@"<ControlTemplate TargetType='ScrollBar'>
                <Border Background='Transparent' Padding='1,2'>
                    <Track x:Name='PART_Track' IsDirectionReversed='True'>
                        <Track.DecreaseRepeatButton><RepeatButton Command='ScrollBar.PageUpCommand' Focusable='False'>
                            <RepeatButton.Template><ControlTemplate TargetType='RepeatButton'><Border Background='Transparent'/></ControlTemplate></RepeatButton.Template>
                        </RepeatButton></Track.DecreaseRepeatButton>
                        <Track.Thumb><Thumb MinHeight='12'>
                            <Thumb.Template><ControlTemplate TargetType='Thumb'>
                                <Border Width='3' HorizontalAlignment='Center' CornerRadius='2' Opacity='.7' Background='{Binding Foreground, RelativeSource={RelativeSource AncestorType=ScrollBar}}'/>
                            </ControlTemplate></Thumb.Template>
                        </Thumb></Track.Thumb>
                        <Track.IncreaseRepeatButton><RepeatButton Command='ScrollBar.PageDownCommand' Focusable='False'>
                            <RepeatButton.Template><ControlTemplate TargetType='RepeatButton'><Border Background='Transparent'/></ControlTemplate></RepeatButton.Template>
                        </RepeatButton></Track.IncreaseRepeatButton>
                    </Track>
                </Border></ControlTemplate>");
            var style=new Style(typeof(ScrollBar));
            style.Setters.Add(new Setter(FrameworkElement.WidthProperty,6.0));
            style.Setters.Add(new Setter(UIElement.OpacityProperty,0.0));
            style.Setters.Add(new Setter(Control.ForegroundProperty,Brush(theme.Muted)));
            style.Setters.Add(new Setter(Control.TemplateProperty,compactScrollbar));
            foreach(var property in new[]{"IsMouseOver","IsKeyboardFocusWithin"})
            {
                var visible=new DataTrigger {Binding=new System.Windows.Data.Binding(property) {
                    RelativeSource=new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.FindAncestor,typeof(ScrollViewer),1)
                },Value=true};
                visible.Setters.Add(new Setter(UIElement.OpacityProperty,1.0));
                style.Triggers.Add(visible);
            }
            container.Resources[SystemParameters.VerticalScrollBarWidthKey]=6.0;
            container.Resources[typeof(ScrollBar)]=style;
        }
        public static DockPanel Header(string title, string symbol, string ink, UIElement action,DeskTheme theme=null)
        {
            var head = new DockPanel { Margin = new Thickness(0, 0, 0, 8), Height = 25 };
            var chip = Box(Icon(symbol, 13,theme==null ? ink : theme.Accent),theme==null ? Wash : theme.Tint,7,5);
            chip.Width=24; chip.Height=24; chip.Margin=new Thickness(0,0,8,0); head.Children.Add(chip);
            if (action != null) { DockPanel.SetDock(action, Dock.Right); head.Children.Add(action); }
            var name = Text(title, 15, ink); name.FontWeight = FontWeights.SemiBold; head.Children.Add(name);
            return head;
        }
        static T Template<T>(string markup)
        {
            return (T)XamlReader.Parse(markup.Replace("<ControlTemplate ","<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' "));
        }
        static ControlTemplate popover, compactPopover, menuRow, compactMenuRow, input, select, slider;
        public static ContextMenu Menu(DeskTheme theme=null, bool compact=false)
        {
            const string markup=@"<ControlTemplate TargetType='ContextMenu'>
                <Border Margin='3,3,5,6' Padding='6' CornerRadius='14' Background='{TemplateBinding Background}' BorderBrush='{TemplateBinding BorderBrush}' BorderThickness='1'>
                    <Border.Effect><DropShadowEffect Color='#212238' BlurRadius='12' ShadowDepth='2' Opacity='.22'/></Border.Effect>
                    <ScrollViewer VerticalScrollBarVisibility='Auto' HorizontalScrollBarVisibility='Disabled'><ItemsPresenter/></ScrollViewer>
                </Border></ControlTemplate>";
            if(popover==null) popover=Template<ControlTemplate>(markup);
            if(compact && compactPopover==null) compactPopover=Template<ControlTemplate>(markup.Replace("'Auto'", "'Hidden'"));
            var menu=new ContextMenu {FontFamily=UI,FontSize=14,Template=compact ? compactPopover : popover,MinWidth=180,
                MaxHeight=compact ? 650 : 520,StaysOpen=false,HasDropShadow=false,OverridesDefaultStyle=true, Background=Brush(theme==null ? "#F8F7FF" : theme.Dock),
                BorderBrush=Brush(theme==null ? Line : theme.Border),Foreground=Brush(theme==null ? Ink : theme.Ink),
                Tag=Brush(theme==null ? "#EAE6FE" : theme.Tint) };
            SetTextRendering(menu);return menu;
        }
        public static void Item(ContextMenu menu, string name, Action click)
        {
            const string markup=@"<ControlTemplate TargetType='MenuItem'>
                <Border x:Name='Row' CornerRadius='8' Padding='12,7' Background='Transparent'>
                    <ContentPresenter ContentSource='Header' RecognizesAccessKey='True'/>
                </Border><ControlTemplate.Triggers>
                    <Trigger Property='IsHighlighted' Value='True'><Setter TargetName='Row' Property='Background' Value='{Binding Tag, RelativeSource={RelativeSource TemplatedParent}}'/></Trigger>
                    <Trigger Property='IsEnabled' Value='False'><Setter Property='Opacity' Value='.48'/></Trigger>
                </ControlTemplate.Triggers></ControlTemplate>";
            if(menuRow==null) menuRow=Template<ControlTemplate>(markup);
            bool compact=compactPopover!=null && menu.Template==compactPopover;
            if(compact && compactMenuRow==null) compactMenuRow=Template<ControlTemplate>(markup.Replace("12,7","12,4"));
            var item = new MenuItem { Header = name, Foreground=menu.Foreground, Template=compact ? compactMenuRow : menuRow,Tag=menu.Tag };
            item.Click += delegate { click(); }; menu.Items.Add(item);
        }
        public static void Pop(ContextMenu menu)
        {
            menu.Placement = System.Windows.Controls.Primitives.PlacementMode.MousePoint;
            menu.IsOpen = true;
        }
        public static TextBox Input(string value, bool lines = false)
        {
            if(input==null) input=Template<ControlTemplate>(@"<ControlTemplate TargetType='TextBox'>
                <Border x:Name='Frame' CornerRadius='9' Background='{TemplateBinding Background}' BorderBrush='{TemplateBinding BorderBrush}'
                    BorderThickness='{TemplateBinding BorderThickness}'>
                    <ScrollViewer x:Name='PART_ContentHost' Margin='{TemplateBinding Padding}' Focusable='False'
                        VerticalAlignment='{TemplateBinding VerticalContentAlignment}'/>
                </Border><ControlTemplate.Triggers>
                    <MultiTrigger><MultiTrigger.Conditions><Condition Property='IsKeyboardFocusWithin' Value='True'/>
                    <Condition Property='Tag' Value='Field'/></MultiTrigger.Conditions>
                    <Setter TargetName='Frame' Property='BorderBrush' Value='#7563D9'/></MultiTrigger>
                </ControlTemplate.Triggers></ControlTemplate>");
            return new TextBox { Text = value, AcceptsReturn = lines, TextWrapping = lines ? TextWrapping.Wrap : TextWrapping.NoWrap,
                FontFamily = UI, FontSize = 15, Padding = new Thickness(11,8,11,8), Background = Brush("#FFFFFF"), Foreground = Brush(Ink),
                BorderBrush = Brush(Line), BorderThickness = new Thickness(1), Template=input, Tag="Field",
                VerticalContentAlignment = lines ? VerticalAlignment.Stretch : VerticalAlignment.Center,
                VerticalScrollBarVisibility = lines ? ScrollBarVisibility.Auto : ScrollBarVisibility.Hidden };
        }
        public static Window Dialog(string title, double width, double height, out StackPanel body)
        {
            DockPanel frame;
            var dialog=DialogFrame(title,width,height,out frame);
            body=new StackPanel();
            frame.Children.Add(new ScrollViewer {Content=body,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled});
            return dialog;
        }
        public static Window PlannerWindow(string title,double width,double height,out Grid canvas)
        {
            DockPanel frame;
            var area=SystemParameters.WorkArea;
            var dialog=DialogFrame(title,Math.Min(width,area.Width-28),Math.Min(height,area.Height-24),out frame);
            canvas=new Grid();frame.Children.Add(canvas);
            return dialog;
        }
        static Window DialogFrame(string title,double width,double height,out DockPanel inner)
        {
            var host = new DockPanel();
            var owner=Application.Current.Windows.Cast<Window>().FirstOrDefault(w=>w.IsActive && w.Tag is DialogMarker);
            var dialog = StyledWindow(title + " · DeskForma",owner==null);
            dialog.ShowActivated=true;
            dialog.Width=width; dialog.Height=height;
            dialog.WindowStartupLocation=WindowStartupLocation.CenterScreen;
            if(owner!=null) {dialog.Owner=owner;dialog.WindowStartupLocation=WindowStartupLocation.CenterOwner;}
            dialog.Tag=new DialogMarker();
            var chrome=new DockPanel {Background=Brush("#E9E6FA")};
            var close=ActionIcon("\uE711","关闭窗口",Ink,dialog.Close);
            close.Width=38;close.Height=32;close.Margin=new Thickness(0,4,7,4);
            DockPanel.SetDock(close,Dock.Right);chrome.Children.Add(close);
            var mark=new StackPanel {Orientation=Orientation.Horizontal,Margin=new Thickness(17,0,8,0)};
            mark.Children.Add(new FormaMark(17,Accent));
            var word=Text("DeskForma",12,Accent);word.FontWeight=FontWeights.SemiBold;word.Margin=new Thickness(8,0,0,0);
            mark.Children.Add(word);chrome.Children.Add(mark);
            chrome.MouseLeftButtonDown += (s,e)=> {if(e.ButtonState==MouseButtonState.Pressed) dialog.DragMove();};
            DockTop(host,chrome);
            inner=new DockPanel {Margin=new Thickness(22,15,22,18)};
            var heading = Text(title, 25, Ink); heading.FontFamily=Display;heading.FontWeight=FontWeights.SemiBold;
            heading.Margin = new Thickness(0,0,0,13); DockTop(inner, heading);
            host.Children.Add(inner);
            var shell=Box(host,"#F8F7FF",16,0);
            shell.BorderBrush=Brush("#C9C6E3");shell.BorderThickness=new Thickness(1);
            shell.SizeChanged += (s,e)=> shell.Clip=new RectangleGeometry(new Rect(0,0,shell.ActualWidth,shell.ActualHeight),16,16);
            dialog.Content=shell;
            dialog.PreviewKeyDown += (s,e)=> {if(e.Key==Key.Escape) {e.Handled=true;dialog.Close();}};
            return dialog;
        }
        public static void ShowPage(Window window)
        {
            window.Owner=null;
            window.ShowInTaskbar=true;
            window.WindowStartupLocation=WindowStartupLocation.CenterScreen;
            window.Show();
        }
        sealed class DialogMarker {}
        public static Button LineButton(string title, Action action)
        {
            var b = Button(Text(title, 14, Accent), action, title, Quiet); b.MinHeight = 36; b.Margin = new Thickness(0,5,0,5); return b;
        }
        public static ComboBox Select(string label)
        {
            if(select==null) select=Template<ControlTemplate>(@"<ControlTemplate TargetType='ComboBox'>
                <Grid>
                    <ToggleButton x:Name='Trigger' Focusable='False' IsChecked='{Binding IsDropDownOpen, Mode=TwoWay, RelativeSource={RelativeSource TemplatedParent}}'>
                        <ToggleButton.Template><ControlTemplate TargetType='ToggleButton'>
                            <Border x:Name='Frame' CornerRadius='9' Background='White' BorderBrush='#DAD9EC' BorderThickness='1'>
                                <Path Data='M 0,0 L 4,4 8,0' Stroke='#5142A9' StrokeThickness='1.5' HorizontalAlignment='Right' VerticalAlignment='Center' Margin='0,0,13,0'/>
                            </Border>
                            <ControlTemplate.Triggers><Trigger Property='IsMouseOver' Value='True'><Setter TargetName='Frame' Property='BorderBrush' Value='#8A7CDA'/></Trigger></ControlTemplate.Triggers>
                        </ControlTemplate></ToggleButton.Template>
                    </ToggleButton>
                    <ContentPresenter Margin='12,0,32,0' VerticalAlignment='Center' IsHitTestVisible='False'
                        Content='{TemplateBinding SelectionBoxItem}' ContentTemplate='{TemplateBinding SelectionBoxItemTemplate}'/>
                    <Popup x:Name='PART_Popup' IsOpen='{TemplateBinding IsDropDownOpen}' Placement='Bottom' AllowsTransparency='True' Focusable='False'>
                        <Border Margin='0,3,0,0' CornerRadius='9' Padding='5' Background='#F8F7FF' BorderBrush='#DAD9EC' BorderThickness='1'
                            MinWidth='{Binding ActualWidth, RelativeSource={RelativeSource TemplatedParent}}' MaxHeight='{TemplateBinding MaxDropDownHeight}'>
                            <ScrollViewer VerticalScrollBarVisibility='Auto'><ItemsPresenter/></ScrollViewer>
                        </Border>
                    </Popup>
                </Grid></ControlTemplate>");
            var control=new ComboBox {MinHeight=34,Padding=new Thickness(9,4,9,4),Foreground=Brush(Ink),
                Background=Brush("#FFFFFF"),BorderBrush=Brush(Line),FontFamily=UI,FontSize=14,Template=select};
            control.ItemContainerStyle=new Style(typeof(ComboBoxItem));
            control.ItemContainerStyle.Setters.Add(new Setter(Control.PaddingProperty,new Thickness(8,5,8,5)));
            var row=Template<ControlTemplate>(@"<ControlTemplate TargetType='ComboBoxItem'>
                <Border x:Name='Row' CornerRadius='6' Background='Transparent' Padding='{TemplateBinding Padding}'><ContentPresenter/></Border>
                <ControlTemplate.Triggers>
                    <Trigger Property='IsSelected' Value='True'><Setter TargetName='Row' Property='Background' Value='#EAE6FE'/></Trigger>
                    <Trigger Property='IsHighlighted' Value='True'><Setter TargetName='Row' Property='Background' Value='#DCD5FF'/></Trigger>
                </ControlTemplate.Triggers></ControlTemplate>");
            control.ItemContainerStyle.Setters.Add(new Setter(Control.TemplateProperty,row));
            System.Windows.Automation.AutomationProperties.SetName(control,label);
            return control;
        }
        public static Slider Slider(double minimum,double maximum,double value,string name,bool continuous=false)
        {
            if(slider==null) slider=Template<ControlTemplate>(@"<ControlTemplate TargetType='Slider'>
                <Grid Background='Transparent' Height='24'>
                    <Border Height='4' Background='#E2DDF5' CornerRadius='2'/>
                    <Track x:Name='PART_Track'>
                        <Track.DecreaseRepeatButton><RepeatButton Command='Slider.DecreaseLarge' Focusable='False'>
                            <RepeatButton.Template><ControlTemplate TargetType='RepeatButton'><Grid Background='Transparent'><Border Height='4' Background='#7563D9' CornerRadius='2'/></Grid></ControlTemplate></RepeatButton.Template>
                        </RepeatButton></Track.DecreaseRepeatButton>
                        <Track.IncreaseRepeatButton><RepeatButton Command='Slider.IncreaseLarge' Focusable='False'>
                            <RepeatButton.Template><ControlTemplate TargetType='RepeatButton'><Border Background='Transparent'/></ControlTemplate></RepeatButton.Template>
                        </RepeatButton></Track.IncreaseRepeatButton>
                        <Track.Thumb><Thumb Width='15' Height='15' Cursor='Hand'>
                            <Thumb.Template><ControlTemplate TargetType='Thumb'><Ellipse Fill='#5142A9' Stroke='White' StrokeThickness='2'/></ControlTemplate></Thumb.Template>
                        </Thumb></Track.Thumb>
                    </Track>
                </Grid></ControlTemplate>");
            var control=new Slider { Minimum=minimum, Maximum=maximum, Value=value, Template=slider,
                TickFrequency=1, IsSnapToTickEnabled=!continuous, IsMoveToPointEnabled=true,VerticalAlignment=VerticalAlignment.Center,
                SmallChange=1, LargeChange=5 };
            System.Windows.Automation.AutomationProperties.SetName(control,name);
            return control;
        }
        public static void Field(StackPanel panel,string label,FrameworkElement control)
        {
            var heading=Text(label,14,Soft);heading.Margin=new Thickness(0,8,0,5);
            panel.Children.Add(heading);panel.Children.Add(control);
            System.Windows.Automation.AutomationProperties.SetLabeledBy(control,heading);
        }
        public static StackPanel Actions()
        {
            return new StackPanel { Orientation=Orientation.Horizontal, HorizontalAlignment=HorizontalAlignment.Right, Margin=new Thickness(0,12,0,0) };
        }
        public static Button FormButton(string label,Action action,bool primary)
        {
            var button=Button(Text(label,14,primary ? "#FFFFFF" : Ink),action,label,primary ? Accent : Quiet);
            button.MinWidth=76;button.MinHeight=36;button.Margin=new Thickness(8,0,0,0);
            return button;
        }
        public static bool Confirm(string title,string message,string label)
        {
            StackPanel panel;
            var dialog=Dialog(title,410,239,out panel);
            var text=Text(message,14,Soft);text.TextWrapping=TextWrapping.Wrap;panel.Children.Add(text);
            var actions=Actions();panel.Children.Add(actions);
            actions.Children.Add(FormButton("取消",dialog.Close,false));
            actions.Children.Add(FormButton(label,()=>dialog.DialogResult=true,true));
            return dialog.ShowDialog()==true;
        }
        public static string Ask(string title, string value)
        {
            StackPanel panel;
            var dialog = Dialog(title, 400, 232, out panel);
            var field = Input(value);
            System.Windows.Automation.AutomationProperties.SetName(field,title);
            panel.Children.Add(field);
            var actions=Actions();panel.Children.Add(actions);
            actions.Children.Add(FormButton("取消",dialog.Close,false));
            var ok = FormButton(title=="添加待办" || title=="从便签添加待办" ? "添加" : "保存", () => dialog.DialogResult = true,true);
            ok.IsDefault = true; actions.Children.Add(ok);
            dialog.ContentRendered += delegate { field.Focus(); field.SelectAll(); };
            return dialog.ShowDialog() == true ? field.Text.Trim() : null;
        }
        public static Window Surface(string title,bool clickThrough=false)
        {
            var window=StyledWindow(title,false);
            DesktopLayer.ToolWindow(window,clickThrough);
            return window;
        }
        static Window StyledWindow(string title,bool inTaskbar)
        {
            var window=new Window { Title = title, WindowStyle = WindowStyle.None, AllowsTransparency = true,
                Background = Brushes.Transparent, ShowInTaskbar = inTaskbar, ShowActivated = false, ResizeMode = ResizeMode.NoResize,
                FontFamily = UI, FontSize=14, WindowStartupLocation = WindowStartupLocation.Manual,
                UseLayoutRounding = true, SnapsToDevicePixels=true };
            SetTextRendering(window);
            return window;
        }
    }

    sealed class FormaMark : FrameworkElement
    {
        readonly Brush ink;
        public FormaMark(double size,string color) { Width=size;Height=size;VerticalAlignment=VerticalAlignment.Center;ink=V.Brush(color); }
        protected override void OnRender(DrawingContext dc)
        {
            dc.PushTransform(new ScaleTransform(ActualWidth/20,ActualHeight/20));
            var shape=new StreamGeometry();
            using(var path=shape.Open())
            {
                path.BeginFigure(new Point(1,14),true,true);
                path.PolyLineTo(new[]{new Point(8,2),new Point(13,2),new Point(6,14)},true,false);
                path.BeginFigure(new Point(7,18),true,true);
                path.PolyLineTo(new[]{new Point(14,6),new Point(19,6),new Point(12,18)},true,false);
            }
            dc.DrawGeometry(ink,null,shape);dc.Pop();
        }
    }

    // Retained artwork. Time updates replace text only.
    sealed class Orbit : FrameworkElement
    {
        readonly Color accent;
        readonly double radius;
        bool isDay;
        string sky;
        public Orbit(string color,double radius=19) { accent=(Color)ColorConverter.ConvertFromString(color);this.radius=radius; }
        public void SetSky(bool day,string condition)
        {
            if(isDay==day && sky==condition) return;
            isDay=day;sky=condition;InvalidateVisual();
        }
        protected override void OnRender(DrawingContext dc)
        {
            double w = ActualWidth, h = ActualHeight;
            if (w <= 0 || h <= 0) return;
            dc.PushClip(new RectangleGeometry(new Rect(0,0,w,h),radius,radius));
            dc.PushTransform(new ScaleTransform(w / 264, h / 208));
            bool wet=sky=="雨" || sky=="雷雨", snow=sky=="雪", cloudy=wet || snow || sky=="多云" || sky=="阴" || sky=="雾";
            Color tint=sky==null ? accent : isDay && !cloudy ? Color.FromRgb(244,176,100) :
                cloudy ? Color.FromRgb(137,193,227) : Color.FromRgb(154,155,234);
            var glow=new RadialGradientBrush(Color.FromArgb(84,tint.R,tint.G,tint.B),Color.FromArgb(0,tint.R,tint.G,tint.B));
            glow.Center=sky==null ? new Point(.71,.42) : new Point(.77,.36);
            glow.GradientOrigin=glow.Center;glow.RadiusX=.54;glow.RadiusY=.62;
            dc.DrawRectangle(glow,null,new Rect(0,0,264,208));
            if(sky!=null) dc.PushTransform(new TranslateTransform(8,-5));
            dc.PushTransform(new RotateTransform(-27,204,92));
            for(int ring=0;ring<6;ring++)
            {
                dc.DrawEllipse(null,new Pen(new SolidColorBrush(Color.FromArgb((byte)(ring==2 ? 146 : 62),tint.R,tint.G,tint.B)),.85),
                    new Point(204,92),34+ring*14,17+ring*10);
            }
            var ink=new SolidColorBrush(tint);
            dc.DrawEllipse(ink,null,new Point(236,76),5,5);
            dc.DrawEllipse(ink,null,new Point(148,98),2,2);
            dc.Pop();
            if(sky!=null)
            {
                var skyInk=new SolidColorBrush(Color.FromArgb(172,tint.R,tint.G,tint.B));
                if(!cloudy && isDay) dc.DrawEllipse(skyInk,null,new Point(211,58),15,15);
                if(!cloudy && !isDay)
                {
                    var moon=new CombinedGeometry(GeometryCombineMode.Exclude,
                        new EllipseGeometry(new Point(211,58),16,16),new EllipseGeometry(new Point(217,52),14,14));
                    dc.DrawGeometry(skyInk,null,moon);
                    dc.DrawEllipse(skyInk,null,new Point(233,38),2,2);
                    dc.DrawEllipse(skyInk,null,new Point(184,45),1.5,1.5);
                }
                if(cloudy)
                {
                    var cloud=new CombinedGeometry(GeometryCombineMode.Union,new EllipseGeometry(new Point(213,59),15,13),
                        new EllipseGeometry(new Point(204,66),24,10));
                    dc.DrawGeometry(skyInk,null,cloud);
                    for(int i=0;i<4 && (wet || snow);i++)
                    {
                        double x=188+i*10;
                        if(wet) dc.DrawLine(new Pen(skyInk,1.5),new Point(x+3,81),new Point(x,89));
                        else dc.DrawEllipse(skyInk,null,new Point(x,86),1.6,1.6);
                    }
                }
            }
            if(sky!=null) dc.Pop();
            dc.Pop(); dc.Pop();
        }
    }
}
