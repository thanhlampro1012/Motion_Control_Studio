using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using MotionControl.Core.Contracts;
using MotionControl.Core.Services;
using MotionControl.Windows;

namespace MotionControl.App.Views;

/// <summary>
/// A small lamp in a screen corner with the user's hand in it. Visible exactly while the camera is in use, never takes a click
/// or the focus, and steps aside when the pointer comes near.
/// </summary>
public sealed class HudOverlayWindow : Window
{
    private readonly DispatcherTimer _dodge;
    private readonly Win32ForegroundContext _cursor = new();
    private readonly HudHand _hand = new();
    private readonly TextBlock _title = new() { FontWeight = FontWeights.Bold, Foreground = Look.LampBrush, TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly TextBlock _line = new() { Foreground = Look.Frozen(Look.C("#E4D3D3")), TextWrapping = TextWrapping.Wrap, TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly StackPanel _words = new() { VerticalAlignment = VerticalAlignment.Center };
    private readonly Border _body;
    private string _corner = "top-right";
    private string? _screen;
    private bool _still, _aside;
    private double _left, _top;

    public HudOverlayWindow()
    {
        Title = "Motion Control";
        (WindowStyle, ResizeMode, AllowsTransparency, Background) = (WindowStyle.None, ResizeMode.NoResize, true, Brushes.Transparent);
        (Topmost, ShowInTaskbar, ShowActivated, Focusable, IsHitTestVisible) = (true, false, false, false, false);
        SetResourceReference(FontFamilyProperty, "TextFont");
        _words.Children.Add(_title);
        _words.Children.Add(_line);
        var inside = new DockPanel();
        DockPanel.SetDock(_hand, Dock.Left);
        inside.Children.Add(_hand);
        inside.Children.Add(_words);
        _body = new Border { Background = Look.Frozen(Color.FromArgb(0xF0, Look.WallDark.R, Look.WallDark.G, Look.WallDark.B)), Child = inside };
        Content = _body;

        _dodge = new DispatcherTimer(TimeSpan.FromMilliseconds(180), DispatcherPriority.Background, (_, _) => StepAside(), Dispatcher);
        _dodge.Stop();
        SourceInitialized += (_, _) => Win32SystemBridge.MakeWindowNonActivatingOverlay(new WindowInteropHelper(this).Handle, clickThrough: true);
        Closed += (_, _) => _dodge.Stop();
    }

    public void ShowHand(HandSighting hand)
    {
        if (IsVisible)
            _hand.Show(hand);
    }

    public void UpdateFromSnapshot(MasterStatusSnapshot now, AppSettings settings)
    {
        if (now.State == MasterState.Off)
        {
            _dodge.Stop();
            Hide();
            _hand.Show(null);
            return;
        }

        Dress(now, settings);
        if (IsVisible)
        {
            Place();
            return;
        }
        Place();
        Show();
        Place(); // again, now that the screen's scaling is known
        _dodge.Start();
    }

    /// <summary>Fills in size and words. Separate from showing, so pictures can be made of it.</summary>
    internal void Dress(MasterStatusSnapshot now, AppSettings settings)
    {
        (_corner, _screen, _still) = (settings.Privacy.HudCorner, settings.Calibration.MonitorId, Look.IsStill(settings));
        var (height, width, size) = settings.Privacy.HudScale switch { "compact" => (46.0, 210.0, 13.5), "large" => (76.0, 330.0, 19.0), _ => (60.0, 268.0, 16.0) };
        (Height, Width) = (height, width);
        _body.CornerRadius = new CornerRadius(height / 2, 8, 8, height / 2);
        _hand.Width = _hand.Height = height - 8;
        _hand.Margin = new Thickness(4);
        _words.Margin = new Thickness(6, 0, 12, 0);
        (_title.FontSize, _line.FontSize) = (size, size - 2);
        (_line.LineHeight, _line.LineStackingStrategy) = (size - 1, LineStackingStrategy.BlockLineHeight);
        _line.MaxHeight = (size - 1) * 2;

        var key = settings.Hotkey.ToDisplayString();
        var (title, line) = now.State switch
        {
            MasterState.Starting => (Say.It("Đang mở camera", "Opening the camera"), Say.It($"{key} để thôi", $"{key} to cancel")),
            MasterState.Stopping => (Say.It("Đang tắt camera", "Turning it off"), ""),
            MasterState.Error => (Say.It("Camera đã tắt", "The camera is off"), now.StatusTextVi),
            MasterState.Calibrating => (Say.It("Đang tập", "Practice"), Say.It("Camera đang bật", "The camera is on")),
            _ => Live(now, settings, key)
        };
        _title.Text = title;
        _line.Text = line;
        _line.Visibility = line.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        _hand.State(lit: now.State is MasterState.On or MasterState.Calibrating, hold: now.IsTimedDragActive || now.HoldProgress < 0.999 ? now.HoldProgress : 0,
            animal: now.ActiveCandidate switch { GestureId.VictoryHold => HandPose.Victory, GestureId.Pinch => HandPose.Pinch, _ => null });
    }

    private (string, string) Live(MasterStatusSnapshot now, AppSettings settings, string key)
    {
        if (now.IsTimedDragActive)
            return (Say.It("Đang kéo", "Dragging"), Say.It("Mở ngón tay để thả", "Open your fingers to drop"));
        if (now.Substatus == TrackingSubstatus.NoHand)
            return (Say.It("Camera đang bật", "The camera is on"), Say.It($"{key} để tắt", $"{key} to turn it off"));
        if (now.Substatus == TrackingSubstatus.Blocked || now.ActiveProfileId == "safe")
            return (Say.It("Tay chưa dùng được ở đây", "Not in use here"), now.BlockedReasonVi ?? "");
        var name = BuiltInProfileCatalog.DisplayName(new AppProfile { Id = now.ActiveProfileId, Name = now.ActiveProfileName });
        if (settings.Privacy.ShowActionFeedback && now.LastActionAgeMs < 1600 && now.LastActionTextVi is { } did)
            return (did, name);
        return (name, now.BlockedReasonVi ?? "");
    }

    public void RefreshPosition()
    {
        if (IsVisible)
            Place();
    }

    private void Place()
    {
        var area = Area();
        const double gap = 14;
        _left = _corner is "top-left" or "bottom-left" ? area.Left + gap : Math.Max(area.Left, area.Right - Width - gap);
        _top = _corner is "bottom-left" or "bottom-right" ? Math.Max(area.Top, area.Bottom - Height - gap) : area.Top + gap;
        Settle();
    }

    private Rect Area()
    {
        try
        {
            var px = _cursor.GetMonitorWorkArea(_screen);
            if (px is { Width: > 0, Height: > 0 } && PresentationSource.FromVisual(this)?.CompositionTarget is { } target)
                return new Rect(target.TransformFromDevice.Transform(new Point(px.Left, px.Top)), target.TransformFromDevice.Transform(new Point(px.Right, px.Bottom)));
        }
        catch
        {
            // the main screen is a fine fallback
        }
        return SystemParameters.WorkArea;
    }

    private void StepAside()
    {
        if (!IsVisible)
            return;
        var raw = _cursor.GetPhysicalCursorPosition();
        var at = new Point(raw.X, raw.Y);
        if (PresentationSource.FromVisual(this)?.CompositionTarget is { } target)
            at = target.TransformFromDevice.Transform(at);
        var near = new Rect(_left - 36, _top - 36, Width + 72, Height + 72).Contains(at);
        if (near == _aside)
            return;
        _aside = near;
        Settle();
    }

    private void Settle()
    {
        Left = _left;
        var away = Height + 10;
        Top = !_aside ? _top : _corner.StartsWith("bottom", StringComparison.Ordinal) ? Math.Max(8, _top - away) : _top + away;
        Opacity = !_aside ? 1 : _still ? 0.7 : 0.45;
    }
}

/// <summary>The lamp of the corner display. The hand is always centred here, so it never leaves the light.</summary>
internal sealed class HudHand : FrameworkElement
{
    private Point[]? _points;
    private bool _lit;
    private double _hold;
    private HandPose? _animal;

    public void Show(HandSighting? hand)
    {
        _points = hand is { Points.Count: 21 } ? HandShadow.ToPicture(hand.Points, hand.Mirror, new Rect(0, 0, HandPoses.CameraAspect, 1)) : null;
        InvalidateVisual();
    }

    public void State(bool lit, double hold, HandPose? animal)
    {
        (_lit, _hold, _animal) = (lit, hold, animal);
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        var r = Math.Min(ActualWidth, ActualHeight) / 2;
        var middle = new Point(ActualWidth / 2, ActualHeight / 2);
        dc.DrawEllipse(_lit ? Look.LampBrush : Look.Frozen(Look.WallDusk), null, middle, r, r);
        if (_lit && _points is not null)
        {
            var palm = HandShadow.PalmLength(_points);
            if (palm > 0.01)
            {
                double x = (_points.Min(p => p.X) + _points.Max(p => p.X)) / 2, y = (_points.Min(p => p.Y) + _points.Max(p => p.Y)) / 2;
                var scale = r * 0.86 / palm / 1.05;
                Point[] shown = [.. _points.Select(p => middle + new Vector(p.X - x, p.Y - y) * scale)];
                dc.PushClip(new EllipseGeometry(middle, r, r));
                HandShadow.Draw(dc, shown, Look.InkBrush, arm: true, fat: 1.08);
                if (_animal is { } pose && HandShadow.Eye(pose, shown) is { } eye)
                    dc.DrawEllipse(Look.LampBrush, null, eye.Middle, eye.Size * 1.3, eye.Size * 1.3);
                dc.Pop();
            }
        }
        if (_hold is > 0.02)
        {
            var end = Math.Min(0.9999, _hold) * Math.PI * 2;
            var edge = r - 1.5;
            var arc = new StreamGeometry();
            using (var g = arc.Open())
            {
                g.BeginFigure(middle + new Vector(0, -edge), false, false);
                g.ArcTo(middle + new Vector(Math.Sin(end) * edge, -Math.Cos(end) * edge), new Size(edge, edge), 0, _hold > 0.5, SweepDirection.Clockwise, true, false);
            }
            dc.DrawGeometry(null, new Pen(Look.Frozen(Look.Wall), 3.5), arc);
        }
    }
}
