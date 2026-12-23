using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Shapes;

namespace AstaPSLauncher.UI
{
    /// <summary>
    /// Refined Obsidian Prism (Smoked Obsidian) optical surface primitives &amp; tactile micro-interactions.
    /// Deliberately restrained, neutral charcoal-obsidian surfaces with hairline specular top facets,
    /// cursor-reactive subtle prismatic rim refraction, magnetic feel, and VSync glint anchors for consoles.
    /// </summary>
    public static class ModernEffects
    {
        /// <summary>
        /// Ultra-subtle Obsidian Prism optical rim: stays quiet and refined, only refracting a whisper of
        /// white-specular / prism light around the rounded perimeter.
        /// </summary>
        public static Border CreateMovingBorderOverlay(
            double cornerRadius,
            Color primaryColor,
            Color secondaryColor,
            double thickness,
            double durationSeconds,
            double baseOpacity)
        {
            LinearGradientBrush orbitBrush = new LinearGradientBrush();
            orbitBrush.StartPoint = new Point(0, 0);
            orbitBrush.EndPoint = new Point(1, 1);
            orbitBrush.GradientStops.Add(new GradientStop(Color.FromArgb(0, primaryColor.R, primaryColor.G, primaryColor.B), 0.00));
            orbitBrush.GradientStops.Add(new GradientStop(Color.FromArgb(18, primaryColor.R, primaryColor.G, primaryColor.B), 0.34));
            orbitBrush.GradientStops.Add(new GradientStop(Color.FromArgb(150, 255, 255, 255), 0.49));
            orbitBrush.GradientStops.Add(new GradientStop(Color.FromArgb(105, secondaryColor.R, secondaryColor.G, secondaryColor.B), 0.56));
            orbitBrush.GradientStops.Add(new GradientStop(Color.FromArgb(14, secondaryColor.R, secondaryColor.G, secondaryColor.B), 0.72));
            orbitBrush.GradientStops.Add(new GradientStop(Color.FromArgb(0, secondaryColor.R, secondaryColor.G, secondaryColor.B), 1.00));

            RotateTransform rot = new RotateTransform(0, 0.5, 0.5);
            orbitBrush.RelativeTransform = rot;

            Border overlay = new Border();
            overlay.CornerRadius = new CornerRadius(cornerRadius);
            overlay.BorderThickness = new Thickness(thickness);
            overlay.BorderBrush = orbitBrush;
            overlay.Background = Brushes.Transparent;
            overlay.IsHitTestVisible = false;
            overlay.Opacity = baseOpacity;

            DoubleAnimation spin = new DoubleAnimation(0, 360, new Duration(TimeSpan.FromSeconds(durationSeconds)));
            spin.RepeatBehavior = RepeatBehavior.Forever;

            overlay.Loaded += (s, e) => rot.BeginAnimation(RotateTransform.AngleProperty, spin);
            overlay.IsVisibleChanged += (s, e) =>
            {
                if (overlay.IsVisible) rot.BeginAnimation(RotateTransform.AngleProperty, spin);
                else rot.BeginAnimation(RotateTransform.AngleProperty, null);
            };
            overlay.Unloaded += (s, e) => rot.BeginAnimation(RotateTransform.AngleProperty, null);

            return overlay;
        }

        /// <summary>
        /// Smoked Obsidian 1px neutral specular top edge (--ag-cs-specular: #FFFFFF18), giving physical glass bevel
        /// without harsh cyan neon streaks.
        /// </summary>
        public static Border CreateTopHairlineGlow(Color centerColor, double height, double horizontalInset)
        {
            LinearGradientBrush grad = new LinearGradientBrush();
            grad.StartPoint = new Point(0, 0.5);
            grad.EndPoint = new Point(1, 0.5);
            grad.GradientStops.Add(new GradientStop(Color.FromArgb(0, centerColor.R, centerColor.G, centerColor.B), 0.00));
            grad.GradientStops.Add(new GradientStop(Color.FromArgb(24, centerColor.R, centerColor.G, centerColor.B), 0.28));
            grad.GradientStops.Add(new GradientStop(Color.FromArgb(46, 255, 255, 255), 0.50));
            grad.GradientStops.Add(new GradientStop(Color.FromArgb(24, centerColor.R, centerColor.G, centerColor.B), 0.72));
            grad.GradientStops.Add(new GradientStop(Color.FromArgb(0, centerColor.R, centerColor.G, centerColor.B), 1.00));
            grad.Freeze();

            return new Border
            {
                Height = height,
                Margin = new Thickness(horizontalInset, 0, horizontalInset, 0),
                VerticalAlignment = VerticalAlignment.Top,
                Background = grad,
                IsHitTestVisible = false
            };
        }

        /// <summary>
        /// Obsidian Prism restrained 4-stop optical spectrum hairline (Cobalt -> Iris -> Coral -> Amber)
        /// inspired by RMvdesi/obsidian-prism for modal/console crowns at very low, tasteful opacity.
        /// </summary>
        public static Border CreatePrismSpectrumHairline(double height, double horizontalInset, double opacity)
        {
            LinearGradientBrush grad = new LinearGradientBrush();
            grad.StartPoint = new Point(0, 0.5);
            grad.EndPoint = new Point(1, 0.5);
            grad.GradientStops.Add(new GradientStop(Color.FromArgb(0, 76, 141, 246), 0.00));
            grad.GradientStops.Add(new GradientStop(Color.FromArgb(145, 76, 141, 246), 0.22));
            grad.GradientStops.Add(new GradientStop(Color.FromArgb(160, 155, 114, 203), 0.45));
            grad.GradientStops.Add(new GradientStop(Color.FromArgb(145, 217, 101, 112), 0.68));
            grad.GradientStops.Add(new GradientStop(Color.FromArgb(150, 242, 184, 75), 0.84));
            grad.GradientStops.Add(new GradientStop(Color.FromArgb(0, 242, 184, 75), 1.00));
            grad.Freeze();

            return new Border
            {
                Height = height,
                Margin = new Thickness(horizontalInset, 0, horizontalInset, 0),
                VerticalAlignment = VerticalAlignment.Top,
                Background = grad,
                Opacity = opacity,
                IsHitTestVisible = false
            };
        }

