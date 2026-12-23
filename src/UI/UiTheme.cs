using System;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Brush = System.Windows.Media.Brush;
using Color = System.Windows.Media.Color;
using FontFamily = System.Windows.Media.FontFamily;
using Point = System.Windows.Point;

namespace AstaPSLauncher.UI
{
    public static class UiTheme
    {
        public static readonly FontFamily MainFont = new FontFamily("Microsoft YaHei UI, Segoe UI, SimHei");
        public static readonly FontFamily MonoFont = new FontFamily("Consolas, Cascadia Mono, Microsoft YaHei UI");

        public static SolidColorBrush BrushFromHex(string hex)
        {
            Color c = (Color)System.Windows.Media.ColorConverter.ConvertFromString(hex);
            SolidColorBrush b = new SolidColorBrush(c);
            b.Freeze();
            return b;
        }

        public static Color ColorFromHex(string hex)
        {
            return (Color)System.Windows.Media.ColorConverter.ConvertFromString(hex);
        }

        public static readonly SolidColorBrush GoldPrimary = BrushFromHex("#FFCD28");
        public static readonly SolidColorBrush GoldHover = BrushFromHex("#FFDB58");
        public static readonly SolidColorBrush GoldPressed = BrushFromHex("#E6B41E");
        public static readonly SolidColorBrush GoldTextDark = BrushFromHex("#1A1405");

        // Obsidian Prism (Smoked Obsidian 5-step neutral tonal scale: zero AI blue-purple slop)
        public static readonly SolidColorBrush ObsidianTonal0 = BrushFromHex("#FF08090C");
        public static readonly SolidColorBrush ObsidianTonal1 = BrushFromHex("#FF0D0F14");
        public static readonly SolidColorBrush ObsidianTonal2 = BrushFromHex("#FF13151C");
        public static readonly SolidColorBrush ObsidianTonal3 = BrushFromHex("#FF1A1D26");
        public static readonly SolidColorBrush ObsidianTonal4 = BrushFromHex("#FF222530");

        public static readonly SolidColorBrush DarkPanelBg = BrushFromHex("#F60D0F14");
        public static readonly SolidColorBrush DarkSurfaceBg = BrushFromHex("#FA0D0F14");
        public static readonly SolidColorBrush DarkCardBg = BrushFromHex("#FF13151C");
        public static readonly SolidColorBrush DarkInputBg = BrushFromHex("#FF0A0B0F");
        public static readonly SolidColorBrush SubtleBorder = BrushFromHex("#18FFFFFF");
        public static readonly SolidColorBrush SpecularTopRim = BrushFromHex("#1EFFFFFF");
        public static readonly SolidColorBrush TextPrimary = BrushFromHex("#FFF2F3F7");
        public static readonly SolidColorBrush TextSecondary = BrushFromHex("#FFA6AAB8");
        public static readonly SolidColorBrush TextMuted = BrushFromHex("#FF6E7382");
        public static readonly SolidColorBrush AccentIce = BrushFromHex("#FF8FB8FF");
        public static readonly SolidColorBrush AccentIceDeep = BrushFromHex("#FF4C8DF6");
        public static readonly SolidColorBrush SuccessGreen = BrushFromHex("#FF34D399");
        public static readonly SolidColorBrush WarningAmber = BrushFromHex("#FFF2B84B");
        public static readonly SolidColorBrush DangerRed = BrushFromHex("#FFEA5B66");

        // Obsidian Prism optical refraction spectrum (used subtly on prism rims & console facets)
        public static readonly Color PrismCobalt = ColorFromHex("#FF4C8DF6");
        public static readonly Color PrismIris = ColorFromHex("#FF9B72CB");
        public static readonly Color PrismCoral = ColorFromHex("#FFD96570");
        public static readonly Color PrismAmber = ColorFromHex("#FFF2B84B");

        public static LinearGradientBrush CreateFrostGlassSurfaceBrush()
        {
            // Authentic Smoked Obsidian 162-deg shell gradient (matches Obsidian Prism dark surface)
            LinearGradientBrush bg = new LinearGradientBrush();
            bg.StartPoint = new Point(0.1, 0);
            bg.EndPoint = new Point(0.9, 1);
            bg.GradientStops.Add(new GradientStop(ColorFromHex("#FA13151B"), 0.0));
            bg.GradientStops.Add(new GradientStop(ColorFromHex("#FB0E1015"), 0.48));
            bg.GradientStops.Add(new GradientStop(ColorFromHex("#FC0A0B0F"), 1.0));
            bg.Freeze();
            return bg;
        }

        public static LinearGradientBrush CreateFrostCardBrush()
        {
            // Translucent smoked-obsidian glass facet allowing subtle dot-grid & light-rays backdrop depth to breathe through
            LinearGradientBrush bg = new LinearGradientBrush();
            bg.StartPoint = new Point(0.2, 0);
            bg.EndPoint = new Point(0.8, 1);
            bg.GradientStops.Add(new GradientStop(ColorFromHex("#D4171921"), 0.0));
            bg.GradientStops.Add(new GradientStop(ColorFromHex("#DB13151C"), 0.50));
            bg.GradientStops.Add(new GradientStop(ColorFromHex("#E2101218"), 1.0));
            bg.Freeze();
            return bg;
        }

