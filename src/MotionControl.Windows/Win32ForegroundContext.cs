using System.Text;
using MotionControl.Core.Contracts;
using MotionControl.Core.Interfaces;

namespace MotionControl.Windows;

/// <summary>
/// Win32 foreground window & dual-target cursor guard without reading any window titles or document names.
/// </summary>
public sealed class Win32ForegroundContext : IForegroundContext
{
    private static readonly HashSet<string> DesktopShellClasses = new(StringComparer.OrdinalIgnoreCase)
    {
        "Progman", "WorkerW", "Shell_TrayWnd", "Shell_SecondaryTrayWnd"
    };

    public ForegroundSnapshot GetCurrentForeground()
    {
        if (IsSecureDesktopActive())
        {
            return new ForegroundSnapshot(0, 0, string.Empty, null, false, IsSecureOrLockedDesktop: true, false, false);
        }

        var hwnd = NativeWin32.GetForegroundWindow();
        if (hwnd == 0)
        {
            return new ForegroundSnapshot(0, 0, string.Empty, null, false, false, false, false);
        }

        _ = NativeWin32.GetWindowThreadProcessId(hwnd, out var pid);
        if (pid == 0)
        {
            return new ForegroundSnapshot(hwnd, 0, string.Empty, null, false, false, false, false);
        }

        var isOwn = (int)pid == Environment.ProcessId;
        var (exePath, isElevated) = QueryProcessIdentityAndElevation(pid);
        var processName = !string.IsNullOrEmpty(exePath) ? Path.GetFileName(exePath) : string.Empty;
        var isFullscreen = CheckIfFullscreenWindow(hwnd);

        return new ForegroundSnapshot(
            WindowHandle: hwnd,
            ProcessId: (int)pid,
            ProcessName: processName,
            ExecutablePath: exePath,
            IsElevated: isElevated,
            IsSecureOrLockedDesktop: false,
            IsOwnApplication: isOwn,
            IsFullscreen: isFullscreen);
    }

    public ScreenPoint GetPhysicalCursorPosition()
    {
        return NativeWin32.GetCursorPos(out var pt)
            ? new ScreenPoint(pt.X, pt.Y)
            : new ScreenPoint(0, 0);
    }

    public uint? GetLastUserInputTickMs()
    {
        var lii = new NativeWin32.LASTINPUTINFO { cbSize = (uint)System.Runtime.InteropServices.Marshal.SizeOf<NativeWin32.LASTINPUTINFO>() };
        return NativeWin32.GetLastInputInfo(ref lii) ? lii.dwTime : null;
    }

