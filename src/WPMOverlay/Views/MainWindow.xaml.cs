using System;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using System.Windows.Threading;
using WpfApplication = System.Windows.Application;
using WpfMessageBox = System.Windows.MessageBox;
using WPMOverlay.Models;
using WPMOverlay.Services;

namespace WPMOverlay.Views
{
    public partial class MainWindow : Window
    {
        private const int GWL_EXSTYLE = -20;
        private const int WS_EX_TRANSPARENT = 0x00000020;
        private const int WS_EX_NOACTIVATE = 0x08000000;

        [DllImport("user32.dll", SetLastError = true)]
        private static extern int GetWindowLong(IntPtr hWnd, int nIndex);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern int SetWindowLong(IntPtr hWnd, int nIndex, int dwNewLong);

        private readonly KeyboardHook _keyboardHook;
        private readonly DatabaseService _databaseService;
        private readonly SettingsService _settingsService;
        private readonly TypingEngine _typingEngine;
        private readonly TrayIconService _trayService;
        private readonly DispatcherTimer _autoHideGraceTimer;
        private readonly DispatcherTimer _lerpTimer;

        private bool _isHovered;
        private bool _isExplicitlyHidden;
        private bool _isDialogOpen;
        private bool _isContextMenuOpen;
        private bool _isCleanedUp;
        private string? _lastStatusKey;
        private long _lastObservedKeystrokeTicks;
        private IntPtr _hwnd = IntPtr.Zero;

        // Smooth counter state (LiveWPM-inspired interpolation)
        private double _target15s, _target30s, _target60s, _target5m, _targetTop, _targetAvg, _targetLast, _targetAcc = 100.0;
        private double _disp15s, _disp30s, _disp60s, _disp5m, _dispTop, _dispAvg, _dispLast, _dispAcc = 100.0;
        private int _rendered15s = -1, _rendered30s = -1, _rendered60s = -1, _rendered5m = -1;
        private int _renderedTop = -1, _renderedAvg = -1, _renderedLast = -1, _renderedAcc = -1, _renderedMini = -1;
        private bool _renderedMiniActive;

        private HistoryWindow? _activeHistoryWindow;
        private SettingsWindow? _activeSettingsWindow;

        // Coalescing state for non-blocking UI metrics dispatch
        private readonly object _snapshotLock = new();
        private MetricsSnapshot _latestSnapshot;
        private int _metricsDispatchPending;

        public MainWindow() : this(null, null)
        {
        }

        public MainWindow(SettingsService? settingsService, DatabaseService? databaseService = null)
        {
            InitializeComponent();

            _keyboardHook = new KeyboardHook();
            _databaseService = databaseService ?? new DatabaseService();
            _settingsService = settingsService ?? new SettingsService();
            _typingEngine = new TypingEngine(_keyboardHook, _databaseService, _settingsService, deferInitialSummary: true);

            _trayService = new TrayIconService(action => Dispatcher.BeginInvoke(action));
            _trayService.ToggleVisibilityRequested += ToggleOverlayVisibility;
            _trayService.HistoryRequested += OpenHistoryWindow;
            _trayService.SettingsRequested += OpenSettingsWindow;
            _trayService.ToggleMiniModeRequested += ToggleMiniMode;
            _trayService.ToggleClickThroughRequested += ToggleClickThroughMode;
            _trayService.TogglePauseRequested += TogglePauseMode;
            _trayService.ExitRequested += ExitApplication;

            _autoHideGraceTimer = new DispatcherTimer();
            _autoHideGraceTimer.Tick += (_, _) =>
            {
                _autoHideGraceTimer.Stop();
                if (_settingsService.CurrentSettings.AutoHideEnabled && !_isHovered && !_isDialogOpen && !_isContextMenuOpen && !_isExplicitlyHidden)
                {
                    StartFadeOut();
                }
            };

            _lerpTimer = new DispatcherTimer
            {
                Interval = TimeSpan.FromMilliseconds(50)
            };
            _lerpTimer.Tick += LerpTimer_Tick;

            ApplySettings(_settingsService.CurrentSettings);

            _settingsService.SettingsUpdated += OnSettingsUpdated;
            _typingEngine.MetricsUpdated += OnMetricsUpdated;
            _typingEngine.TypingStarted += OnTypingStarted;
            _typingEngine.TypingIdle += OnTypingIdle;
            _keyboardHook.HotkeyPressed += OnGlobalHotkeyPressed;

            Loaded += MainWindow_Loaded;
            Closing += MainWindow_Closing;
        }

