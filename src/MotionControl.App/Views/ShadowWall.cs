using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using MotionControl.Core.Contracts;
using MotionControl.Core.Services;

namespace MotionControl.App.Views;

/// <summary>
/// The wall. Camera off: a dark room where somebody blinks. Camera on: the lamp is lit and the user's hand throws a shadow.
/// Nothing is drawn repeatedly while the room is dark and still.
/// </summary>
public sealed class ShadowWall : FrameworkElement
{
    public static readonly DependencyProperty InkProperty = DependencyProperty.Register(
        nameof(Ink), typeof(Brush), typeof(ShadowWall), new PropertyMetadata(Look.LampBrush));

    /// <summary>Text colour that stays readable on the wall as it is right now.</summary>
    public Brush Ink { get => (Brush)GetValue(InkProperty); private set => SetValue(InkProperty, value); }

    private readonly DispatcherTimer _blink;
    private readonly Random _random = new();
    private bool _drawing;
    private TimeSpan _last;
    private double _lit, _litTarget, _litSpeed;
    private double _blinkAt = -1, _pulse;
    private Point[]? _hand, _handTarget, _second, _secondTarget;
    private double _handShown;
    private Vector _look;
    private double _time;
    private double _lampX = 0.70;
    private double _zoom = 1.15;
    private HandPose? _ghost;
    private Point _ghostAt = new(0.5, 0.56);
    private bool _leftHand;
    private HandPose? _animal;
    private double _hold;
    private RoiBounds? _area;
    private FireflyGame? _game;
    private readonly List<(Point At, double Age)> _sparks = [];

