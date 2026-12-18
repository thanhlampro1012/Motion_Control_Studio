using System.Runtime.InteropServices;
using MotionControl.Core.Contracts;
using MotionControl.Core.Interfaces;

namespace MotionControl.Windows;

/// <summary>
/// Safe OS input dispatcher executing strictly typed allowlisted actions via atomic SendInput pairs and CoreAudio.
/// Tracks only its own in-flight injected states so ReleaseAllInjectedInputs never touches physical user keys.
/// </summary>
public sealed class Win32ActionDispatcher : IActionDispatcher
{
    private static readonly int InputSize = Marshal.SizeOf<NativeWin32.INPUT>();
    private readonly object _gate = new();
    private readonly HashSet<ushort> _injectedHeldKeys = [];
    private bool _injectedLeftButtonDown;
    private bool _injectedRightButtonDown;
    private uint? _lastSelfInjectedTickMs;

    public uint? LastSelfInjectedTickMs
    {
        get { lock (_gate) { return _lastSelfInjectedTickMs; } }
    }

    private uint SendInputTracked(uint count, NativeWin32.INPUT[] inputs)
    {
        var sent = NativeWin32.SendInput(count, inputs, InputSize);
        if (sent > 0)
        {
            _lastSelfInjectedTickMs = NativeWin32.GetTickCount();
        }
        return sent;
    }

    public bool TryMoveCursor(ScreenPoint target)
    {
        var vx = NativeWin32.GetSystemMetrics(NativeWin32.SM_XVIRTUALSCREEN);
        var vy = NativeWin32.GetSystemMetrics(NativeWin32.SM_YVIRTUALSCREEN);
        var vw = Math.Max(2, NativeWin32.GetSystemMetrics(NativeWin32.SM_CXVIRTUALSCREEN));
        var vh = Math.Max(2, NativeWin32.GetSystemMetrics(NativeWin32.SM_CYVIRTUALSCREEN));

        var absX = (int)Math.Round(((target.X - vx) * 65535.0) / (vw - 1));
        var absY = (int)Math.Round(((target.Y - vy) * 65535.0) / (vh - 1));
        absX = Math.Clamp(absX, 0, 65535);
        absY = Math.Clamp(absY, 0, 65535);

        var inputs = new NativeWin32.INPUT[1];
        inputs[0].type = NativeWin32.INPUT_MOUSE;
        inputs[0].U.mi = new NativeWin32.MOUSEINPUT
        {
            dx = absX,
            dy = absY,
            dwFlags = NativeWin32.MOUSEEVENTF_MOVE | NativeWin32.MOUSEEVENTF_ABSOLUTE | NativeWin32.MOUSEEVENTF_VIRTUALDESK
        };

        lock (_gate)
        {
            return SendInputTracked(1, inputs) == 1;
        }
    }

    public bool TryLeftClick(ForegroundSnapshot approvedForeground, ScreenPoint expectedCursor)
    {
        if (approvedForeground.IsElevated || approvedForeground.IsOwnApplication || approvedForeground.IsSecureOrLockedDesktop)
            return false;

        // Atomic down + up pair (no held mouse button in P0)
        var inputs = new NativeWin32.INPUT[2];
        inputs[0].type = NativeWin32.INPUT_MOUSE;
        inputs[0].U.mi = new NativeWin32.MOUSEINPUT { dwFlags = NativeWin32.MOUSEEVENTF_LEFTDOWN };
        inputs[1].type = NativeWin32.INPUT_MOUSE;
        inputs[1].U.mi = new NativeWin32.MOUSEINPUT { dwFlags = NativeWin32.MOUSEEVENTF_LEFTUP };

        lock (_gate)
        {
            _injectedLeftButtonDown = true;
            var sent = SendInputTracked(2, inputs);
            if (sent == 2)
            {
                _injectedLeftButtonDown = false;
                return true;
            }

            if (sent == 1)
            {
                // Partial send: immediately release our own injected left button
                var release = new NativeWin32.INPUT[1];
                release[0].type = NativeWin32.INPUT_MOUSE;
                release[0].U.mi = new NativeWin32.MOUSEINPUT { dwFlags = NativeWin32.MOUSEEVENTF_LEFTUP };
                _ = SendInputTracked(1, release);
            }
            _injectedLeftButtonDown = false;
            return false;
        }
    }

