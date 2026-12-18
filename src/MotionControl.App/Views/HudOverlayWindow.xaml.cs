using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using MotionControl.App.Themes;
using MotionControl.Core.Contracts;
using MotionControl.Windows;

namespace MotionControl.App.Views;

/// <summary>
/// Compact ~244x48 DIP click-through, non-activating HUD overlay with automatic cursor dodge (docs/02_UX.md).
/// Never steals focus, dodges when cursor enters its corner so window [X] buttons stay clear, and hides when OFF.
/// </summary>
public partial class HudOverlayWindow : Window
{
    private static readonly SolidColorBrush GreenDot = CreateFrozen("#4ADE80");
    private static readonly SolidColorBrush AmberDot = CreateFrozen("#FBBF24");
    private static readonly SolidColorBrush RedDot = CreateFrozen("#F87171");

    private readonly DispatcherTimer _dodgeTimer;
    private readonly Win32ForegroundContext _cursorQuery = new();
    private string _currentCorner = "top-right";
    private string? _targetMonitorId;
    private bool _reducedMotion;
    private double _anchorLeft;
    private double _anchorTop;
    private bool _isDodging;

    public HudOverlayWindow()
    {
        InitializeComponent();
        _dodgeTimer = new DispatcherTimer(TimeSpan.FromMilliseconds(180), DispatcherPriority.Background, OnDodgeTick, Dispatcher);
        _dodgeTimer.Stop();

        SourceInitialized += (_, _) =>
        {
            var hwnd = new WindowInteropHelper(this).Handle;
            Win32SystemBridge.MakeWindowNonActivatingOverlay(hwnd, clickThrough: true);
        };
        Closed += (_, _) => _dodgeTimer.Stop();
    }

    public void UpdateFromSnapshot(MasterStatusSnapshot snap, AppSettings settings)
    {
        // Hide HUD strictly when verified OFF
        if (snap.State == MasterState.Off)
        {
            _dodgeTimer.Stop();
            if (IsVisible)
                Hide();
            return;
        }

        _currentCorner = settings.Privacy.HudCorner;
        _targetMonitorId = settings.Calibration.MonitorId;
        _reducedMotion = ThemeManager.IsReducedMotionEnabled(settings);
        ApplyHudScale(settings.Privacy.HudScale);
        PositionInCorner(_currentCorner, _targetMonitorId);

        var en = UiLocalizer.IsEnglish(settings);
        switch (snap.State)
        {
            case MasterState.Starting:
                CameraDot.Fill = AmberDot;
                PrimaryLine.Text = UiLocalizer.Pick(en, "Đang khởi động Camera...", "Starting Camera...");
                SecondaryLine.Text = UiLocalizer.Pick(en, $"Nhấn {settings.Hotkey.ToDisplayString()} để hủy", $"Press {settings.Hotkey.ToDisplayString()} to cancel");
                break;

            case MasterState.Stopping:
                CameraDot.Fill = AmberDot;
                PrimaryLine.Text = UiLocalizer.Pick(en, "Đang dừng & nhả Camera...", "Stopping & releasing Camera...");
                SecondaryLine.Text = UiLocalizer.Pick(en, "Đã khóa toàn bộ thao tác OS", "All OS dispatch locked");
                break;

            case MasterState.Error:
                CameraDot.Fill = RedDot;
                PrimaryLine.Text = UiLocalizer.Pick(en, $"Lỗi ({snap.LastError}) — Camera OFF", $"Error ({snap.LastError}) — Camera OFF");
                SecondaryLine.Text = snap.StatusTextVi;
                break;

            case MasterState.Calibrating:
                CameraDot.Fill = GreenDot;
                PrimaryLine.Text = UiLocalizer.Pick(en, "Camera ON · Tập thử (Dry-run)", "Camera ON · Practice (Dry-run)");
                SecondaryLine.Text = snap.BlockedReasonVi ?? $"State: {snap.CoachState}";
                break;

            case MasterState.On:
            {
                if (snap.IsTimedDragActive)
                {
                    CameraDot.Fill = AmberDot;
                    PrimaryLine.Text = UiLocalizer.Pick(en, $"ĐANG KÉO-THẢ · {snap.ActiveProfileName}", $"TIMED DRAG · {snap.ActiveProfileName}");
                    SecondaryLine.Text = UiLocalizer.Pick(en, "Cầu chì 8s · Mở ngón hoặc nắm tay để nhả", "8s fuse · Release pinch or close fist");
                }
                else if (snap.Substatus == TrackingSubstatus.Blocked)
                {
                    CameraDot.Fill = AmberDot;
                    PrimaryLine.Text = UiLocalizer.Pick(en, "Camera ON · Tạm ngừng thao tác", "Camera ON · Paused on target");
                    SecondaryLine.Text = snap.BlockedReasonVi ?? UiLocalizer.Pick(en, "Ứng dụng không hỗ trợ", "Unapproved application");
                }
                else
                {
                    CameraDot.Fill = GreenDot;
                    var coachTag = snap.CoachState == CoachFeedbackState.Armed
                        ? UiLocalizer.Pick(en, "Sẵn sàng", "Armed")
                        : UiLocalizer.Pick(en, "Đợi xòe tay", "Hold Open Palm");
                    PrimaryLine.Text = $"Camera ON · {snap.ActiveProfileName}";
                    SecondaryLine.Text = settings.Privacy.ShowActionFeedback && !string.IsNullOrEmpty(snap.LastActionTextVi)
                        ? UiLocalizer.Pick(en, $"{coachTag} · Vừa thực hiện: {snap.LastActionTextVi}", $"{coachTag} · Last: {snap.LastActionTextVi}")
                        : (snap.BlockedReasonVi ?? UiLocalizer.Pick(en, $"{coachTag} ({settings.Hotkey.ToDisplayString()} để tắt)", $"{coachTag} ({settings.Hotkey.ToDisplayString()} to stop)"));
                }
                break;
            }
        }

        var barTrackWidth = Math.Max(120, Width - 24);
        HudHoldFill.Width = Math.Clamp(snap.HoldProgress, 0.0, 1.0) * barTrackWidth;
        HudHoldFill.Background = snap.IsTimedDragActive ? AmberDot : GreenDot;

        if (!IsVisible)
        {
            Show();
            // Re-apply DPI-aware monitor bounds once PresentationSource is bound
            PositionInCorner(_currentCorner, _targetMonitorId);
        }
        if (!_dodgeTimer.IsEnabled)
        {
            _dodgeTimer.Start();
        }
    }