        protected override void OnSourceInitialized(EventArgs e)
        {
            base.OnSourceInitialized(e);
            _hwnd = new WindowInteropHelper(this).Handle;
            if (_hwnd != IntPtr.Zero)
            {
                int exStyle = GetWindowLong(_hwnd, GWL_EXSTYLE);
                SetWindowLong(_hwnd, GWL_EXSTYLE, exStyle | WS_EX_NOACTIVATE);
                UpdateWindowClickThroughState();
            }
        }

        private void SetClickThrough(bool clickThrough)
        {
            IsHitTestVisible = !clickThrough;

            if (_hwnd == IntPtr.Zero) return;
            int exStyle = GetWindowLong(_hwnd, GWL_EXSTYLE);
            if (clickThrough)
            {
                SetWindowLong(_hwnd, GWL_EXSTYLE, exStyle | WS_EX_TRANSPARENT);
            }
            else
            {
                SetWindowLong(_hwnd, GWL_EXSTYLE, exStyle & ~WS_EX_TRANSPARENT);
            }
        }

        private void UpdateWindowClickThroughState()
        {
            bool fadedOut = Opacity < 0.05;
            bool shouldBeClickThrough = _settingsService.CurrentSettings.ClickThroughEnabled || fadedOut;
            SetClickThrough(shouldBeClickThrough);
        }

        private async void MainWindow_Loaded(object sender, RoutedEventArgs e)
        {
            _trayService.Initialize();
            SyncTrayAndMenuCheckStates();
            RestorePosition();
            _typingEngine.Start();

            // Render immediate snapshot, then query SQLite asynchronously so UI never blocks startup
            UpdateVisuals(_typingEngine.GetCurrentSnapshot());
            TriggerAutoHideGracePeriod();

            try
            {
                await Task.Run(() => _typingEngine.RefreshStatsSummary(forceSyncLastSession: true));
            }
            catch (Exception ex)
            {
                AppLogger.LogError("MainWindow.InitialSummaryLoad", ex);
            }
        }

        private void MainWindow_Closing(object? sender, System.ComponentModel.CancelEventArgs e)
        {
            CleanupResources();
        }

        public void WakeFromExternalSignal()
        {
            if (_isCleanedUp) return;
            _isExplicitlyHidden = false;
            BeginAnimation(OpacityProperty, null);
            Opacity = _settingsService.CurrentSettings.WindowOpacity;
            Show();
            UpdateWindowClickThroughState();
            TriggerAutoHideGracePeriod();
        }

        public void CleanupNonUiResources()
        {
            if (_isCleanedUp) return;
            _isCleanedUp = true;

            _keyboardHook.HotkeyPressed -= OnGlobalHotkeyPressed;
            _settingsService.SettingsUpdated -= OnSettingsUpdated;
            _typingEngine.MetricsUpdated -= OnMetricsUpdated;
            _typingEngine.TypingStarted -= OnTypingStarted;
            _typingEngine.TypingIdle -= OnTypingIdle;
            _typingEngine.Dispose();
        }

        public void CleanupResources()
        {
            if (_isCleanedUp) return;
            CleanupNonUiResources();

            _autoHideGraceTimer.Stop();
            _lerpTimer.Stop();
            _trayService.Dispose();
        }

