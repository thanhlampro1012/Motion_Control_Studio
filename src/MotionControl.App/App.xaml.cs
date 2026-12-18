using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using Microsoft.Win32;
using MotionControl.App.Themes;
using MotionControl.App.Views;
using MotionControl.Core.Contracts;
using MotionControl.Core.Interfaces;
using MotionControl.Core.Services;
using MotionControl.Storage;
using MotionControl.Windows;
using MotionControl.WorkerHost;

namespace MotionControl.App;

public partial class App : Application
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
    private CalibrationCoachWindow? _coachWindow;
    private ContextMenu? _trayContextMenu;

    private AppSettings _currentSettings = new();
    private ProfilesDocument _currentProfiles = new();
    private bool _hasExplainedTrayClose;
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

        _settingsStore = new JsonSettingsStore();
        _logger = new BoundedDiagnosticLogger(_settingsStore.BaseDirectory);

        var settingsLoad = _settingsStore.LoadSettings();
        var profilesLoad = _settingsStore.LoadProfiles();
        _currentSettings = settingsLoad.Document;
        _currentProfiles = profilesLoad.Document;

        ThemeManager.ApplyTheme(Resources, _currentSettings.Theme);
        ThemeManager.ApplyLanguage(Resources, _currentSettings.Language);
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
        _systemBridge = new Win32SystemBridge(_messageHwndSource.Handle);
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
                    await _controller.StopAsync("Khôi phục sau chế độ Ngủ — mặc định TẮT camera");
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

        _systemBridge.UpdateTrayIcon(TrayVisualState.Off, $"Motion Control Studio — Đã tắt ({_currentSettings.Hotkey.ToDisplayString()})");
        _logger.LogEvent("INFO", "APP_START", "Launched in OFF state; no camera or worker active.");

        var startTrayOnly = args.Contains("--tray", StringComparer.OrdinalIgnoreCase);
        if (!startTrayOnly)
        {
            ShowSettingsWindow(startupWarning);
            if (!_currentSettings.Calibration.Completed)
            {
                ShowCalibrationCoachWindow();
            }
        }
        else
        {
            // Compact startup transient allocations when starting idle in OFF tray shell
            GC.Collect(2, GCCollectionMode.Aggressive, blocking: true, compacting: true);
        }
    }

    internal AppSettings CurrentSettings => _currentSettings;
    internal ProfilesDocument CurrentProfiles => _currentProfiles;
    internal MasterController Controller => _controller!;
    internal JsonSettingsStore SettingsStore => _settingsStore!;
    internal Win32SystemBridge SystemBridge => _systemBridge!;

    internal async Task ApplyUpdatedConfigurationAsync(AppSettings updatedSettings, ProfilesDocument updatedProfiles)
    {
        if (_controller is null || _settingsStore is null)
            return;

        if (_controller.CurrentState is not MasterState.Off and not MasterState.Error)
        {
            await _controller.StopAsync("Tạm dừng để lưu cấu hình mới");
        }

        _settingsStore.SaveSettings(updatedSettings);
        _settingsStore.SaveProfiles(updatedProfiles);

        _currentSettings = updatedSettings.Clone();
        _currentProfiles = updatedProfiles.Clone();
        _controller.UpdateConfigurationWhenOff(_currentSettings, _currentProfiles);

        ThemeManager.ApplyTheme(Resources, _currentSettings.Theme);
        ThemeManager.ApplyLanguage(Resources, _currentSettings.Language);
        var exePath = Environment.ProcessPath ?? string.Empty;
        WindowsDeviceAndStartupHelper.SetStartWithWindows(_currentSettings.StartWithWindows, exePath);
        EnsureBrowserBridgeState(_currentSettings.EnableBrowserExtensionBridge == true);

        _hudWindow?.UpdateFromSnapshot(_controller.GetSnapshot(), _currentSettings);
        _mainWindow?.RefreshFromState();
    }

    internal void ShowSettingsWindow(string? bannerWarning = null, int initialTabIndex = 0)
    {
        if (_isShuttingDown)
            return;

        if (_mainWindow is null)
        {
            _mainWindow = new MainWindow(this);
            _mainWindow.Closing += (_, args) =>
            {
                if (!_isShuttingDown)
                {
                    args.Cancel = true;
                    _mainWindow.Hide();
                    if (!_hasExplainedTrayClose)
                    {
                        _hasExplainedTrayClose = true;
                        _systemBridge?.UpdateTrayIcon(
                            _controller?.CurrentState is MasterState.On or MasterState.Calibrating or MasterState.Starting
                                ? TrayVisualState.ActiveCameraOn
                                : TrayVisualState.Off,
                            "Motion Control Studio vẫn chạy nhẹ ở khay hệ thống (Camera chỉ bật khi bạn nhấn phím tắt tổng).");
                    }
                }
            };
        }

        _mainWindow.RefreshFromState(bannerWarning, initialTabIndex);
        if (!_mainWindow.IsVisible)
            _mainWindow.Show();
        if (_mainWindow.WindowState == WindowState.Minimized)
            _mainWindow.WindowState = WindowState.Normal;
        _mainWindow.Activate();
    }

    internal async void ShowCalibrationCoachWindow()
    {
        if (_isShuttingDown)
            return;

        if (_controller is not null && _controller.CurrentState is MasterState.On or MasterState.Starting)
        {
            var confirm = MessageBox.Show(
                "Camera hiện đang BẬT điều khiển hệ thống.\n\nBạn có muốn DỪNG điều khiển để chuyển sang Phòng tập / Hiệu chỉnh (Dry-run không gửi lệnh OS)?\n(Lưu ý: Sau khi đóng phòng tập, ứng dụng sẽ giữ trạng thái TẮT an toàn).",
                "Tạm dừng điều khiển để mở Phòng tập",
                MessageBoxButton.YesNo,
                MessageBoxImage.Question);

            if (confirm != MessageBoxResult.Yes)
                return;

            await _controller.StopAsync("Người dùng xác nhận dừng điều khiển để mở Phòng tập Dry-run");
        }

        if (_coachWindow is null || !_coachWindow.IsLoaded)
        {
            _coachWindow = new CalibrationCoachWindow(this);
            _coachWindow.Closed += (_, _) => _coachWindow = null;
            _coachWindow.Show();
        }
        else
        {
            _coachWindow.Activate();
        }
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
            if (_coachWindow is not null)
            {
                try { _coachWindow.Close(); } catch { /* ignore */ }
                _coachWindow = null;
            }

            if (_controller is not null)
            {
                await _controller.StopAsync("Thoát ứng dụng");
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
            _mainWindow?.UpdateLiveStatus(snap);
            _coachWindow?.UpdateLiveStatus(snap);

            var trayState = snap.State switch
            {
                MasterState.On or MasterState.Starting or MasterState.Calibrating or MasterState.Stopping => TrayVisualState.ActiveCameraOn,
                MasterState.Error => TrayVisualState.Error,
                _ => TrayVisualState.Off
            };

            var tip = $"Motion Control Studio — {snap.StatusTextVi} ({_currentSettings.Hotkey.ToDisplayString()})";
            _systemBridge?.UpdateTrayIcon(trayState, tip);

            if (snap.LastError != ErrorCode.None)
            {
                _logger?.LogEvent("ERROR", snap.LastError.ToString(), snap.StatusTextVi);
            }
        });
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

        var snap = _controller.GetSnapshot();
        var isActive = snap.State is MasterState.On or MasterState.Starting or MasterState.Calibrating;
        var en = UiLocalizer.IsEnglish(_currentSettings);

        _trayContextMenu = new ContextMenu
        {
            FontFamily = new System.Windows.Media.FontFamily("Segoe UI"),
            FontSize = 13
        };

        var statusHeader = new MenuItem
        {
            Header = en ? $"Status: {snap.State} ({snap.ActiveProfileName})" : $"Trạng thái: {snap.StatusTextVi}",
            IsEnabled = false,
            FontWeight = FontWeights.SemiBold
        };

        var toggleItem = new MenuItem
        {
            Header = isActive
                ? UiLocalizer.Pick(en,
                    $"Tắt toàn bộ & Nhả Camera ({_currentSettings.Hotkey.ToDisplayString()})",
                    $"Turn OFF & Release Camera ({_currentSettings.Hotkey.ToDisplayString()})")
                : UiLocalizer.Pick(en,
                    $"Bật nhận diện ({_currentSettings.Hotkey.ToDisplayString()})",
                    $"Turn ON Tracking ({_currentSettings.Hotkey.ToDisplayString()})")
        };
        toggleItem.Click += async (_, _) => await _controller.ToggleAsync();

        var settingsItem = new MenuItem { Header = UiLocalizer.Pick(en, "Mở Cài đặt & Profiles...", "Open Settings & Profiles...") };
        settingsItem.Click += (_, _) => ShowSettingsWindow();

        var coachItem = new MenuItem { Header = UiLocalizer.Pick(en, "Hiệu chỉnh & Phòng tập Gesture Coach (Dry-run)...", "Calibration & Gesture Coach (Dry-run)...") };
        coachItem.Click += (_, _) => ShowCalibrationCoachWindow();

        var guideItem = new MenuItem { Header = UiLocalizer.Pick(en, "Hướng dẫn cử chỉ nhanh...", "Quick Gesture Guide...") };
        guideItem.Click += (_, _) => ShowSettingsWindow(initialTabIndex: 2);

        var exitItem = new MenuItem { Header = UiLocalizer.Pick(en, "Thoát hẳn Motion Control Studio", "Exit Motion Control Studio") };
        exitItem.Click += async (_, _) => await ExitApplicationCleanlyAsync();

        _trayContextMenu.Items.Add(statusHeader);
        _trayContextMenu.Items.Add(new Separator());
        _trayContextMenu.Items.Add(toggleItem);
        _trayContextMenu.Items.Add(settingsItem);
        _trayContextMenu.Items.Add(coachItem);
        _trayContextMenu.Items.Add(guideItem);
        _trayContextMenu.Items.Add(new Separator());
        _trayContextMenu.Items.Add(exitItem);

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
                    _ = Dispatcher.InvokeAsync(() => ShowSettingsWindow());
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
                _mainWindow?.RefreshFromState($"Đã tự động ngắt thao tác an toàn sau lỗi giao diện ({args.Exception.GetType().Name}).");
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
                ThemeManager.ApplyTheme(Resources, "system");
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
            _mainWindow?.RefreshDisplayTopology();
        });
    }

    internal BoundedDiagnosticLogger? Logger => _logger;
}
