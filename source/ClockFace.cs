using System;
using System.Globalization;
using System.Windows;
using System.Windows.Media;

namespace PinClock
{
    /// <summary>
    /// Vector-drawn analog clock face. The static dial is cached as a DrawingGroup;
    /// only the hands are re-drawn on each frame, which keeps CPU use tiny.
    /// All measurements are based on a 360-unit reference radius (the reference art).
    /// </summary>
    public sealed class ClockFace : FrameworkElement
    {
        // Reference geometry, in units relative to a 360-unit face radius.
        private const double TickOuter = 348.5;
        private const double TickInner = 319.2;
        private const double TickWidth = 7.6;
        private const double NumeralRadius = 265.4;
        private const double HandWidth = 23.0;
        private const double HourHandLength = 201.0;
        private const double MinuteHandLength = 340.0;
        private const double SecondWidth = 4.3;
        private const double SecondTip = 348.4;
        private const double SecondTail = 58.0;
        private const double HubWhite = 21.7;
        private const double HubOrange = 14.9;
        private const double HubHole = 5.6;
        private const double CapHeightRatio = 0.7229; // Segoe UI digit ink height / em size

        private DateTime _now = DateTime.Now;
        private bool _showSeconds = true;
        private DrawingGroup _faceDrawing;
        private double _cachedRadius = -1;

        private static readonly Brush WhiteBrush = FrozenBrush(0xF5, 0xF5, 0xF8);
        private static readonly Brush GrayBrush = FrozenBrush(0x5C, 0x5C, 0x5C);
        private static readonly Brush OrangeBrush = FrozenBrush(0xFF, 0x9F, 0x0A);
        private static readonly Brush BlackBrush = FrozenBrush(0x00, 0x00, 0x00);
        private static readonly Typeface NumeralTypeface =
            new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);

        public DateTime Now
        {
            get { return _now; }
            set
            {
                _now = value;
                InvalidateVisual();
            }
        }

        public bool ShowSeconds
        {
            get { return _showSeconds; }
            set
            {
                if (_showSeconds != value)
                {
                    _showSeconds = value;
                    InvalidateVisual();
                }
            }
        }

        private static Brush FrozenBrush(byte r, byte g, byte b)
        {
            SolidColorBrush brush = new SolidColorBrush(Color.FromRgb(r, g, b));
            brush.Freeze();
            return brush;
        }

        protected override void OnRenderSizeChanged(SizeChangedInfo sizeInfo)
        {
            base.OnRenderSizeChanged(sizeInfo);
            _faceDrawing = null;
            _cachedRadius = -1;
            InvalidateVisual();
        }

        protected override void OnRender(DrawingContext dc)
        {
            double w = ActualWidth;
            double h = ActualHeight;
            if (w <= 1 || h <= 1) return;

            double side = Math.Min(w, h);
            double radius = side * 0.464; // 7.2% margin around the face for the shadow
            Point center = new Point(w / 2.0, h / 2.0);

            if (_faceDrawing == null || Math.Abs(_cachedRadius - radius) > 0.001)
            {
                BuildFace(radius, center);
            }
            dc.DrawDrawing(_faceDrawing);

            double scale = radius / 360.0;
            double seconds = _now.Second + _now.Millisecond / 1000.0;
            double minutes = _now.Minute + seconds / 60.0;
            double hours = (_now.Hour % 12) + minutes / 60.0;

            double hourAngle = hours * 30.0;
            double minuteAngle = minutes * 6.0;
            double secondAngle = seconds * 6.0;

            DrawCapsuleHand(dc, center, hourAngle, HourHandLength * scale, HandWidth * scale, WhiteBrush);
            DrawCapsuleHand(dc, center, minuteAngle, MinuteHandLength * scale, HandWidth * scale, WhiteBrush);

            if (_showSeconds)
            {
                double sw = SecondWidth * scale;
                Point tail = Polar(center, (-SecondTail + SecondWidth / 2.0) * scale, secondAngle);
                Point tip = Polar(center, (SecondTip - SecondWidth / 2.0) * scale, secondAngle);
                Pen pen = new Pen(OrangeBrush, sw);
                pen.StartLineCap = PenLineCap.Round;
                pen.EndLineCap = PenLineCap.Round;
                dc.DrawLine(pen, tail, tip);
            }

            dc.DrawEllipse(WhiteBrush, null, center, HubWhite * scale, HubWhite * scale);
            dc.DrawEllipse(OrangeBrush, null, center, HubOrange * scale, HubOrange * scale);
            dc.DrawEllipse(BlackBrush, null, center, HubHole * scale, HubHole * scale);
        }

