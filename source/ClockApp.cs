using System;
using System.Windows;
using System.Windows.Threading;

namespace PinClock
{
    /// <summary>
    /// Application-level controller that owns the shared settings, the current
    /// clock window (recreated when the transparent/chroma presentation changes)
    /// and the notification-area icon.
    /// </summary>
    internal sealed class ClockApp
    {
        private readonly Application _application;
        private AppSettings _settings;
        private ClockWindow _window;
        private TrayIcon _tray;
        private bool _exiting;

        public ClockApp(Application application)
        {
            _application = application;
        }

        public bool WindowVisible
        {
            get { return _window != null && _window.IsVisible; }
        }

        public bool WindowTopmost
        {
            get { return _window != null && _window.TopmostEnabled; }
        }

        public bool WindowLocked
        {
            get { return _window != null && _window.Locked; }
        }

        public bool ChromaMode
        {
            get { return _settings != null && _settings.ChromaMode; }
        }

        public bool GameCaptureOutput
        {
            get { return _settings != null && _settings.GameCaptureOutput; }
        }

        public void Start()
        {
            _settings = AppSettings.Load();
            CreateWindow();
            _application.MainWindow = _window;
            _window.Show();
            _tray = new TrayIcon(this);
            _tray.RefreshState();
        }

        private void CreateWindow()
        {
            _window = new ClockWindow(_settings, _settings.ChromaMode, this);
            _window.AllowWindowClose = false;
        }

        public void ShowWindow()
        {
            if (_window == null) return;
            if (!_window.IsVisible) _window.Show();
            if (_window.WindowState == WindowState.Minimized) _window.WindowState = WindowState.Normal;
            _window.Activate();
            if (_tray != null) _tray.RefreshState();
        }

        public void HideWindow()
        {
            if (_window == null) return;
            _window.SyncPosition();
            _window.Hide();
            if (_tray != null) _tray.RefreshState();
        }

        public void ToggleTopmost()
        {
            if (_window == null) return;
            _window.ToggleTopmostFromTray();
            if (_tray != null) _tray.RefreshState();
        }

        public void ToggleLocked()
        {
            if (_window == null) return;
            _window.ToggleLockedFromTray();
            if (_tray != null) _tray.RefreshState();
        }

        public void ToggleChroma()
        {
            if (_settings == null) return;
            _settings.ChromaMode = !_settings.ChromaMode;
            _settings.Save();
            RecreateWindow();
        }

        public void ToggleGameCaptureOutput()
        {
            if (_window == null) return;
            _window.ToggleGameCaptureOutputFromTray();
            if (_tray != null) _tray.RefreshState();
        }

        private void RecreateWindow()
        {
            bool wasVisible = _window != null && _window.IsVisible;
            if (_window != null)
            {
                _window.SyncPosition();
                _window.AllowWindowClose = true;
                _window.Close();
            }
            CreateWindow();
            _application.MainWindow = _window;
            if (wasVisible) _window.Show();
            if (_tray != null) _tray.RefreshState();
        }

        public void ShowSettingsMenu()
        {
            if (_window == null) return;
            if (!_window.IsVisible) ShowWindow();
            ClockWindow window = _window;
            // Let the WinForms tray menu finish closing before opening the WPF popup.
            window.Dispatcher.BeginInvoke(new Action(delegate
            {
                if (window == _window) window.ShowSettingsMenuFromTray();
            }), DispatcherPriority.Input);
        }

        public void Exit()
        {
            if (_exiting) return;
            _exiting = true;
            try
            {
                if (_window != null)
                {
                    _window.SyncPosition();
                    _settings.Save();
                    _window.AllowWindowClose = true;
                    _window.Close();
                }
            }
            catch
            {
            }
            if (_tray != null)
            {
                try { _tray.Dispose(); }
                catch { }
                _tray = null;
            }
            _application.Shutdown();
        }
    }
}