        private void RestorePosition()
        {
            var settings = _settingsService.CurrentSettings;
            double width = ActualWidth > 0 ? ActualWidth : 260;
            double height = ActualHeight > 0 ? ActualHeight : 120;

            double virtualLeft = SystemParameters.VirtualScreenLeft;
            double virtualTop = SystemParameters.VirtualScreenTop;
            double virtualRight = virtualLeft + SystemParameters.VirtualScreenWidth;
            double virtualBottom = virtualTop + SystemParameters.VirtualScreenHeight;

            if (settings.PositionX.HasValue && settings.PositionY.HasValue)
            {
                double x = settings.PositionX.Value;
                double y = settings.PositionY.Value;

                double maxLeft = Math.Max(virtualLeft, virtualRight - width);
                double maxTop = Math.Max(virtualTop, virtualBottom - height);

                Left = Math.Clamp(x, virtualLeft, maxLeft);
                Top = Math.Clamp(y, virtualTop, maxTop);
            }
            else
            {
                var workArea = SystemParameters.WorkArea;
                Left = Math.Max(workArea.Left, workArea.Right - width - 40);
                Top = workArea.Top + 40;
            }
        }

        private void SavePosition()
        {
            _settingsService.UpdateSettings(s =>
            {
                s.PositionX = Left;
                s.PositionY = Top;
            });
        }

        private void OnSettingsUpdated(AppSettings settings)
        {
            if (Dispatcher.HasShutdownStarted || Dispatcher.HasShutdownFinished) return;
            Dispatcher.BeginInvoke(new Action(() => ApplySettings(settings)));
        }

        private void ApplySettings(AppSettings s)
        {
            ThemeManager.ApplyTheme(s);
            _keyboardHook.GlobalHotkeysEnabled = s.GlobalHotkeyEnabled;

            HudScaleTransform.ScaleX = s.ScaleFactor;
            HudScaleTransform.ScaleY = s.ScaleFactor;

            // Minimal Pill Mode vs Full Two-Column HUD
            FullHudContainer.Visibility = s.MinimalMode ? Visibility.Collapsed : Visibility.Visible;
            MiniPillContainer.Visibility = s.MinimalMode ? Visibility.Visible : Visibility.Collapsed;
            CardBorder.Padding = s.MinimalMode ? new Thickness(12, 6, 12, 6) : new Thickness(12, 8, 12, 8);

            // Suffix visibility
            var suffixVis = s.ShowWpmSuffix ? Visibility.Visible : Visibility.Collapsed;
            Unit15s.Visibility = suffixVis;
            Unit30s.Visibility = suffixVis;
            Unit60s.Visibility = suffixVis;
            Unit5m.Visibility = suffixVis;
            UnitTop.Visibility = suffixVis;
            UnitAvg.Visibility = suffixVis;
            UnitLast.Visibility = suffixVis;
            MiniUnitWpm.Visibility = suffixVis;

            // Metric visibility
            Row15s.Visibility = s.Show15s ? Visibility.Visible : Visibility.Collapsed;
            Row30s.Visibility = s.Show30s ? Visibility.Visible : Visibility.Collapsed;
            Row60s.Visibility = s.Show60s ? Visibility.Visible : Visibility.Collapsed;
            Row5m.Visibility = s.Show5m ? Visibility.Visible : Visibility.Collapsed;

            RowTop.Visibility = s.ShowTop ? Visibility.Visible : Visibility.Collapsed;
            RowAvg.Visibility = s.ShowAvg ? Visibility.Visible : Visibility.Collapsed;
            RowLast.Visibility = s.ShowLast ? Visibility.Visible : Visibility.Collapsed;

            bool hasLeft = s.Show15s || s.Show30s || s.Show60s || s.Show5m;
            bool hasRight = s.ShowTop || s.ShowAvg || s.ShowLast;

            LeftMetricsColumn.Visibility = hasLeft ? Visibility.Visible : Visibility.Collapsed;
            LeftColDef.MinWidth = hasLeft ? 105 : 0;
            LeftMetricsColumn.Margin = hasLeft && hasRight ? new Thickness(0, 0, 10, 0) : new Thickness(0);

            RightMetricsColumn.Visibility = hasRight ? Visibility.Visible : Visibility.Collapsed;
            RightColDef.MinWidth = hasRight ? 95 : 0;
            RightMetricsColumn.Margin = hasLeft && hasRight ? new Thickness(10, 0, 0, 0) : new Thickness(0);

            bool showDivider = hasLeft && hasRight;
            VerticalDivider.Visibility = showDivider ? Visibility.Visible : Visibility.Collapsed;
            DividerColDef.Width = showDivider ? new GridLength(1) : new GridLength(0);

            Topmost = s.AlwaysOnTop;
            SyncTrayAndMenuCheckStates();

            if (!_isExplicitlyHidden)
            {
                BeginAnimation(OpacityProperty, null);
                Opacity = s.WindowOpacity;
                UpdateWindowClickThroughState();
            }

            if (!s.AutoHideEnabled)
            {
                _autoHideGraceTimer.Stop();
            }
            else if (IsLoaded && !_isExplicitlyHidden)
            {
                TriggerAutoHideGracePeriod();
            }

            // Re-render Mini/Full text immediately on mode changes
            _renderedMini = -1;
            RenderDisplayValues();
        }

