using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using ShapePath = System.Windows.Shapes.Path;

namespace AstaPSLauncher.UI
{
    /// <summary>
    /// Unified in-window modal overlay host inside MainWindow (matching official HoYoPlay's single-window design).
    /// Zero extra OS windows or taskbar entries; supports X button, Esc key, and backdrop click to close cleanly.
    /// </summary>
    public class OverlayHost : Grid
    {
        private readonly Border _backdrop;
        private readonly Grid _cardSlot;
        private Action _onClosingCleanup;
        private bool _isOpen;

        public bool IsOverlayOpen
        {
            get { return _isOpen; }
        }

        public OverlayHost()
        {
            Visibility = Visibility.Collapsed;
            Opacity = 1;

            _backdrop = new Border();
            RadialGradientBrush backdropGrad = new RadialGradientBrush();
            backdropGrad.Center = new Point(0.5, 0.5);
            backdropGrad.GradientOrigin = new Point(0.5, 0.45);
            backdropGrad.RadiusX = 0.78;
            backdropGrad.RadiusY = 0.78;
            backdropGrad.GradientStops.Add(new GradientStop(UiTheme.ColorFromHex("#8A06070A"), 0.0));
            backdropGrad.GradientStops.Add(new GradientStop(UiTheme.ColorFromHex("#CC040507"), 1.0));
            backdropGrad.Freeze();
            _backdrop.Background = backdropGrad;
            _backdrop.Opacity = 0;
            _backdrop.MouseLeftButtonDown += (s, e) =>
            {
                if (e.Source == _backdrop)
                {
                    e.Handled = true;
                    CloseOverlay();
                }
            };
            Children.Add(_backdrop);

            _cardSlot = new Grid
            {
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            Children.Add(_cardSlot);
        }

        public void ShowPanel(FrameworkElement panel, Action onClosingCleanup)
        {
            if (_onClosingCleanup != null)
            {
                try { _onClosingCleanup(); } catch { }
                _onClosingCleanup = null;
            }

            _onClosingCleanup = onClosingCleanup;
            _cardSlot.Children.Clear();

            // Smoked Obsidian modal shell with hairline neutral rim & restrained prism spectrum crown
            Grid wrapperStack = new Grid();
            wrapperStack.MouseLeftButtonDown += (s, e) => { e.Handled = true; };

            Border wrapper = new Border
            {
                CornerRadius = new CornerRadius(15),
                Background = UiTheme.ObsidianTonal1,
                BorderBrush = UiTheme.BrushFromHex("#1DFFFFFF"),
                BorderThickness = new Thickness(1),
                ClipToBounds = true,
                Effect = new DropShadowEffect
                {
                    Color = Colors.Black,
                    BlurRadius = 40,
                    ShadowDepth = 10,
                    Opacity = 0.85
                }
            };

            // Layer React Bits / Aceternity interactive dot-grid + volumetric light rays underneath every modal panel
            Grid modalLayers = new Grid();
            modalLayers.SizeChanged += (s, e) =>
            {
                if (modalLayers.ActualWidth > 2 && modalLayers.ActualHeight > 2)
                    modalLayers.Clip = new RectangleGeometry(new Rect(0, 0, modalLayers.ActualWidth, modalLayers.ActualHeight), 14, 14);
            };
            InteractivePanelBackdrop modalBackdrop = new InteractivePanelBackdrop(false, 14);
            modalBackdrop.AttachPointerSource(wrapper);
            modalLayers.Children.Add(modalBackdrop);
            modalLayers.Children.Add(panel);

            wrapper.Child = modalLayers;
            wrapperStack.Children.Add(wrapper);

            // Whisper-subtle neutral specular orbit + restrained Obsidian Prism 4-stop top edge
            wrapperStack.Children.Add(ModernEffects.CreateMovingBorderOverlay(
                15,
                UiTheme.PrismCobalt,
                UiTheme.PrismAmber,
                1.0,
                10.5,
                0.34));
            wrapperStack.Children.Add(ModernEffects.CreatePrismSpectrumHairline(1.1, 56, 0.55));
            wrapperStack.Children.Add(ModernEffects.CreateTopHairlineGlow(Colors.White, 1.0, 28));

            _cardSlot.Children.Add(wrapperStack);
            Visibility = Visibility.Visible;
            _isOpen = true;

            MotionHelper.AnimateOpacity(_backdrop, 1.0, 190, null);
            MotionHelper.PlayEntranceReveal(wrapperStack, 0, 22, 0.93, 250, 0);
        }

        public void CloseOverlay()
        {
            if (!_isOpen) return;
            _isOpen = false;

            Action cleanup = _onClosingCleanup;
            _onClosingCleanup = null;
            if (cleanup != null)
            {
                try { cleanup(); } catch { }
            }

            FrameworkElement activeCard = _cardSlot.Children.Count > 0 ? _cardSlot.Children[0] as FrameworkElement : null;
            MotionHelper.AnimateOpacity(_backdrop, 0.0, 150, null);

            if (activeCard != null)
            {
                MotionHelper.PlaySlideFadeOut(activeCard, 0, 12, 0.96, 150, () =>
                {
                    if (!_isOpen)
                    {
                        _cardSlot.Children.Clear();
                        Visibility = Visibility.Collapsed;
                    }
                });
            }
            else
            {
                _cardSlot.Children.Clear();
                Visibility = Visibility.Collapsed;
            }
        }

        /// <summary>
        /// Builds a standardized HoYoPlay dark panel header with a rock-solid Click-based Close (X) button.
        /// </summary>
        public static Border CreatePanelHeader(string iconData, string title, string subtitle, Action onClose)
        {
            LinearGradientBrush headerBg = new LinearGradientBrush();
            headerBg.StartPoint = new Point(0, 0);
            headerBg.EndPoint = new Point(1, 0);
            headerBg.GradientStops.Add(new GradientStop(UiTheme.ColorFromHex("#CC101218"), 0.0));
            headerBg.GradientStops.Add(new GradientStop(UiTheme.ColorFromHex("#C414161E"), 0.5));
            headerBg.GradientStops.Add(new GradientStop(UiTheme.ColorFromHex("#CC0E1015"), 1.0));
            headerBg.Freeze();

            Border header = new Border
            {
                Height = 56,
                Background = headerBg,
                BorderBrush = UiTheme.BrushFromHex("#14FFFFFF"),
                BorderThickness = new Thickness(0, 0, 0, 1)
            };

            Grid g = new Grid();
            StackPanel left = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(20, 0, 60, 0)
            };

            if (!string.IsNullOrEmpty(iconData))
            {
                Border iconBadge = new Border
                {
                    Width = 30,
                    Height = 30,
                    CornerRadius = new CornerRadius(8),
                    Background = UiTheme.BrushFromHex("#12FFFFFF"),
                    BorderBrush = UiTheme.BrushFromHex("#1EFFFFFF"),
                    BorderThickness = new Thickness(1),
                    Margin = new Thickness(0, 0, 11, 0)
                };
                ShapePath icon = Icons.CreateStrokeIcon(iconData, 15.5, UiTheme.GoldPrimary, 1.85);
                iconBadge.Child = icon;
                left.Children.Add(iconBadge);
            }

            left.Children.Add(new TextBlock
            {
                Text = title,
                Foreground = UiTheme.TextPrimary,
                FontFamily = UiTheme.MainFont,
                FontSize = 16,
                FontWeight = FontWeights.SemiBold,
                VerticalAlignment = VerticalAlignment.Center
            });

            if (!string.IsNullOrEmpty(subtitle))
            {
                left.Children.Add(new TextBlock
                {
                    Text = "  ·  " + subtitle,
                    Foreground = UiTheme.TextMuted,
                    FontFamily = UiTheme.MainFont,
                    FontSize = 12.2,
                    VerticalAlignment = VerticalAlignment.Center
                });
            }
            g.Children.Add(left);

            // Real WPF Button with tactile crimson hover & smooth 90-deg close rotation
            Button btnClose = UiTheme.CreateStyledButton(
                string.Empty,
                UiTheme.BrushFromHex("#14FFFFFF"),
                UiTheme.BrushFromHex("#CCDC3038"),
                UiTheme.TextPrimary,
                34,
                17,
                14);
            btnClose.Width = 34;
            btnClose.Padding = new Thickness(0);
            btnClose.HorizontalAlignment = HorizontalAlignment.Right;
            btnClose.VerticalAlignment = VerticalAlignment.Center;
            btnClose.Margin = new Thickness(0, 0, 14, 0);
            btnClose.ToolTip = Services.L10n.T("关闭 (Esc)", "Close (Esc)");
            ShapePath closeIcon = Icons.CreateStrokeIcon(Icons.Close, 13, UiTheme.BrushFromHex("#F0FFFFFF"), 1.9);
            RotateTransform closeRot = new RotateTransform(0);
            closeIcon.RenderTransformOrigin = new Point(0.5, 0.5);
            closeIcon.RenderTransform = closeRot;
            btnClose.Content = closeIcon;
            btnClose.MouseEnter += (s, e) => MotionHelper.AnimateRotate(closeRot, 90, 220, MotionHelper.EaseOutQuart());
            btnClose.MouseLeave += (s, e) => MotionHelper.AnimateRotate(closeRot, 0, 200, MotionHelper.EaseOutCubic());
            btnClose.Click += (s, e) =>
            {
                e.Handled = true;
                if (onClose != null) onClose();
            };
            g.Children.Add(btnClose);

            header.Child = g;
            return header;
        }
    }
}