        private void BuildFace(double radius, Point center)
        {
            double scale = radius / 360.0;
            DrawingGroup group = new DrawingGroup();
            using (DrawingContext dc = group.Open())
            {
                // Black disc.
                dc.DrawEllipse(BlackBrush, null, center, radius, radius);

                // 60 minute ticks, with every fifth tick highlighted in white.
                double tickWidth = TickWidth * scale;
                double outer = TickOuter * scale - tickWidth / 2.0;
                double inner = TickInner * scale + tickWidth / 2.0;
                Pen grayPen = MakePen(GrayBrush, tickWidth);
                Pen whitePen = MakePen(WhiteBrush, tickWidth);
                for (int i = 0; i < 60; i++)
                {
                    double angle = i * 6.0;
                    Point a = Polar(center, inner, angle);
                    Point b = Polar(center, outer, angle);
                    dc.DrawLine((i % 5 == 0) ? whitePen : grayPen, a, b);
                }

                // Numerals 1..12, centred on their ink bounds at a fixed radius.
                double fontSize = (60.5 * scale) / CapHeightRatio;
                double textRadius = NumeralRadius * scale;
                double pixelsPerDip = VisualTreeHelper.GetDpi(this).PixelsPerDip;
                for (int hour = 1; hour <= 12; hour++)
                {
                    string text = hour.ToString(CultureInfo.InvariantCulture);
                    double angle = hour * 30.0;
                    Point target = Polar(center, textRadius, angle);
                    FormattedText ft = new FormattedText(
                        text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                        NumeralTypeface, fontSize, WhiteBrush, pixelsPerDip);
                    Geometry geometry = ft.BuildGeometry(new Point(0, 0));
                    Rect bounds = geometry.Bounds;
                    double dx = target.X - (bounds.Left + bounds.Width / 2.0);
                    double dy = target.Y - (bounds.Top + bounds.Height / 2.0);
                    dc.PushTransform(new TranslateTransform(dx, dy));
                    dc.DrawGeometry(WhiteBrush, null, geometry);
                    dc.Pop();
                }
            }
            group.Freeze();
            _faceDrawing = group;
            _cachedRadius = radius;
        }

        private static Pen MakePen(Brush brush, double thickness)
        {
            Pen pen = new Pen(brush, thickness);
            pen.StartLineCap = PenLineCap.Round;
            pen.EndLineCap = PenLineCap.Round;
            pen.Freeze();
            return pen;
        }

        private static Point Polar(Point center, double radius, double angleDegrees)
        {
            double rad = angleDegrees * Math.PI / 180.0;
            return new Point(center.X + radius * Math.Sin(rad), center.Y - radius * Math.Cos(rad));
        }

        private static void DrawCapsuleHand(DrawingContext dc, Point center, double angleDegrees,
            double length, double width, Brush brush)
        {
            double r = width / 2.0;
            dc.PushTransform(new RotateTransform(angleDegrees, center.X, center.Y));
            // The rounded top cap ends exactly at distance "length" from the centre;
            // the rounded base extends r past the centre and is hidden by the hub.
            Rect rect = new Rect(center.X - r, center.Y - length, width, length + r);
            dc.DrawRoundedRectangle(brush, null, rect, r, r);
            dc.Pop();
        }
    }
}