        private void SyncTrayAndMenuCheckStates()
        {
            var s = _settingsService.CurrentSettings;
            MenuTopmost.IsChecked = s.AlwaysOnTop;
            MenuMiniMode.IsChecked = s.MinimalMode;
            MenuClickThrough.IsChecked = s.ClickThroughEnabled;
            MenuPause.IsChecked = _typingEngine.IsPaused;
            _trayService.UpdateToggleStates(s.MinimalMode, s.ClickThroughEnabled, _typingEngine.IsPaused);
        }

        private void OnMetricsUpdated(MetricsSnapshot snapshot)
        {
            if (Dispatcher.HasShutdownStarted || Dispatcher.HasShutdownFinished) return;

            lock (_snapshotLock)
            {
                _latestSnapshot = snapshot;
            }

            if (Interlocked.Exchange(ref _metricsDispatchPending, 1) == 0)
            {
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    Interlocked.Exchange(ref _metricsDispatchPending, 0);
                    MetricsSnapshot current;
                    lock (_snapshotLock)
                    {
                        current = _latestSnapshot;
                    }
                    UpdateVisuals(current);
                }), DispatcherPriority.Background);
            }
        }

        private void UpdateVisuals(MetricsSnapshot snapshot)
        {
            var summary = snapshot.Summary ?? new StatsSummary();
            bool active = snapshot.IsTypingActive;

            // Reset exact Auto-Hide countdown whenever a new keystroke was processed (supports 1–15s cleanly)
            if (snapshot.LastKeystrokeTicks > 0 && snapshot.LastKeystrokeTicks != _lastObservedKeystrokeTicks)
            {
                _lastObservedKeystrokeTicks = snapshot.LastKeystrokeTicks;
                if (_settingsService.CurrentSettings.AutoHideEnabled && !_isExplicitlyHidden)
                {
                    ResetAutoHideCountdown(_settingsService.CurrentSettings.AutoHideDelaySeconds);
                }
            }

            if (active)
            {
                _target15s = snapshot.Current15sWpm;
                _target30s = snapshot.Current30sWpm;
                _target60s = snapshot.Current60sWpm;
                _target5m = snapshot.Current5mWpm;
                _targetTop = summary.AllTimeTopWpm;
                _targetAvg = summary.OverallAvgWpm;
                _targetLast = summary.LastSessionWpm;
                _targetAcc = snapshot.CurrentAccuracy;
            }
            else
            {
                double last15s = snapshot.LastFinished15sWpm > 0 ? snapshot.LastFinished15sWpm : summary.LastSession15sWpm;
                double last30s = snapshot.LastFinished30sWpm > 0 ? snapshot.LastFinished30sWpm : summary.LastSession30sWpm;
                double last60s = snapshot.LastFinished60sWpm > 0 ? snapshot.LastFinished60sWpm : summary.LastSession60sWpm;
                double lastAvg = snapshot.LastFinishedAvgWpm > 0 ? snapshot.LastFinishedAvgWpm : summary.LastSessionWpm;
                double last5m = snapshot.Current5mWpm > 0 ? snapshot.Current5mWpm : (snapshot.LastFinished5mWpm > 0 ? snapshot.LastFinished5mWpm : lastAvg);
                double lastAcc = snapshot.LastFinishedAccuracy;

                _target15s = last15s;
                _target30s = last30s;
                _target60s = last60s;
                _target5m = last5m;
                _targetTop = summary.AllTimeTopWpm;
                _targetAvg = summary.OverallAvgWpm;
                _targetLast = lastAvg;
                _targetAcc = lastAcc;
            }

            _renderedMiniActive = active;

            bool useSmooth = _settingsService.CurrentSettings.SmoothCounter && SystemParameters.ClientAreaAnimation;
            if (useSmooth && !AreDisplayTargetsConverged())
            {
                if (!_lerpTimer.IsEnabled)
                {
                    _lerpTimer.Start();
                }
            }
            else
            {
                SnapDisplayToTargets();
                _lerpTimer.Stop();
                RenderDisplayValues();
            }

            // Update status pill only on state transition
            string statusKey = !snapshot.IsHookActive
                ? "Error"
                : snapshot.IsPaused
                    ? "Paused"
                    : active ? "Live" : "Last";

            if (!string.Equals(_lastStatusKey, statusKey, StringComparison.Ordinal))
            {
                _lastStatusKey = statusKey;
                string token = statusKey switch
                {
                    "Error" => "AppDangerBrush",
                    "Paused" => "AppTextSecondaryBrush",
                    "Live" => "AppHighlightBrush",
                    _ => "AppAccentBrush"
                };

                StatusDot.SetResourceReference(Shape.FillProperty, token);
                StatusText.SetResourceReference(TextBlock.ForegroundProperty, token);
                MiniStatusDot.SetResourceReference(Shape.FillProperty, token);
                StatusText.Text = statusKey == "Error" ? "Hook Err" : statusKey;
            }

            _trayService.UpdateTooltip(summary.AllTimeTopWpm, summary.LastSessionWpm, snapshot.IsPaused, snapshot.IsHookActive);
        }

        private void LerpTimer_Tick(object? sender, EventArgs e)
        {
            const double alpha = 0.28;
            _disp15s += (_target15s - _disp15s) * alpha;
            _disp30s += (_target30s - _disp30s) * alpha;
            _disp60s += (_target60s - _disp60s) * alpha;
            _disp5m += (_target5m - _disp5m) * alpha;
            _dispTop += (_targetTop - _dispTop) * alpha;
            _dispAvg += (_targetAvg - _dispAvg) * alpha;
            _dispLast += (_targetLast - _dispLast) * alpha;
            _dispAcc += (_targetAcc - _dispAcc) * alpha;

            if (AreDisplayTargetsConverged())
            {
                SnapDisplayToTargets();
                _lerpTimer.Stop();
            }

            RenderDisplayValues();
        }

        private bool AreDisplayTargetsConverged() =>
            Math.Abs(_target15s - _disp15s) < 0.25 &&
            Math.Abs(_target30s - _disp30s) < 0.25 &&
            Math.Abs(_target60s - _disp60s) < 0.25 &&
            Math.Abs(_target5m - _disp5m) < 0.25 &&
            Math.Abs(_targetTop - _dispTop) < 0.25 &&
            Math.Abs(_targetAvg - _dispAvg) < 0.25 &&
            Math.Abs(_targetLast - _dispLast) < 0.25 &&
            Math.Abs(_targetAcc - _dispAcc) < 0.25;

        private void SnapDisplayToTargets()
        {
            _disp15s = _target15s;
            _disp30s = _target30s;
            _disp60s = _target60s;
            _disp5m = _target5m;
            _dispTop = _targetTop;
            _dispAvg = _targetAvg;
            _dispLast = _targetLast;
            _dispAcc = _targetAcc;
        }

        private void RenderDisplayValues()
        {
            int v15 = (int)Math.Round(_disp15s);
            int v30 = (int)Math.Round(_disp30s);
            int v60 = (int)Math.Round(_disp60s);
            int v5m = (int)Math.Round(_disp5m);
            int vTop = (int)Math.Round(_dispTop);
            int vAvg = (int)Math.Round(_dispAvg);
            int vLast = (int)Math.Round(_dispLast);
            int vAcc = (int)Math.Round(_dispAcc);

            if (v15 != _rendered15s) { _rendered15s = v15; Value15s.Text = v15.ToString(); }
            if (v30 != _rendered30s) { _rendered30s = v30; Value30s.Text = v30.ToString(); }
            if (v60 != _rendered60s) { _rendered60s = v60; Value60s.Text = v60.ToString(); }
            if (v5m != _rendered5m) { _rendered5m = v5m; Value5m.Text = v5m.ToString(); }
            if (vTop != _renderedTop) { _renderedTop = vTop; ValueTop.Text = vTop.ToString(); }
            if (vAvg != _renderedAvg) { _renderedAvg = vAvg; ValueAvg.Text = vAvg.ToString(); }
            if (vLast != _renderedLast) { _renderedLast = vLast; ValueLast.Text = vLast.ToString(); }
            if (vAcc != _renderedAcc) { _renderedAcc = vAcc; AccuracyText.Text = $"{vAcc}% Acc"; }

            int vMini = _renderedMiniActive ? v15 : vLast;
            if (vMini != _renderedMini)
            {
                _renderedMini = vMini;
                MiniValueWpm.Text = vMini.ToString();
            }
        }

        private void StartFadeIn()
        {
            if (_isExplicitlyHidden) return;
            UpdateWindowClickThroughState();

            double targetOpacity = _settingsService.CurrentSettings.WindowOpacity;
            if (!SystemParameters.ClientAreaAnimation)
            {
                BeginAnimation(OpacityProperty, null);
                Opacity = targetOpacity;
                return;
            }

            var anim = new DoubleAnimation
            {
                To = targetOpacity,
                Duration = TimeSpan.FromMilliseconds(200),
                EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut }
            };
            BeginAnimation(OpacityProperty, anim);
        }

        private void StartFadeOut()
        {
            if (_isExplicitlyHidden || _isHovered || _isDialogOpen || _isContextMenuOpen) return;
            if (!_settingsService.CurrentSettings.AutoHideEnabled) return;

            if (!SystemParameters.ClientAreaAnimation)
            {
                BeginAnimation(OpacityProperty, null);
                Opacity = 0.0;
                SetClickThrough(true);
                return;
            }

            var anim = new DoubleAnimation
            {
                To = 0.0,
                Duration = TimeSpan.FromMilliseconds(600),
                EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseIn }
            };
            anim.Completed += (_, _) =>
            {
                if (!_isHovered && !_isDialogOpen && !_isContextMenuOpen && !_isExplicitlyHidden && Opacity < 0.05)
                {
                    SetClickThrough(true);
                }
            };
            BeginAnimation(OpacityProperty, anim);
        }

        private void ResetAutoHideCountdown(double delaySec)
        {
            if (_isHovered || _isDialogOpen || _isContextMenuOpen || _isExplicitlyHidden || !_settingsService.CurrentSettings.AutoHideEnabled)
            {
                return;
            }

            _autoHideGraceTimer.Stop();
            _autoHideGraceTimer.Interval = TimeSpan.FromSeconds(Math.Max(0.5, delaySec));
            _autoHideGraceTimer.Start();
        }

        private void TriggerAutoHideGracePeriod(double? overrideDelaySeconds = null)
        {
            if (_isHovered || _isDialogOpen || _isContextMenuOpen || _isExplicitlyHidden || !_settingsService.CurrentSettings.AutoHideEnabled) return;

            double delaySec = overrideDelaySeconds ?? _settingsService.CurrentSettings.AutoHideDelaySeconds;
            if (delaySec <= 0)
            {
                StartFadeOut();
                return;
            }

            _autoHideGraceTimer.Stop();
            _autoHideGraceTimer.Interval = TimeSpan.FromSeconds(delaySec);
            _autoHideGraceTimer.Start();
        }

        private void OnTypingStarted()
        {
            if (Dispatcher.HasShutdownStarted || Dispatcher.HasShutdownFinished) return;
            Dispatcher.BeginInvoke(new Action(() =>
            {
                StartFadeIn();
                if (_settingsService.CurrentSettings.AutoHideEnabled)
                {
                    ResetAutoHideCountdown(_settingsService.CurrentSettings.AutoHideDelaySeconds);
                }
            }), DispatcherPriority.Normal);
        }

        private void OnTypingIdle()
        {
            if (Dispatcher.HasShutdownStarted || Dispatcher.HasShutdownFinished) return;
            Dispatcher.BeginInvoke(new Action(() =>
            {
                // Start grace timer only if not already counting down from recent keystrokes
                if (!_autoHideGraceTimer.IsEnabled && Opacity > 0.05)
                {
                    TriggerAutoHideGracePeriod();
                }
            }), DispatcherPriority.Background);
        }

        private void OnGlobalHotkeyPressed(GlobalHotkeyAction action)
        {
            if (Dispatcher.HasShutdownStarted || Dispatcher.HasShutdownFinished) return;
            Dispatcher.BeginInvoke(new Action(() =>
            {
                switch (action)
                {
                    case GlobalHotkeyAction.ToggleOverlay:
                        ToggleOverlayVisibility();
                        break;
                    case GlobalHotkeyAction.TogglePause:
                        TogglePauseMode();
                        break;
                    case GlobalHotkeyAction.ToggleClickThrough:
                        ToggleClickThroughMode();
                        break;
                }
            }));
        }

        private void Window_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ButtonState == MouseButtonState.Pressed)
            {
                try
                {
                    DragMove();
                    SavePosition();
                }
                catch (InvalidOperationException)
                {
                }
            }
        }

        private void Window_MouseRightButtonUp(object sender, MouseButtonEventArgs e)
        {
            OverlayContextMenu.IsOpen = true;
        }

        private void OverlayContextMenu_Opened(object sender, RoutedEventArgs e)
        {
            _isContextMenuOpen = true;
            _autoHideGraceTimer.Stop();
            SyncTrayAndMenuCheckStates();
            if (!_isExplicitlyHidden)
            {
                BeginAnimation(OpacityProperty, null);
                Opacity = _settingsService.CurrentSettings.WindowOpacity;
            }
        }

        private void OverlayContextMenu_Closed(object sender, RoutedEventArgs e)
        {
            _isContextMenuOpen = false;
            TriggerAutoHideGracePeriod();
        }

        private void Window_MouseEnter(object sender, System.Windows.Input.MouseEventArgs e)
        {
            _isHovered = true;
            _autoHideGraceTimer.Stop();
            if (!_isExplicitlyHidden)
            {
                UpdateWindowClickThroughState();
                BeginAnimation(OpacityProperty, null);
                Opacity = _settingsService.CurrentSettings.WindowOpacity;
            }
        }

        private void Window_MouseLeave(object sender, System.Windows.Input.MouseEventArgs e)
        {
            _isHovered = false;
            TriggerAutoHideGracePeriod();
        }

        private void ToggleOverlayVisibility()
        {
            _isExplicitlyHidden = !_isExplicitlyHidden;
            if (_isExplicitlyHidden)
            {
                _autoHideGraceTimer.Stop();
                BeginAnimation(OpacityProperty, null);
                Hide();
            }
            else
            {
                BeginAnimation(OpacityProperty, null);
                Opacity = _settingsService.CurrentSettings.WindowOpacity;
                Show();
                UpdateWindowClickThroughState();
                TriggerAutoHideGracePeriod();
            }
        }

        private void ToggleMiniMode()
        {
            _settingsService.UpdateSettings(s => s.MinimalMode = !s.MinimalMode);
        }

        private void ToggleClickThroughMode()
        {
            _settingsService.UpdateSettings(s => s.ClickThroughEnabled = !s.ClickThroughEnabled);
        }

        private void TogglePauseMode()
        {
            _typingEngine.SetPaused(!_typingEngine.IsPaused);
            SyncTrayAndMenuCheckStates();
        }

        private void MenuHistory_Click(object sender, RoutedEventArgs e) => OpenHistoryWindow();
        private void MenuSettings_Click(object sender, RoutedEventArgs e) => OpenSettingsWindow();
        private void MenuMiniMode_Click(object sender, RoutedEventArgs e) => ToggleMiniMode();
        private void MenuClickThrough_Click(object sender, RoutedEventArgs e) => ToggleClickThroughMode();
        private void MenuPause_Click(object sender, RoutedEventArgs e) => TogglePauseMode();
        private void MenuReset_Click(object sender, RoutedEventArgs e) => _typingEngine.ResetSession();

        private void MenuTopmost_Click(object sender, RoutedEventArgs e)
        {
            bool isTop = MenuTopmost.IsChecked;
            Topmost = isTop;
            _settingsService.UpdateSettings(s => s.AlwaysOnTop = isTop);
        }

        private void MenuHide_Click(object sender, RoutedEventArgs e)
        {
            _isExplicitlyHidden = true;
            _autoHideGraceTimer.Stop();
            BeginAnimation(OpacityProperty, null);
            Hide();
        }

        private void MenuExit_Click(object sender, RoutedEventArgs e) => ExitApplication();

        private void OpenHistoryWindow()
        {
            if (_activeHistoryWindow != null)
            {
                _activeHistoryWindow.Activate();
                return;
            }

            try
            {
                _isDialogOpen = true;
                _autoHideGraceTimer.Stop();

                if (!_isExplicitlyHidden)
                {
                    SetClickThrough(false);
                    BeginAnimation(OpacityProperty, null);
                    Opacity = _settingsService.CurrentSettings.WindowOpacity;
                }

                var historyWin = new HistoryWindow(_databaseService, _typingEngine);
                historyWin.Owner = IsVisible ? this : null;
                _activeHistoryWindow = historyWin;
                historyWin.ShowDialog();

                UpdateVisuals(_typingEngine.GetCurrentSnapshot());
            }
            catch (Exception ex)
            {
                AppLogger.LogError("MainWindow.OpenHistoryWindow", ex);
                WpfMessageBox.Show($"Failed to open History: {ex.Message}", "History Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
            finally
            {
                _activeHistoryWindow = null;
                _isDialogOpen = false;
                UpdateWindowClickThroughState();
                TriggerAutoHideGracePeriod();
            }
        }

        private void OpenSettingsWindow()
        {
            if (_activeSettingsWindow != null)
            {
                _activeSettingsWindow.Activate();
                return;
            }

            try
            {
                _isDialogOpen = true;
                _autoHideGraceTimer.Stop();

                if (!_isExplicitlyHidden)
                {
                    SetClickThrough(false);
                    BeginAnimation(OpacityProperty, null);
                    Opacity = _settingsService.CurrentSettings.WindowOpacity;
                }

                var settingsWin = new SettingsWindow(_settingsService);
                settingsWin.Owner = IsVisible ? this : null;
                settingsWin.PreviewSettingsRequested += ApplySettings;
                _activeSettingsWindow = settingsWin;

                try
                {
                    settingsWin.ShowDialog();
                }
                finally
                {
                    settingsWin.PreviewSettingsRequested -= ApplySettings;
                }

                ApplySettings(_settingsService.CurrentSettings);
            }
            catch (Exception ex)
            {
                AppLogger.LogError("MainWindow.OpenSettingsWindow", ex);
                WpfMessageBox.Show($"Failed to open Settings: {ex.Message}", "Settings Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
            finally
            {
                _activeSettingsWindow = null;
                _isDialogOpen = false;
                UpdateWindowClickThroughState();
                TriggerAutoHideGracePeriod();
            }
        }

        private void ExitApplication()
        {
            WpfApplication.Current.Shutdown();
        }
    }
}