        /// <summary>
        /// Subtle silk-silver sheen text brush for hero titles (neutral white -> soft ice-silver, zero loud neon).
        /// </summary>
        public static LinearGradientBrush CreateShinyTextBrush(Color topColor, Color bottomColor, Color gleamColor, double cycleSeconds)
        {
            LinearGradientBrush brush = new LinearGradientBrush();
            brush.StartPoint = new Point(-0.4, 0.0);
            brush.EndPoint = new Point(1.4, 1.0);
            brush.GradientStops.Add(new GradientStop(topColor, 0.00));
            brush.GradientStops.Add(new GradientStop(bottomColor, 0.38));
            brush.GradientStops.Add(new GradientStop(gleamColor, 0.49));
            brush.GradientStops.Add(new GradientStop(Colors.White, 0.52));
            brush.GradientStops.Add(new GradientStop(gleamColor, 0.55));
            brush.GradientStops.Add(new GradientStop(bottomColor, 0.66));
            brush.GradientStops.Add(new GradientStop(topColor, 1.00));

            TranslateTransform shift = new TranslateTransform(-0.85, 0);
            brush.RelativeTransform = shift;

            DoubleAnimationUsingKeyFrames anim = new DoubleAnimationUsingKeyFrames();
            anim.RepeatBehavior = RepeatBehavior.Forever;
            anim.Duration = new Duration(TimeSpan.FromSeconds(cycleSeconds));
            anim.KeyFrames.Add(new LinearDoubleKeyFrame(-0.85, KeyTime.FromPercent(0.00)));
            anim.KeyFrames.Add(new SplineDoubleKeyFrame(0.95, KeyTime.FromPercent(0.32), new KeySpline(0.22, 0.1, 0.25, 1.0)));
            anim.KeyFrames.Add(new DiscreteDoubleKeyFrame(-0.85, KeyTime.FromPercent(0.34)));
            anim.KeyFrames.Add(new LinearDoubleKeyFrame(-0.85, KeyTime.FromPercent(1.00)));
            shift.BeginAnimation(TranslateTransform.XProperty, anim);

            return brush;
        }

        /// <summary>
        /// Obsidian Prism neutral glass spotlight: on hover, gently illuminates the dark obsidian facet
        /// with a crisp low-alpha neutral white wash and delicate edge highlight (never garish neon blue).
        /// </summary>
        public static void AttachSpotlightHover(Border card, Color spotlightColor, Color borderGlowColor, double spotRadiusNormalized)
        {
            if (card == null) return;

            UIElement originalChild = card.Child;
            Grid hostGrid = originalChild as Grid;
            if (hostGrid == null)
            {
                hostGrid = new Grid();
                card.Child = null;
                if (originalChild != null) hostGrid.Children.Add(originalChild);
                card.Child = hostGrid;
            }

            RadialGradientBrush spotBrush = new RadialGradientBrush();
            spotBrush.Center = new Point(0.5, 0.5);
            spotBrush.GradientOrigin = new Point(0.5, 0.5);
            spotBrush.RadiusX = spotRadiusNormalized;
            spotBrush.RadiusY = spotRadiusNormalized * 1.3;
            spotBrush.GradientStops.Add(new GradientStop(Color.FromArgb(20, spotlightColor.R, spotlightColor.G, spotlightColor.B), 0.0));
            spotBrush.GradientStops.Add(new GradientStop(Color.FromArgb(7, spotlightColor.R, spotlightColor.G, spotlightColor.B), 0.48));
            spotBrush.GradientStops.Add(new GradientStop(Color.FromArgb(0, spotlightColor.R, spotlightColor.G, spotlightColor.B), 1.0));

            Border spotLayer = new Border
            {
                CornerRadius = card.CornerRadius,
                Background = spotBrush,
                Opacity = 0.0,
                IsHitTestVisible = false,
                Margin = new Thickness(-card.Padding.Left, -card.Padding.Top, -card.Padding.Right, -card.Padding.Bottom)
            };

            RadialGradientBrush rimBrush = new RadialGradientBrush();
            rimBrush.Center = new Point(0.5, 0.5);
            rimBrush.GradientOrigin = new Point(0.5, 0.5);
            rimBrush.RadiusX = spotRadiusNormalized * 0.85;
            rimBrush.RadiusY = spotRadiusNormalized * 1.15;
            rimBrush.GradientStops.Add(new GradientStop(Color.FromArgb(84, borderGlowColor.R, borderGlowColor.G, borderGlowColor.B), 0.0));
            rimBrush.GradientStops.Add(new GradientStop(Color.FromArgb(22, borderGlowColor.R, borderGlowColor.G, borderGlowColor.B), 0.55));
            rimBrush.GradientStops.Add(new GradientStop(Color.FromArgb(0, borderGlowColor.R, borderGlowColor.G, borderGlowColor.B), 1.0));

            Border rimLayer = new Border
            {
                CornerRadius = card.CornerRadius,
                BorderBrush = rimBrush,
                BorderThickness = new Thickness(1),
                Background = Brushes.Transparent,
                Opacity = 0.0,
                IsHitTestVisible = false,
                Margin = new Thickness(-card.Padding.Left - card.BorderThickness.Left, -card.Padding.Top - card.BorderThickness.Top, -card.Padding.Right - card.BorderThickness.Right, -card.Padding.Bottom - card.BorderThickness.Bottom)
            };

            hostGrid.Children.Insert(0, spotLayer);
            hostGrid.Children.Add(rimLayer);

            card.MouseEnter += (s, e) =>
            {
                MotionHelper.AnimateOpacity(spotLayer, 1.0, 200, null);
                MotionHelper.AnimateOpacity(rimLayer, 1.0, 200, null);
            };
            card.MouseLeave += (s, e) =>
            {
                MotionHelper.AnimateOpacity(spotLayer, 0.0, 260, null);
                MotionHelper.AnimateOpacity(rimLayer, 0.0, 260, null);
            };
            card.MouseMove += (s, e) =>
            {
                double w = card.ActualWidth;
                double h = card.ActualHeight;
                if (w > 4 && h > 4)
                {
                    Point p = e.GetPosition(card);
                    Point norm = new Point(Math.Max(0.0, Math.Min(1.0, p.X / w)), Math.Max(0.0, Math.Min(1.0, p.Y / h)));
                    spotBrush.Center = norm;
                    spotBrush.GradientOrigin = norm;
                    rimBrush.Center = norm;
                    rimBrush.GradientOrigin = norm;
                }
            };
        }

