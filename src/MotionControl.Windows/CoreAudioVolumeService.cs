using System.Runtime.InteropServices;

namespace MotionControl.Windows;

/// <summary>
/// Direct Windows Core Audio (MMDevice / IAudioEndpointVolume) scalar volume stepper.
/// Caps step size strictly within 2..5% and clamps [0.0, 1.0] without sudden mute/unmute (docs/03_ARCHITECTURE.md).
/// </summary>
public static class CoreAudioVolumeService
{
    public static bool TryAdjustDefaultOutputVolume(int deltaPercent)
    {
        if (deltaPercent == 0)
            return false;

        var clampedStep = Math.Sign(deltaPercent) * Math.Clamp(Math.Abs(deltaPercent), 2, 5);
        IMMDeviceEnumerator? enumerator = null;
        IMMDevice? device = null;
        object? endpointObj = null;

        try
        {
            var clsid = new Guid("BCDE0395-E52F-467C-8E3D-C4579291692E");
            var type = Type.GetTypeFromCLSID(clsid, throwOnError: false);
            if (type is null)
                return false;

            enumerator = Activator.CreateInstance(type) as IMMDeviceEnumerator;
            if (enumerator is null)
                return false;

            // eRender = 0, eMultimedia = 1
            if (enumerator.GetDefaultAudioEndpoint(0, 1, out device) != 0 || device is null)
                return false;

            var iidEndpointVolume = typeof(IAudioEndpointVolume).GUID;
            if (device.Activate(ref iidEndpointVolume, 23 /* CLSCTX_ALL */, 0, out endpointObj) != 0 ||
                endpointObj is not IAudioEndpointVolume volume)
            {
                return false;
            }

            if (volume.GetMasterVolumeLevelScalar(out var currentScalar) != 0)
                return false;

            var nextScalar = Math.Clamp(currentScalar + (clampedStep / 100.0f), 0.0f, 1.0f);
            var eventCtx = Guid.Empty;
            return volume.SetMasterVolumeLevelScalar(nextScalar, ref eventCtx) == 0;
        }
        catch
        {
            return false;
        }
        finally
        {
            if (endpointObj is not null && Marshal.IsComObject(endpointObj))
                Marshal.ReleaseComObject(endpointObj);
            if (device is not null && Marshal.IsComObject(device))
                Marshal.ReleaseComObject(device);
            if (enumerator is not null && Marshal.IsComObject(enumerator))
                Marshal.ReleaseComObject(enumerator);
        }
    }

    [ComImport]
    [Guid("A95664D2-9614-4F35-A746-DE8DB63617E6")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDeviceEnumerator
    {
        int EnumAudioEndpoints(int dataFlow, uint dwStateMask, out nint ppDevices);
        [PreserveSig]
        int GetDefaultAudioEndpoint(int dataFlow, int role, out IMMDevice? ppDevice);
    }

    [ComImport]
    [Guid("D666063F-1587-4E43-81F1-B948E807363F")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDevice
    {
        [PreserveSig]
        int Activate(ref Guid iid, uint dwClsCtx, nint pActivationParams, [MarshalAs(UnmanagedType.IUnknown)] out object? ppInterface);
    }

    [ComImport]
    [Guid("5CDF2C82-841E-4546-9722-0CF74078229A")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioEndpointVolume
    {
        int RegisterControlChangeNotify(nint pNotify);
        int UnregisterControlChangeNotify(nint pNotify);
        int GetChannelCount(out uint pnChannelCount);
        int SetMasterVolumeLevel(float fLevelDB, ref Guid pguidEventContext);
        int SetMasterVolumeLevelScalar(float fLevel, ref Guid pguidEventContext);
        int GetMasterVolumeLevel(out float pfLevelDB);
        [PreserveSig]
        int GetMasterVolumeLevelScalar(out float pfLevel);
    }
}
