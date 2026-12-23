using MotionControl.Core.Contracts;
using MotionControl.Core.Services;
using MotionControl.Storage;
using MotionControl.Windows;

namespace MotionControl.App;

/// <summary>What the pages need from the running program. The screenshots and checks use a stand-in without camera or files.</summary>
public interface IStudio
{
    AppSettings Settings { get; }
    ProfilesDocument Profiles { get; }
    MasterController Controller { get; }
    JsonSettingsStore Store { get; }
    BoundedDiagnosticLogger? Log { get; }

    /// <summary>
    /// Saves and applies. Keeps the camera on when the change allows it; returns true when the camera had to be turned off.
    /// </summary>
    Task<bool> SaveAsync(AppSettings? settings = null, ProfilesDocument? profiles = null);

    bool HasHotkey { get; }
    bool TryHotkey(HotkeyConfig hotkey, out string? problem);

    IReadOnlyList<CameraDeviceInfo> Cameras();
    IReadOnlyList<(string DeviceId, bool IsPrimary, ScreenRect WorkArea)> Screens();
    IReadOnlyList<string> RunningApps();

    Task ExitAsync();
}