        /// <summary>
        /// Tactile Magnetic micro-interaction with restrained travel &amp; spring return.
        /// </summary>
        public static void AttachMagneticHover(FrameworkElement el, double maxPullPx, double hoverScale, double pressScale)
        {
            if (el == null) return;

            ScaleTransform st;
            TranslateTransform tt;
            RotateTransform rt;
            MotionHelper.EnsureTransformGroup(el, out st, out tt, out rt);

            el.MouseEnter += (s, e) =>
            {
                MotionHelper.AnimateScale(st, hoverScale, 190, MotionHelper.EaseOutBack(0.32));
            };
            el.MouseMove += (s, e) =>
            {
                double w = el.ActualWidth;
                double h = el.ActualHeight;
                if (w > 4 && h > 4)
                {
                    Point p = e.GetPosition(el);
                    double nx = ((p.X / w) - 0.5) * 2.0;
                    double ny = ((p.Y / h) - 0.5) * 2.0;
                    double tx = Math.Max(-maxPullPx, Math.Min(maxPullPx, nx * maxPullPx));
                    double ty = Math.Max(-maxPullPx, Math.Min(maxPullPx, ny * maxPullPx));
                    MotionHelper.AnimateTranslate(tt, tx, ty, 90, MotionHelper.EaseOutCubic());
                }
            };
            el.MouseLeave += (s, e) =>
            {
                MotionHelper.AnimateScale(st, 1.0, 220, MotionHelper.EaseOutCubic());
                MotionHelper.AnimateTranslate(tt, 0, 0, 280, MotionHelper.EaseOutBack(0.38));
            };
            el.PreviewMouseLeftButtonDown += (s, e) =>
            {
                MotionHelper.AnimateScale(st, pressScale, 80, MotionHelper.EaseOutCubic());
            };
            el.PreviewMouseLeftButtonUp += (s, e) =>
            {
                MotionHelper.AnimateScale(st, el.IsMouseOver ? hoverScale : 1.0, 170, MotionHelper.EaseOutBack(0.32));
            };
        }

        /// <summary>
        /// Cult UI vertical dock magnification wave with subtle neighbor follow-through.
        /// </summary>
        public static void AttachVerticalDockWave(List<FrameworkElement> iconTargets, double peakScale, double neighborScale, double peakShiftX)
        {
            if (iconTargets == null || iconTargets.Count == 0) return;

            List<ScaleTransform> scales = new List<ScaleTransform>();
            List<TranslateTransform> shifts = new List<TranslateTransform>();

            for (int i = 0; i < iconTargets.Count; i++)
            {
                ScaleTransform st;
                TranslateTransform tt;
                RotateTransform rt;
                MotionHelper.EnsureTransformGroup(iconTargets[i], out st, out tt, out rt);
                scales.Add(st);
                shifts.Add(tt);
            }

            for (int idx = 0; idx < iconTargets.Count; idx++)
            {
                int capturedIdx = idx;
                FrameworkElement target = iconTargets[idx];

                target.MouseEnter += (s, e) =>
                {
                    for (int j = 0; j < iconTargets.Count; j++)
                    {
                        int dist = Math.Abs(j - capturedIdx);
                        double sc = dist == 0 ? peakScale : (dist == 1 ? neighborScale : 1.0);
                        double sx = dist == 0 ? peakShiftX : (dist == 1 ? peakShiftX * 0.35 : 0.0);
                        MotionHelper.AnimateScale(scales[j], sc, 200, dist == 0 ? MotionHelper.EaseOutBack(0.35) : MotionHelper.EaseOutCubic());
                        MotionHelper.AnimateTranslate(shifts[j], sx, 0, 200, MotionHelper.EaseOutQuart());
                    }
                };
                target.MouseLeave += (s, e) =>
                {
                    for (int j = 0; j < iconTargets.Count; j++)
                    {
                        MotionHelper.AnimateScale(scales[j], 1.0, 200, MotionHelper.EaseOutCubic());
                        MotionHelper.AnimateTranslate(shifts[j], 0, 0, 200, MotionHelper.EaseOutCubic());
                    }
                };
                target.PreviewMouseLeftButtonDown += (s, e) =>
                {
                    MotionHelper.AnimateScale(scales[capturedIdx], 0.91, 80, MotionHelper.EaseOutCubic());
                };
                target.PreviewMouseLeftButtonUp += (s, e) =>
                {
                    MotionHelper.AnimateScale(scales[capturedIdx], target.IsMouseOver ? peakScale : 1.0, 160, MotionHelper.EaseOutBack(0.34));
                };
            }
        }

