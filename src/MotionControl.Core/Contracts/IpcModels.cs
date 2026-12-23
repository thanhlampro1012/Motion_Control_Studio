namespace MotionControl.Core.Contracts;

public readonly record struct LandmarkPoint3D(double X, double Y, double Z);

public readonly record struct ScreenPoint(int X, int Y);

public readonly record struct ScreenRect(int Left, int Top, int Right, int Bottom)
{
    public int Width => Math.Max(0, Right - Left);
    public int Height => Math.Max(0, Bottom - Top);
}

public sealed record WorkerReadyEvent(string Session, int Width, int Height, double Fps, double HostReceiptMs);

public sealed record WorkerResultEvent(
    string Session,
    long Seq,
    double WorkerSendMs,
    double CaptureAgeMs,
    string? Hand,
    IReadOnlyList<LandmarkPoint3D> Points,
    double? HandednessScore,
    double HostReceiptMs,
    double? MeanLuma = null,
    IReadOnlyList<LandmarkPoint3D>? SecondPoints = null);

public sealed record WorkerHeartbeatEvent(string Session, long Seq, double WorkerSendMs, double HostReceiptMs);

public sealed record WorkerPongEvent(
    string Session,
    long PingId,
    double WorkerRecvMs,
    double WorkerSendMs,
    double HostSendMs,
    double HostReceiptMs);

public sealed record WorkerErrorEvent(string Session, ErrorCode Code, string Message, double HostReceiptMs);

public sealed record WorkerStoppedEvent(string Session, double HostReceiptMs);

public sealed record ForegroundSnapshot(
    nint WindowHandle,
    int ProcessId,
    string ProcessName,
    string? ExecutablePath,
    bool IsElevated,
    bool IsSecureOrLockedDesktop,
    bool IsOwnApplication,
    bool IsFullscreen);

public sealed record MasterStatusSnapshot(
    MasterState State,
    TrackingSubstatus Substatus,
    long Generation,
    string ActiveProfileId,
    string ActiveProfileName,
    ErrorCode LastError,
    string StatusTextVi,
    string? LastActionTextVi,
    CoachFeedbackState CoachState,
    GestureId ActiveCandidate,
    string? BlockedReasonVi,
    LightingHealth Lighting = LightingHealth.Unknown,
    bool IsTimedDragActive = false,
    double HoldProgress = 0.0,
    double LiveFps = 0.0,
    double? LastIpcRttMs = null,
    double? LastCaptureAgeMs = null,
    double? MeanLuma = null,
    bool IsBatterySaverActive = false,
    double LastActionAgeMs = double.MaxValue);

/// <summary>One hand as the camera sees it right now. Kept in memory only, for drawing its shadow.</summary>
public sealed record HandSighting(IReadOnlyList<LandmarkPoint3D> Points, bool Mirror, IReadOnlyList<LandmarkPoint3D>? SecondPoints = null);

public sealed record LaserOverlayUpdate(
    bool IsVisible,
    ScreenPoint Position,
    bool IsSpotlightMode = false,
    double RemainingDragRatio = 0.0,
    bool IsClickRipple = false,
    double SpotlightRadiusDip = 118.0);
