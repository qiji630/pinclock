using System;
using System.ComponentModel;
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
    /// <summary>
    /// Borderless, draggable, always-on-top-capable analog clock window.
    /// In normal mode it is a per-pixel transparent layered window. In chroma
    /// mode it becomes an ordinary opaque window with a pure-green background
    /// so capture tools (including BitBlt window capture) can see it and key
    /// the green out.
    /// </summary>
    public sealed class ClockWindow : Window
    {
        private static readonly IntPtr HWND_TOPMOST = new IntPtr(-1);
        private static readonly IntPtr HWND_NOTOPMOST = new IntPtr(-2);
        private const uint SWP_NOSIZE = 0x0001;
        private const uint SWP_NOMOVE = 0x0002;
        private const uint SWP_NOACTIVATE = 0x0010;
        private const double MenuWidth = 238;
        private const int VK_LBUTTON = 0x01;
        private const int VK_RBUTTON = 0x02;
        private const uint GA_ROOT = 2;

        [StructLayout(LayoutKind.Sequential)]
        private struct NativePoint
        {
            public int X;
            public int Y;
        }

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter,
            int X, int Y, int cx, int cy, uint uFlags);

        [DllImport("user32.dll")]
        private static extern short GetAsyncKeyState(int vKey);

        [DllImport("user32.dll")]
        private static extern bool GetCursorPos(out NativePoint lpPoint);

        [DllImport("user32.dll")]
        private static extern IntPtr WindowFromPoint(NativePoint point);

        [DllImport("user32.dll")]
        private static extern IntPtr GetAncestor(IntPtr hWnd, uint gaFlags);

        private AppSettings _settings;
        private bool _chromaMode;
        private ClockApp _app;
        private Grid _root;
        private ClockFace _face;
        private Canvas _overlay;
        private IconButton _pinButton;
        private IconButton _menuButton;
        private IconButton _closeButton;
        private ResizeGrip _resizeGrip;
        private DispatcherTimer _timer;
        private ClockMenu _menu;
        private DispatcherTimer _menuDismissTimer;
        private IntPtr _menuPopupHwnd;
        private bool _menuMouseWasDown;
        private int _menuWatchTicks;
        private bool _controlsShown;
        private bool _resizing;
        private Point _resizeStartScreen;
        private double _resizeStartSize;
        private GameCapturePresenter _capturePresenter;
        private Grid _captureRoot;
        private ClockFace _captureFace;
        private RenderTargetBitmap _captureBitmap;
        private byte[] _capturePixels;
        private int _capturePixelWidth;
        private int _capturePixelHeight;

        public bool AllowWindowClose { get; set; }

        public bool TopmostEnabled
        {
            get { return _settings.Topmost; }
        }

        public bool Locked
        {
            get { return _settings.Locked; }
        }

        public bool ChromaMode
        {
            get { return _chromaMode; }
        }

        /// <summary>Standalone constructor used by tests and preview generators.</summary>
        public ClockWindow() : this(AppSettings.Load(), false, null)
        {
            AllowWindowClose = true;
        }

        internal ClockWindow(AppSettings settings, bool chromaMode, ClockApp app)
        {
            _settings = settings;
            _chromaMode = chromaMode;
            _app = app;
            AllowWindowClose = false;

            Title = "置顶时钟";
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            AllowsTransparency = !chromaMode;
            Background = chromaMode ? ChromaBrush() : Brushes.Transparent;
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
            if (chromaMode)
            {
                _root.Background = ChromaBrush();
            }
            else
            {
                // A nearly invisible alpha=1 fill keeps the whole square hit-testable.
                // Fully transparent pixels of a layered WPF window let the mouse pass
                // through, which would make the hover controls in the transparent
                // corners unreachable.
                SolidColorBrush hitTestFill = new SolidColorBrush(Color.FromArgb(1, 0, 0, 0));
                hitTestFill.Freeze();
                _root.Background = hitTestFill;
            }
            _root.ClipToBounds = false;
            _root.SnapsToDevicePixels = false;
            _root.UseLayoutRounding = false;

            _face = new ClockFace();
            _face.ShowSeconds = _settings.ShowSeconds;
            if (!chromaMode)
            {
                DropShadowEffect shadow = new DropShadowEffect();
                shadow.Color = Colors.Black;
                shadow.BlurRadius = 20;
                shadow.ShadowDepth = 3;
                shadow.Direction = 270;
                shadow.Opacity = 0.55;
                shadow.RenderingBias = RenderingBias.Quality;
                _face.Effect = shadow;
            }
            _root.Children.Add(_face);

            if (!chromaMode) SetupHoverControls();

            Content = _root;
            UpdatePinButton();
            ApplyInitialPosition();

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
            _timer.Tick += delegate
            {
                DateTime now = DateTime.Now;
                _face.Now = now;
                UpdateGameCapture(now);
            };
            _timer.Start();

            if (!chromaMode && _settings.GameCaptureOutput)
            {
                EnableGameCaptureOutput(true);
            }
        }

        private static Brush ChromaBrush()
        {
            SolidColorBrush brush = new SolidColorBrush(Color.FromRgb(0x00, 0xFF, 0x00));
            brush.Freeze();
            return brush;
        }

        private void SetupHoverControls()
        {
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
            _closeButton.Click += delegate { Program.DebugLog("close button Click"); ExitOrClose(); };

            ToolTipService.SetInitialShowDelay(_pinButton, 350);
            ToolTipService.SetInitialShowDelay(_menuButton, 350);
            ToolTipService.SetInitialShowDelay(_closeButton, 350);
            ToolTipService.SetShowDuration(_pinButton, 6000);
            ToolTipService.SetShowDuration(_menuButton, 6000);
            ToolTipService.SetShowDuration(_closeButton, 6000);
            ToolTipService.SetToolTip(_menuButton, "设置");
            ToolTipService.SetToolTip(_closeButton, "退出");

            PrepareHoverElement(_pinButton);
            PrepareHoverElement(_menuButton);
            PrepareHoverElement(_closeButton);
            _overlay.Children.Add(_pinButton);
            _overlay.Children.Add(_menuButton);
            _overlay.Children.Add(_closeButton);

            _resizeGrip = new ResizeGrip();
            ToolTipService.SetInitialShowDelay(_resizeGrip, 350);
            ToolTipService.SetShowDuration(_resizeGrip, 6000);
            ToolTipService.SetToolTip(_resizeGrip, "拖动调整大小");
            _resizeGrip.DragStarted += OnResizeGripStarted;
            _resizeGrip.DragMoved += OnResizeGripMoved;
            _resizeGrip.DragCompleted += OnResizeGripCompleted;
            PrepareHoverElement(_resizeGrip);
            _overlay.Children.Add(_resizeGrip);

            _root.MouseEnter += delegate { Program.DebugLog("root MouseEnter"); ShowControls(true); };
            _root.MouseLeave += delegate { Program.DebugLog("root MouseLeave"); ShowControls(false); };
        }

        private static void PrepareHoverElement(FrameworkElement element)
        {
            element.Opacity = 0;
            element.IsHitTestVisible = false;
        }

        private void ExitOrClose()
        {
            if (_app != null) _app.Exit();
            else Close();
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

        private void OnWindowClosing(object sender, CancelEventArgs e)
        {
            if (!AllowWindowClose)
            {
                e.Cancel = true;
                if (_app != null)
                {
                    Dispatcher.BeginInvoke(new Action(delegate { _app.Exit(); }), DispatcherPriority.Normal);
                }
                return;
            }
            if (_timer != null) _timer.Stop();
            CloseMenu();
            DisposeGameCaptureOutput();
            SaveSettings();
        }

        private void OnWindowClosed(object sender, EventArgs e)
        {
            if (_timer != null) _timer.Stop();
            DisposeGameCaptureOutput();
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

        /// <summary>Copies the live window geometry into the shared settings object.</summary>
        public void SyncPosition()
        {
            if (!double.IsNaN(Left) && !double.IsNaN(Top) && !double.IsInfinity(Left) && !double.IsInfinity(Top))
            {
                _settings.Left = Left;
                _settings.Top = Top;
                _settings.HasPosition = true;
            }
            _settings.Size = Width;
        }

        public void ToggleTopmostFromTray()
        {
            ToggleTopmost();
        }

        public void ToggleLockedFromTray()
        {
            SetLocked(!_settings.Locked);
        }

        public void ToggleGameCaptureOutputFromTray()
        {
            _settings.GameCaptureOutput = !_settings.GameCaptureOutput;
            if (!_chromaMode)
            {
                EnableGameCaptureOutput(_settings.GameCaptureOutput);
            }
            SaveSettings();
        }

        private void EnableGameCaptureOutput(bool enable)
        {
            if (enable == (_capturePresenter != null)) return;
            if (!enable)
            {
                DisposeGameCaptureOutput();
                return;
            }
            try
            {
                _captureFace = new ClockFace();
                _captureFace.ShowSeconds = _settings.ShowSeconds;
                _captureFace.IsHitTestVisible = false;
                _captureRoot = new Grid();
                _captureRoot.Background = Brushes.Transparent;
                _captureRoot.Children.Add(_captureFace);
                _captureBitmap = null;
                _capturePixels = null;
                _capturePixelWidth = 0;
                _capturePixelHeight = 0;
                _capturePresenter = new GameCapturePresenter();
                UpdateGameCapture(DateTime.Now);
                Program.DebugLog("game capture output enabled");
            }
            catch (Exception ex)
            {
                Program.DebugLog("game capture output enable failed: " + ex.Message);
                DisposeGameCaptureOutput();
            }
        }

        private void DisposeGameCaptureOutput()
        {
            if (_capturePresenter != null)
            {
                try { _capturePresenter.Dispose(); }
                catch { }
                _capturePresenter = null;
            }
            _captureRoot = null;
            _captureFace = null;
            _captureBitmap = null;
            _capturePixels = null;
            _capturePixelWidth = 0;
            _capturePixelHeight = 0;
        }

        /// <summary>
        /// Renders the transparent clock offscreen with alpha and presents it
        /// through the hidden DXGI swapchain so Livehime/OBS Game Capture can
        /// hook it while the visible desktop window remains a clean layered window.
        /// </summary>
        private void UpdateGameCapture(DateTime now)
        {
            if (_capturePresenter == null || _captureFace == null || _captureRoot == null) return;
            try
            {
                double scaleX = 1.0;
                double scaleY = 1.0;
                try
                {
                    DpiScale dpi = VisualTreeHelper.GetDpi(this);
                    if (dpi.DpiScaleX > 0.1) scaleX = dpi.DpiScaleX;
                    if (dpi.DpiScaleY > 0.1) scaleY = dpi.DpiScaleY;
                }
                catch { }

                int pw = Math.Max(1, (int)Math.Round(Width * scaleX));
                int ph = Math.Max(1, (int)Math.Round(Height * scaleY));
                if (_captureBitmap == null || _capturePixelWidth != pw || _capturePixelHeight != ph)
                {
                    _capturePixelWidth = pw;
                    _capturePixelHeight = ph;
                    _captureFace.Width = Width;
                    _captureFace.Height = Height;
                    _captureFace.ShowSeconds = _settings.ShowSeconds;
                    _captureRoot.Width = Width;
                    _captureRoot.Height = Height;
                    _captureRoot.Measure(new Size(Width, Height));
                    _captureRoot.Arrange(new Rect(0, 0, Width, Height));
                    _captureRoot.UpdateLayout();
                    _captureBitmap = new RenderTargetBitmap(pw, ph, 96.0 * scaleX, 96.0 * scaleY, PixelFormats.Pbgra32);
                    _capturePixels = new byte[pw * ph * 4];
                    _capturePresenter.Resize(pw, ph);
                    if (!_capturePresenter.IsReady) return;
                }

                _captureFace.Now = now;
                _captureBitmap.Clear();
                _captureBitmap.Render(_captureRoot);
                _captureBitmap.CopyPixels(_capturePixels, pw * 4, 0);
                _capturePresenter.Present(_capturePixels, pw, ph);
            }
            catch (Exception ex)
            {
                Program.DebugLog("game capture output update failed: " + ex.Message);
                DisposeGameCaptureOutput();
            }
        }

        public void ShowSettingsMenuFromTray()
        {
            ShowContextMenu();
        }

        private void SaveSettings()
        {
            SyncPosition();
            _settings.Save();
        }

        private void LayoutControls()
        {
            if (_chromaMode || _overlay == null) return;
            double w = _root.ActualWidth;
            double h = _root.ActualHeight;
            if (w <= 0 || h <= 0) return;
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
            if (_resizeGrip != null)
            {
                Canvas.SetTop(_resizeGrip, h - margin - d);
                Canvas.SetLeft(_resizeGrip, w - margin - d);
            }
        }

        private void ShowControls(bool show)
        {
            if (_chromaMode) return;
            if (_controlsShown == show) return;
            Program.DebugLog("ShowControls " + show);
            _controlsShown = show;
            AnimateControl(_pinButton, show);
            AnimateControl(_menuButton, show);
            AnimateControl(_closeButton, show);
            AnimateControl(_resizeGrip, show && !_settings.Locked);
        }

        private static void AnimateControl(FrameworkElement element, bool show)
        {
            if (element == null) return;
            element.IsHitTestVisible = show;
            DoubleAnimation animation = new DoubleAnimation(show ? 1.0 : 0.0,
                TimeSpan.FromMilliseconds(show ? 120 : 160));
            animation.FillBehavior = FillBehavior.HoldEnd;
            element.BeginAnimation(UIElement.OpacityProperty, animation);
        }

        private void OnResizeGripStarted(Point screenPoint)
        {
            if (_settings.Locked) return;
            _resizing = true;
            _resizeStartScreen = screenPoint;
            _resizeStartSize = Width;
        }

        private void OnResizeGripMoved(Point screenPoint)
        {
            if (!_resizing) return;
            double dx = screenPoint.X - _resizeStartScreen.X;
            double dy = screenPoint.Y - _resizeStartScreen.Y;
            double delta = Math.Max(dx, dy);
            SetSizeInternal(_resizeStartSize + delta, false, false);
        }

        private void OnResizeGripCompleted()
        {
            if (!_resizing) return;
            _resizing = false;
            SaveSettings();
        }

        private void UpdatePinButton()
        {
            if (_pinButton == null) return;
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
            if (_captureFace != null) _captureFace.ShowSeconds = show;
            SaveSettings();
        }

        private void SetLocked(bool locked)
        {
            _settings.Locked = locked;
            UpdateCursor();
            SaveSettings();
            if (!_chromaMode && _resizeGrip != null && _controlsShown)
            {
                AnimateControl(_resizeGrip, !locked);
            }
        }

        /// <summary>Size used by the menu presets, Ctrl+wheel and tests.</summary>
        private void SetSize(double newSize)
        {
            SetSizeInternal(newSize, true, true);
        }

        private void SetSizeInternal(double newSize, bool keepCenter, bool save)
        {
            newSize = AppSettings.NormalizeSize(newSize);
            if (Math.Abs(newSize - Width) < 0.01) return;
            double centerX = Left + Width / 2.0;
            double centerY = Top + Height / 2.0;
            _settings.Size = newSize;
            Width = newSize;
            Height = newSize;
            if (keepCenter)
            {
                Left = centerX - newSize / 2.0;
                Top = centerY - newSize / 2.0;
                ClampToVirtualScreen();
            }
            LayoutControls();
            if (save) SaveSettings();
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
            StopMenuDismissWatcher();
            if (_menu != null)
            {
                _menu.IsOpen = false;
                _menu = null;
            }
        }

        /// <summary>
        /// WPF's StaysOpen=false normally light-dismisses a Popup, but on this
        /// layered/topmost window clicks on the desktop or another application
        /// don't always close it. Poll the mouse button + the window under the
        /// cursor while the menu is open, and close it on any new press outside
        /// the popup. This is independent of window activation and mouse capture.
        /// </summary>
        private void StartMenuDismissWatcher()
        {
            StopMenuDismissWatcher();
            _menuPopupHwnd = IntPtr.Zero;
            _menuWatchTicks = 0;
            _menuMouseWasDown = IsAnyMouseButtonDown();
            TryResolveMenuPopupHwnd();
            _menuDismissTimer = new DispatcherTimer(DispatcherPriority.Input);
            _menuDismissTimer.Interval = TimeSpan.FromMilliseconds(35);
            _menuDismissTimer.Tick += delegate { OnMenuDismissTick(); };
            _menuDismissTimer.Start();
        }

        private void StopMenuDismissWatcher()
        {
            if (_menuDismissTimer != null)
            {
                _menuDismissTimer.Stop();
                _menuDismissTimer = null;
            }
            _menuPopupHwnd = IntPtr.Zero;
        }

        private static bool IsAnyMouseButtonDown()
        {
            return ((GetAsyncKeyState(VK_LBUTTON) & 0x8000) != 0) ||
                   ((GetAsyncKeyState(VK_RBUTTON) & 0x8000) != 0);
        }

        private bool TryResolveMenuPopupHwnd()
        {
            if (_menuPopupHwnd != IntPtr.Zero) return true;
            try
            {
                if (_menu != null && _menu.Child != null)
                {
                    HwndSource source = PresentationSource.FromVisual(_menu.Child) as HwndSource;
                    if (source != null && source.Handle != IntPtr.Zero)
                    {
                        _menuPopupHwnd = source.Handle;
                        return true;
                    }
                }
            }
            catch
            {
            }
            return false;
        }

        private void OnMenuDismissTick()
        {
            _menuWatchTicks++;
            bool down = IsAnyMouseButtonDown();
            if (down && !_menuMouseWasDown)
            {
                bool resolved = TryResolveMenuPopupHwnd();
                bool insidePopup = false;
                if (resolved)
                {
                    NativePoint point;
                    if (GetCursorPos(out point))
                    {
                        IntPtr hit = WindowFromPoint(point);
                        if (hit != IntPtr.Zero)
                        {
                            IntPtr hitRoot = GetAncestor(hit, GA_ROOT);
                            IntPtr popupRoot = GetAncestor(_menuPopupHwnd, GA_ROOT);
                            insidePopup = (hit == _menuPopupHwnd) || (hitRoot != IntPtr.Zero && hitRoot == popupRoot);
                        }
                    }
                }
                // If the popup HWND cannot be resolved yet, give layout a short
                // grace period instead of treating a click on the menu as outside.
                if (!insidePopup && (resolved || _menuWatchTicks > 8)) CloseMenu();
            }
            _menuMouseWasDown = down;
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
                delegate { ExitOrClose(); });
            menu.Closed += delegate
            {
                if (_menu == menu) StopMenuDismissWatcher();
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
            StartMenuDismissWatcher();
        }

        private void ShowMenuBelowButton()
        {
            if (_chromaMode) return;
            CloseMenu();
            _menu = CreateMenu();
            _menu.PlacementTarget = _root;
            _menu.Placement = PlacementMode.RelativePoint;
            _menu.HorizontalOffset = Math.Max(6, _root.ActualWidth - 10 - MenuWidth);
            _menu.VerticalOffset = 10 + 30 + 6;
            _menu.IsOpen = true;
            StartMenuDismissWatcher();
        }
    }
}
