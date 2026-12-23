using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;

namespace AstaPSLauncher.UI
{
    /// <summary>
    /// Official HoYoPlay-style circular golden progress ring with VSync smooth value interpolation
    /// and a continuously spinning luminous outer sweep arc while active.
    /// </summary>
    public class CircularProgressRing : Grid
    {
        private readonly Ellipse _trackEllipse;
        private readonly Path _arcPath;
        private readonly Path _spinGleamPath;
        private readonly RotateTransform _spinTransform;
        private readonly TextBlock _percentText;

        private double _targetValue;
        private double _displayValue;
        private bool _isRenderingHooked;

        public CircularProgressRing(double diameter)
        {
            Width = diameter;
            Height = diameter;

            _trackEllipse = new Ellipse();
            _trackEllipse.Width = diameter;
            _trackEllipse.Height = diameter;
            _trackEllipse.Stroke = UiTheme.BrushFromHex("#3AFFFFFF");
            _trackEllipse.StrokeThickness = 3.2;
            _trackEllipse.Fill = UiTheme.BrushFromHex("#38000000");
            Children.Add(_trackEllipse);

            // Subtle spinning highlight gleam around the track (HoYoPlay verification ring feel)
            _spinGleamPath = new Path();
            _spinGleamPath.Stroke = UiTheme.BrushFromHex("#66FFE680");
            _spinGleamPath.StrokeThickness = 2.0;
            _spinGleamPath.StrokeStartLineCap = PenLineCap.Round;
            _spinGleamPath.StrokeEndLineCap = PenLineCap.Round;
            _spinGleamPath.Data = BuildArcGeometry(diameter, 0, 72);
            _spinTransform = new RotateTransform(0, diameter / 2.0, diameter / 2.0);
            _spinGleamPath.RenderTransform = _spinTransform;
            Children.Add(_spinGleamPath);

            LinearGradientBrush arcGrad = new LinearGradientBrush();
            arcGrad.StartPoint = new Point(0, 0);
            arcGrad.EndPoint = new Point(1, 1);
            arcGrad.GradientStops.Add(new GradientStop(UiTheme.ColorFromHex("#FFFFEA94"), 0.0));
            arcGrad.GradientStops.Add(new GradientStop(UiTheme.ColorFromHex("#FFFFCD28"), 0.55));
            arcGrad.GradientStops.Add(new GradientStop(UiTheme.ColorFromHex("#FFF2B84B"), 1.0));
            arcGrad.Freeze();

            _arcPath = new Path();
            _arcPath.Stroke = arcGrad;
            _arcPath.StrokeThickness = 3.6;
            _arcPath.StrokeStartLineCap = PenLineCap.Round;
            _arcPath.StrokeEndLineCap = PenLineCap.Round;
            Children.Add(_arcPath);

            _percentText = new TextBlock();
            _percentText.Text = "0";
            _percentText.Foreground = Brushes.White;
            _percentText.FontFamily = UiTheme.MainFont;
            _percentText.FontSize = diameter * 0.34;
            _percentText.FontWeight = FontWeights.Bold;
            _percentText.HorizontalAlignment = HorizontalAlignment.Center;
            _percentText.VerticalAlignment = VerticalAlignment.Center;
            Children.Add(_percentText);

            IsVisibleChanged += (s, e) =>
            {
                if (IsVisible) StartActiveAnimations();
                else StopActiveAnimations();
            };

            SetProgress(0);
        }

        public void SetProgress(int percent)
        {
            _targetValue = Math.Max(0, Math.Min(100, percent));
            if (!IsVisible)
            {
                _displayValue = _targetValue;
                RenderCurrent();
            }
        }

        private void StartActiveAnimations()
        {
            DoubleAnimation spin = new DoubleAnimation(0, 360, new Duration(TimeSpan.FromMilliseconds(1500)));
            spin.RepeatBehavior = RepeatBehavior.Forever;
            _spinTransform.BeginAnimation(RotateTransform.AngleProperty, spin);

            if (!_isRenderingHooked)
            {
                CompositionTarget.Rendering += OnRenderFrame;
                _isRenderingHooked = true;
            }
        }

        private void StopActiveAnimations()
        {
            _spinTransform.BeginAnimation(RotateTransform.AngleProperty, null);
            if (_isRenderingHooked)
            {
                CompositionTarget.Rendering -= OnRenderFrame;
                _isRenderingHooked = false;
            }
        }

        private void OnRenderFrame(object sender, EventArgs e)
        {
            double diff = _targetValue - _displayValue;
            if (Math.Abs(diff) < 0.15)
            {
                if (Math.Abs(_displayValue - _targetValue) > 0.001)
                {
                    _displayValue = _targetValue;
                    RenderCurrent();
                }
                return;
            }
            _displayValue += diff * 0.18;
            RenderCurrent();
        }

        private void RenderCurrent()
        {
            _percentText.Text = ((int)Math.Round(_displayValue)).ToString();
            if (_displayValue <= 0.1)
            {
                _arcPath.Data = null;
                return;
            }
            double sweep = _displayValue >= 99.9 ? 359.95 : (_displayValue / 100.0) * 360.0;
            _arcPath.Data = BuildArcGeometry(Width, 0, sweep);
        }

        private static Geometry BuildArcGeometry(double diameter, double startDeg, double sweepDeg)
        {
            double r = (diameter - 3.8) / 2.0;
            double cx = diameter / 2.0;
            double cy = diameter / 2.0;

            double startRad = (startDeg - 90.0) * Math.PI / 180.0;
            double endRad = (startDeg + sweepDeg - 90.0) * Math.PI / 180.0;

            Point startPoint = new Point(cx + r * Math.Cos(startRad), cy + r * Math.Sin(startRad));
            Point endPoint = new Point(cx + r * Math.Cos(endRad), cy + r * Math.Sin(endRad));
            bool isLargeArc = sweepDeg > 180.0;

            PathFigure fig = new PathFigure();
            fig.StartPoint = startPoint;
            fig.IsClosed = false;
            fig.Segments.Add(new ArcSegment(endPoint, new Size(r, r), 0, isLargeArc, SweepDirection.Clockwise, true));

            PathGeometry geom = new PathGeometry();
            geom.Figures.Add(fig);
            return geom;
        }
    }
}
