using System;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using WpfApplication = System.Windows.Application;
using WPMOverlay.Services;
using WPMOverlay.Views;

namespace WPMOverlay
{
    public partial class App : WpfApplication
    {
        private const string SingleInstanceMutexName = @"Local\WPMOverlay_SingleInstance_Mutex";
        private const string ShowSignalEventName = @"Local\WPMOverlay_ShowSignal";

        private Mutex? _singleInstanceMutex;
        private EventWaitHandle? _showSignalEvent;
        private RegisteredWaitHandle? _showSignalWaitHandle;
        private bool _ownsMutex;

        protected override void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);

            _singleInstanceMutex = new Mutex(true, SingleInstanceMutexName, out _ownsMutex);
            if (!_ownsMutex)
            {
                try
                {
                    using var existingSignal = EventWaitHandle.OpenExisting(ShowSignalEventName);
                    existingSignal.Set();
                }
                catch
                {
                }

                _singleInstanceMutex.Dispose();
                _singleInstanceMutex = null;
                Shutdown(0);
                return;
            }

            RegisterGlobalExceptionHandlers();

            _showSignalEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ShowSignalEventName);
            _showSignalWaitHandle = ThreadPool.RegisterWaitForSingleObject(
                _showSignalEvent,
                static (state, _) =>
                {
                    if (state is App app && !app.Dispatcher.HasShutdownStarted && !app.Dispatcher.HasShutdownFinished)
                    {
                        app.Dispatcher.BeginInvoke(new Action(() =>
                        {
                            if (app.MainWindow is MainWindow mw)
                            {
                                mw.WakeFromExternalSignal();
                            }
                        }));
                    }
                },
                this,
                Timeout.Infinite,
                executeOnlyOnce: false);

            var settingsService = new SettingsService();
            StartupManager.SyncStartupPathIfEnabled(settingsService.CurrentSettings.StartWithWindows);
            ThemeManager.ApplyTheme(settingsService.CurrentSettings);

            var mainWindow = new MainWindow(settingsService);
            MainWindow = mainWindow;
            mainWindow.Show();
        }

        protected override void OnExit(ExitEventArgs e)
        {
            _showSignalWaitHandle?.Unregister(null);
            _showSignalWaitHandle = null;

            _showSignalEvent?.Dispose();
            _showSignalEvent = null;

            if (_singleInstanceMutex != null)
            {
                if (_ownsMutex)
                {
                    try
                    {
                        _singleInstanceMutex.ReleaseMutex();
                    }
                    catch (ApplicationException)
                    {
                    }
                }
                _singleInstanceMutex.Dispose();
                _singleInstanceMutex = null;
            }

            base.OnExit(e);
        }

        private void RegisterGlobalExceptionHandlers()
        {
            DispatcherUnhandledException += OnDispatcherUnhandledException;
            AppDomain.CurrentDomain.UnhandledException += OnDomainUnhandledException;
            TaskScheduler.UnobservedTaskException += OnUnobservedTaskException;
        }

        private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
        {
            AppLogger.LogError("DispatcherUnhandledException", e.Exception);
            CleanupOnCrash();
        }

        private void OnDomainUnhandledException(object sender, UnhandledExceptionEventArgs e)
        {
            if (e.ExceptionObject is Exception ex)
            {
                AppLogger.LogError("AppDomainUnhandledException", ex);
            }
            CleanupOnCrash();
        }

        private void OnUnobservedTaskException(object? sender, UnobservedTaskExceptionEventArgs e)
        {
            AppLogger.LogError("UnobservedTaskException", e.Exception);
            e.SetObserved();
        }

        private void CleanupOnCrash()
        {
            try
            {
                if (MainWindow is MainWindow mainWin)
                {
                    if (mainWin.Dispatcher.CheckAccess())
                    {
                        mainWin.CleanupResources();
                    }
                    else
                    {
                        mainWin.CleanupNonUiResources();
                    }
                }
            }
            catch
            {
            }
        }
    }
}
