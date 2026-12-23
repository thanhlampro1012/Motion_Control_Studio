using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using Microsoft.Win32;
using MotionControl.App.Views;
using MotionControl.Core.Contracts;
using MotionControl.Core.Interfaces;
using MotionControl.Core.Services;
using MotionControl.Storage;
using MotionControl.Windows;
using MotionControl.WorkerHost;

namespace MotionControl.App;

public partial class App : Application, IStudio
{
    private const string SingleInstanceMutexName = @"Local\MotionControlStudio.SingleInstance.v1";
    private const string ActivateExistingEventName = @"Local\MotionControlStudio.ActivateExisting.v1";

    private Mutex? _instanceMutex;
    private EventWaitHandle? _activateEvent;
    private CancellationTokenSource? _ipcSignalCts;
    private HwndSource? _messageHwndSource;
    private Win32SystemBridge? _systemBridge;
    private JsonSettingsStore? _settingsStore;
    private BoundedDiagnosticLogger? _logger;
    private MasterController? _controller;
    private BrowserBridgePipeServer? _browserBridge;
    private HudOverlayWindow? _hudWindow;
    private LaserPointerOverlayWindow? _laserWindow;
    private MainWindow? _mainWindow;
    private ContextMenu? _trayContextMenu;

    private AppSettings _currentSettings = new();
    private ProfilesDocument _currentProfiles = new();
    private bool _isShuttingDown;

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        RegisterFailClosedGlobalSafetyNets();

        var args = e.Args ?? [];

        if (args.Contains("--uninstall-cleanup", StringComparer.OrdinalIgnoreCase))
        {
            _ = WindowsDeviceAndStartupHelper.RemovePerUserShortcutsAndRegistrations();
            Shutdown(0);
            return;
        }

        if (args.Contains("--browser-native-host", StringComparer.OrdinalIgnoreCase) ||
            args.Any(a => a.StartsWith("chrome-extension://", StringComparison.OrdinalIgnoreCase)))
        {
            var rc = await BrowserNativeMessagingStdioRelay.RunRelayAsync(
                Console.OpenStandardInput(),
                Console.OpenStandardOutput());
            Shutdown(rc);
            return;
        }

        if (args.Contains("--health-check", StringComparer.OrdinalIgnoreCase))
        {
            var tempStorage = Path.Combine(Path.GetTempPath(), "mcs-health-" + Guid.NewGuid().ToString("N")[..8]);
            try
            {
                var cams = WindowsDeviceAndStartupHelper.EnumerateCamerasWithoutStreaming();
                var mons = Win32ForegroundContext.GetAllMonitors();
                var report = SystemSelfCheckService.RunOfflineHealthCheck(
                    tempStorage,
                    isHotkeyRegistered: true,
                    hotkeyLabel: "Ctrl + Alt + M",
                    detectedCameraCount: cams.Count,
                    detectedMonitorCount: mons.Count);
                Console.WriteLine(report.ToSummaryTextVi());
                Shutdown(report.AllCriticalPassed ? 0 : 3);
                return;
            }
            finally
            {
                try { Directory.Delete(tempStorage, recursive: true); } catch { /* ignore */ }
            }
        }

        // Automated package/CI smoke mode: verify clean OFF boot without opening camera or blocking desktop
        if (args.Contains("--smoke-off-check", StringComparer.OrdinalIgnoreCase))
        {
            var tempDir = Path.Combine(Path.GetTempPath(), "mcs-smoke-" + Guid.NewGuid().ToString("N")[..8]);
            try
            {
                var store = new JsonSettingsStore(tempDir);
                var s = store.LoadSettings().Document;
                var p = store.LoadProfiles().Document;
                var clock = new SystemMonotonicClock();
                await using var ctrl = new MasterController(
                    clock,
                    new StdioWorkerSessionFactory(clock),
                    new Win32ForegroundContext(),
                    new Win32ActionDispatcher(),
                    s,
                    p);

                if (ctrl.CurrentState != MasterState.Off || ctrl.IsDispatchEnabled)
                {
                    Shutdown(2);
                    return;
                }
            }
            finally
            {
                try { Directory.Delete(tempDir, recursive: true); } catch { /* ignore */ }
            }

            Console.WriteLine("SMOKE_OFF_OK");
            Shutdown(0);
            return;
        }

