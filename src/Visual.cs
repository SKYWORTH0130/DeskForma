using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;

namespace DeskForma
{
    static class V
    {
        public const string Ink = "#20382F", Paper = "#F8F7EE", Mint = "#D8EFAB", Soft = "#5D7063";
        public static readonly FontFamily UI = new FontFamily("Segoe UI, Microsoft YaHei UI");
        public static readonly FontFamily Display = new FontFamily("Segoe UI Light, Microsoft YaHei UI");
        static readonly Dictionary<string,SolidColorBrush> palette = new Dictionary<string,SolidColorBrush>();
        static ControlTemplate buttonTemplate;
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
        public static TextBlock Icon(string symbol, double size, string ink)
        {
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
            frame.SetValue(Border.CornerRadiusProperty, new CornerRadius(7));
            frame.SetBinding(Border.BackgroundProperty, new System.Windows.Data.Binding("Background") {
                RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent) });
            var label = new FrameworkElementFactory(typeof(ContentPresenter));
            label.SetValue(FrameworkElement.MarginProperty, new Thickness(6, 3, 6, 3));
            label.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            label.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            frame.AppendChild(label);
            var template = new ControlTemplate(typeof(Button)) { VisualTree = frame };
            var hover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
            hover.Setters.Add(new Setter(Control.BackgroundProperty, Brush("#407C967C")));
            template.Triggers.Add(hover);
            buttonTemplate = template;
            return template;
        }
        public static Button Button(object content, Action click, string hint, string fill = "#00000000")
        {
            var button = new Button { Content = content, Background = Brush(fill), Template = ButtonTemplate(), Cursor = Cursors.Hand,
                ToolTip = hint, FontFamily = UI, MinHeight = 26 };
            System.Windows.Automation.AutomationProperties.SetName(button, hint);
            button.Click += delegate { click(); }; return button;
        }
        public static Button ActionIcon(string symbol, string hint, string ink, Action click)
        {
            return Button(Icon(symbol, 14, ink), click, hint);
        }
        public static void DockTop(DockPanel dock, UIElement child)
        {
            DockPanel.SetDock(child, Dock.Top); dock.Children.Add(child);
        }
        public static void DockBottom(DockPanel dock, UIElement child)
        {
            DockPanel.SetDock(child, Dock.Bottom); dock.Children.Add(child);
        }
        public static DockPanel Header(string title, string symbol, string ink, UIElement action)
        {
            var head = new DockPanel { Margin = new Thickness(0, 0, 0, 8), Height = 25 };
            var icon = Icon(symbol, 15, ink); icon.Margin = new Thickness(0, 0, 8, 0); head.Children.Add(icon);
            if (action != null) { DockPanel.SetDock(action, Dock.Right); head.Children.Add(action); }
            var name = Text(title, 14, ink); name.FontWeight = FontWeights.SemiBold; head.Children.Add(name);
            return head;
        }
        public static ContextMenu Menu() { return new ContextMenu { FontFamily = UI, FontSize = 13 }; }
        public static void Item(ContextMenu menu, string name, Action click)
        {
            var item = new MenuItem { Header = name }; item.Click += delegate { click(); }; menu.Items.Add(item);
        }
        public static void Pop(ContextMenu menu) { menu.Placement = System.Windows.Controls.Primitives.PlacementMode.MousePoint; menu.IsOpen = true; }
        public static TextBox Input(string value, bool lines = false)
        {
            return new TextBox { Text = value, AcceptsReturn = lines, TextWrapping = lines ? TextWrapping.Wrap : TextWrapping.NoWrap,
                FontFamily = UI, FontSize = 15, Padding = new Thickness(9), Background = Brush("#FFFFFF"), Foreground = Brush(Ink),
                BorderBrush = Brush("#CAD2C8"), BorderThickness = new Thickness(1), VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        }
        public static Window Dialog(string title, double width, double height, out StackPanel body)
        {
            var host = new DockPanel { Margin = new Thickness(22) };
            var heading = Text(title, 23, Ink); heading.FontWeight = FontWeights.SemiBold;
            heading.Margin = new Thickness(0,0,0,16); DockTop(host, heading);
            body = new StackPanel();
            host.Children.Add(new ScrollViewer { Content = body, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
            return new Window { Title = title + " · DeskForma", Width = width, Height = height, MinWidth = Math.Min(width, 300),
                MinHeight = Math.Min(height, 180), Background = Brush(Paper), Content = host, FontFamily = UI,
                WindowStartupLocation = WindowStartupLocation.CenterScreen };
        }
        public static Button LineButton(string title, Action action)
        {
            var b = Button(Text(title, 14, Ink), action, title, "#E3EAD9"); b.MinHeight = 34; b.Margin = new Thickness(0,4,0,4); return b;
        }
        public static string Ask(string title, string value)
        {
            StackPanel panel;
            var dialog = Dialog(title, 380, 205, out panel);
            var field = Input(value); panel.Children.Add(field);
            var ok = LineButton("保存", () => dialog.DialogResult = true); ok.IsDefault = true; panel.Children.Add(ok);
            dialog.ContentRendered += delegate { field.Focus(); field.SelectAll(); };
            dialog.PreviewKeyDown += (s,e) => { if (e.Key == Key.Escape) dialog.DialogResult = false; };
            return dialog.ShowDialog() == true ? field.Text.Trim() : null;
        }
        public static Window Surface(string title)
        {
            return new Window { Title = title, WindowStyle = WindowStyle.None, AllowsTransparency = true,
                Background = Brushes.Transparent, ShowInTaskbar = false, ShowActivated = false, ResizeMode = ResizeMode.NoResize,
                FontFamily = UI, WindowStartupLocation = WindowStartupLocation.Manual, UseLayoutRounding = true };
        }
    }

    // Minute changes only update the text. The landscape is retained vector artwork.
    class Landscape : FrameworkElement
    {
        protected override void OnRender(DrawingContext dc)
        {
            double w = ActualWidth, h = ActualHeight;
            if (w <= 0 || h <= 0) return;
            dc.PushClip(new RectangleGeometry(new Rect(0,0,w,h), 17,17));
            dc.PushTransform(new ScaleTransform(w / 264, h / 208));
            dc.DrawEllipse(V.Brush("#D2E3A9"), null, new Point(211,64), 20,20);
            var ring = new Pen(V.Brush("#389FBBA0"), .8);
            dc.DrawEllipse(null, ring, new Point(211,64), 29,29);
            for (int layer = 0; layer < 3; layer++)
            {
                var geometry = new StreamGeometry();
                using (var g = geometry.Open())
                {
                    double y = 99 + layer * 25;
                    g.BeginFigure(new Point(-2, y + 31), true, true);
                    g.BezierTo(new Point(50, y - 8), new Point(75, y + 54), new Point(145, y + 17), true, false);
                    g.BezierTo(new Point(214, y - 25), new Point(217, y + 11), new Point(266, y - 10), true, false);
                    g.LineTo(new Point(266,210), true, false); g.LineTo(new Point(-2,210), true, false);
                }
                dc.DrawGeometry(V.Brush(new[]{"#557C70","#3F665B","#315549"}[layer]), null, geometry);
            }
            dc.Pop(); dc.Pop();
        }
    }
}
