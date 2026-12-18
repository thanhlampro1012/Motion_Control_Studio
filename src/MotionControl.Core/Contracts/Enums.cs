namespace MotionControl.Core.Contracts;

public enum MasterState
{
    Off = 0,
    Starting = 1,
    On = 2,
    Calibrating = 3,
    Stopping = 4,
    Error = 5
}

public enum TrackingSubstatus
{
    None = 0,
    Tracking = 1,
    NoHand = 2,
    Blocked = 3
}

public enum CoachFeedbackState
{
    Ready = 0,
    Armed = 1,
    Blocked = 2
}

public enum ErrorCode
{
    None = 0,
    HOTKEY_CONFLICT,
    CAMERA_DENIED,
    CAMERA_BUSY,
    CAMERA_MISSING,
    MODEL_INVALID,
    WORKER_TIMEOUT,
    WORKER_EXITED,
    PROTOCOL_INVALID,
    INPUT_BLOCKED,
    CONFIG_INVALID
}

public enum GestureId
{
    None = 0,
    Neutral,
    Fist,
    Point,
    Pinch,
    TwoFingerScroll,
    SwipeLeft,
    SwipeRight,
    VictoryHold,
    ThumbUp,
    ThumbDown,
    PalmHoldMedia,
    CustomPersonalPose,
    TwoHandPinchZoom
}

/// <summary>
/// Strict typed action allowlist per docs/08_CONTRACTS.md + ADR-001/002 safe visual/drag/zoom extensions.
/// No arbitrary keys, macros, or shell commands.
/// </summary>
public enum ActionType
{
    NoAction = 0,
    MoveCursor,
    LeftClick,
    RightClick,
    DoubleClick,
    ScrollUp,
    ScrollDown,
    MediaPlayPause,
    MediaNext,
    MediaPrevious,
    VolumeUp,
    VolumeDown,
    SlideNext,
    SlidePrevious,
    LaserPointer,
    SpotlightPointer,
    SafeDragStart,
    SafeDragEnd,
    ZoomIn,
    ZoomOut
}

public enum LightingHealth
{
    Unknown = 0,
    Good = 1,
    TooDark = 2,
    OverexposedOrBacklit = 3
}