        // "--data-dir <folder>" keeps settings in a folder of your choice: for a USB stick, or to try a build without touching your own.
        var dataAt = Array.FindIndex(args, a => string.Equals(a, "--data-dir", StringComparison.OrdinalIgnoreCase));
        var dataDirectory = dataAt >= 0 && dataAt + 1 < args.Length ? args[dataAt + 1] : null;

        _instanceMutex = new Mutex(initiallyOwned: true, SingleInstanceMutexName, out var createdNew);
        if (!createdNew)
        {
            try
            {
                using var existingEvt = EventWaitHandle.OpenExisting(ActivateExistingEventName);
                existingEvt.Set();
            }
            catch
            {
                // Ignore if first instance is exiting
            }
            _instanceMutex.Dispose();
            _instanceMutex = null;
            Shutdown(0);
            return;
        }

        _activateEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ActivateExistingEventName);
        _ipcSignalCts = new CancellationTokenSource();
        _ = Task.Run(() => ListenForSecondInstanceActivation(_ipcSignalCts.Token));

        _settingsStore = new JsonSettingsStore(dataDirectory);
        _logger = new BoundedDiagnosticLogger(_settingsStore.BaseDirectory);

        var settingsLoad = _settingsStore.LoadSettings();
        var profilesLoad = _settingsStore.LoadProfiles();
        _currentSettings = settingsLoad.Document;
        _currentProfiles = profilesLoad.Document;

        ApplyLook();
        SystemEvents.UserPreferenceChanged += OnSystemUserPreferenceChanged;
        SystemEvents.DisplaySettingsChanged += OnSystemDisplaySettingsChanged;

        var sysClock = new SystemMonotonicClock();
        _controller = new MasterController(
            sysClock,
            new StdioWorkerSessionFactory(sysClock, () => WorkerExecutableLocator.ResolveForEngine(_currentSettings.WorkerEngine)),
            new Win32ForegroundContext(),
            new Win32ActionDispatcher(),
            _currentSettings,
            _currentProfiles,
            new Win32PowerStatusProvider(),
            new Win32SoundFeedback());

        _controller.StatusChanged += OnControllerStatusChanged;
        _controller.LaserOverlayUpdated += OnLaserOverlayUpdated;
        _controller.HandSeen += OnHandSeen;
        _controller.BrowserExtensionInterceptor = act => _browserBridge?.TryBroadcastAction(act) == true;
        EnsureBrowserBridgeState(_currentSettings.EnableBrowserExtensionBridge == true);

        // Create hidden message HWND for single global hotkey, lock/sleep notifications, and System Tray
        var hwndParams = new HwndSourceParameters("MotionControlStudioMessageSink")
        {
            Width = 0,
            Height = 0,
            WindowStyle = 0
        };
        _messageHwndSource = new HwndSource(hwndParams);
        _systemBridge = new Win32SystemBridge(_messageHwndSource.Handle) { TrayPicture = TrayArt.Pixels };
        _messageHwndSource.AddHook(_systemBridge.ProcessWndProc);

        _systemBridge.HotkeyPressed += () =>
        {
            _ = Dispatcher.InvokeAsync(async () =>
            {
                if (_controller is not null)
                {
                    await _controller.ToggleAsync();
                }
            });
        };

        _systemBridge.SystemLockOrSuspendDetected += reason =>
        {
            _logger?.LogEvent("INFO", "POWER_LOCK", reason);
            _ = Dispatcher.InvokeAsync(async () =>
            {
                if (_controller is not null)
                {
                    await _controller.StopAsync(reason);
                }
            });
        };

        _systemBridge.SystemResumeDetected += () =>
        {
            // Never auto-reopen camera after sleep/resume (invariant!)
            _ = Dispatcher.InvokeAsync(async () =>
            {
                if (_controller is not null && _controller.CurrentState != MasterState.Off)
                {
                    await _controller.StopAsync("resumed");
                }
            });
        };

        _systemBridge.TrayIconClicked += isRightClick =>
        {
            _ = Dispatcher.InvokeAsync(async () =>
            {
                if (!isRightClick && _currentSettings.Privacy.TrayLeftClickToggles == true && _controller is not null)
                {
                    await _controller.ToggleAsync();
                }
                else
                {
                    ShowTrayMenu();
                }
            });
        };

        string? startupWarning = settingsLoad.WarningMessageVi ?? profilesLoad.WarningMessageVi;
        if (!_systemBridge.TryRegister(_currentSettings.Hotkey, out var hotkeyErr))
        {
            _logger.LogEvent("WARN", nameof(ErrorCode.HOTKEY_CONFLICT), hotkeyErr ?? "Hotkey conflict");
            startupWarning = string.IsNullOrEmpty(startupWarning)
                ? hotkeyErr
                : $"{startupWarning}\n{hotkeyErr}";
        }

        _systemBridge.UpdateTrayIcon(TrayVisualState.Off, Say.It($"Camera đang tắt. {_currentSettings.Hotkey.ToDisplayString()} để bật.", $"The camera is off. {_currentSettings.Hotkey.ToDisplayString()} turns it on."));
        _logger.LogEvent("INFO", "APP_START", "Launched in OFF state; no camera or worker active.");

        var startTrayOnly = args.Contains("--tray", StringComparer.OrdinalIgnoreCase);
        if (!startTrayOnly)
        {
            // First time: go straight to practising, with the mouse, so nobody has to turn a camera on to understand the app.
            var firstTime = _currentSettings.Practice is null && !_currentSettings.Calibration.Completed;
            ShowMainWindow(startupWarning, firstTime ? 1 : null);
        }
        else
        {
            // Compact startup transient allocations when starting idle in OFF tray shell
            GC.Collect(2, GCCollectionMode.Aggressive, blocking: true, compacting: true);
        }
    }

    public AppSettings Settings => _currentSettings;
    public ProfilesDocument Profiles => _currentProfiles;
    public MasterController Controller => _controller!;
    public JsonSettingsStore Store => _settingsStore!;
    public BoundedDiagnosticLogger? Log => _logger;
    public bool HasHotkey => _systemBridge?.CurrentHotkey is not null;
    public IReadOnlyList<CameraDeviceInfo> Cameras() => WindowsDeviceAndStartupHelper.EnumerateCamerasWithoutStreaming();
    public IReadOnlyList<(string DeviceId, bool IsPrimary, ScreenRect WorkArea)> Screens() => Win32ForegroundContext.GetAllMonitors();
    public IReadOnlyList<string> RunningApps() => WindowsDeviceAndStartupHelper.EnumerateRunningVisibleAppProcessNames();
    public Task ExitAsync() => ExitApplicationCleanlyAsync();

    public bool TryHotkey(HotkeyConfig hotkey, out string? problem)
    {
        problem = null;
        return _systemBridge is not null && _systemBridge.TryRegister(hotkey, out problem);
    }

    public async Task<bool> SaveAsync(AppSettings? settings = null, ProfilesDocument? profiles = null)
    {
        if (_controller is null || _settingsStore is null)
            return false;

        var nextSettings = settings ?? _currentSettings;
        var nextProfiles = profiles ?? _currentProfiles;
        var running = _controller.CurrentState is not MasterState.Off and not MasterState.Error;
        var appsChanged = profiles is not null &&
            System.Text.Json.JsonSerializer.Serialize(profiles) != System.Text.Json.JsonSerializer.Serialize(_currentProfiles);
        var stopped = false;
        if (running && (appsChanged || !_controller.TryUpdateWhileRunning(nextSettings)))
        {
            await _controller.StopAsync("settings changed");
            stopped = true;
        }

        _settingsStore.SaveSettings(nextSettings);
        _settingsStore.SaveProfiles(nextProfiles);

        var startupChanged = nextSettings.StartWithWindows != _currentSettings.StartWithWindows;
        _currentSettings = nextSettings.Clone();
        _currentProfiles = nextProfiles.Clone();
        if (_controller.CurrentState is MasterState.Off or MasterState.Error)
            _controller.UpdateConfigurationWhenOff(_currentSettings, _currentProfiles);

        ApplyLook();
        if (startupChanged)
            WindowsDeviceAndStartupHelper.SetStartWithWindows(_currentSettings.StartWithWindows, Environment.ProcessPath ?? string.Empty);
        EnsureBrowserBridgeState(_currentSettings.EnableBrowserExtensionBridge == true);
        _hudWindow?.UpdateFromSnapshot(_controller.GetSnapshot(), _currentSettings);
        return stopped;
    }

    private void ApplyLook()
    {
        Say.English = string.Equals(_currentSettings.Language, "en", StringComparison.OrdinalIgnoreCase);
        Look.ApplyTheme(Resources, _currentSettings.Theme);
    }

    internal void ShowMainWindow(string? message = null, int? page = null)
    {
        if (_isShuttingDown)
            return;

        if (_mainWindow is null)
        {
            _mainWindow = new MainWindow(this);
            _mainWindow.Closing += (_, args) =>
            {
                if (_isShuttingDown)
                    return;
                args.Cancel = true;
                _mainWindow.Hide();
            };
        }

        if (page is { } index)
            _mainWindow.GoTo(index);
        if (!_mainWindow.IsVisible)
            _mainWindow.Show();
        if (_mainWindow.WindowState == WindowState.Minimized)
            _mainWindow.WindowState = WindowState.Normal;
        _mainWindow.Activate();
        if (!string.IsNullOrWhiteSpace(message))
            _mainWindow.Tell(message, HasHotkey ? null : Say.It("Đổi phím tắt", "Change shortcut"), HasHotkey ? null : () => _mainWindow.GoTo(3));
    }

    internal async Task ExitApplicationCleanlyAsync()
    {
        if (_isShuttingDown)
            return;
        _isShuttingDown = true;

        try
        {
            SystemEvents.UserPreferenceChanged -= OnSystemUserPreferenceChanged;
            SystemEvents.DisplaySettingsChanged -= OnSystemDisplaySettingsChanged;
            _ipcSignalCts?.Cancel();
            if (_controller is not null)
            {
                await _controller.StopAsync("exit");
                await _controller.DisposeAsync();
            }

            if (_browserBridge is not null)
            {
                await _browserBridge.DisposeAsync();
                _browserBridge = null;
            }

            _laserWindow?.Close();
            _hudWindow?.Close();
            _mainWindow?.Close();
            _systemBridge?.Dispose();
            _messageHwndSource?.Dispose();
            _logger?.LogEvent("INFO", "APP_EXIT", "Clean shutdown completed; worker stopped and hardware released.");
        }
        finally
        {
            _activateEvent?.Dispose();
            if (_instanceMutex is not null)
            {
                try { _instanceMutex.ReleaseMutex(); } catch { /* ignore */ }
                _instanceMutex.Dispose();
                _instanceMutex = null;
            }
            Shutdown(0);
        }
    }

    private void OnControllerStatusChanged(MasterStatusSnapshot snap)
    {
        _ = Dispatcher.InvokeAsync(() =>
        {
            if (_isShuttingDown)
                return;

            if (snap.State == MasterState.Off)
            {
                _laserWindow?.UpdateLaser(new LaserOverlayUpdate(false, new ScreenPoint(0, 0)));
            }

            if (snap.State != MasterState.Off && _hudWindow is null)
            {
                _hudWindow = new HudOverlayWindow();
            }
            _hudWindow?.UpdateFromSnapshot(snap, _currentSettings);

            var trayState = snap.State switch
            {
                MasterState.On or MasterState.Starting or MasterState.Calibrating or MasterState.Stopping => TrayVisualState.ActiveCameraOn,
                MasterState.Error => TrayVisualState.Error,
                _ => TrayVisualState.Off
            };

            var tip = $"{snap.StatusTextVi} ({_currentSettings.Hotkey.ToDisplayString()})";
            _systemBridge?.UpdateTrayIcon(trayState, tip);

            if (snap.LastError != ErrorCode.None)
            {
                _logger?.LogEvent("ERROR", snap.LastError.ToString(), snap.StatusTextVi);
            }
        });
    }

    private void OnHandSeen(HandSighting hand)
    {
        if (_hudWindow is not null)
            _ = Dispatcher.InvokeAsync(() => _hudWindow?.ShowHand(hand));
    }

    private void OnLaserOverlayUpdated(LaserOverlayUpdate update)
    {
        _ = Dispatcher.InvokeAsync(() =>
        {
            if (_isShuttingDown)
                return;

            if (!update.IsVisible && _laserWindow is null)
                return;

            _laserWindow ??= new LaserPointerOverlayWindow();
            _laserWindow.UpdateLaser(update);
        });
    }

    private void EnsureBrowserBridgeState(bool enabled)
    {
        if (enabled && _browserBridge is null)
        {
            _browserBridge = new BrowserBridgePipeServer();
            _browserBridge.Start();
        }
        else if (!enabled && _browserBridge is not null)
        {
            var old = _browserBridge;
            _browserBridge = null;
            _ = Task.Run(async () => await old.DisposeAsync());
        }
    }

    private void ShowTrayMenu()
    {
        if (_controller is null)
            return;

        var on = _controller.CurrentState is MasterState.On or MasterState.Starting or MasterState.Calibrating;
        _trayContextMenu = new ContextMenu();
        void Add(string text, Action act)
        {
            var item = new MenuItem { Header = text };
            item.Click += (_, _) => act();
            _trayContextMenu.Items.Add(item);
        }

        var key = _currentSettings.Hotkey.ToDisplayString();
        Add(on ? Say.It($"Tắt camera ({key})", $"Turn camera off ({key})") : Say.It($"Bật camera ({key})", $"Turn camera on ({key})"), () => _ = _controller.ToggleAsync());
        Add(Say.It("Mở Motion Control", "Open Motion Control"), () => ShowMainWindow());
        Add(Say.It("Tập tay", "Practise"), () => ShowMainWindow(page: 1));
        Add(Say.It("Thoát hẳn", "Quit"), () => _ = ExitApplicationCleanlyAsync());
        _trayContextMenu.IsOpen = true;
    }

    private void ListenForSecondInstanceActivation(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested && _activateEvent is not null)
        {
            try
            {
                if (_activateEvent.WaitOne(500) && !ct.IsCancellationRequested)
                {
                    _ = Dispatcher.InvokeAsync(() => ShowMainWindow());
                }
            }
            catch
            {
                break;
            }
        }
    }

    private void RegisterFailClosedGlobalSafetyNets()
    {
        DispatcherUnhandledException += (_, args) =>
        {
            _controller?.EmergencyFailClosedShutdown();
            _logger?.LogEvent("ERROR", "UI_UNHANDLED", args.Exception.GetType().Name);
            args.Handled = true;
            try
            {
                _mainWindow?.Tell(Say.It($"Có lỗi nên camera đã tắt ({args.Exception.GetType().Name}).", $"Something went wrong, so the camera is off ({args.Exception.GetType().Name})."));
            }
            catch
            {
                // Ignore secondary UI update error
            }
        };

        TaskScheduler.UnobservedTaskException += (_, args) =>
        {
            _logger?.LogEvent("WARN", "TASK_UNOBSERVED", args.Exception.GetBaseException().GetType().Name);
            args.SetObserved();
        };

        AppDomain.CurrentDomain.UnhandledException += (_, _) =>
        {
            _controller?.EmergencyFailClosedShutdown();
            _systemBridge?.Dispose();
        };

        AppDomain.CurrentDomain.ProcessExit += (_, _) =>
        {
            _controller?.EmergencyFailClosedShutdown();
            _systemBridge?.Dispose();
        };
    }

    private void OnSystemUserPreferenceChanged(object sender, UserPreferenceChangedEventArgs e)
    {
        if (_isShuttingDown)
            return;

        _ = Dispatcher.InvokeAsync(() =>
        {
            if (string.Equals(_currentSettings.Theme, "system", StringComparison.OrdinalIgnoreCase))
            {
                Look.ApplyTheme(Resources, "system");
            }
            _hudWindow?.RefreshPosition();
        });
    }

    private void OnSystemDisplaySettingsChanged(object? sender, EventArgs e)
    {
        if (_isShuttingDown)
            return;

        _ = Dispatcher.InvokeAsync(() =>
        {
            _hudWindow?.RefreshPosition();
            _mainWindow?.DisplaysChanged();
        });
    }

}
