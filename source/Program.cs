using System;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;

namespace PinClock
{
    internal static class Program
    {
        private static Mutex _singleInstanceMutex;

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr FindWindow(string lpClassName, string lpWindowName);

        [DllImport("user32.dll")]
        private static extern bool SetForegroundWindow(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

        [STAThread]
        public static int Main(string[] args)
        {
            if (args.Length > 0 && args[0].Equals("--preview", StringComparison.OrdinalIgnoreCase))
            {
                return RunPreview(args);
            }
            if (args.Length > 0 && args[0].Equals("--ui-preview", StringComparison.OrdinalIgnoreCase))
            {
                return RunUiPreview(args);
            }

            bool createdNew;
            _singleInstanceMutex = new Mutex(true, "Local\\PinClock_SingleInstance_v1", out createdNew);
            if (!createdNew)
            {
                ActivateExistingWindow();
                return 0;
            }

            try
            {
                Application app = new Application();
                app.ShutdownMode = ShutdownMode.OnExplicitShutdown;
                app.DispatcherUnhandledException += OnDispatcherUnhandledException;
                AddTooltipStyle(app);
                ClockApp clockApp = new ClockApp(app);
                app.Startup += delegate { clockApp.Start(); };
                app.Run();
            }
            catch (Exception ex)
            {
                LogException("startup", ex);
            }
            finally
            {
                try { _singleInstanceMutex.ReleaseMutex(); }
                catch { }
                _singleInstanceMutex.Dispose();
            }
            return 0;
        }

        private static void OnDispatcherUnhandledException(object sender, System.Windows.Threading.DispatcherUnhandledExceptionEventArgs e)
        {
            LogException("dispatcher", e.Exception);
            // Keep the clock alive after an unexpected UI exception.
            e.Handled = true;
        }

        internal static void DebugLog(string message)
        {
            string log = Environment.GetEnvironmentVariable("PINCLOCK_DEBUG");
            if (string.IsNullOrEmpty(log) || log == "0") return;
            try
            {
                File.AppendAllText(log, DateTime.Now.ToString("HH:mm:ss.fff", CultureInfo.InvariantCulture) + " " + message + Environment.NewLine);
            }
            catch { }
        }

        private static void LogException(string source, Exception ex)
        {
            try
            {
                string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "PinClock");
                Directory.CreateDirectory(dir);
                string log = Path.Combine(dir, "error.log");
                File.AppendAllText(log, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)
                    + " [" + source + "] " + ex.ToString() + Environment.NewLine + Environment.NewLine);
            }
            catch { }
        }

        private static void ActivateExistingWindow()
        {
            IntPtr hwnd = FindWindow(null, "置顶时钟");
            if (hwnd != IntPtr.Zero)
            {
                ShowWindow(hwnd, 5); // SW_SHOW
                SetForegroundWindow(hwnd);
            }
        }

        private static void AddTooltipStyle(Application app)
        {
            try
            {
                const string xaml =
                    "<Style xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' " +
                    "xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='{x:Type ToolTip}'>" +
                    "<Setter Property='Template'><Setter.Value>" +
                    "<ControlTemplate TargetType='{x:Type ToolTip}'>" +
                    "<Border Background='#2C2C2E' BorderBrush='#48484A' BorderThickness='1' CornerRadius='7' Padding='9,5'>" +
                    "<ContentPresenter/>" +
                    "</Border>" +
                    "</ControlTemplate>" +
                    "</Setter.Value></Setter>" +
                    "<Setter Property='Foreground' Value='#F5F5F8'/>" +
                    "<Setter Property='FontFamily' Value='Microsoft YaHei UI, Segoe UI'/>" +
                    "<Setter Property='FontSize' Value='12'/>" +
                    "<Setter Property='HasDropShadow' Value='False'/>" +
                    "</Style>";
                Style style = (Style)XamlReader.Parse(xaml);
                app.Resources.Add(typeof(ToolTip), style);
            }
            catch
            {
                // Styling tooltips is cosmetic; fall back to the system tooltip.
            }
        }

