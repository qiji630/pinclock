using System;
using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace PinClock
{
    public enum ClockIcon
    {
        PinOn,
        PinOff,
        More,
        Close
    }

    /// <summary>A small circular, fully custom-drawn hover button.</summary>
    public sealed class IconButton : FrameworkElement
    {
        private const string IconFontName = "Segoe MDL2 Assets";
        private static readonly Brush TrackBrush = FrozenBrush(0x2C, 0x2C, 0x2E);
        private static readonly Brush TrackHoverBrush = FrozenBrush(0x3A, 0x3A, 0x3C);
        private static readonly Brush TrackPressedBrush = FrozenBrush(0x48, 0x48, 0x4A);
        private static readonly Brush AccentBrush = FrozenBrush(0xFF, 0x9F, 0x0A);
        private static readonly Brush AccentHoverBrush = FrozenBrush(0xFF, 0xB3, 0x40);
        private static readonly Brush LightBrush = FrozenBrush(0xF5, 0xF5, 0xF8);
        private static readonly Brush DarkInkBrush = FrozenBrush(0x0A, 0x0A, 0x0A);

        private bool _hover;
        private bool _pressed;
        private bool _accent;
        private ClockIcon _icon;

        public event EventHandler Click;

        public IconButton()
        {
            Width = 30;
            Height = 30;
            Cursor = Cursors.Hand;
            Focusable = false;
            SnapsToDevicePixels = false;
            MouseEnter += delegate { _hover = true; InvalidateVisual(); };
            MouseLeave += delegate { _hover = false; _pressed = false; InvalidateVisual(); };
            MouseLeftButtonDown += OnMouseDown;
            MouseLeftButtonUp += OnMouseUp;
            LostMouseCapture += delegate { _pressed = false; InvalidateVisual(); };
        }

        public ClockIcon Icon
        {
            get { return _icon; }
            set { if (_icon != value) { _icon = value; InvalidateVisual(); } }
        }

        public bool Accent
        {
            get { return _accent; }
            set { if (_accent != value) { _accent = value; InvalidateVisual(); } }
        }

        private static Brush FrozenBrush(byte r, byte g, byte b)
        {
            SolidColorBrush b2 = new SolidColorBrush(Color.FromRgb(r, g, b));
            b2.Freeze();
            return b2;
        }

        private void OnMouseDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ChangedButton != MouseButton.Left) return;
            _pressed = true;
            CaptureMouse();
            InvalidateVisual();
            e.Handled = true;
        }

        private void OnMouseUp(object sender, MouseButtonEventArgs e)
        {
            if (e.ChangedButton != MouseButton.Left) return;
            bool inside = IsMouseOver;
            _pressed = false;
            ReleaseMouseCapture();
            InvalidateVisual();
            e.Handled = true;
            if (inside && Click != null) Click(this, EventArgs.Empty);
        }

        protected override void OnRender(DrawingContext dc)
        {
            double cx = ActualWidth / 2.0;
            double cy = ActualHeight / 2.0;
            if (cx <= 0 || cy <= 0) return;

            Brush background;
            if (_accent)
            {
                background = _hover ? AccentHoverBrush : AccentBrush;
            }
            else
            {
                background = _pressed ? TrackPressedBrush : (_hover ? TrackHoverBrush : TrackBrush);
            }

            double r = Math.Min(ActualWidth, ActualHeight) / 2.0 - 0.5;
            dc.DrawEllipse(background, null, new Point(cx, cy), r, r);

            string glyph;
            switch (_icon)
            {
                case ClockIcon.PinOn: glyph = "\uE840"; break;
                case ClockIcon.PinOff: glyph = "\uE77A"; break;
                case ClockIcon.Close: glyph = "\uE8BB"; break;
                default: glyph = "\uE712"; break;
            }

            Typeface tf = new Typeface(new FontFamily(IconFontName), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
            double pixelsPerDip = VisualTreeHelper.GetDpi(this).PixelsPerDip;
            FormattedText ft = new FormattedText(glyph, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                tf, 13.5, _accent ? DarkInkBrush : LightBrush, pixelsPerDip);
            Geometry geometry = ft.BuildGeometry(new Point(0, 0));
            Rect bounds = geometry.Bounds;
            double dx = cx - (bounds.Left + bounds.Width / 2.0);
            double dy = cy - (bounds.Top + bounds.Height / 2.0);
            dc.PushTransform(new TranslateTransform(dx, dy));
            dc.DrawGeometry(_accent ? DarkInkBrush : LightBrush, null, geometry);
            dc.Pop();
        }
    }
}
