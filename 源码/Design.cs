using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Shapes;

namespace Qibian
{
    internal static class UI
    {
        public const string Ink = "#1B2C47", Soft = "#677792", Blue = "#385DDB", Tint = "#E5ECFF", Line = "#DCE4F0";
        public static readonly FontFamily Normal = new FontFamily("Segoe UI, Microsoft YaHei UI");
        static readonly Dictionary<string, SolidColorBrush> BrushesByName = new Dictionary<string, SolidColorBrush>();
        public static SolidColorBrush B(string value)
        {
            SolidColorBrush b;
            if (!BrushesByName.TryGetValue(value, out b))
            {
                b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(value));
                b.Freeze();
                BrushesByName[value] = b;
            }
            return b;
        }

        public static Border Card(double radius, bool floating)
        {
            return new Border {
                CornerRadius = new CornerRadius(radius),
                Background = new LinearGradientBrush(B(floating ? "#FAFFFFFF" : "#FFFDFEFF").Color,
                    B(floating ? "#F5EDF4FC" : "#FFF6F9FD").Color, 75),
                BorderBrush = B("#E8FFFFFF"), BorderThickness = new Thickness(1),
                Effect = new DropShadowEffect { Color = B("#14294B").Color, Opacity = .27,
                    ShadowDepth = floating ? 2 : 3, BlurRadius = floating ? 9 : 16, Direction = 270 }
            };
        }

        public static TextBlock Text(string phrase, double size, string color = Ink, bool bold = false)
        {
            return new TextBlock { Text = phrase, FontSize = size, Foreground = B(color),
                VerticalAlignment = VerticalAlignment.Center, FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal,
                TextTrimming = TextTrimming.CharacterEllipsis };
        }

        public static TextBlock Symbol(string code, double size, string color = Soft)
        {
            var t = Text(code, size, color);
            t.FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets");
            t.HorizontalAlignment = HorizontalAlignment.Center;
            return t;
        }

        public static Button Button(object content, Action run, string tip = null)
        {
            var b = new Button { Content = content, Padding = new Thickness(0) };
            if (tip != null)
            {
                b.ToolTip = tip;
                AutomationProperties.SetName(b, tip);
                ToolTipService.SetInitialShowDelay(b, 340);
                ToolTipService.SetBetweenShowDelay(b, 100);
            }
            if (run != null) b.Click += delegate { run(); };
            return b;
        }

        public static Button ActionButton(string symbol, string text, Action run)
        {
            var t = Text(text, 13, Blue, true);
            t.Margin = new Thickness(7,0,0,0);
            var b = Button(HStack(Symbol(symbol, 15, Blue), t), run);
            b.Height = 36;
            b.Background = B(Tint);
            return b;
        }

        public static StackPanel HStack(params UIElement[] parts)
        {
            var p = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            foreach (var e in parts) p.Children.Add(e);
            return p;
        }

        public static Grid Row(FrameworkElement left, FrameworkElement right)
        {
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition());
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            Grid.SetColumn(right, 1);
            g.Children.Add(left);
            g.Children.Add(right);
            return g;
        }

        public static Border Rule(double margin = 10)
        {
            return new Border { Height = 1, Background = B(Line), Margin = new Thickness(0,margin,0,margin) };
        }

        public static FrameworkElement Icon(Entry e, double size, ShellIcons icons)
        {
            size = Math.Max(4, size);
            if (e.Folder) return Folder(e, size);
            var root = new Grid { Width = size, Height = size, IsHitTestVisible = false };
            var fallback = Symbol(e.IsSystem ? "\uE770" : "\uECAA", size * .72, "#879FC8");
            root.Children.Add(fallback);
            icons.Load(e, delegate(ImageSource source) {
                if (source == null) return;
                var image = new Image { Source = source, Stretch = Stretch.Uniform, SnapsToDevicePixels = true };
                RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.HighQuality);
                root.Children.Clear();
                root.Children.Add(image);
            });
            return root;
        }

        static FrameworkElement Folder(Entry e, double size)
        {
            string color, shade, glyph;
            switch (System.IO.Path.GetFileName(e.Target).ToLowerInvariant())
            {
                case "临时文件": color="#FFCB55"; shade="#E48B18"; glyph="\uE823"; break;
                case "dsh": color="#56B4FF"; shade="#2872EB"; glyph="\uE8F1"; break;
                case "dsh-save": color="#50D1BD"; shade="#079682"; glyph="\uE74E"; break;
                case "大学文件": color="#B7A0FF"; shade="#8152DB"; glyph="\uE82D"; break;
                case "codex": color="#7289A9"; shade="#304665"; glyph="\uE943"; break;
                default: color="#FFDA6A"; shade="#EAA12D"; glyph=null; break;
            }
            var c = new Canvas { Width=36, Height=36 };
            c.Children.Add(new Path { Data = Geometry.Parse("M1,9 Q1,5 5,5 H13 L17,9 H31 Q35,9 35,13 V26 Q35,31 31,31 H5 Q1,31 1,26 Z"), Fill=B(shade) });
            c.Children.Add(new Path { Data = Geometry.Parse("M4,12 H32 V23 H4 Z"), Fill=B("#E5F6FF") });
            c.Children.Add(new Path { Data = Geometry.Parse("M0.5,17 Q0.5,14 4,14 H32 Q35.5,14 35.5,17 L34,28 Q33.5,31.5 30,31.5 H6 Q2.5,31.5 2,28 Z"),
                Fill=new LinearGradientBrush(B(color).Color,B(shade).Color,90) });
            if (glyph != null)
            {
                var badge = Symbol(glyph,12,"#FFFFFF");
                badge.Width=18; badge.Height=15;
                Canvas.SetLeft(badge,9); Canvas.SetTop(badge,15);
                c.Children.Add(badge);
            }
            return new Viewbox { Child = c, Width = size, Height = size, IsHitTestVisible=false };
        }

        public static void Configure(Window w, string title, bool activate)
        {
            w.Title = title;
            w.WindowStyle = WindowStyle.None;
            w.ResizeMode = ResizeMode.NoResize;
            w.AllowsTransparency = true;
            w.Background = Brushes.Transparent;
            w.ShowInTaskbar = false;
            w.ShowActivated = activate;
            w.Topmost = true;
            w.FontFamily = Normal;
            w.UseLayoutRounding = true;
            w.SnapsToDevicePixels = true;
            w.WindowStartupLocation = WindowStartupLocation.Manual;
            w.Left=0; w.Top=0; w.Width=1; w.Height=1;
            TextOptions.SetTextFormattingMode(w, TextFormattingMode.Display);
        }
    }
}