        /// <summary>
        /// Clean smoked-obsidian version status pill with neutral hairline rim &amp; live beacon dot.
        /// </summary>
        public static Border CreateGlassVersionBadge(string text, out TextBlock textBlockOut, out Ellipse dotOut, out Ellipse pulseOut)
        {
            Border pill = new Border
            {
                Height = 27,
                CornerRadius = new CornerRadius(13.5),
                Background = UiTheme.BrushFromHex("#8C0D0E12"),
                BorderBrush = UiTheme.BrushFromHex("#24FFFFFF"),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(10, 0, 13, 0),
                HorizontalAlignment = HorizontalAlignment.Left,
                ClipToBounds = true
            };

            Grid g = new Grid();
            g.Children.Add(CreateTopHairlineGlow(Colors.White, 1.0, 10));

            StackPanel row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            Grid dotHost = new Grid { Width = 14, Height = 14, Margin = new Thickness(0, 0, 6, 0) };

            pulseOut = new Ellipse
            {
                Width = 8,
                Height = 8,
                Stroke = UiTheme.GoldPrimary,
                StrokeThickness = 1.3,
                Opacity = 0.0,
                RenderTransformOrigin = new Point(0.5, 0.5),
                RenderTransform = new ScaleTransform(1.0, 1.0)
            };
            dotHost.Children.Add(pulseOut);

            dotOut = new Ellipse
            {
                Width = 6,
                Height = 6,
                Fill = UiTheme.GoldPrimary
            };
            dotHost.Children.Add(dotOut);
            row.Children.Add(dotHost);

            textBlockOut = new TextBlock
            {
                Text = text,
                Foreground = UiTheme.BrushFromHex("#EEF2F4F8"),
                FontFamily = UiTheme.MainFont,
                FontSize = 11.6,
                FontWeight = FontWeights.SemiBold,
                VerticalAlignment = VerticalAlignment.Center
            };
            row.Children.Add(textBlockOut);
            g.Children.Add(row);

            pill.Child = g;
            return pill;
        }
    }

    /// <summary>
    /// React Bits (DotGrid + LightRays) &amp; Aceternity UI (Radial-Masked Dot Matrix + Background Beams)
    /// interactive optical backdrop for Settings, Popover Cards, and Modals:
    /// - Deep neutral obsidian canvas (#0D0E12 -> #08090C)
    /// - Radial-masked 20px hardware-tiled micro dot-matrix for crisp architectural texture
    /// - Live cursor-tracking illuminated dot-grid + soft spotlight mist (dots softly light up around cursor!)
    /// - Restrained slow-breathing diagonal volumetric light rays from top crown
    /// </summary>
    public class InteractivePanelBackdrop : Grid
    {
        private readonly RadialGradientBrush _litMaskBrush;
        private readonly Border _litDotLayer;
        private readonly RadialGradientBrush _mistBrush;
        private readonly Border _mistLayer;
        private readonly double _cornerRadius;

