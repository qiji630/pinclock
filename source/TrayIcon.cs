using System;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Windows.Forms;

namespace PinClock
{
    /// <summary>Notification-area (system tray) icon and its context menu.</summary>
    internal sealed class TrayIcon : IDisposable
    {
        private readonly ClockApp _app;
        private readonly NotifyIcon _notifyIcon;
        private readonly ContextMenuStrip _menu;
        private readonly ToolStripMenuItem _showHideItem;
        private readonly ToolStripMenuItem _topmostItem;
        private readonly ToolStripMenuItem _lockedItem;
        private readonly ToolStripMenuItem _startupItem;
        private readonly ToolStripMenuItem _chromaItem;
        private readonly ToolStripMenuItem _gameCaptureItem;
        private readonly Icon _icon;
        private readonly bool _ownsIcon;

        public TrayIcon(ClockApp app)
        {
            _app = app;
            _menu = new ContextMenuStrip();

            _showHideItem = new ToolStripMenuItem("隐藏时钟");
            _showHideItem.Click += delegate
            {
                if (_app.WindowVisible) _app.HideWindow();
                else _app.ShowWindow();
            };

            _topmostItem = new ToolStripMenuItem("置顶显示");
            _topmostItem.Click += delegate { _app.ToggleTopmost(); };

            _lockedItem = new ToolStripMenuItem("锁定位置");
            _lockedItem.Click += delegate { _app.ToggleLocked(); };

            _startupItem = new ToolStripMenuItem("开机启动");
            _startupItem.Click += delegate { StartupManager.SetEnabled(!StartupManager.IsEnabled()); };

            _chromaItem = new ToolStripMenuItem("直播色键模式（绿幕）");
            _chromaItem.Click += delegate { _app.ToggleChroma(); };

            _gameCaptureItem = new ToolStripMenuItem("游戏采集透明输出");
            _gameCaptureItem.Click += delegate { _app.ToggleGameCaptureOutput(); };

            ToolStripMenuItem settingsItem = new ToolStripMenuItem("设置…");
            settingsItem.Click += delegate { _app.ShowSettingsMenu(); };

            ToolStripMenuItem exitItem = new ToolStripMenuItem("退出");
            exitItem.Click += delegate { _app.Exit(); };

            _menu.Items.AddRange(new ToolStripItem[]
            {
                _showHideItem, _topmostItem, _lockedItem, _startupItem, _gameCaptureItem, _chromaItem,
                new ToolStripSeparator(), settingsItem, exitItem
            });
            _menu.Opening += delegate { RefreshState(); };

            _icon = LoadTrayIcon(out _ownsIcon);
            _notifyIcon = new NotifyIcon();
            _notifyIcon.Icon = _icon;
            _notifyIcon.Text = "PinClock · 桌面置顶时钟";
            _notifyIcon.ContextMenuStrip = _menu;
            _notifyIcon.Visible = true;
            _notifyIcon.MouseClick += delegate(object sender, MouseEventArgs e)
            {
                if (e.Button == MouseButtons.Left) _app.ShowWindow();
            };

            RefreshState();
        }

        private static Icon LoadTrayIcon(out bool ownsIcon)
        {
            ownsIcon = false;
            try
            {
                using (Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("PinClock.icon.ico"))
                {
                    if (stream != null)
                    {
                        Icon icon = new Icon(stream, SystemInformation.SmallIconSize);
                        ownsIcon = true;
                        return icon;
                    }
                }
            }
            catch
            {
            }
            return SystemIcons.Application;
        }

        public void RefreshState()
        {
            if (_showHideItem == null) return;
            _showHideItem.Text = _app.WindowVisible ? "隐藏时钟" : "显示时钟";
            _topmostItem.Checked = _app.WindowTopmost;
            _lockedItem.Checked = _app.WindowLocked;
            _startupItem.Checked = StartupManager.IsEnabled();
            _chromaItem.Checked = _app.ChromaMode;
            _gameCaptureItem.Checked = _app.GameCaptureOutput;
        }

        public void Dispose()
        {
            try
            {
                _notifyIcon.Visible = false;
                _notifyIcon.Dispose();
            }
            catch
            {
            }
            try { _menu.Dispose(); }
            catch { }
            if (_ownsIcon && _icon != null)
            {
                try { _icon.Dispose(); }
                catch { }
            }
        }
    }
}
