using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;

namespace AstaPSLauncher.UI
{
    /// <summary>
    /// HoYoPlay-grade GPU-composited micro-interaction and motion animation library.
    /// </summary>
    public static class MotionHelper
    {
        public static IEasingFunction EaseOutCubic()
        {
            return new CubicEase { EasingMode = EasingMode.EaseOut };
        }

        public static IEasingFunction EaseOutQuart()
        {
            return new PowerEase { Power = 4, EasingMode = EasingMode.EaseOut };
        }

        public static IEasingFunction EaseOutQuint()
        {
            return new QuinticEase { EasingMode = EasingMode.EaseOut };
        }

        public static IEasingFunction EaseOutExpo()
        {
            return new ExponentialEase { Exponent = 5.5, EasingMode = EasingMode.EaseOut };
        }

        public static IEasingFunction EaseInOutSine()
        {
            return new SineEase { EasingMode = EasingMode.EaseInOut };
        }

        public static IEasingFunction EaseOutBack(double amplitude)
        {
            return new BackEase { Amplitude = amplitude, EasingMode = EasingMode.EaseOut };
        }

        public static void EnsureTransformGroup(FrameworkElement el, out ScaleTransform scale, out TranslateTransform translate, out RotateTransform rotate)
        {
            TransformGroup tg = el.RenderTransform as TransformGroup;
            if (tg != null && tg.Children.Count >= 3 &&
                tg.Children[0] is ScaleTransform &&
                tg.Children[1] is RotateTransform &&
                tg.Children[2] is TranslateTransform)
            {
                scale = (ScaleTransform)tg.Children[0];
                rotate = (RotateTransform)tg.Children[1];
                translate = (TranslateTransform)tg.Children[2];
                return;
            }

            scale = new ScaleTransform(1.0, 1.0);
            rotate = new RotateTransform(0.0);
            translate = new TranslateTransform(0.0, 0.0);

            TransformGroup newGroup = new TransformGroup();
            newGroup.Children.Add(scale);
            newGroup.Children.Add(rotate);
            newGroup.Children.Add(translate);

            el.RenderTransformOrigin = new Point(0.5, 0.5);
            el.RenderTransform = newGroup;
        }

        public static void AnimateScale(ScaleTransform st, double toScale, int ms, IEasingFunction easing)
        {
            Duration dur = new Duration(TimeSpan.FromMilliseconds(ms));
            DoubleAnimation ax = new DoubleAnimation(toScale, dur) { EasingFunction = easing };
            DoubleAnimation ay = new DoubleAnimation(toScale, dur) { EasingFunction = easing };
            st.BeginAnimation(ScaleTransform.ScaleXProperty, ax);
            st.BeginAnimation(ScaleTransform.ScaleYProperty, ay);
        }