        public InteractivePanelBackdrop(bool compactMode, double cornerRadius)
        {
            _cornerRadius = cornerRadius;
            IsHitTestVisible = false;
            ClipToBounds = true;
            SizeChanged += (s, e) =>
            {
                if (_cornerRadius > 0 && ActualWidth > 2 && ActualHeight > 2)
                {
                    Clip = new RectangleGeometry(new Rect(0, 0, ActualWidth, ActualHeight), _cornerRadius, _cornerRadius);
                }
            };

            // 1. Neutral smoked-obsidian base
            Background = UiTheme.CreateFrostGlassSurfaceBrush();

            double tileStep = compactMode ? 16.0 : 20.0;
            double dotRadius = compactMode ? 0.90 : 1.05;

            // 2. Ambient radial-masked micro dot-matrix (Aceternity Dot Background)
            DrawingBrush baseDotBrush = CreateDotTileBrush(tileStep, dotRadius, Color.FromArgb(62, 238, 242, 250));
            RadialGradientBrush ambientMask = new RadialGradientBrush();
            ambientMask.Center = new Point(0.65, 0.22);
            ambientMask.GradientOrigin = new Point(0.65, 0.22);
            ambientMask.RadiusX = 0.88;
            ambientMask.RadiusY = 0.92;
            ambientMask.GradientStops.Add(new GradientStop(Color.FromArgb(245, 255, 255, 255), 0.0));
            ambientMask.GradientStops.Add(new GradientStop(Color.FromArgb(145, 255, 255, 255), 0.55));
            ambientMask.GradientStops.Add(new GradientStop(Color.FromArgb(36, 255, 255, 255), 1.0));
            ambientMask.Freeze();

            Border ambientDotLayer = new Border
            {
                Background = baseDotBrush,
                OpacityMask = ambientMask
            };
            Children.Add(ambientDotLayer);

            // 3. Soft diagonal volumetric light beams (React Bits LightRays / Aceternity Beams)
            Border beamPrimary = CreateSoftLightBeam(
                Color.FromArgb(compactMode ? (byte)34 : (byte)28, 248, 250, 255),
                Color.FromArgb(compactMode ? (byte)16 : (byte)14, 255, 218, 128),
                new Point(0.16, 0.0),
                new Point(0.76, 0.85));
            Children.Add(beamPrimary);

            Border beamSecondary = CreateSoftLightBeam(
                Color.FromArgb(compactMode ? (byte)22 : (byte)20, 255, 214, 110),
                Color.FromArgb(0, 12, 14, 18),
                new Point(0.88, 0.0),
                new Point(0.35, 0.92));
            Children.Add(beamSecondary);

            // Gentle 7.5s ambient breathing on top volumetric ray
            DoubleAnimation breathe = new DoubleAnimation(0.55, 1.0, new Duration(TimeSpan.FromSeconds(7.5)))
            {
                AutoReverse = true,
                RepeatBehavior = RepeatBehavior.Forever,
                EasingFunction = MotionHelper.EaseInOutSine()
            };
            beamPrimary.Loaded += (s, e) => beamPrimary.BeginAnimation(OpacityProperty, breathe);
            beamPrimary.Unloaded += (s, e) => beamPrimary.BeginAnimation(OpacityProperty, null);

            // 4. React Bits Interactive Cursor-Lit Dot Matrix (illuminates crisp dots right under the mouse!)
            DrawingBrush brightDotBrush = CreateDotTileBrush(tileStep, dotRadius + 0.3, Color.FromArgb(175, 255, 245, 215));
            _litMaskBrush = new RadialGradientBrush();
            _litMaskBrush.Center = new Point(0.5, 0.5);
            _litMaskBrush.GradientOrigin = new Point(0.5, 0.5);
            _litMaskBrush.RadiusX = compactMode ? 0.52 : 0.28;
            _litMaskBrush.RadiusY = compactMode ? 0.58 : 0.38;
            _litMaskBrush.GradientStops.Add(new GradientStop(Color.FromArgb(255, 255, 255, 255), 0.0));
            _litMaskBrush.GradientStops.Add(new GradientStop(Color.FromArgb(145, 255, 255, 255), 0.42));
            _litMaskBrush.GradientStops.Add(new GradientStop(Color.FromArgb(0, 255, 255, 255), 1.0));

            _litDotLayer = new Border
            {
                Background = brightDotBrush,
                OpacityMask = _litMaskBrush,
                Opacity = 0.0
            };
            Children.Add(_litDotLayer);

            // 5. Delicate warm-silver ambient spotlight mist following cursor
            _mistBrush = new RadialGradientBrush();
            _mistBrush.Center = new Point(0.5, 0.5);
            _mistBrush.GradientOrigin = new Point(0.5, 0.5);
            _mistBrush.RadiusX = compactMode ? 0.62 : 0.34;
            _mistBrush.RadiusY = compactMode ? 0.68 : 0.44;
            _mistBrush.GradientStops.Add(new GradientStop(Color.FromArgb(24, 255, 248, 232), 0.0));
            _mistBrush.GradientStops.Add(new GradientStop(Color.FromArgb(10, 225, 235, 255), 0.45));
            _mistBrush.GradientStops.Add(new GradientStop(Color.FromArgb(0, 10, 11, 15), 1.0));

            _mistLayer = new Border
            {
                Background = _mistBrush,
                Opacity = 0.0
            };
            Children.Add(_mistLayer);

            // 6. Subtle architectural cross-hair intersection accents on large modal canvases
            if (!compactMode)
            {
                RadialGradientBrush topCrownWash = new RadialGradientBrush();
                topCrownWash.Center = new Point(0.5, -0.08);
                topCrownWash.GradientOrigin = new Point(0.5, -0.08);
                topCrownWash.RadiusX = 0.68;
                topCrownWash.RadiusY = 0.42;
                topCrownWash.GradientStops.Add(new GradientStop(Color.FromArgb(22, 255, 255, 255), 0.0));
                topCrownWash.GradientStops.Add(new GradientStop(Color.FromArgb(8, 255, 225, 145), 0.48));
                topCrownWash.GradientStops.Add(new GradientStop(Color.FromArgb(0, 10, 11, 15), 1.0));
                topCrownWash.Freeze();
                Children.Add(new Border { Background = topCrownWash });
            }
        }

        public void AttachPointerSource(FrameworkElement host)
        {
            if (host == null) return;
            host.MouseEnter += (s, e) =>
            {
                MotionHelper.AnimateOpacity(_litDotLayer, 1.0, 220, null);
                MotionHelper.AnimateOpacity(_mistLayer, 1.0, 240, null);
            };
            host.MouseLeave += (s, e) =>
            {
                MotionHelper.AnimateOpacity(_litDotLayer, 0.0, 300, null);
                MotionHelper.AnimateOpacity(_mistLayer, 0.0, 320, null);
            };
            host.MouseMove += (s, e) =>
            {
                double w = host.ActualWidth;
                double h = host.ActualHeight;
                if (w > 4 && h > 4)
                {
                    Point p = e.GetPosition(host);
                    Point norm = new Point(Math.Max(0.0, Math.Min(1.0, p.X / w)), Math.Max(0.0, Math.Min(1.0, p.Y / h)));
                    _litMaskBrush.Center = norm;
                    _litMaskBrush.GradientOrigin = norm;
                    _mistBrush.Center = norm;
                    _mistBrush.GradientOrigin = norm;
                }
            };
        }