        public static LinearGradientBrush CreateGoldGradientBrush()
        {
            LinearGradientBrush bg = new LinearGradientBrush();
            bg.StartPoint = new Point(0, 0);
            bg.EndPoint = new Point(1, 1);
            bg.GradientStops.Add(new GradientStop(ColorFromHex("#FFFFDC5E"), 0.0));
            bg.GradientStops.Add(new GradientStop(ColorFromHex("#FFFFCD28"), 0.55));
            bg.GradientStops.Add(new GradientStop(ColorFromHex("#FFF2B918"), 1.0));
            bg.Freeze();
            return bg;
        }

        public static Button CreateStyledButton(string text, Brush bg, Brush hoverBg, Brush fg, double height, double cornerRadius, double fontSize)
        {
            Button btn = new Button();
            btn.Content = text;
            btn.Height = height;
            btn.Foreground = fg;
            btn.FontFamily = MainFont;
            btn.FontSize = fontSize;
            btn.FontWeight = FontWeights.SemiBold;
            btn.Cursor = System.Windows.Input.Cursors.Hand;
            btn.Padding = new Thickness(16, 0, 16, 0);
            btn.Background = bg;
            btn.BorderBrush = BrushFromHex("#18FFFFFF");
            btn.BorderThickness = new Thickness(1);

            ControlTemplate tpl = new ControlTemplate(typeof(Button));
            FrameworkElementFactory bd = new FrameworkElementFactory(typeof(Border));
            bd.Name = "bd";
            bd.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Button.BackgroundProperty));
            bd.SetValue(Border.CornerRadiusProperty, new CornerRadius(cornerRadius));
            bd.SetValue(Border.BorderBrushProperty, new TemplateBindingExtension(Button.BorderBrushProperty));
            bd.SetValue(Border.BorderThicknessProperty, new TemplateBindingExtension(Button.BorderThicknessProperty));
            bd.SetValue(Border.PaddingProperty, new TemplateBindingExtension(Button.PaddingProperty));
            bd.SetValue(UIElement.SnapsToDevicePixelsProperty, true);

            FrameworkElementFactory cp = new FrameworkElementFactory(typeof(ContentPresenter));
            cp.SetValue(ContentPresenter.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            cp.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
            bd.AppendChild(cp);
            tpl.VisualTree = bd;

            Trigger hoverTrigger = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
            hoverTrigger.Setters.Add(new Setter(Border.BackgroundProperty, hoverBg, "bd"));
            hoverTrigger.Setters.Add(new Setter(Border.BorderBrushProperty, BrushFromHex("#30FFFFFF"), "bd"));
            tpl.Triggers.Add(hoverTrigger);

            Trigger disabledTrigger = new Trigger { Property = UIElement.IsEnabledProperty, Value = false };
            disabledTrigger.Setters.Add(new Setter(UIElement.OpacityProperty, 0.42, "bd"));
            tpl.Triggers.Add(disabledTrigger);

            btn.Template = tpl;
            MotionHelper.AttachSpringHover(btn, 1.02, 0.97, -0.5);
            return btn;
        }

        public static TextBox CreateDarkTextBox(string text, string tooltip)
        {
            TextBox tb = new TextBox();
            tb.Text = text ?? string.Empty;
            tb.ToolTip = tooltip;
            tb.Height = 34;
            tb.Padding = new Thickness(10, 6, 10, 6);
            tb.Background = DarkInputBg;
            tb.Foreground = TextPrimary;
            tb.CaretBrush = AccentIce;
            tb.BorderBrush = SubtleBorder;
            tb.BorderThickness = new Thickness(1);
            tb.FontFamily = MainFont;
            tb.FontSize = 13;
            tb.VerticalContentAlignment = VerticalAlignment.Center;
            return tb;
        }

        public static TextBlock CreateFieldLabel(string text)
        {
            TextBlock tb = new TextBlock();
            tb.Text = text;
            tb.Foreground = TextSecondary;
            tb.FontFamily = MainFont;
            tb.FontSize = 12.5;
            tb.Margin = new Thickness(0, 8, 0, 4);
            return tb;
        }

        [DllImport("gdi32.dll", SetLastError = true)]
        private static extern bool DeleteObject(IntPtr hObject);

        public static ImageSource ExtractExeIcon(string exePath)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(exePath) || !File.Exists(exePath))
                    return null;
                using (Icon icon = Icon.ExtractAssociatedIcon(exePath))
                {
                    if (icon == null) return null;
                    using (Bitmap bmp = icon.ToBitmap())
                    {
                        IntPtr hBitmap = bmp.GetHbitmap();
                        try
                        {
                            BitmapSource src = Imaging.CreateBitmapSourceFromHBitmap(
                                hBitmap, IntPtr.Zero, Int32Rect.Empty,
                                BitmapSizeOptions.FromEmptyOptions());
                            src.Freeze();
                            return src;
                        }
                        finally
                        {
                            DeleteObject(hBitmap);
                        }
                    }
                }
            }
            catch
            {
                return null;
            }
        }
    }
}