    public ShadowWall()
    {
        ClipToBounds = true;
        _blink = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3.2) };
        _blink.Tick += (_, _) =>
        {
            _blink.Interval = TimeSpan.FromSeconds(2.4 + _random.NextDouble() * 3.6);
            if (_lit < 0.01 && !Still)
            {
                _blinkAt = 0;
                Wake();
            }
        };
        IsVisibleChanged += (_, _) =>
        {
            if (IsVisible) _blink.Start(); else _blink.Stop();
            if (!IsVisible) Rest();
        };
        Unloaded += (_, _) => { _blink.Stop(); Rest(); };
    }

    public bool Still { get; set; }

    private void Set<T>(ref T field, T value)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
            return;
        field = value;
        Wake();
    }

    /// <summary>Horizontal place of the lamp light, 0 to 1.</summary>
    public double LampX { get => _lampX; set => Set(ref _lampX, value); }

    /// <summary>1 maps the whole camera picture into the light; larger values zoom in on the hand.</summary>
    public double Zoom { get => _zoom; set => Set(ref _zoom, value); }

    /// <summary>A faint hand to copy.</summary>
    public HandPose? Ghost { get => _ghost; set => Set(ref _ghost, value); }
    public Point GhostAt { get => _ghostAt; set => Set(ref _ghostAt, value); }
    public bool LeftHand { get => _leftHand; set => Set(ref _leftHand, value); }

    /// <summary>Lets light through as an eye when the current hand looks like an animal.</summary>
    public HandPose? Animal { get => _animal; set => Set(ref _animal, value); }

    public double Hold { get => _hold; set => Set(ref _hold, value); }
    public RoiBounds? Area { get => _area; set => Set(ref _area, value); }
    public FireflyGame? Game { get => _game; set => Set(ref _game, value); }

    public bool IsLit
    {
        get => _litTarget > 0.5;
        set
        {
            if (value == _litTarget > 0.5)
                return;
            _litTarget = value ? 1 : 0;
            if (!value)
            {
                _handTarget = _secondTarget = null;
                Hold = 0;
            }
            if (Still || !IsVisible)
            {
                _lit = _litTarget;
                UpdateInk();
            }
            Wake();
        }
    }

    public void ShowHand(IReadOnlyList<LandmarkPoint3D> points, bool mirror, IReadOnlyList<LandmarkPoint3D>? second = null)
    {
        var first = points.Count == 21 ? HandShadow.ToPicture(points, mirror, new Rect(0, 0, 1, 1)) : null;
        var other = second is { Count: 21 } ? HandShadow.ToPicture(second, mirror, new Rect(0, 0, 1, 1)) : null;
        if (Same(first, _handTarget) && Same(other, _secondTarget))
            return;
        (_handTarget, _secondTarget) = (first, other);
        if (Still)
        {
            _hand = _handTarget;
            _second = _secondTarget;
            _handShown = _hand is null ? 0 : 1;
        }
        Wake();
    }

    /// <summary>The light swells for a moment: a lesson worked, a firefly was caught.</summary>
    public void Cheer(Point? pictureSpot = null)
    {
        _pulse = 1;
        if (pictureSpot is { } p && !Still)
            _sparks.Add((p, 0));
        Wake();
    }

    /// <summary>In the dark the eyes follow the mouse.</summary>
    public void LookAt(Point spot)
    {
        if (_lit > 0.01 || Still)
            return;
        var v = spot - Lamp().Middle;
        var far = v.Length;
        var next = far < 1 ? new Vector() : v / far * Math.Min(1, far / 180);
        if ((next - _look).Length < 0.04)
            return;
        _look = next;
        InvalidateVisual();
    }

    public Point ToPicture(Point onWall)
    {
        var r = Picture();
        return new Point((onWall.X - r.X) / r.Width, (onWall.Y - r.Y) / r.Height);
    }

    public void Refresh()
    {
        UpdateInk();
        InvalidateVisual();
    }

    private (Point Middle, double Radius) Lamp()
    {
        var h = ActualHeight;
        var radius = Math.Min(h * 0.60, ActualWidth * 0.32) * (1 + 0.035 * _pulse);
        return (new Point(ActualWidth * LampX, h * 0.515), radius);
    }

    private Rect Picture()
    {
        var (middle, radius) = Lamp();
        var tall = radius * 1.72 * Zoom;
        var wide = tall * HandPoses.CameraAspect;
        return new Rect(middle.X - wide / 2, middle.Y - tall / 2, wide, tall);
    }

    private void Wake()
    {
        if (_drawing || !IsVisible)
        {
            InvalidateVisual();
            return;
        }
        _drawing = true;
        _last = TimeSpan.Zero;
        CompositionTarget.Rendering += Frame;
    }

    private void Rest()
    {
        if (!_drawing)
            return;
        _drawing = false;
        CompositionTarget.Rendering -= Frame;
    }

    private void Frame(object? sender, EventArgs e)
    {
        var now = ((RenderingEventArgs)e).RenderingTime;
        // On a 144 Hz screen this would run 144 times a second; 60 is plenty for a shadow.
        if (now == _last || now - _last < TimeSpan.FromMilliseconds(14) && _last != TimeSpan.Zero)
            return;
        var dt = _last == TimeSpan.Zero ? 0.016 : Math.Clamp((now - _last).TotalSeconds, 0.001, 0.05);
        _last = now;
        Advance(dt);
        InvalidateVisual();

        if (_lit != _litTarget || _blinkAt >= 0 || _pulse > 0.01 || _sparks.Count > 0 || Game is not null ||
            _handShown is > 0 and < 1 || (_handTarget is null) != (_hand is null) || _handTarget is not null && !Same(_hand, _handTarget) ||
            _secondTarget is not null && !Same(_second, _secondTarget))
            return;
        Rest(); // nothing moves any more, so stop drawing until something does
    }

    private static bool Same(Point[]? a, Point[]? b)
    {
        if (a is null || b is null)
            return ReferenceEquals(a, b);
        for (var i = 0; i < a.Length; i++)
            if (Math.Abs(a[i].X - b[i].X) > 0.0005 || Math.Abs(a[i].Y - b[i].Y) > 0.0005)
                return false;
        return true;
    }

    /// <summary>One step of movement; public so a still picture can be made at any moment.</summary>
    public void Advance(double dt)
    {
        _time += dt;

        // A critically damped spring: quick, no bounce, and it can be turned around half way.
        const double stiff = 13;
        var pull = stiff * stiff * (_litTarget - _lit) - 2 * stiff * _litSpeed;
        _litSpeed += pull * dt;
        _lit = Math.Clamp(_lit + _litSpeed * dt, 0, 1);
        if (Math.Abs(_litTarget - _lit) < 0.002 && Math.Abs(_litSpeed) < 0.02)
            (_lit, _litSpeed) = (_litTarget, 0);

        if (_blinkAt >= 0 && (_blinkAt += dt) > 0.26)
            _blinkAt = -1;
        _pulse = Math.Max(0, _pulse - dt * 2.6);
        for (var i = _sparks.Count - 1; i >= 0; i--)
        {
            _sparks[i] = (_sparks[i].At, _sparks[i].Age + dt * 1.8);
            if (_sparks[i].Age > 1)
                _sparks.RemoveAt(i);
        }

        _handShown = Math.Clamp(_handShown + (_handTarget is null ? -dt * 5 : dt * 7), 0, 1);
        _hand = Follow(_hand, _handTarget, dt);
        _second = Follow(_second, _secondTarget, dt);
        if (_handShown <= 0)
            _hand = null;
        UpdateInk();
    }

    private static Point[]? Follow(Point[]? now, Point[]? target, double dt)
    {
        if (target is null)
            return now;
        if (now is null)
            return [.. target];
        var t = 1 - Math.Exp(-dt / 0.045);
        for (var i = 0; i < now.Length; i++)
            now[i] += (target[i] - now[i]) * t;
        return now;
    }

    private Color WallColor()
    {
        var lit = Game is null ? Look.Wall : Look.Mix(Look.WallDusk, Look.Wall, Game.Glow);
        return Look.Mix(Look.WallDark, lit, _lit);
    }

    private void UpdateInk()
    {
        var wall = WallColor();
        var next = Look.Contrast(wall, Look.Ink) > Look.Contrast(wall, Look.Lamp) ? Look.InkBrush : Look.LampBrush;
        if (!ReferenceEquals(next, Ink))
            Ink = next;
    }

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight;
        if (w < 1 || h < 1)
            return;

        var wall = WallColor();
        dc.DrawRectangle(new SolidColorBrush(wall), null, new Rect(0, 0, w, h));
        var (middle, radius) = Lamp();

        if (_lit < 0.99)
            Eyes(dc, middle, 1 - Math.Min(1, _lit * 2.5));
        if (_lit < 0.005)
            return;

        var r = radius * (0.25 + 0.75 * _lit);
        var lampColor = Game is null ? Look.Lamp : Look.Mix(Look.LampDusk, Look.Lamp, Game.Glow);
        var solid = Color.FromArgb((byte)(255 * Math.Min(1, _lit * 1.4)), lampColor.R, lampColor.G, lampColor.B);
        var edge = Color.FromArgb(0, lampColor.R, lampColor.G, lampColor.B);
        dc.DrawEllipse(new RadialGradientBrush(
        [
            new GradientStop(solid, 0), new GradientStop(solid, 0.90),
            new GradientStop(Look.Mix(edge, solid, 0.45), 0.935), new GradientStop(edge, 1)
        ]), null, middle, r * 1.06, r * 1.06);

        var light = new EllipseGeometry(middle, r * 1.01, r * 1.01);
        var picture = Picture();
        Point[] OnWall(Point[] p) => [.. p.Select(q => new Point(picture.X + q.X * picture.Width, picture.Y + q.Y * picture.Height))];

        dc.PushClip(light);
        if (Area is { } a)
        {
            var box = new Rect(picture.X + a.XMin * picture.Width, picture.Y + a.YMin * picture.Height,
                (a.XMax - a.XMin) * picture.Width, (a.YMax - a.YMin) * picture.Height);
            dc.DrawRectangle(new SolidColorBrush(Color.FromArgb(70, Look.Wall.R, Look.Wall.G, Look.Wall.B)),
                new Pen(new SolidColorBrush(Look.Wall), 3) { DashStyle = new DashStyle([2, 2], 0) }, box);
        }

        if (Ghost is { } ghost)
        {
            var points = HandPoses.Place(ghost, GhostAt.X, GhostAt.Y, 0.24, mirror: true, LeftHand);
            dc.PushOpacity(0.17);
            HandShadow.Draw(dc, OnWall(HandShadow.ToPicture(points, true, new Rect(0, 0, 1, 1))), Look.InkBrush);
            dc.Pop();
        }

        if (_second is not null && _secondTarget is not null)
            Hand(dc, OnWall(_second), lampColor, null);
        if (_hand is not null)
            Hand(dc, OnWall(_hand), lampColor, Animal);
        dc.Pop();

        if (Hold is > 0.02 and < 0.999)
            Ring(dc, middle, r * 1.085, Hold);
        if (Game is { } game)
            foreach (var fly in game.Flies)
                Fly(dc, new Point(picture.X + fly.X * picture.Width, picture.Y + fly.Y * picture.Height), fly.Light, radius);
        foreach (var (at, age) in _sparks)
            Spark(dc, new Point(picture.X + at.X * picture.Width, picture.Y + at.Y * picture.Height), age, radius);
    }

    private void Hand(DrawingContext dc, Point[] p, Color lamp, HandPose? animal)
    {
        var t = _handShown * Math.Min(1, _lit * 1.2);
        dc.PushOpacity(0.16 * t);
        HandShadow.Draw(dc, p, Look.InkBrush, arm: true, fat: 1.13);
        dc.Pop();
        dc.PushOpacity(t);
        HandShadow.Draw(dc, p, Look.InkBrush);
        if (animal is { } pose && HandShadow.Eye(pose, p) is { } eye)
            dc.DrawEllipse(new SolidColorBrush(lamp), null, eye.Middle, eye.Size, eye.Size);
        dc.Pop();
    }

    private void Eyes(DrawingContext dc, Point middle, double strength)
    {
        if (strength <= 0)
            return;
        // Closed for a moment in the middle of a blink.
        var open = _blinkAt < 0 ? 1 : Math.Abs(_blinkAt / 0.26 * 2 - 1);
        var tall = 15 * Math.Max(0.08, open * open);
        dc.PushOpacity(strength);
        foreach (var side in new[] { -1, 1 })
        {
            var at = middle + new Vector(side * 27, 0) + _look * 7;
            dc.DrawEllipse(Look.LampBrush, null, at, 12.5, tall);
            if (open > 0.4)
                dc.DrawEllipse(new SolidColorBrush(Look.WallDark), null, at + _look * 4.5 + new Vector(0, 1), 5.5, 7.5 * open);
        }
        dc.Pop();
    }

    private static void Ring(DrawingContext dc, Point middle, double r, double part)
    {
        var end = part * Math.PI * 2;
        var arc = new StreamGeometry();
        using (var g = arc.Open())
        {
            g.BeginFigure(middle + new Vector(0, -r), false, false);
            g.ArcTo(middle + new Vector(Math.Sin(end) * r, -Math.Cos(end) * r), new Size(r, r), 0, part > 0.5, SweepDirection.Clockwise, true, false);
        }
        arc.Freeze();
        dc.DrawGeometry(null, new Pen(Look.InkBrush, 6) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, arc);
    }

    private void Fly(DrawingContext dc, Point at, double light, double radius)
    {
        var beat = Still ? 0.9 : 0.78 + 0.22 * Math.Sin(_time * 5 + at.X * 0.03);
        var glow = radius * 0.17 * light * beat;
        var c = Color.FromRgb(0xF7, 0xFF, 0x8C);
        dc.DrawEllipse(new RadialGradientBrush(
        [
            new GradientStop(Color.FromArgb(255, c.R, c.G, c.B), 0), new GradientStop(Color.FromArgb(235, c.R, c.G, c.B), 0.24),
            new GradientStop(Color.FromArgb(90, c.R, c.G, c.B), 0.45), new GradientStop(Color.FromArgb(0, c.R, c.G, c.B), 1)
        ]), null, at, glow, glow);
        var body = radius * 0.021 * light;
        dc.DrawEllipse(Look.InkBrush, null, at + new Vector(0, -body * 1.7), body, body * 1.5);
        var wing = Still ? 0.6 : 0.35 + 0.65 * Math.Abs(Math.Sin(_time * 22 + at.Y));
        foreach (var side in new[] { -1, 1 })
            dc.DrawEllipse(Look.InkBrush, null, at + new Vector(side * body * 1.8, -body * 2.3), body * 1.6, body * 0.75 * wing + 0.6);
    }

    private static void Spark(DrawingContext dc, Point at, double age, double radius)
    {
        var grow = 1 - Math.Pow(1 - age, 3);
        var brush = new SolidColorBrush(Color.FromArgb((byte)(255 * (1 - age)), 0xFF, 0xFF, 0xD0));
        for (var i = 0; i < 9; i++)
        {
            var dir = new Vector(Math.Cos(i * Math.PI * 2 / 9 + 0.3), Math.Sin(i * Math.PI * 2 / 9 + 0.3));
            dc.DrawEllipse(brush, null, at + dir * radius * (0.05 + 0.20 * grow), radius * 0.018 * (1.2 - age), radius * 0.018 * (1.2 - age));
        }
    }
}
