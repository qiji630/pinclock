using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace PinClock
{
    /// <summary>Borderless, draggable, always-on-top-capable analog clock window.</summary>
    public sealed class ClockWindow : Window
    {
        private static readonly IntPtr HWND_TOPMOST = new IntPtr(-1);
        private static readonly IntPtr HWND_NOTOPMOST = new IntPtr(-2);
        private const uint SWP_NOSIZE = 0x0001;
        private const uint SWP_NOMOVE = 0x0002;
        private const uint SWP_NOACTIVATE = 0x0010;
        private const double MenuWidth = 238;

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter,
            int X, int Y, int cx, int cy, uint uFlags);

        private AppSettings _settings;
        private Grid _root;
        private ClockFace _face;
        private Canvas _overlay;
        private IconButton _pinButton;
        private IconButton _menuButton;
        private IconButton _closeButton;
        private DispatcherTimer _timer;
        private ClockMenu _menu;
        private bool _controlsShown;

        public ClockWindow()
        {
            _settings = AppSettings.Load();

            Title = "置顶时钟";
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ShowInTaskbar = true;
            SizeToContent = SizeToContent.Manual;
            WindowStartupLocation = WindowStartupLocation.Manual;
            Width = _settings.Size;
            Height = _settings.Size;
            Topmost = _settings.Topmost;
            SnapsToDevicePixels = false;
            UseLayoutRounding = false;
            LoadApplicationIcon();

            _root = new Grid();
            // A nearly invisible alpha=1 fill keeps the whole square hit-testable.
            // Fully transparent pixels of a layered WPF window let the mouse pass
            // through, which would make the hover buttons in the transparent corner
            // unreachable and cause MouseLeave to fire while crossing that corner.
            SolidColorBrush hitTestFill = new SolidColorBrush(Color.FromArgb(1, 0, 0, 0));
            hitTestFill.Freeze();
            _root.Background = hitTestFill;
            _root.ClipToBounds = false;
            _root.SnapsToDevicePixels = false;
            _root.UseLayoutRounding = false;

            _face = new ClockFace();
            _face.ShowSeconds = _settings.ShowSeconds;
            DropShadowEffect shadow = new DropShadowEffect();
            shadow.Color = Colors.Black;
            shadow.BlurRadius = 20;
            shadow.ShadowDepth = 3;
            shadow.Direction = 270;
            shadow.Opacity = 0.55;
            shadow.RenderingBias = RenderingBias.Quality;
            _face.Effect = shadow;
            _root.Children.Add(_face);

            _overlay = new Canvas();
            _overlay.Background = null;
            _root.Children.Add(_overlay);

            _pinButton = new IconButton();
            _pinButton.Click += delegate { Program.DebugLog("pin button Click"); ToggleTopmost(); };
            _menuButton = new IconButton();
            _menuButton.Icon = ClockIcon.More;
            _menuButton.Click += delegate { Program.DebugLog("more button Click"); ShowMenuBelowButton(); };
            _closeButton = new IconButton();
            _closeButton.Icon = ClockIcon.Close;
            _closeButton.Click += delegate { Program.DebugLog("close button Click"); Close(); };

            ToolTipService.SetInitialShowDelay(_pinButton, 350);
            ToolTipService.SetInitialShowDelay(_menuButton, 350);
            ToolTipService.SetInitialShowDelay(_closeButton, 350);
            ToolTipService.SetShowDuration(_pinButton, 6000);
            ToolTipService.SetShowDuration(_menuButton, 6000);
            ToolTipService.SetShowDuration(_closeButton, 6000);
            ToolTipService.SetToolTip(_menuButton, "设置");
            ToolTipService.SetToolTip(_closeButton, "退出");

            _pinButton.Opacity = 0;
            _menuButton.Opacity = 0;
            _closeButton.Opacity = 0;
            _pinButton.IsHitTestVisible = false;
            _menuButton.IsHitTestVisible = false;
            _closeButton.IsHitTestVisible = false;

            _overlay.Children.Add(_pinButton);
            _overlay.Children.Add(_menuButton);
            _overlay.Children.Add(_closeButton);

            Content = _root;
            UpdatePinButton();
            ApplyInitialPosition();

            _root.MouseEnter += delegate { Program.DebugLog("root MouseEnter"); ShowControls(true); };
            _root.MouseLeave += delegate { Program.DebugLog("root MouseLeave"); ShowControls(false); };
            _root.MouseLeftButtonDown += OnMouseLeftButtonDown;
            _root.MouseRightButtonUp += OnMouseRightButtonUp;
            _root.MouseWheel += OnMouseWheel;
            _root.SizeChanged += delegate { LayoutControls(); };

            Loaded += OnWindowLoaded;
            Closing += OnWindowClosing;
            Closed += OnWindowClosed;
            SourceInitialized += delegate { ApplyNativeTopmost(); };
            PreviewKeyDown += OnPreviewKeyDown;

            _timer = new DispatcherTimer(DispatcherPriority.Render);
            _timer.Interval = TimeSpan.FromMilliseconds(40);
            _timer.Tick += delegate { _face.Now = DateTime.Now; };
            _timer.Start();
        }

        private void LoadApplicationIcon()
        {
            try
            {
                System.IO.Stream stream = System.Reflection.Assembly.GetExecutingAssembly()
                    .GetManifestResourceStream("PinClock.icon.ico");
                if (stream != null)
                {
                    using (stream)
                    {
                        IconBitmapDecoder decoder = new IconBitmapDecoder(stream,
                            BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
                        BitmapFrame best = null;
                        foreach (BitmapFrame frame in decoder.Frames)
                        {
                            if (best == null || frame.PixelWidth > best.PixelWidth) best = frame;
                        }
                        if (best != null) Icon = best;
                    }
                }
            }
            catch
            {
                // The embedded icon is optional; the window still works without it.
            }
        }

        private void OnWindowLoaded(object sender, RoutedEventArgs e)
        {
            LayoutControls();
            UpdateCursor();
        }

        private void OnWindowClosing(object sender, System.ComponentModel.CancelEventArgs e)
        {
            if (_timer != null) _timer.Stop();
            CloseMenu();
            SaveSettings();
        }

        private void OnWindowClosed(object sender, EventArgs e)
        {
            if (_timer != null) _timer.Stop();
        }

        private void ApplyInitialPosition()
        {
            double left, top;
            if (_settings.HasPosition && IsMostlyVisible(_settings.Left, _settings.Top, Width, Height))
            {
                left = _settings.Left;
                top = _settings.Top;
            }
            else
            {
                GetDefaultPosition(out left, out top);
            }
            Left = left;
            Top = top;
        }

        private void GetDefaultPosition(out double left, out double top)
        {
            Rect workArea = SystemParameters.WorkArea;
            left = workArea.Right - Width - 28;
            top = workArea.Top + 36;
            if (left < workArea.Left) left = workArea.Left;
            if (top < workArea.Top) top = workArea.Top;
        }

        private static Rect VirtualScreenRect()
        {
            return new Rect(SystemParameters.VirtualScreenLeft, SystemParameters.VirtualScreenTop,
                SystemParameters.VirtualScreenWidth, SystemParameters.VirtualScreenHeight);
        }

        private static bool IsMostlyVisible(double left, double top, double width, double height)
        {
            Rect inter = Rect.Intersect(VirtualScreenRect(), new Rect(left, top, width, height));
            return !inter.IsEmpty && inter.Width >= 100 && inter.Height >= 100;
        }

        private void ClampToVirtualScreen()
        {
            Rect vs = VirtualScreenRect();
            const double keep = 80;
            if (Left + Width < vs.Left + keep) Left = vs.Left + keep - Width;
            if (Left > vs.Right - keep) Left = vs.Right - keep;
            if (Top + Height < vs.Top + keep) Top = vs.Top + keep - Height;
            if (Top > vs.Bottom - keep) Top = vs.Bottom - keep;
        }

        private void SaveSettings()
        {
            if (!double.IsNaN(Left) && !double.IsNaN(Top))
            {
                _settings.Left = Left;
                _settings.Top = Top;
                _settings.HasPosition = true;
            }
            _settings.Size = Width;
            _settings.Save();
        }

        private void LayoutControls()
        {
            double w = _root.ActualWidth;
            if (w <= 0) return;
            const double d = 30;
            const double gap = 6;
            const double margin = 10;
            const double top = 10;
            Canvas.SetTop(_closeButton, top);
            Canvas.SetLeft(_closeButton, w - margin - d);
            Canvas.SetTop(_menuButton, top);
            Canvas.SetLeft(_menuButton, w - margin - d - gap - d);
            Canvas.SetTop(_pinButton, top);
            Canvas.SetLeft(_pinButton, w - margin - d - gap - d - gap - d);
        }

        private void ShowControls(bool show)
        {
            if (_controlsShown == show) return;
            Program.DebugLog("ShowControls " + show);
            _controlsShown = show;
            AnimateControl(_pinButton, show);
            AnimateControl(_menuButton, show);
            AnimateControl(_closeButton, show);
        }

        private static void AnimateControl(IconButton button, bool show)
        {
            button.IsHitTestVisible = show;
            DoubleAnimation animation = new DoubleAnimation(show ? 1.0 : 0.0,
                TimeSpan.FromMilliseconds(show ? 120 : 160));
            animation.FillBehavior = FillBehavior.HoldEnd;
            button.BeginAnimation(UIElement.OpacityProperty, animation);
        }

        private void UpdatePinButton()
        {
            _pinButton.Accent = _settings.Topmost;
            _pinButton.Icon = _settings.Topmost ? ClockIcon.PinOn : ClockIcon.PinOff;
            ToolTipService.SetToolTip(_pinButton, _settings.Topmost ? "已置顶 · 点击取消" : "置顶显示 · 点击开启");
        }

        private void UpdateCursor()
        {
            _root.Cursor = _settings.Locked ? Cursors.Arrow : Cursors.SizeAll;
        }

        private void ToggleTopmost()
        {
            SetTopmost(!_settings.Topmost);
        }

        private void SetTopmost(bool on)
        {
            Program.DebugLog("SetTopmost " + on);
            _settings.Topmost = on;
            Topmost = on;
            ApplyNativeTopmost();
            UpdatePinButton();
            SaveSettings();
        }

        private void ApplyNativeTopmost()
        {
            IntPtr hwnd = new WindowInteropHelper(this).Handle;
            if (hwnd == IntPtr.Zero) return;
            SetWindowPos(hwnd, _settings.Topmost ? HWND_TOPMOST : HWND_NOTOPMOST,
                0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
        }

        private void SetShowSeconds(bool show)
        {
            _settings.ShowSeconds = show;
            _face.ShowSeconds = show;
            SaveSettings();
        }

        private void SetLocked(bool locked)
        {
            _settings.Locked = locked;
            UpdateCursor();
            SaveSettings();
        }

        private void SetSize(double newSize)
        {
            newSize = AppSettings.NormalizeSize(newSize);
            if (Math.Abs(newSize - Width) < 0.5) return;
            double centerX = Left + Width / 2.0;
            double centerY = Top + Height / 2.0;
            _settings.Size = newSize;
            Width = newSize;
            Height = newSize;
            Left = centerX - newSize / 2.0;
            Top = centerY - newSize / 2.0;
            ClampToVirtualScreen();
            LayoutControls();
            SaveSettings();
        }

        private void ResetPosition()
        {
            double left, top;
            GetDefaultPosition(out left, out top);
            Left = left;
            Top = top;
            SaveSettings();
        }

        private void OnMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            Program.DebugLog("root left down at " + e.GetPosition(_root) + " clickCount " + e.ClickCount);
            if (e.ChangedButton != MouseButton.Left) return;
            if (_settings.Locked) return;
            try
            {
                DragMove();
            }
            catch (InvalidOperationException)
            {
                // The mouse button was already released; nothing to do.
            }
            SaveSettings();
        }

        private void OnMouseRightButtonUp(object sender, MouseButtonEventArgs e)
        {
            if (e.ChangedButton != MouseButton.Right) return;
            e.Handled = true;
            ShowContextMenu();
        }

        private void OnMouseWheel(object sender, MouseWheelEventArgs e)
        {
            if ((Keyboard.Modifiers & ModifierKeys.Control) != ModifierKeys.Control) return;
            int index = AppSettings.PresetIndex(Width);
            if (e.Delta > 0) index = Math.Min(index + 1, AppSettings.SizePresets.Length - 1);
            else if (e.Delta < 0) index = Math.Max(index - 1, 0);
            double target = AppSettings.SizePresets[index];
            if (Math.Abs(target - Width) > 0.5) SetSize(target);
            e.Handled = true;
        }

        private void OnPreviewKeyDown(object sender, KeyEventArgs e)
        {
            ModifierKeys mods = Keyboard.Modifiers;
            if (mods == ModifierKeys.Control && e.Key == Key.T)
            {
                ToggleTopmost();
                e.Handled = true;
            }
            else if (mods == ModifierKeys.Control && e.Key == Key.L)
            {
                SetLocked(!_settings.Locked);
                e.Handled = true;
            }
        }

        private void CloseMenu()
        {
            if (_menu != null)
            {
                _menu.IsOpen = false;
                _menu = null;
            }
        }

        private ClockMenu CreateMenu()
        {
            ClockMenu menu = new ClockMenu(
                _settings.Topmost, _settings.ShowSeconds, _settings.Locked, Width,
                delegate(bool on) { SetTopmost(on); },
                delegate(bool show) { SetShowSeconds(show); },
                delegate(bool locked) { SetLocked(locked); },
                delegate(double size) { SetSize(size); },
                delegate { ResetPosition(); },
                delegate { Close(); });
            menu.Closed += delegate
            {
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    if (_root != null && _root.IsMouseOver) ShowControls(true);
                }), DispatcherPriority.Background);
            };
            return menu;
        }

        private void ShowContextMenu()
        {
            CloseMenu();
            _menu = CreateMenu();
            _menu.PlacementTarget = _root;
            _menu.Placement = PlacementMode.MousePoint;
            _menu.HorizontalOffset = 4;
            _menu.VerticalOffset = 4;
            _menu.IsOpen = true;
        }

        private void ShowMenuBelowButton()
        {
            CloseMenu();
            _menu = CreateMenu();
            _menu.PlacementTarget = _root;
            _menu.Placement = PlacementMode.RelativePoint;
            _menu.HorizontalOffset = Math.Max(6, _root.ActualWidth - 10 - MenuWidth);
            _menu.VerticalOffset = 10 + 30 + 6;
            _menu.IsOpen = true;
        }
    }
}
