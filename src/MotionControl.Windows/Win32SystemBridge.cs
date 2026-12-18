using System.Runtime.InteropServices;
using MotionControl.Core.Contracts;
using MotionControl.Core.Interfaces;

namespace MotionControl.Windows;

public enum TrayVisualState
{
    Off = 0,
    ActiveCameraOn = 1,
    Error = 2
}

/// <summary>
/// Manages the single global RegisterHotKey (MOD_NOREPEAT), session lock / sleep notifications,
/// and native Windows System Tray icon on a provided Win32 HWND.
/// </summary>
public sealed class Win32SystemBridge : IGlobalHotkeyService
{
    private const int PrimaryHotkeyId = 9001;
    private const int AltSlotHotkeyId = 9002;
    private const uint TrayIconUid = 1;

    private readonly nint _hwnd;
    private int _activeHotkeySlotId;
    private HotkeyConfig? _currentHotkey;
    private bool _trayAdded;
    private bool _sessionHooked;
    private nint _currentIconHandle;
    private bool _disposed;

    public Win32SystemBridge(nint hwnd)
    {
        _hwnd = hwnd;
        if (_hwnd != 0)
        {
            _sessionHooked = NativeWin32.WTSRegisterSessionNotification(_hwnd, NativeWin32.NOTIFY_FOR_THIS_SESSION);
        }
    }

    public HotkeyConfig? CurrentHotkey => _currentHotkey;

    public event Action? HotkeyPressed;
    public event Action<string>? SystemLockOrSuspendDetected;
    public event Action? SystemResumeDetected;
    public event Action<bool>? TrayIconClicked; // bool isRightClick

    public bool TryRegister(HotkeyConfig hotkey, out string? errorMessageVi)
    {
        if (_hwnd == 0)
        {
            errorMessageVi = "Chưa khởi tạo cửa sổ nhận thông điệp hệ thống.";
            return false;
        }

        if (!TryTranslateHotkey(hotkey, out var modifiers, out var vk))
        {
            errorMessageVi = "Tổ hợp phím tắt tổng không hợp lệ.";
            return false;
        }

        // Register on alternate slot first so if new key conflicts, existing valid registration stays intact!
        var candidateSlot = _activeHotkeySlotId == PrimaryHotkeyId ? AltSlotHotkeyId : PrimaryHotkeyId;
        if (!NativeWin32.RegisterHotKey(_hwnd, candidateSlot, modifiers | NativeWin32.MOD_NOREPEAT, vk))
        {
            errorMessageVi = $"Phím tắt '{hotkey.ToDisplayString()}' đang bị ứng dụng khác chiếm dụng. Vẫn giữ phím cũ hoặc dùng khay hệ thống.";
            return false;
        }

        if (_activeHotkeySlotId != 0)
        {
            _ = NativeWin32.UnregisterHotKey(_hwnd, _activeHotkeySlotId);
        }

        _activeHotkeySlotId = candidateSlot;
        _currentHotkey = new HotkeyConfig
        {
            Modifiers = [.. hotkey.Modifiers],
            Key = hotkey.Key.Trim().ToUpperInvariant()
        };
        errorMessageVi = null;
        return true;
    }

    public void Unregister()
    {
        if (_hwnd != 0 && _activeHotkeySlotId != 0)
        {
            _ = NativeWin32.UnregisterHotKey(_hwnd, _activeHotkeySlotId);
            _activeHotkeySlotId = 0;
            _currentHotkey = null;
        }
    }

    public void UpdateTrayIcon(TrayVisualState state, string tooltipVi)
    {
        if (_hwnd == 0 || _disposed)
            return;

        var newIcon = CreateSolidCircleTrayIcon(state);
        var oldIcon = _currentIconHandle;
        _currentIconHandle = newIcon;

        var tip = string.IsNullOrWhiteSpace(tooltipVi) ? "Motion Control Studio" : tooltipVi;
        if (tip.Length > 120)
            tip = tip[..120];

        var data = new NativeWin32.NOTIFYICONDATAW
        {
            cbSize = (uint)Marshal.SizeOf<NativeWin32.NOTIFYICONDATAW>(),
            hWnd = _hwnd,
            uID = TrayIconUid,
            uFlags = NativeWin32.NIF_MESSAGE | NativeWin32.NIF_ICON | NativeWin32.NIF_TIP,
            uCallbackMessage = NativeWin32.WM_TRAYICON,
            hIcon = newIcon,
            szTip = tip,
            szInfo = string.Empty,
            szInfoTitle = string.Empty
        };

        if (!_trayAdded)
        {
            _trayAdded = NativeWin32.Shell_NotifyIconW(NativeWin32.NIM_ADD, ref data);
        }
        else
        {
            _ = NativeWin32.Shell_NotifyIconW(NativeWin32.NIM_MODIFY, ref data);
        }

        if (oldIcon != 0)
        {
            _ = NativeWin32.DestroyIcon(oldIcon);
        }
    }