    public bool TryRightClick(ForegroundSnapshot approvedForeground, ScreenPoint expectedCursor)
    {
        if (approvedForeground.IsElevated || approvedForeground.IsOwnApplication || approvedForeground.IsSecureOrLockedDesktop)
            return false;

        var inputs = new NativeWin32.INPUT[2];
        inputs[0].type = NativeWin32.INPUT_MOUSE;
        inputs[0].U.mi = new NativeWin32.MOUSEINPUT { dwFlags = NativeWin32.MOUSEEVENTF_RIGHTDOWN };
        inputs[1].type = NativeWin32.INPUT_MOUSE;
        inputs[1].U.mi = new NativeWin32.MOUSEINPUT { dwFlags = NativeWin32.MOUSEEVENTF_RIGHTUP };

        lock (_gate)
        {
            _injectedRightButtonDown = true;
            var sent = SendInputTracked(2, inputs);
            if (sent == 2)
            {
                _injectedRightButtonDown = false;
                return true;
            }

            if (sent == 1)
            {
                var release = new NativeWin32.INPUT[1];
                release[0].type = NativeWin32.INPUT_MOUSE;
                release[0].U.mi = new NativeWin32.MOUSEINPUT { dwFlags = NativeWin32.MOUSEEVENTF_RIGHTUP };
                _ = SendInputTracked(1, release);
            }
            _injectedRightButtonDown = false;
            return false;
        }
    }

    public bool TryDoubleClick(ForegroundSnapshot approvedForeground, ScreenPoint expectedCursor)
    {
        if (!TryLeftClick(approvedForeground, expectedCursor))
            return false;
        return TryLeftClick(approvedForeground, expectedCursor);
    }

    public bool TryBeginTimedDrag(ForegroundSnapshot approvedForeground, ScreenPoint expectedCursor)
    {
        if (approvedForeground.IsElevated || approvedForeground.IsOwnApplication || approvedForeground.IsSecureOrLockedDesktop)
            return false;

        lock (_gate)
        {
            if (_injectedLeftButtonDown)
                return true;

            var down = new NativeWin32.INPUT[1];
            down[0].type = NativeWin32.INPUT_MOUSE;
            down[0].U.mi = new NativeWin32.MOUSEINPUT { dwFlags = NativeWin32.MOUSEEVENTF_LEFTDOWN };
            if (SendInputTracked(1, down) == 1)
            {
                _injectedLeftButtonDown = true;
                return true;
            }
            return false;
        }
    }

    public bool TryEndTimedDrag()
    {
        lock (_gate)
        {
            if (!_injectedLeftButtonDown)
                return true;

            var up = new NativeWin32.INPUT[1];
            up[0].type = NativeWin32.INPUT_MOUSE;
            up[0].U.mi = new NativeWin32.MOUSEINPUT { dwFlags = NativeWin32.MOUSEEVENTF_LEFTUP };
            var ok = SendInputTracked(1, up) == 1;
            _injectedLeftButtonDown = false;
            return ok;
        }
    }

    public bool TryScroll(int wheelDelta, ForegroundSnapshot approvedForeground)
    {
        if (approvedForeground.IsElevated || approvedForeground.IsOwnApplication || approvedForeground.IsSecureOrLockedDesktop)
            return false;

        var clamped = Math.Clamp(wheelDelta, -240, 240);
        var inputs = new NativeWin32.INPUT[1];
        inputs[0].type = NativeWin32.INPUT_MOUSE;
        inputs[0].U.mi = new NativeWin32.MOUSEINPUT
        {
            mouseData = clamped,
            dwFlags = NativeWin32.MOUSEEVENTF_WHEEL
        };

        lock (_gate)
        {
            return SendInputTracked(1, inputs) == 1;
        }
    }

    public bool TryZoom(int zoomStepsDelta, ForegroundSnapshot approvedForeground)
    {
        if (zoomStepsDelta == 0 || approvedForeground.IsElevated ||
            approvedForeground.IsOwnApplication || approvedForeground.IsSecureOrLockedDesktop)
        {
            return false;
        }

        var wheel = Math.Sign(zoomStepsDelta) * 120;
        var inputs = new NativeWin32.INPUT[3];
        inputs[0].type = NativeWin32.INPUT_KEYBOARD;
        inputs[0].U.ki = new NativeWin32.KEYBDINPUT { wVk = NativeWin32.VK_CONTROL };
        inputs[1].type = NativeWin32.INPUT_MOUSE;
        inputs[1].U.mi = new NativeWin32.MOUSEINPUT { mouseData = wheel, dwFlags = NativeWin32.MOUSEEVENTF_WHEEL };
        inputs[2].type = NativeWin32.INPUT_KEYBOARD;
        inputs[2].U.ki = new NativeWin32.KEYBDINPUT { wVk = NativeWin32.VK_CONTROL, dwFlags = NativeWin32.KEYEVENTF_KEYUP };

        lock (_gate)
        {
            _injectedHeldKeys.Add(NativeWin32.VK_CONTROL);
            var sent = SendInputTracked(3, inputs);
            if (sent == 3)
            {
                _injectedHeldKeys.Remove(NativeWin32.VK_CONTROL);
                return true;
            }

            var up = new NativeWin32.INPUT[1];
            up[0].type = NativeWin32.INPUT_KEYBOARD;
            up[0].U.ki = new NativeWin32.KEYBDINPUT { wVk = NativeWin32.VK_CONTROL, dwFlags = NativeWin32.KEYEVENTF_KEYUP };
            _ = SendInputTracked(1, up);
            _injectedHeldKeys.Remove(NativeWin32.VK_CONTROL);
            return false;
        }
    }