        private static int RunPreview(string[] args)
        {
            try
            {
                string outPath = null;
                double size = 1000;
                bool showSeconds = true;
                DateTime now = new DateTime(2026, 1, 1, 5, 2, 6, 400);
                for (int i = 1; i < args.Length; i++)
                {
                    string a = args[i];
                    if (a.Equals("--size", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                    {
                        double.TryParse(args[++i], NumberStyles.Float, CultureInfo.InvariantCulture, out size);
                    }
                    else if (a.Equals("--time", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                    {
                        DateTime parsed;
                        string[] formats = new string[] { @"hh\:mm\:ss\.fff", @"hh\:mm\:ss", @"hh\:mm" };
                        if (DateTime.TryParseExact(args[++i], formats, CultureInfo.InvariantCulture, DateTimeStyles.None, out parsed))
                        {
                            now = new DateTime(2026, 1, 1).Add(parsed.TimeOfDay);
                        }
                    }
                    else if (a.Equals("--no-seconds", StringComparison.OrdinalIgnoreCase))
                    {
                        showSeconds = false;
                    }
                    else if (outPath == null && !a.StartsWith("--"))
                    {
                        outPath = a;
                    }
                }
                if (string.IsNullOrEmpty(outPath)) return 2;
                if (size < 64) size = 64;
                RenderPreview(outPath, size, now, showSeconds);
                return 0;
            }
            catch (Exception ex)
            {
                try
                {
                    string log = Path.Combine(Path.GetTempPath(), "PinClock-preview-error.txt");
                    File.WriteAllText(log, ex.ToString());
                }
                catch { }
                Console.Error.WriteLine(ex.ToString());
                return 1;
            }
        }

        private static int RunUiPreview(string[] args)
        {
            try
            {
                string outPath = args.Length > 1 && !args[1].StartsWith("--") ? args[1] : "ui-preview.png";
                RenderUiPreview(outPath);
                return 0;
            }
            catch (Exception ex)
            {
                try
                {
                    string log = Path.Combine(Path.GetTempPath(), "PinClock-ui-preview-error.txt");
                    File.WriteAllText(log, ex.ToString());
                }
                catch { }
                Console.Error.WriteLine(ex.ToString());
                return 1;
            }
        }

        private static TextBlock MakeText(string text, double size, FontWeight weight, Brush brush, string family)
        {
            TextBlock tb = new TextBlock();
            tb.Text = text;
            tb.FontSize = size;
            tb.FontWeight = weight;
            tb.Foreground = brush;
            tb.FontFamily = new FontFamily(family);
            tb.TextWrapping = TextWrapping.NoWrap;
            return tb;
        }

        private static Brush Solid(byte r, byte g, byte b)
        {
            SolidColorBrush brush = new SolidColorBrush(Color.FromRgb(r, g, b));
            brush.Freeze();
            return brush;
        }

        private static void AddFeature(Canvas canvas, double x, double y, string glyph, string title, string description)
        {
            Border badge = new Border();
            badge.Width = 38;
            badge.Height = 38;
            badge.CornerRadius = new CornerRadius(19);
            SolidColorBrush tint = new SolidColorBrush(Color.FromArgb(0x2E, 0xFF, 0x9F, 0x0A));
            tint.Freeze();
            badge.Background = tint;
            TextBlock icon = MakeText(glyph, 15, FontWeights.Normal, Solid(0xFF, 0x9F, 0x0A), "Segoe MDL2 Assets");
            icon.HorizontalAlignment = HorizontalAlignment.Center;
            icon.VerticalAlignment = VerticalAlignment.Center;
            badge.Child = icon;
            Canvas.SetLeft(badge, x);
            Canvas.SetTop(badge, y);
            canvas.Children.Add(badge);

            TextBlock titleBlock = MakeText(title, 16, FontWeights.SemiBold, Solid(0xF5, 0xF5, 0xF8), "Microsoft YaHei UI, Segoe UI");
            Canvas.SetLeft(titleBlock, x + 54);
            Canvas.SetTop(titleBlock, y - 2);
            canvas.Children.Add(titleBlock);

            TextBlock descBlock = MakeText(description, 12.5, FontWeights.Normal, Solid(0x98, 0xA2, 0xB3), "Microsoft YaHei UI, Segoe UI");
            Canvas.SetLeft(descBlock, x + 54);
            Canvas.SetTop(descBlock, y + 24);
            canvas.Children.Add(descBlock);
        }

        private static void RenderUiPreview(string outPath)
        {
            const double width = 1280;
            const double height = 840;
            const double clockSize = 560;
            const double clockLeft = 640;
            const double clockTop = 75;

            Canvas canvas = new Canvas();
            canvas.Width = width;
            canvas.Height = height;
            canvas.UseLayoutRounding = false;

            LinearGradientBrush background = new LinearGradientBrush();
            background.StartPoint = new Point(0, 0);
            background.EndPoint = new Point(1, 1);
            background.GradientStops.Add(new GradientStop(Color.FromRgb(0x09, 0x0D, 0x16), 0.0));
            background.GradientStops.Add(new GradientStop(Color.FromRgb(0x12, 0x19, 0x28), 0.55));
            background.GradientStops.Add(new GradientStop(Color.FromRgb(0x1B, 0x23, 0x36), 1.0));
            background.Freeze();
            canvas.Background = background;

            // Soft cool glow behind the clock.
            RadialGradientBrush glow = new RadialGradientBrush();
            glow.Center = new Point(0.5, 0.5);
            glow.GradientOrigin = new Point(0.5, 0.5);
            glow.RadiusX = 0.5;
            glow.RadiusY = 0.5;
            glow.GradientStops.Add(new GradientStop(Color.FromArgb(0x88, 0x36, 0x4B, 0x77), 0.0));
            glow.GradientStops.Add(new GradientStop(Color.FromArgb(0x22, 0x36, 0x4B, 0x77), 0.55));
            glow.GradientStops.Add(new GradientStop(Color.FromArgb(0x00, 0x36, 0x4B, 0x77), 1.0));
            glow.Freeze();
            System.Windows.Shapes.Ellipse glowEllipse = new System.Windows.Shapes.Ellipse();
            glowEllipse.Width = 1020;
            glowEllipse.Height = 1020;
            glowEllipse.Fill = glow;
            Canvas.SetLeft(glowEllipse, 440);
            Canvas.SetTop(glowEllipse, -200);
            canvas.Children.Add(glowEllipse);

            // Warm glow behind the text block.
            RadialGradientBrush warm = new RadialGradientBrush();
            warm.Center = new Point(0.5, 0.5);
            warm.GradientOrigin = new Point(0.5, 0.5);
            warm.RadiusX = 0.5;
            warm.RadiusY = 0.5;
            warm.GradientStops.Add(new GradientStop(Color.FromArgb(0x24, 0xFF, 0x9F, 0x0A), 0.0));
            warm.GradientStops.Add(new GradientStop(Color.FromArgb(0x00, 0xFF, 0x9F, 0x0A), 1.0));
            warm.Freeze();
            System.Windows.Shapes.Ellipse warmEllipse = new System.Windows.Shapes.Ellipse();
            warmEllipse.Width = 700;
            warmEllipse.Height = 700;
            warmEllipse.Fill = warm;
            Canvas.SetLeft(warmEllipse, -250);
            Canvas.SetTop(warmEllipse, -210);
            canvas.Children.Add(warmEllipse);

            // Left-hand title block.
            System.Windows.Shapes.Ellipse dot = new System.Windows.Shapes.Ellipse();
            dot.Width = 8;
            dot.Height = 8;
            dot.Fill = Solid(0xFF, 0x9F, 0x0A);
            Canvas.SetLeft(dot, 72);
            Canvas.SetTop(dot, 207);
            canvas.Children.Add(dot);

            TextBlock kicker = MakeText("PIN CLOCK  ·  桌面小组件", 12.5, FontWeights.SemiBold, Solid(0xFF, 0x9F, 0x0A), "Microsoft YaHei UI, Segoe UI");
            Canvas.SetLeft(kicker, 90);
            Canvas.SetTop(kicker, 200);
            canvas.Children.Add(kicker);

            TextBlock title = MakeText("桌面置顶时钟", 52, FontWeights.Bold, Solid(0xF5, 0xF5, 0xF8), "Microsoft YaHei UI, Segoe UI");
            Canvas.SetLeft(title, 68);
            Canvas.SetTop(title, 230);
            canvas.Children.Add(title);

            TextBlock subtitle = MakeText("始终置顶，抬眼就能看见时间。", 18, FontWeights.Normal, Solid(0xA9, 0xB4, 0xC6), "Microsoft YaHei UI, Segoe UI");
            Canvas.SetLeft(subtitle, 72);
            Canvas.SetTop(subtitle, 318);
            canvas.Children.Add(subtitle);

            AddFeature(canvas, 72, 404, "\uE840", "始终置顶", "默认开启；悬停图钉或右键菜单随时切换");
            AddFeature(canvas, 72, 470, "\uE7E8", "托盘图标", "开机启动、透明游戏采集、绿幕色键、退出");
            AddFeature(canvas, 72, 536, "\uE74E", "自由缩放", "拖动右下角手柄自定义大小，重开自动记住");

            TextBlock hint = MakeText("左键拖动   ·   右键菜单   ·   右下角手柄调大小   ·   Ctrl + 滚轮切档", 12.5, FontWeights.Normal, Solid(0x70, 0x7C, 0x91), "Microsoft YaHei UI, Segoe UI");
            Canvas.SetLeft(hint, 72);
            Canvas.SetTop(hint, 760);
            canvas.Children.Add(hint);

            // Clock face with the same shadow as the real window.
            ClockFace face = new ClockFace();
            face.Width = clockSize;
            face.Height = clockSize;
            face.Now = new DateTime(2026, 1, 1, 5, 2, 6, 400);
            face.ShowSeconds = true;
            DropShadowEffect shadow = new DropShadowEffect();
            shadow.Color = Colors.Black;
            shadow.BlurRadius = 20;
            shadow.ShadowDepth = 3;
            shadow.Direction = 270;
            shadow.Opacity = 0.55;
            shadow.RenderingBias = RenderingBias.Quality;
            face.Effect = shadow;
            Canvas.SetLeft(face, clockLeft);
            Canvas.SetTop(face, clockTop);
            canvas.Children.Add(face);

            // Hover controls, matching ClockWindow.LayoutControls at a 560px size.
            const double d = 30;
            const double gap = 6;
            const double margin = 10;
            const double top = 10;
            IconButton pin = new IconButton();
            pin.Icon = ClockIcon.PinOn;
            pin.Accent = true;
            pin.Opacity = 1;
            pin.IsHitTestVisible = false;
            Canvas.SetLeft(pin, clockLeft + clockSize - margin - d - gap - d - gap - d);
            Canvas.SetTop(pin, clockTop + top);
            canvas.Children.Add(pin);

            IconButton more = new IconButton();
            more.Icon = ClockIcon.More;
            more.Opacity = 1;
            more.IsHitTestVisible = false;
            Canvas.SetLeft(more, clockLeft + clockSize - margin - d - gap - d);
            Canvas.SetTop(more, clockTop + top);
            canvas.Children.Add(more);

            IconButton close = new IconButton();
            close.Icon = ClockIcon.Close;
            close.Opacity = 1;
            close.IsHitTestVisible = false;
            Canvas.SetLeft(close, clockLeft + clockSize - margin - d);
            Canvas.SetTop(close, clockTop + top);
            canvas.Children.Add(close);

            ResizeGrip grip = new ResizeGrip();
            grip.Opacity = 1;
            grip.IsHitTestVisible = false;
            Canvas.SetLeft(grip, clockLeft + clockSize - margin - d);
            Canvas.SetTop(grip, clockTop + clockSize - margin - d);
            canvas.Children.Add(grip);

            // Menu panel, detached from its Popup so it can be composed into the preview.
            ClockMenu menu = new ClockMenu(
                true, true, false, 540,
                delegate(bool on) { }, delegate(bool on) { }, delegate(bool on) { },
                delegate(double size) { }, delegate { }, delegate { });
            Border menuRoot = (Border)menu.Child;
            menu.Child = null;
            Canvas.SetLeft(menuRoot, clockLeft + clockSize - margin - MenuWidth(width));
            Canvas.SetTop(menuRoot, clockTop + top + d + 6);
            canvas.Children.Add(menuRoot);

            canvas.Measure(new Size(width, height));
            canvas.Arrange(new Rect(0, 0, width, height));
            canvas.UpdateLayout();

            int pw = (int)(width * 2);
            int ph = (int)(height * 2);
            RenderTargetBitmap bitmap = new RenderTargetBitmap(pw, ph, 192, 192, PixelFormats.Pbgra32);
            bitmap.Render(canvas);
            PngBitmapEncoder encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(bitmap));
            string dir = Path.GetDirectoryName(Path.GetFullPath(outPath));
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            using (FileStream fs = File.Create(outPath))
            {
                encoder.Save(fs);
            }
        }

        private static double MenuWidth(double windowSize)
        {
            return 238;
        }

        private static void RenderPreview(string outPath, double size, DateTime now, bool showSeconds)
        {
            Grid root = new Grid();
            root.Width = size;
            root.Height = size;
            root.Background = Brushes.Transparent;
            root.UseLayoutRounding = false;

            ClockFace face = new ClockFace();
            face.Width = size;
            face.Height = size;
            face.Now = now;
            face.ShowSeconds = showSeconds;
            DropShadowEffect shadow = new DropShadowEffect();
            shadow.Color = Colors.Black;
            shadow.BlurRadius = 20;
            shadow.ShadowDepth = 3;
            shadow.Direction = 270;
            shadow.Opacity = 0.55;
            shadow.RenderingBias = RenderingBias.Quality;
            face.Effect = shadow;
            root.Children.Add(face);

            root.Measure(new Size(size, size));
            root.Arrange(new Rect(0, 0, size, size));
            root.UpdateLayout();

            int pixels = (int)Math.Round(size);
            RenderTargetBitmap bitmap = new RenderTargetBitmap(pixels, pixels, 96, 96, PixelFormats.Pbgra32);
            bitmap.Render(root);
            PngBitmapEncoder encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(bitmap));
            string dir = Path.GetDirectoryName(Path.GetFullPath(outPath));
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            using (FileStream fs = File.Create(outPath))
            {
                encoder.Save(fs);
            }
        }
    }
}