    public nint ProcessWndProc(nint hwnd, int msg, nint wParam, nint lParam, ref bool handled)
    {
        switch (msg)
        {
            case NativeWin32.WM_HOTKEY:
            {
                var id = (int)wParam;
                if (id == _activeHotkeySlotId && _activeHotkeySlotId != 0)
                {
                    handled = true;
                    HotkeyPressed?.Invoke();
                }
                break;
            }

            case NativeWin32.WM_WTSSESSION_CHANGE:
            {
                var eventCode = (int)wParam;
                if (eventCode == NativeWin32.WTS_SESSION_LOCK)
                {
                    SystemLockOrSuspendDetected?.Invoke("Khóa màn hình Windows");
                }
                break;
            }

            case NativeWin32.WM_POWERBROADCAST:
            {
                var powerEvent = (int)wParam;
                if (powerEvent == NativeWin32.PBT_APMSUSPEND)
                {
                    SystemLockOrSuspendDetected?.Invoke("Máy chuyển sang chế độ Ngủ (Sleep)");
                }
                else if (powerEvent == NativeWin32.PBT_APMRESUMEAUTOMATIC)
                {
                    SystemResumeDetected?.Invoke();
                }
                break;
            }

            case NativeWin32.WM_TRAYICON:
            {
                var mouseMsg = (int)(lParam & 0xFFFF);
                if (mouseMsg == NativeWin32.WM_LBUTTONUP)
                {
                    handled = true;
                    TrayIconClicked?.Invoke(false);
                }
                else if (mouseMsg is NativeWin32.WM_RBUTTONUP or NativeWin32.WM_CONTEXTMENU)
                {
                    handled = true;
                    TrayIconClicked?.Invoke(true);
                }
                break;
            }
        }

        return 0;
    }

    public static void MakeWindowNonActivatingOverlay(nint hwnd, bool clickThrough = false)
    {
        if (hwnd == 0)
            return;
        var ex = NativeWin32.GetWindowLong(hwnd, NativeWin32.GWL_EXSTYLE);
        var flags = NativeWin32.WS_EX_NOACTIVATE | NativeWin32.WS_EX_TOOLWINDOW;
        if (clickThrough)
            flags |= NativeWin32.WS_EX_TRANSPARENT;
        _ = NativeWin32.SetWindowLong(hwnd, NativeWin32.GWL_EXSTYLE, ex | flags);
    }

    private static bool TryTranslateHotkey(HotkeyConfig hotkey, out uint modifiers, out uint vk)
    {
        modifiers = 0;
        vk = 0;
        if (hotkey?.Modifiers is null || hotkey.Modifiers.Count == 0 || string.IsNullOrWhiteSpace(hotkey.Key))
            return false;

        foreach (var mod in hotkey.Modifiers)
        {
            switch (mod)
            {
                case "Ctrl": modifiers |= NativeWin32.MOD_CONTROL; break;
                case "Alt": modifiers |= NativeWin32.MOD_ALT; break;
                case "Shift": modifiers |= NativeWin32.MOD_SHIFT; break;
                case "Win": modifiers |= NativeWin32.MOD_WIN; break;
                default: return false;
            }
        }

        var key = hotkey.Key.Trim().ToUpperInvariant();
        if (key.Length == 1 && char.IsLetterOrDigit(key[0]))
        {
            vk = key[0];
            return true;
        }

        if (key.StartsWith('F') && int.TryParse(key[1..], out var fn) && fn is >= 1 and <= 12)
        {
            vk = (uint)(0x70 + (fn - 1)); // VK_F1..VK_F12
            return true;
        }

        return false;
    }

    private static nint CreateSolidCircleTrayIcon(TrayVisualState state)
    {
        const int size = 16;
        // BGRA 32-bit icon pixels: Off = slate #64748B, On = teal #247A79 with bright indicator dot, Error = red #DC2626
        uint primaryBg = state switch
        {
            TrayVisualState.ActiveCameraOn => 0xFF247A79,
            TrayVisualState.Error => 0xFFDC2626,
            _ => 0xFF5A6878
        };

        var pixels = new uint[size * size];
        for (var y = 0; y < size; y++)
        {
            for (var x = 0; x < size; x++)
            {
                var dx = x - 7.5;
                var dy = y - 7.5;
                var distSq = dx * dx + dy * dy;
                if (distSq <= 46.0)
                {
                    pixels[y * size + x] = primaryBg;
                    if (state == TrayVisualState.ActiveCameraOn)
                    {
                        var dotDx = x - 11.5;
                        var dotDy = y - 3.5;
                        if (dotDx * dotDx + dotDy * dotDy <= 5.5)
                        {
                            pixels[y * size + x] = 0xFF4ADE80; // Bright green live camera indicator dot
                        }
                    }
                }
            }
        }

        var pinned = GCHandle.Alloc(pixels, GCHandleType.Pinned);
        nint hColor = 0;
        nint hMask = 0;
        try
        {
            hColor = NativeWin32.CreateBitmap(size, size, 1, 32, pinned.AddrOfPinnedObject());
            hMask = NativeWin32.CreateBitmap(size, size, 1, 1, 0);
            var info = new NativeWin32.ICONINFO
            {
                fIcon = true,
                hbmColor = hColor,
                hbmMask = hMask
            };
            return NativeWin32.CreateIconIndirect(ref info);
        }
        finally
        {
            if (hColor != 0) NativeWin32.DeleteObject(hColor);
            if (hMask != 0) NativeWin32.DeleteObject(hMask);
            pinned.Free();
        }
    }

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;

        Unregister();

        if (_sessionHooked && _hwnd != 0)
        {
            _ = NativeWin32.WTSUnRegisterSessionNotification(_hwnd);
            _sessionHooked = false;
        }

        if (_trayAdded && _hwnd != 0)
        {
            var data = new NativeWin32.NOTIFYICONDATAW
            {
                cbSize = (uint)Marshal.SizeOf<NativeWin32.NOTIFYICONDATAW>(),
                hWnd = _hwnd,
                uID = TrayIconUid
            };
            _ = NativeWin32.Shell_NotifyIconW(NativeWin32.NIM_DELETE, ref data);
            _trayAdded = false;
        }

        if (_currentIconHandle != 0)
        {
            _ = NativeWin32.DestroyIcon(_currentIconHandle);
            _currentIconHandle = 0;
        }
    }
}
