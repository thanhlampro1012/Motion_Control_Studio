using MotionControl.Core.Contracts;

namespace MotionControl.Core.Interfaces;

public interface IClock
{
    double MonotonicMs();
    DateTimeOffset UtcNow { get; }
    Task DelayAsync(TimeSpan delay, CancellationToken cancellationToken = default);
}

public sealed class SystemMonotonicClock : IClock
{
    private readonly long _originTicks = System.Diagnostics.Stopwatch.GetTimestamp();

    public double MonotonicMs()
    {
        var elapsed = System.Diagnostics.Stopwatch.GetElapsedTime(_originTicks);
        return elapsed.TotalMilliseconds;
    }

    public DateTimeOffset UtcNow => DateTimeOffset.UtcNow;

    public Task DelayAsync(TimeSpan delay, CancellationToken cancellationToken = default) =>
        Task.Delay(delay, cancellationToken);
}

public sealed record StorageLoadResult<T>(T Document, bool RecoveredFromBackupOrDefault, string? WarningMessageVi);

public interface ISettingsStore
{
    StorageLoadResult<AppSettings> LoadSettings();
    StorageLoadResult<ProfilesDocument> LoadProfiles();
    void SaveSettings(AppSettings settings);
    void SaveProfiles(ProfilesDocument profiles);
    void ExportBundle(string destinationPath, AppSettings settings, ProfilesDocument profiles);
    (AppSettings Settings, ProfilesDocument Profiles) ImportBundle(string sourcePath, bool isMasterOff);
}

public interface IForegroundContext
{
    ForegroundSnapshot GetCurrentForeground();
    ScreenRect GetMonitorWorkArea(string? monitorId);
    ScreenPoint GetPhysicalCursorPosition();
    bool IsWindowUnderCursorMatchingForeground(ForegroundSnapshot expectedForeground, ScreenPoint cursorPoint);
    /// <summary>Zero-hook OS last user input tick (Win32 GetLastInputInfo); never reads key codes.</summary>
    uint? GetLastUserInputTickMs() => null;
}

public interface IActionDispatcher
{
    /// <summary>OS tick recorded right after this dispatcher injected input, used to ignore self-echoes in Keyboard Auto-Pause.</summary>
    uint? LastSelfInjectedTickMs => null;
    bool TryMoveCursor(ScreenPoint target);
    bool TryLeftClick(ForegroundSnapshot approvedForeground, ScreenPoint expectedCursor);
    bool TryRightClick(ForegroundSnapshot approvedForeground, ScreenPoint expectedCursor) => false;
    bool TryDoubleClick(ForegroundSnapshot approvedForeground, ScreenPoint expectedCursor) => false;
    bool TryBeginTimedDrag(ForegroundSnapshot approvedForeground, ScreenPoint expectedCursor);
    bool TryEndTimedDrag();
    bool TryScroll(int wheelDelta, ForegroundSnapshot approvedForeground);
    bool TryZoom(int zoomStepsDelta, ForegroundSnapshot approvedForeground);
    bool TryMediaOrSlideAction(ActionType action, ForegroundSnapshot approvedForeground);
    bool TryAdjustVolume(int deltaPercent);
    void ReleaseAllInjectedInputs();
}

public interface IWorkerSession : IAsyncDisposable
{
    string SessionId { get; }
    bool IsRunning { get; }
    event Action<WorkerReadyEvent>? ReadyReceived;
    event Action<WorkerResultEvent>? ResultReceived;
    event Action<WorkerHeartbeatEvent>? HeartbeatReceived;
    event Action<WorkerPongEvent>? PongReceived;
    event Action<WorkerErrorEvent>? ErrorReceived;
    event Action<WorkerStoppedEvent>? StoppedReceived;
    event Action<int>? ProcessExited;

    Task StartProcessAsync(
        CameraSettings camera,
        string preferredHand,
        CancellationToken cancellationToken,
        bool twoHands = false,
        bool lowLightBoost = true);
    Task SendPingAsync(long pingId, double hostSendMs, CancellationToken cancellationToken);
    Task StopProcessAsync(TimeSpan gracefulTimeout, TimeSpan forceKillTimeout);
}

public interface IWorkerSessionFactory
{
    IWorkerSession CreateSession(string sessionId);
}

public interface IGlobalHotkeyService : IDisposable
{
    HotkeyConfig? CurrentHotkey { get; }
    event Action? HotkeyPressed;
    bool TryRegister(HotkeyConfig hotkey, out string? errorMessageVi);
    void Unregister();
}

public readonly record struct PowerStatusSnapshot(bool IsOnBattery, byte? BatteryPercent, bool IsOsBatterySaver);

public interface IPowerStatusProvider
{
    PowerStatusSnapshot GetPowerStatus();
}

public interface ISoundFeedbackPort
{
    void PlayMasterOn();
    void PlayMasterOff();
    void PlayActionTick();
}
