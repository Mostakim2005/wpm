using System;
using System.Windows;
using WpfApplication = System.Windows.Application;
using Forms = System.Windows.Forms;

namespace WPMOverlay.Services
{
    /// <summary>
    /// Manages the WinForms NotifyIcon and ContextMenuStrip cleanly outside MainWindow (Trap 4, Trap 5).
    /// </summary>
    public sealed class TrayIconService : IDisposable
    {
        private readonly Action<Action> _dispatchToUi;
        private Forms.NotifyIcon? _trayIcon;
        private Forms.ContextMenuStrip? _menu;
        private System.Drawing.Icon? _customIcon;

        private Forms.ToolStripMenuItem? _miniModeItem;
        private Forms.ToolStripMenuItem? _clickThroughItem;
        private Forms.ToolStripMenuItem? _pauseItem;
        private string? _lastTooltip;
        private bool _disposed;

        public event Action? ToggleVisibilityRequested;
        public event Action? HistoryRequested;
        public event Action? SettingsRequested;
        public event Action? ToggleMiniModeRequested;
        public event Action? ToggleClickThroughRequested;
        public event Action? TogglePauseRequested;
        public event Action? ExitRequested;

        public TrayIconService(Action<Action> dispatchToUi)
        {
            _dispatchToUi = dispatchToUi;
        }

        public void Initialize()
        {
            if (_trayIcon != null || _disposed) return;

            try
            {
                var iconUri = new Uri("pack://application:,,,/WPMOverlay;component/app_icon.ico");
                var streamInfo = WpfApplication.GetResourceStream(iconUri);
                if (streamInfo != null)
                {
                    using (streamInfo.Stream)
                    {
                        _customIcon = new System.Drawing.Icon(streamInfo.Stream);
                    }
                }
            }
            catch (Exception ex)
            {
                AppLogger.LogError("TrayIconService.LoadIcon", ex);
                _customIcon = null;
            }

            _trayIcon = new Forms.NotifyIcon
            {
                Icon = _customIcon ?? System.Drawing.SystemIcons.Application,
                Text = "WPM Overlay - Typing Speed Tracker",
                Visible = true
            };
            _lastTooltip = _trayIcon.Text;

            _menu = new Forms.ContextMenuStrip();
            _menu.Items.Add("Show / Hide Overlay (Ctrl+Alt+W)", null, (_, _) => _dispatchToUi(() => ToggleVisibilityRequested?.Invoke()));

            _miniModeItem = new Forms.ToolStripMenuItem("Mini Pill Mode");
            _miniModeItem.Click += (_, _) => _dispatchToUi(() => ToggleMiniModeRequested?.Invoke());
            _menu.Items.Add(_miniModeItem);

            _clickThroughItem = new Forms.ToolStripMenuItem("Click-Through Mode (Ctrl+Alt+T)");
            _clickThroughItem.Click += (_, _) => _dispatchToUi(() => ToggleClickThroughRequested?.Invoke());
            _menu.Items.Add(_clickThroughItem);

            _pauseItem = new Forms.ToolStripMenuItem("Pause Tracking (Ctrl+Alt+P)");
            _pauseItem.Click += (_, _) => _dispatchToUi(() => TogglePauseRequested?.Invoke());
            _menu.Items.Add(_pauseItem);

            _menu.Items.Add("-");
            _menu.Items.Add("History & Analytics", null, (_, _) => _dispatchToUi(() => HistoryRequested?.Invoke()));
            _menu.Items.Add("Settings & Theme", null, (_, _) => _dispatchToUi(() => SettingsRequested?.Invoke()));
            _menu.Items.Add("-");
            _menu.Items.Add("Exit", null, (_, _) => _dispatchToUi(() => ExitRequested?.Invoke()));

            _trayIcon.ContextMenuStrip = _menu;
            _trayIcon.DoubleClick += (_, _) => _dispatchToUi(() => ToggleVisibilityRequested?.Invoke());
        }

        public void UpdateToggleStates(bool miniMode, bool clickThrough, bool paused)
        {
            if (_miniModeItem != null) _miniModeItem.Checked = miniMode;
            if (_clickThroughItem != null) _clickThroughItem.Checked = clickThrough;
            if (_pauseItem != null) _pauseItem.Checked = paused;
        }

        public void UpdateTooltip(double topWpm, double lastWpm, bool paused, bool hookHealthy)
        {
            if (_trayIcon == null) return;

            string text = !hookHealthy
                ? "WPM Overlay | Hook Inactive"
                : paused
                    ? $"WPM Overlay (Paused) | Top: {Math.Round(topWpm)}"
                    : $"WPM Overlay | Top: {Math.Round(topWpm)} | Last: {Math.Round(lastWpm)}";

            if (text.Length > 63)
            {
                text = text[..63];
            }

            if (!string.Equals(_lastTooltip, text, StringComparison.Ordinal))
            {
                _lastTooltip = text;
                _trayIcon.Text = text;
            }
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;

            if (_trayIcon != null)
            {
                _trayIcon.Visible = false;
                _trayIcon.ContextMenuStrip = null;
                _trayIcon.Dispose();
                _trayIcon = null;
            }

            _menu?.Dispose();
            _menu = null;

            _customIcon?.Dispose();
            _customIcon = null;
        }
    }
}