        private static DrawingBrush CreateDotTileBrush(double step, double radius, Color dotColor)
        {
            SolidColorBrush fill = new SolidColorBrush(dotColor);
            fill.Freeze();

            GeometryDrawing dot = new GeometryDrawing(
                fill,
                null,
                new EllipseGeometry(new Point(step * 0.5, step * 0.5), radius, radius));
            dot.Freeze();

            DrawingGroup grp = new DrawingGroup();
            grp.Children.Add(new GeometryDrawing(Brushes.Transparent, null, new RectangleGeometry(new Rect(0, 0, step, step))));
            grp.Children.Add(dot);
            grp.Freeze();

            DrawingBrush tile = new DrawingBrush(grp);
            tile.TileMode = TileMode.Tile;
            tile.Viewport = new Rect(0, 0, step, step);
            tile.ViewportUnits = BrushMappingMode.Absolute;
            tile.Freeze();
            return tile;
        }

        private static Border CreateSoftLightBeam(Color c1, Color c2, Point startPt, Point endPt)
        {
            LinearGradientBrush beam = new LinearGradientBrush();
            beam.StartPoint = startPt;
            beam.EndPoint = endPt;
            beam.GradientStops.Add(new GradientStop(Color.FromArgb(0, c1.R, c1.G, c1.B), 0.00));
            beam.GradientStops.Add(new GradientStop(c1, 0.28));
            beam.GradientStops.Add(new GradientStop(c2, 0.58));
            beam.GradientStops.Add(new GradientStop(Color.FromArgb(0, c2.R, c2.G, c2.B), 1.00));
            beam.Freeze();
            return new Border { Background = beam };
        }
    }

    /// <summary>
    /// Obsidian Prism optical console backdrop inspired by RMvdesi/obsidian-prism (crystal-prism-core):
    /// - Deep smoked-obsidian tonal-0 canvas (#08090C) with diagonal facet light plane (172-deg subtle specular wash)
    /// - Ultra-restrained corner prism chromatic dispersion halos (Cobalt / Iris / Coral / Amber at 4%-7% opacity)
    /// - 4 asynchronous irrational-frequency micro-glint star anchors (zero visual clutter, pauses automatically when hidden)
    /// - Optional subtle cursor proximity optical reflection on the obsidian surface
    /// </summary>
    public class ObsidianPrismBackdrop : Grid
    {
        private class GlintAnchor
        {
            public Grid Visual;
            public double U;
            public double V;
            public double Freq;
            public double Phase;
            public double WobFreq;
            public double WobAmp;
            public double WobPhase;
            public double Scale;
        }

        private readonly Canvas _glintCanvas;
        private readonly List<GlintAnchor> _glints = new List<GlintAnchor>();
        private readonly RadialGradientBrush _cursorAuraBrush;
        private readonly Border _cursorAuraLayer;
        private readonly Stopwatch _clock = Stopwatch.StartNew();
        private bool _hooked;