    private void ApplyHudScale(string? hudScale)
    {
        switch (hudScale?.ToLowerInvariant())
        {
            case "compact":
                Width = 228;
                Height = 46;
                PrimaryLine.FontSize = 11.5;
                SecondaryLine.FontSize = 10.5;
                CameraDot.Width = 9;
                CameraDot.Height = 9;
                break;

            case "large":
                Width = 316;
                Height = 64;
                PrimaryLine.FontSize = 14;
                SecondaryLine.FontSize = 12.5;
                CameraDot.Width = 12;
                CameraDot.Height = 12;
                break;

            default:
                Width = 256;
                Height = 52;
                PrimaryLine.FontSize = 12;
                SecondaryLine.FontSize = 11;
                CameraDot.Width = 10;
                CameraDot.Height = 10;
                break;
        }
    }

    public void RefreshPosition() => PositionInCorner(_currentCorner, _targetMonitorId);

    private void PositionInCorner(string corner, string? monitorId)
    {
        var workArea = ResolveTargetMonitorDipWorkArea(monitorId);
        const double margin = 16.0;

        _anchorLeft = corner switch
        {
            "top-left" or "bottom-left" => workArea.Left + margin,
            _ => Math.Max(workArea.Left, workArea.Right - Width - margin)
        };

        _anchorTop = corner switch
        {
            "bottom-left" or "bottom-right" => Math.Max(workArea.Top, workArea.Bottom - Height - margin),
            _ => workArea.Top + margin
        };

        ApplyDodgePosition();
    }

    private Rect ResolveTargetMonitorDipWorkArea(string? monitorId)
    {
        try
        {
            var pxRect = _cursorQuery.GetMonitorWorkArea(monitorId);
            if (pxRect.Width > 0 && pxRect.Height > 0)
            {
                var source = PresentationSource.FromVisual(this);
                if (source?.CompositionTarget is not null)
                {
                    var tl = source.CompositionTarget.TransformFromDevice.Transform(new Point(pxRect.Left, pxRect.Top));
                    var br = source.CompositionTarget.TransformFromDevice.Transform(new Point(pxRect.Right, pxRect.Bottom));
                    return new Rect(tl, br);
                }
            }
        }
        catch
        {
            // Fall back safely to primary DIP work area
        }

        return SystemParameters.WorkArea;
    }

    private void OnDodgeTick(object? sender, EventArgs e)
    {
        if (!IsVisible)
            return;

        var rawPt = _cursorQuery.GetPhysicalCursorPosition();
        double cx = rawPt.X;
        double cy = rawPt.Y;

        var source = PresentationSource.FromVisual(this);
        if (source?.CompositionTarget is not null)
        {
            var dip = source.CompositionTarget.TransformFromDevice.Transform(new Point(rawPt.X, rawPt.Y));
            cx = dip.X;
            cy = dip.Y;
        }

        const double pad = 36.0;
        var nearAnchor = cx >= (_anchorLeft - pad) && cx <= (_anchorLeft + Width + pad) &&
                         cy >= (_anchorTop - pad) && cy <= (_anchorTop + Height + pad);

        if (nearAnchor != _isDodging)
        {
            _isDodging = nearAnchor;
            ApplyDodgePosition();
        }
    }

    private void ApplyDodgePosition()
    {
        Left = _anchorLeft;
        if (_isDodging)
        {
            var offset = _reducedMotion ? 52.0 : 60.0;
            var isBottom = _currentCorner is "bottom-left" or "bottom-right";
            Top = isBottom ? Math.Max(8, _anchorTop - offset) : (_anchorTop + offset);
            Opacity = _reducedMotion ? 0.70 : 0.45;
        }
        else
        {
            Top = _anchorTop;
            Opacity = 1.0;
        }
    }

    private static SolidColorBrush CreateFrozen(string hex)
    {
        var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
        b.Freeze();
        return b;
    }
}