    public bool TryAdjustVolume(int deltaPercent)
    {
        if (CoreAudioVolumeService.TryAdjustDefaultOutputVolume(deltaPercent))
            return true;

        // Safe fallback to single media volume key step if no CoreAudio endpoint is active
        var vk = deltaPercent > 0 ? NativeWin32.VK_VOLUME_UP : NativeWin32.VK_VOLUME_DOWN;
        return SendAtomicVirtualKeyPair(vk);
    }

    public bool TryMediaOrSlideAction(ActionType action, ForegroundSnapshot approvedForeground)
    {
        if (approvedForeground.IsElevated || approvedForeground.IsOwnApplication || approvedForeground.IsSecureOrLockedDesktop)
            return false;

        ushort vk = action switch
        {
            ActionType.MediaPlayPause => NativeWin32.VK_MEDIA_PLAY_PAUSE,
            ActionType.MediaNext => NativeWin32.VK_MEDIA_NEXT_TRACK,
            ActionType.MediaPrevious => NativeWin32.VK_MEDIA_PREV_TRACK,
            ActionType.SlideNext => NativeWin32.VK_RIGHT,
            ActionType.SlidePrevious => NativeWin32.VK_LEFT,
            _ => 0
        };

        if (vk == 0)
            return false;

        return SendAtomicVirtualKeyPair(vk);
    }

    public void ReleaseAllInjectedInputs()
    {
        lock (_gate)
        {
            if (_injectedLeftButtonDown)
            {
                var up = new NativeWin32.INPUT[1];
                up[0].type = NativeWin32.INPUT_MOUSE;
                up[0].U.mi = new NativeWin32.MOUSEINPUT { dwFlags = NativeWin32.MOUSEEVENTF_LEFTUP };
                _ = NativeWin32.SendInput(1, up, InputSize);
                _injectedLeftButtonDown = false;
            }

            if (_injectedRightButtonDown)
            {
                var upRight = new NativeWin32.INPUT[1];
                upRight[0].type = NativeWin32.INPUT_MOUSE;
                upRight[0].U.mi = new NativeWin32.MOUSEINPUT { dwFlags = NativeWin32.MOUSEEVENTF_RIGHTUP };
                _ = NativeWin32.SendInput(1, upRight, InputSize);
                _injectedRightButtonDown = false;
            }

            if (_injectedHeldKeys.Count > 0)
            {
                foreach (var vk in _injectedHeldKeys.ToArray())
                {
                    var up = new NativeWin32.INPUT[1];
                    up[0].type = NativeWin32.INPUT_KEYBOARD;
                    up[0].U.ki = new NativeWin32.KEYBDINPUT
                    {
                        wVk = vk,
                        dwFlags = NativeWin32.KEYEVENTF_EXTENDEDKEY | NativeWin32.KEYEVENTF_KEYUP
                    };
                    _ = NativeWin32.SendInput(1, up, InputSize);
                }
                _injectedHeldKeys.Clear();
            }
        }
    }

    private bool SendAtomicVirtualKeyPair(ushort vk)
    {
        var inputs = new NativeWin32.INPUT[2];
        inputs[0].type = NativeWin32.INPUT_KEYBOARD;
        inputs[0].U.ki = new NativeWin32.KEYBDINPUT
        {
            wVk = vk,
            dwFlags = NativeWin32.KEYEVENTF_EXTENDEDKEY
        };
        inputs[1].type = NativeWin32.INPUT_KEYBOARD;
        inputs[1].U.ki = new NativeWin32.KEYBDINPUT
        {
            wVk = vk,
            dwFlags = NativeWin32.KEYEVENTF_EXTENDEDKEY | NativeWin32.KEYEVENTF_KEYUP
        };

        lock (_gate)
        {
            _injectedHeldKeys.Add(vk);
            var sent = SendInputTracked(2, inputs);
            if (sent == 2)
            {
                _injectedHeldKeys.Remove(vk);
                return true;
            }

            if (sent == 1)
            {
                var release = new NativeWin32.INPUT[1];
                release[0].type = NativeWin32.INPUT_KEYBOARD;
                release[0].U.ki = new NativeWin32.KEYBDINPUT
                {
                    wVk = vk,
                    dwFlags = NativeWin32.KEYEVENTF_EXTENDEDKEY | NativeWin32.KEYEVENTF_KEYUP
                };
                _ = SendInputTracked(1, release);
            }

            _injectedHeldKeys.Remove(vk);
            return false;
        }
    }
}