        public ObsidianPrismBackdrop()
        {
            IsHitTestVisible = false;
            ClipToBounds = true;

            // 1. Base tonal-0 smoked obsidian canvas (#08090C -> #0B0C10)
            LinearGradientBrush baseObsidian = new LinearGradientBrush();
            baseObsidian.StartPoint = new Point(0.15, 0);
            baseObsidian.EndPoint = new Point(0.85, 1);
            baseObsidian.GradientStops.Add(new GradientStop(UiTheme.ColorFromHex("#FF0B0D12"), 0.0));
            baseObsidian.GradientStops.Add(new GradientStop(UiTheme.ColorFromHex("#FF08090C"), 0.55));
            baseObsidian.GradientStops.Add(new GradientStop(UiTheme.ColorFromHex("#FF0A0B0F"), 1.0));
            baseObsidian.Freeze();
            Background = baseObsidian;

            // 2. Diagonal cut obsidian prism facet sheen (mirrors --_sh: 172deg smoked facet)
            LinearGradientBrush facetSheen = new LinearGradientBrush();
            facetSheen.StartPoint = new Point(0.0, 0.0);
            facetSheen.EndPoint = new Point(0.85, 1.0);
            facetSheen.GradientStops.Add(new GradientStop(Color.FromArgb(14, 255, 255, 255), 0.00));
            facetSheen.GradientStops.Add(new GradientStop(Color.FromArgb(6, 180, 200, 240), 0.34));
            facetSheen.GradientStops.Add(new GradientStop(Color.FromArgb(0, 10, 11, 16), 0.52));
            facetSheen.GradientStops.Add(new GradientStop(Color.FromArgb(26, 0, 0, 0), 1.00));
            facetSheen.Freeze();
            Children.Add(new Border { Background = facetSheen });

            // 3. Whisper-soft corner chromatic prism dispersions (Cobalt + Iris top-left, Coral + Amber bottom-right)
            RadialGradientBrush tlDispersion = new RadialGradientBrush();
            tlDispersion.Center = new Point(0.12, 0.08);
            tlDispersion.GradientOrigin = new Point(0.12, 0.08);
            tlDispersion.RadiusX = 0.52;
            tlDispersion.RadiusY = 0.62;
            tlDispersion.GradientStops.Add(new GradientStop(Color.FromArgb(22, 76, 141, 246), 0.00));
            tlDispersion.GradientStops.Add(new GradientStop(Color.FromArgb(12, 155, 114, 203), 0.42));
            tlDispersion.GradientStops.Add(new GradientStop(Color.FromArgb(0, 8, 9, 12), 1.00));
            tlDispersion.Freeze();
            Children.Add(new Border { Background = tlDispersion });

            RadialGradientBrush brDispersion = new RadialGradientBrush();
            brDispersion.Center = new Point(0.90, 0.92);
            brDispersion.GradientOrigin = new Point(0.90, 0.92);
            brDispersion.RadiusX = 0.48;
            brDispersion.RadiusY = 0.58;
            brDispersion.GradientStops.Add(new GradientStop(Color.FromArgb(18, 242, 184, 75), 0.00));
            brDispersion.GradientStops.Add(new GradientStop(Color.FromArgb(10, 217, 101, 112), 0.44));
            brDispersion.GradientStops.Add(new GradientStop(Color.FromArgb(0, 8, 9, 12), 1.00));
            brDispersion.Freeze();
            Children.Add(new Border { Background = brDispersion });

            // 4. Diagonal micro-prism fracture hairlines (very low 4% white opacity)
            Canvas facetLines = new Canvas();
            Line diagA = new Line { X1 = 0, Y1 = 160, X2 = 340, Y2 = 0, Stroke = UiTheme.BrushFromHex("#0BFFFFFF"), StrokeThickness = 1 };
            Line diagB = new Line { X1 = 560, Y1 = 420, X2 = 900, Y2 = 160, Stroke = UiTheme.BrushFromHex("#09FFFFFF"), StrokeThickness = 1 };
            facetLines.Children.Add(diagA);
            facetLines.Children.Add(diagB);
            Children.Add(facetLines);

            // 5. Subtle cursor-following optical reflection layer
            _cursorAuraBrush = new RadialGradientBrush();
            _cursorAuraBrush.Center = new Point(0.5, 0.5);
            _cursorAuraBrush.GradientOrigin = new Point(0.5, 0.5);
            _cursorAuraBrush.RadiusX = 0.36;
            _cursorAuraBrush.RadiusY = 0.48;
            _cursorAuraBrush.GradientStops.Add(new GradientStop(Color.FromArgb(20, 220, 232, 255), 0.0));
            _cursorAuraBrush.GradientStops.Add(new GradientStop(Color.FromArgb(9, 155, 114, 203), 0.42));
            _cursorAuraBrush.GradientStops.Add(new GradientStop(Color.FromArgb(0, 8, 9, 12), 1.0));
            _cursorAuraLayer = new Border { Background = _cursorAuraBrush, Opacity = 0.0 };
            Children.Add(_cursorAuraLayer);

            // 6. Four irrational-frequency asynchronous prism star glints (ported from crystal-prism-core)
            _glintCanvas = new Canvas();
            Children.Add(_glintCanvas);

            double[,] anchorSpecs = new double[,]
            {
                { 0.17, 0.28, 0.2718282, 0.15, 0.0713, 0.55, 0.4, 1.00 },
                { 0.43, 0.68, 0.3819660, 1.72, 0.0527, 0.62, 2.1, 0.90 },
                { 0.68, 0.26, 0.2236068, 3.29, 0.0891, 0.48, 4.3, 1.05 },
                { 0.86, 0.64, 0.3141593, 4.86, 0.0618, 0.58, 5.6, 0.85 }
            };
            Color[] anchorCols = new Color[] { UiTheme.PrismCobalt, UiTheme.PrismIris, Colors.White, UiTheme.PrismAmber };

            for (int i = 0; i < 4; i++)
            {
                Grid gNode = CreateMicroStarNode(anchorCols[i], anchorSpecs[i, 7]);
                _glintCanvas.Children.Add(gNode);
                _glints.Add(new GlintAnchor
                {
                    Visual = gNode,
                    U = anchorSpecs[i, 0],
                    V = anchorSpecs[i, 1],
                    Freq = anchorSpecs[i, 2],
                    Phase = anchorSpecs[i, 3],
                    WobFreq = anchorSpecs[i, 4],
                    WobAmp = anchorSpecs[i, 5],
                    WobPhase = anchorSpecs[i, 6],
                    Scale = anchorSpecs[i, 7]
                });
            }

            SizeChanged += (s, e) => RepositionGlints();
            Loaded += (s, e) => { RepositionGlints(); Hook(); };
            IsVisibleChanged += (s, e) => { if (IsVisible) Hook(); else Unhook(); };
            Unloaded += (s, e) => Unhook();
        }

        public void AttachPointerSource(FrameworkElement host)
        {
            if (host == null) return;
            host.MouseEnter += (s, e) => MotionHelper.AnimateOpacity(_cursorAuraLayer, 1.0, 240, null);
            host.MouseLeave += (s, e) => MotionHelper.AnimateOpacity(_cursorAuraLayer, 0.0, 320, null);
            host.MouseMove += (s, e) =>
            {
                double w = host.ActualWidth;
                double h = host.ActualHeight;
                if (w > 4 && h > 4)
                {
                    Point p = e.GetPosition(host);
                    Point norm = new Point(Math.Max(0.0, Math.Min(1.0, p.X / w)), Math.Max(0.0, Math.Min(1.0, p.Y / h)));
                    _cursorAuraBrush.Center = norm;
                    _cursorAuraBrush.GradientOrigin = norm;
                }
            };
        }

