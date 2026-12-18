using System;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace PinClock
{
    /// <summary>
    /// Bottom-right resize handle. Raises drag events with screen positions in
    /// device-independent pixels so the window can resize itself smoothly.
    /// </summary>
    public sealed class ResizeGrip : FrameworkElement
    {
        private static readonly Brush TrackBrush = FrozenBrush(0x2C, 0x2C, 0x2E);
        private static readonly Brush TrackHoverBrush = FrozenBrush(0x3A, 0x3A, 0x3C);
        private static readonly Brush TrackPressedBrush = FrozenBrush(0x48, 0x48, 0x4A);
        private static readonly Brush LightBrush = FrozenBrush(0xF5, 0xF5, 0xF8);

        private bool _hover;
        private bool _pressed;

        public event Action<Point> DragStarted;
        public event Action<Point> DragMoved;
        public event Action DragCompleted;

        public ResizeGrip()
        {
            Width = 30;
            Height = 30;
            Cursor = Cursors.SizeNWSE;
            Focusable = false;
            SnapsToDevicePixels = false;
            MouseEnter += delegate { _hover = true; InvalidateVisual(); };
            MouseLeave += delegate { _hover = false; if (!_pressed) InvalidateVisual(); };
            MouseLeftButtonDown += OnMouseDown;
            MouseMove += OnMouseMove;
            MouseLeftButtonUp += OnMouseUp;
            LostMouseCapture += OnLostCapture;
        }

        private static Brush FrozenBrush(byte r, byte g, byte b)
        {
            SolidColorBrush brush = new SolidColorBrush(Color.FromRgb(r, g, b));
            brush.Freeze();
            return brush;
        }

        private Point ScreenPointInDips(MouseEventArgs e)
        {
            Point pixels = PointToScreen(e.GetPosition(this));
            DpiScale dpi = VisualTreeHelper.GetDpi(this);
            return new Point(pixels.X / dpi.DpiScaleX, pixels.Y / dpi.DpiScaleY);
        }

        private void OnMouseDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ChangedButton != MouseButton.Left) return;
            _pressed = true;
            CaptureMouse();
            InvalidateVisual();
            e.Handled = true;
            if (DragStarted != null) DragStarted(ScreenPointInDips(e));
        }

        private void OnMouseMove(object sender, MouseEventArgs e)
        {
            if (!_pressed || e.LeftButton != MouseButtonState.Pressed) return;
            if (DragMoved != null) DragMoved(ScreenPointInDips(e));
            e.Handled = true;
        }

        private void OnMouseUp(object sender, MouseButtonEventArgs e)
        {
            if (e.ChangedButton != MouseButton.Left) return;
            if (!_pressed) return;
            _pressed = false;
            if (IsMouseCaptured) ReleaseMouseCapture();
            InvalidateVisual();
            e.Handled = true;
            if (DragCompleted != null) DragCompleted();
        }

        private void OnLostCapture(object sender, MouseEventArgs e)
        {
            if (!_pressed) return;
            _pressed = false;
            InvalidateVisual();
            if (DragCompleted != null) DragCompleted();
        }

        protected override void OnRender(DrawingContext dc)
        {
            double cx = ActualWidth / 2.0;
            double cy = ActualHeight / 2.0;
            if (cx <= 0 || cy <= 0) return;

            Brush background = _pressed ? TrackPressedBrush : (_hover ? TrackHoverBrush : TrackBrush);
            double r = Math.Min(ActualWidth, ActualHeight) / 2.0 - 0.5;
            dc.DrawEllipse(background, null, new Point(cx, cy), r, r);

            Pen pen = new Pen(LightBrush, 1.7);
            pen.StartLineCap = PenLineCap.Round;
            pen.EndLineCap = PenLineCap.Round;
            pen.Freeze();
            // Three diagonal strokes, like a classic bottom-right resize grip.
            dc.DrawLine(pen, new Point(cx - 7.0, cy + 2.5), new Point(cx + 2.5, cy - 7.0));
            dc.DrawLine(pen, new Point(cx - 3.0, cy + 7.0), new Point(cx + 7.0, cy - 3.0));
            dc.DrawLine(pen, new Point(cx + 1.5, cy + 8.0), new Point(cx + 8.0, cy + 1.5));
        }
    }
}