    public bool IsWindowUnderCursorMatchingForeground(ForegroundSnapshot expectedForeground, ScreenPoint cursorPoint)
    {
        if (expectedForeground.WindowHandle == 0 || expectedForeground.ProcessId <= 0 ||
            expectedForeground.IsElevated || expectedForeground.IsOwnApplication || expectedForeground.IsSecureOrLockedDesktop)
        {
            return false;
        }

        var pt = new NativeWin32.POINT { X = cursorPoint.X, Y = cursorPoint.Y };
        var childHwnd = NativeWin32.WindowFromPoint(pt);
        if (childHwnd == 0)
            return false;

        var rootHwnd = NativeWin32.GetAncestor(childHwnd, NativeWin32.GA_ROOT);
        if (rootHwnd == 0)
            rootHwnd = childHwnd;

        // Block clicking onto Windows Taskbar / system tray even if explorer.exe is foreground
        var className = GetWindowClassName(rootHwnd);
        if (string.Equals(className, "Shell_TrayWnd", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(className, "Shell_SecondaryTrayWnd", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        _ = NativeWin32.GetWindowThreadProcessId(rootHwnd, out var cursorPid);
        if ((int)cursorPid == Environment.ProcessId || (int)cursorPid != expectedForeground.ProcessId)
        {
            return false;
        }

        if (rootHwnd == expectedForeground.WindowHandle)
            return true;

        // Windows 10/11 splits Desktop wallpaper & SysListView32 icons across sibling Progman and WorkerW
        // root windows owned by the same explorer.exe PID (never Shell_TrayWnd taskbar, already blocked above).
        var fgClass = GetWindowClassName(expectedForeground.WindowHandle);
        return IsDesktopBackdropContainer(className) && IsDesktopBackdropContainer(fgClass);
    }

    private static bool IsDesktopBackdropContainer(string className) =>
        string.Equals(className, "Progman", StringComparison.OrdinalIgnoreCase) ||
        string.Equals(className, "WorkerW", StringComparison.OrdinalIgnoreCase);

    public ScreenRect GetMonitorWorkArea(string? monitorId)
    {
        var monitors = GetAllMonitors();
        if (!string.IsNullOrWhiteSpace(monitorId))
        {
            var matched = monitors.FirstOrDefault(m =>
                string.Equals(m.DeviceId, monitorId.Trim(), StringComparison.OrdinalIgnoreCase));
            if (matched.WorkArea.Width > 0 && matched.WorkArea.Height > 0)
                return matched.WorkArea;
        }

        var primary = monitors.FirstOrDefault(m => m.IsPrimary);
        if (primary.WorkArea.Width > 0 && primary.WorkArea.Height > 0)
            return primary.WorkArea;

        var cx = Math.Max(800, NativeWin32.GetSystemMetrics(NativeWin32.SM_CXVIRTUALSCREEN));
        var cy = Math.Max(600, NativeWin32.GetSystemMetrics(NativeWin32.SM_CYVIRTUALSCREEN));
        return new ScreenRect(0, 0, cx, cy);
    }

    public static IReadOnlyList<(string DeviceId, bool IsPrimary, ScreenRect WorkArea)> GetAllMonitors()
    {
        var list = new List<(string DeviceId, bool IsPrimary, ScreenRect WorkArea)>();
        NativeWin32.EnumDisplayMonitors(0, 0, (nint hMon, nint _, ref NativeWin32.RECT _, nint _) =>
        {
            var info = new NativeWin32.MONITORINFOEXW { cbSize = System.Runtime.InteropServices.Marshal.SizeOf<NativeWin32.MONITORINFOEXW>() };
            if (NativeWin32.GetMonitorInfoW(hMon, ref info))
            {
                var isPrimary = (info.dwFlags & 1) != 0;
                var rect = new ScreenRect(info.rcWork.Left, info.rcWork.Top, info.rcWork.Right, info.rcWork.Bottom);
                list.Add((info.szDevice ?? string.Empty, isPrimary, rect));
            }
            return true;
        }, 0);
        return list;
    }

    private static bool IsSecureDesktopActive()
    {
        // DESKTOP_SWITCHDESKTOP = 0x0100; returns 0 when UAC secure desktop or lock screen owns input
        var hDesk = NativeWin32.OpenInputDesktop(0, false, 0x0100);
        if (hDesk == 0)
            return true;

        NativeWin32.CloseDesktop(hDesk);
        return false;
    }

    private static (string? ExePath, bool IsElevated) QueryProcessIdentityAndElevation(uint pid)
    {
        var hProc = NativeWin32.OpenProcess(NativeWin32.PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
        if (hProc == 0)
        {
            // Unable to open even with QUERY_LIMITED_INFORMATION -> treat conservatively as protected/elevated
            return (null, true);
        }

        try
        {
            string? exePath = null;
            var sb = new StringBuilder(520);
            uint size = (uint)sb.Capacity;
            if (NativeWin32.QueryFullProcessImageNameW(hProc, 0, sb, ref size) && size > 0)
            {
                exePath = sb.ToString(0, (int)size);
            }

            var isElevated = false;
            if (NativeWin32.OpenProcessToken(hProc, NativeWin32.TOKEN_QUERY, out var hToken) && hToken != 0)
            {
                try
                {
                    if (NativeWin32.GetTokenInformation(
                            hToken,
                            NativeWin32.TokenElevation,
                            out var elev,
                            System.Runtime.InteropServices.Marshal.SizeOf<NativeWin32.TOKEN_ELEVATION>(),
                            out _))
                    {
                        isElevated = elev.TokenIsElevated != 0;
                    }
                }
                finally
                {
                    NativeWin32.CloseHandle(hToken);
                }
            }

            return (exePath, isElevated);
        }
        finally
        {
            NativeWin32.CloseHandle(hProc);
        }
    }

    private static bool CheckIfFullscreenWindow(nint hwnd)
    {
        var cls = GetWindowClassName(hwnd);
        if (DesktopShellClasses.Contains(cls))
            return false;

        if (!NativeWin32.GetWindowRect(hwnd, out var winRect))
            return false;

        var hMon = NativeWin32.MonitorFromWindow(hwnd, NativeWin32.MONITOR_DEFAULTTONEAREST);
        if (hMon == 0)
            return false;

        var info = new NativeWin32.MONITORINFOEXW { cbSize = System.Runtime.InteropServices.Marshal.SizeOf<NativeWin32.MONITORINFOEXW>() };
        if (!NativeWin32.GetMonitorInfoW(hMon, ref info))
            return false;

        return winRect.Left <= info.rcMonitor.Left &&
               winRect.Top <= info.rcMonitor.Top &&
               winRect.Right >= info.rcMonitor.Right &&
               winRect.Bottom >= info.rcMonitor.Bottom;
    }

    private static string GetWindowClassName(nint hwnd)
    {
        var sb = new StringBuilder(128);
        var len = NativeWin32.GetClassNameW(hwnd, sb, sb.Capacity);
        return len > 0 ? sb.ToString(0, len) : string.Empty;
    }
}