        public static void AnimateTranslate(TranslateTransform tt, double toX, double toY, int ms, IEasingFunction easing)
        {
            Duration dur = new Duration(TimeSpan.FromMilliseconds(ms));
            tt.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(toX, dur) { EasingFunction = easing });
            tt.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(toY, dur) { EasingFunction = easing });
        }

        public static void AnimateRotate(RotateTransform rt, double toAngle, int ms, IEasingFunction easing)
        {
            Duration dur = new Duration(TimeSpan.FromMilliseconds(ms));
            rt.BeginAnimation(RotateTransform.AngleProperty, new DoubleAnimation(toAngle, dur) { EasingFunction = easing });
        }

        public static void AnimateOpacity(UIElement el, double toOpacity, int ms, Action onCompleted)
        {
            DoubleAnimation anim = new DoubleAnimation(toOpacity, new Duration(TimeSpan.FromMilliseconds(ms)));
            anim.EasingFunction = EaseOutCubic();
            if (onCompleted != null)
            {
                anim.Completed += (s, e) => onCompleted();
            }
            el.BeginAnimation(UIElement.OpacityProperty, anim);
        }

        public static void AnimateBrushColor(SolidColorBrush brush, Color toColor, int ms)
        {
            if (brush == null || brush.IsFrozen) return;
            ColorAnimation anim = new ColorAnimation(toColor, new Duration(TimeSpan.FromMilliseconds(ms)));
            anim.EasingFunction = EaseOutCubic();
            brush.BeginAnimation(SolidColorBrush.ColorProperty, anim);
        }

        /// <summary>
        /// Attaches silky spring hover-lift and tactile press-down animation to any interactive control.
        /// </summary>
        public static void AttachSpringHover(FrameworkElement el, double hoverScale, double pressScale, double hoverOffsetY)
        {
            ScaleTransform st;
            TranslateTransform tt;
            RotateTransform rt;
            EnsureTransformGroup(el, out st, out tt, out rt);

            el.MouseEnter += (s, e) =>
            {
                AnimateScale(st, hoverScale, 200, EaseOutBack(0.32));
                if (Math.Abs(hoverOffsetY) > 0.01)
                    AnimateTranslate(tt, 0, hoverOffsetY, 200, EaseOutCubic());
            };
            el.MouseLeave += (s, e) =>
            {
                AnimateScale(st, 1.0, 190, EaseOutCubic());
                if (Math.Abs(hoverOffsetY) > 0.01)
                    AnimateTranslate(tt, 0, 0, 190, EaseOutCubic());
            };
            el.PreviewMouseLeftButtonDown += (s, e) =>
            {
                AnimateScale(st, pressScale, 90, EaseOutCubic());
            };
            el.PreviewMouseLeftButtonUp += (s, e) =>
            {
                AnimateScale(st, el.IsMouseOver ? hoverScale : 1.0, 160, EaseOutBack(0.3));
            };
        }

        /// <summary>
        /// Staggered GPU slide + fade + scale reveal used for HoYoPlay window entrance & popover opens.
        /// </summary>
        public static void PlayEntranceReveal(FrameworkElement el, double fromX, double fromY, double fromScale, int durationMs, int delayMs)
        {
            ScaleTransform st;
            TranslateTransform tt;
            RotateTransform rt;
            EnsureTransformGroup(el, out st, out tt, out rt);

            el.Opacity = 0;
            st.ScaleX = fromScale;
            st.ScaleY = fromScale;
            tt.X = fromX;
            tt.Y = fromY;

            TimeSpan delay = TimeSpan.FromMilliseconds(delayMs);
            Duration dur = new Duration(TimeSpan.FromMilliseconds(durationMs));
            IEasingFunction ease = EaseOutQuart();

            DoubleAnimation aOp = new DoubleAnimation(0, 1, dur) { BeginTime = delay, EasingFunction = ease };
            DoubleAnimation aTx = new DoubleAnimation(fromX, 0, dur) { BeginTime = delay, EasingFunction = ease };
            DoubleAnimation aTy = new DoubleAnimation(fromY, 0, dur) { BeginTime = delay, EasingFunction = ease };
            DoubleAnimation aSx = new DoubleAnimation(fromScale, 1.0, dur) { BeginTime = delay, EasingFunction = ease };
            DoubleAnimation aSy = new DoubleAnimation(fromScale, 1.0, dur) { BeginTime = delay, EasingFunction = ease };

            el.BeginAnimation(UIElement.OpacityProperty, aOp);
            tt.BeginAnimation(TranslateTransform.XProperty, aTx);
            tt.BeginAnimation(TranslateTransform.YProperty, aTy);
            st.BeginAnimation(ScaleTransform.ScaleXProperty, aSx);
            st.BeginAnimation(ScaleTransform.ScaleYProperty, aSy);
        }

        public static void PlaySlideFadeOut(FrameworkElement el, double toX, double toY, double toScale, int durationMs, Action onDone)
        {
            ScaleTransform st;
            TranslateTransform tt;
            RotateTransform rt;
            EnsureTransformGroup(el, out st, out tt, out rt);

            Duration dur = new Duration(TimeSpan.FromMilliseconds(durationMs));
            IEasingFunction ease = EaseOutCubic();

            DoubleAnimation aOp = new DoubleAnimation(0, dur) { EasingFunction = ease };
            if (onDone != null) aOp.Completed += (s, e) => onDone();

            el.BeginAnimation(UIElement.OpacityProperty, aOp);
            tt.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(toX, dur) { EasingFunction = ease });
            tt.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(toY, dur) { EasingFunction = ease });
            st.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(toScale, dur) { EasingFunction = ease });
            st.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(toScale, dur) { EasingFunction = ease });
        }

        public static void AnimateDouble(DependencyObject target, DependencyProperty prop, double toValue, int ms, IEasingFunction easing)
        {
            if (target == null) return;
            DoubleAnimation anim = new DoubleAnimation(toValue, new Duration(TimeSpan.FromMilliseconds(ms))) { EasingFunction = easing };
            IAnimatable animatable = target as IAnimatable;
            if (animatable != null)
            {
                animatable.BeginAnimation(prop, anim);
            }
        }

        /// <summary>
        /// Motion Primitives smooth spring width/height animation.
        /// </summary>
        public static void AnimateWidth(FrameworkElement el, double toWidth, int ms, IEasingFunction easing)
        {
            if (el == null) return;
            DoubleAnimation anim = new DoubleAnimation(toWidth, new Duration(TimeSpan.FromMilliseconds(ms))) { EasingFunction = easing };
            el.BeginAnimation(FrameworkElement.WidthProperty, anim);
        }

        /// <summary>
        /// Triggers a smooth diagonal light-sweep glint across a button container (signature HoYoPlay golden shimmer!).
        /// </summary>
        public static void TriggerLightSweep(TranslateTransform shimmerTransform, double startX, double endX, int durationMs)
        {
            if (shimmerTransform == null) return;
            DoubleAnimation sweep = new DoubleAnimation(startX, endX, new Duration(TimeSpan.FromMilliseconds(durationMs)));
            sweep.EasingFunction = EaseInOutSine();
            shimmerTransform.BeginAnimation(TranslateTransform.XProperty, sweep);
        }

        /// <summary>
        /// Creates a tilted soft light-sweep sheen strip clipped inside a capsule/pill button.
        /// </summary>
        public static Border CreateShimmerSheen(double containerWidth, double containerHeight, double cornerRadius, Color highlightColor, out TranslateTransform sweepTransform)
        {
            Border clipHost = new Border();
            clipHost.CornerRadius = new CornerRadius(cornerRadius);
            clipHost.ClipToBounds = true;
            clipHost.IsHitTestVisible = false;
            clipHost.Clip = new RectangleGeometry(new Rect(0, 0, containerWidth, containerHeight), cornerRadius, cornerRadius);

            LinearGradientBrush grad = new LinearGradientBrush();
            grad.StartPoint = new Point(0, 0);
            grad.EndPoint = new Point(1, 0);
            grad.GradientStops.Add(new GradientStop(Color.FromArgb(0, highlightColor.R, highlightColor.G, highlightColor.B), 0.0));
            grad.GradientStops.Add(new GradientStop(Color.FromArgb(140, highlightColor.R, highlightColor.G, highlightColor.B), 0.5));
            grad.GradientStops.Add(new GradientStop(Color.FromArgb(0, highlightColor.R, highlightColor.G, highlightColor.B), 1.0));

            Rectangle bar = new Rectangle();
            bar.Width = 76;
            bar.Height = containerHeight * 2.2;
            bar.Fill = grad;
            bar.HorizontalAlignment = HorizontalAlignment.Left;
            bar.VerticalAlignment = VerticalAlignment.Center;

            TransformGroup tg = new TransformGroup();
            tg.Children.Add(new SkewTransform(-24, 0));
            sweepTransform = new TranslateTransform(-120, 0);
            tg.Children.Add(sweepTransform);
            bar.RenderTransform = tg;

            clipHost.Child = bar;
            return clipHost;
        }
    }
}
