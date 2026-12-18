using MotionControl.Core.Interfaces;

namespace MotionControl.Windows;

/// <summary>
/// Reads laptop AC/Battery state via non-admin Win32 GetSystemPowerStatus (0 dependencies, 0 polling threads).
/// </summary>
public sealed class Win32PowerStatusProvider : IPowerStatusProvider
{
    public PowerStatusSnapshot GetPowerStatus()
    {
        try
        {
            if (NativeWin32.GetSystemPowerStatus(out var st))
            {
                // ACLineStatus: 0 = Offline (On Battery), 1 = Online (AC), 255 = Unknown
                var onBattery = st.ACLineStatus == 0;
                byte? percent = st.BatteryLifePercent <= 100 ? st.BatteryLifePercent : null;
                var osSaver = (st.SystemStatusFlag & 1) != 0;
                return new PowerStatusSnapshot(onBattery, percent, osSaver);
            }
        }
        catch
        {
            // Fall back cleanly to AC/unknown
        }

        return new PowerStatusSnapshot(false, null, false);
    }
}