        private static Grid CreateMicroStarNode(Color tint, double scale)
        {
            double size = 20.0 * scale;
            Grid g = new Grid { Width = size, Height = size, Opacity = 0.08 };

            RadialGradientBrush halo = new RadialGradientBrush(
                Color.FromArgb(140, tint.R, tint.G, tint.B),
                Color.FromArgb(0, tint.R, tint.G, tint.B));
            halo.Freeze();
            g.Children.Add(new Ellipse { Width = size, Height = size, Fill = halo });

            double mid = size * 0.5;
            g.Children.Add(new Line { X1 = mid, Y1 = 2, X2 = mid, Y2 = size - 2, Stroke = UiTheme.BrushFromHex("#CCFFFFFF"), StrokeThickness = 0.9 });
            g.Children.Add(new Line { X1 = 2, Y1 = mid, X2 = size - 2, Y2 = mid, Stroke = UiTheme.BrushFromHex("#CCFFFFFF"), StrokeThickness = 0.9 });
            return g;
        }

        private void RepositionGlints()
        {
            double w = ActualWidth > 10 ? ActualWidth : 840;
            double h = ActualHeight > 10 ? ActualHeight : 360;
            foreach (GlintAnchor a in _glints)
            {
                Canvas.SetLeft(a.Visual, w * a.U - a.Visual.Width * 0.5);
                Canvas.SetTop(a.Visual, h * a.V - a.Visual.Height * 0.5);
            }
        }

        private void Hook()
        {
            if (_hooked) return;
            CompositionTarget.Rendering += OnRenderGlints;
            _hooked = true;
        }

        private void Unhook()
        {
            if (!_hooked) return;
            CompositionTarget.Rendering -= OnRenderGlints;
            _hooked = false;
        }

        private void OnRenderGlints(object sender, EventArgs e)
        {
            double t = _clock.Elapsed.TotalSeconds;
            double twoPi = Math.PI * 2.0;
            for (int i = 0; i < _glints.Count; i++)
            {
                GlintAnchor a = _glints[i];
                double wob = a.WobAmp * Math.Sin(t * twoPi * a.WobFreq + a.WobPhase);
                double wave = Math.Sin(t * twoPi * a.Freq + a.Phase + wob);
                double glint = wave > 0.0 ? Math.Pow(wave, 12.0) : 0.0;
                a.Visual.Opacity = 0.07 + glint * 0.62;
            }
        }
    }

    /// <summary>
    /// Restrained silver-gold ClickSpark micro-burst overlay (zero idle overhead).
    /// </summary>
    public class ClickSparkLayer : Canvas
    {
        private class SparkRay
        {
            public Line Visual;
            public double OriginX;
            public double OriginY;
            public double AngleRad;
            public double MaxRadius;
            public double StartTime;
            public double Duration;
        }

        private readonly List<SparkRay> _activeSparks = new List<SparkRay>();
        private readonly Stopwatch _clock = Stopwatch.StartNew();
        private bool _hooked;

        public ClickSparkLayer()
        {
            IsHitTestVisible = false;
            ClipToBounds = true;
            Background = Brushes.Transparent;
        }

        public void TriggerSpark(Point origin, Color primaryColor, Color secondaryColor)
        {
            double now = _clock.Elapsed.TotalSeconds;
            int count = 8;
            double angleOffset = (now * 2.7) % (Math.PI * 2.0);

            for (int i = 0; i < count; i++)
            {
                double ang = angleOffset + (i * Math.PI * 2.0 / count);
                Color col = (i % 2 == 0) ? primaryColor : secondaryColor;
                SolidColorBrush brush = new SolidColorBrush(col);

                Line ray = new Line
                {
                    Stroke = brush,
                    StrokeThickness = (i % 2 == 0) ? 1.5 : 1.15,
                    StrokeStartLineCap = PenLineCap.Round,
                    StrokeEndLineCap = PenLineCap.Round,
                    X1 = origin.X,
                    Y1 = origin.Y,
                    X2 = origin.X,
                    Y2 = origin.Y,
                    Opacity = 0.78
                };

                Children.Add(ray);
                _activeSparks.Add(new SparkRay
                {
                    Visual = ray,
                    OriginX = origin.X,
                    OriginY = origin.Y,
                    AngleRad = ang,
                    MaxRadius = (i % 2 == 0) ? 18.0 : 12.0,
                    StartTime = now,
                    Duration = 0.25
                });
            }

            if (!_hooked)
            {
                CompositionTarget.Rendering += OnRenderSparks;
                _hooked = true;
            }
        }

        private void OnRenderSparks(object sender, EventArgs e)
        {
            double now = _clock.Elapsed.TotalSeconds;

            for (int i = _activeSparks.Count - 1; i >= 0; i--)
            {
                SparkRay sp = _activeSparks[i];
                double t = (now - sp.StartTime) / sp.Duration;
                if (t >= 1.0)
                {
                    Children.Remove(sp.Visual);
                    _activeSparks.RemoveAt(i);
                    continue;
                }

                double inv = 1.0 - t;
                double easeOut = 1.0 - inv * inv * inv;
                double tailEase = t * t;

                double rHead = sp.MaxRadius * easeOut;
                double rTail = sp.MaxRadius * (tailEase * 0.92);
                double cos = Math.Cos(sp.AngleRad);
                double sin = Math.Sin(sp.AngleRad);

                sp.Visual.X1 = sp.OriginX + cos * rTail;
                sp.Visual.Y1 = sp.OriginY + sin * rTail;
                sp.Visual.X2 = sp.OriginX + cos * rHead;
                sp.Visual.Y2 = sp.OriginY + sin * rHead;
                sp.Visual.Opacity = Math.Max(0.0, (1.0 - t) * 0.72);
            }

            if (_activeSparks.Count == 0 && _hooked)
            {
                CompositionTarget.Rendering -= OnRenderSparks;
                _hooked = false;
            }
        }
    }
}
