using MotionControl.Core.Contracts;

namespace MotionControl.Core.Services;

/// <summary>What the firefly game needs from a hand: where it grabs and whether it is closed.</summary>
public readonly record struct Grip(double X, double Y, bool Closed)
{
    /// <summary>Reads the grabbing point (as the user sees it) from 21 points; false when there is no usable hand.</summary>
    public static bool TryRead(IReadOnlyList<LandmarkPoint3D>? points, bool mirror, out Grip grip)
    {
        grip = default;
        if (points is not { Count: 21 })
            return false;

        double X(int i) => mirror ? 1 - points[i].X : points[i].X;
        double Y(int i) => points[i].Y;
        double Far(int a, int b) => Math.Sqrt(Math.Pow((X(a) - X(b)) * HandPoses.CameraAspect, 2) + Math.Pow(Y(a) - Y(b), 2));

        var palm = Math.Max(Far(0, 9), Far(5, 17));
        if (!double.IsFinite(palm) || palm < 0.03)
            return false;

        var pinched = Far(4, 8) < palm * 0.34;
        var fist = Far(0, 8) < palm * 1.28 && Far(0, 12) < palm * 1.30 && Far(0, 16) < palm * 1.30;
        grip = fist
            ? new Grip((X(5) + X(17) + X(0)) / 3, (Y(5) + Y(17) + Y(0)) / 3, true)
            : new Grip((X(4) + X(8)) / 2, (Y(4) + Y(8)) / 2, pinched);
        return true;
    }
}

public sealed class Firefly
{
    internal double SeedX, SeedY, Pace, Age;
    public double X { get; internal set; }
    public double Y { get; internal set; }

    /// <summary>0 while appearing, 1 when fully lit.</summary>
    public double Light { get; internal set; }
}

/// <summary>
/// Thirty seconds of catching fireflies with a closing hand. Pure rules: the screen feeds time and a grip, and draws the result.
/// </summary>
public sealed class FireflyGame
{
    public const double Seconds = 30;
    public const int InTheAir = 5;
    public const double Reach = 0.105;

    private readonly Random _random;
    private readonly List<Firefly> _flies = [];
    private bool _wasClosed = true;

    public FireflyGame(int? seed = null)
    {
        _random = seed is null ? new Random() : new Random(seed.Value);
        for (var i = 0; i < InTheAir; i++)
            _flies.Add(NewFly(0.5, 0.5));
    }

    public IReadOnlyList<Firefly> Flies => _flies;
    public int Caught { get; private set; }
    public double Left { get; private set; } = Seconds;
    public bool IsOver => Left <= 0;

    /// <summary>How bright the room has become, 0 to 1.</summary>
    public double Glow => 1 - Math.Exp(-Caught / 9.0);

    /// <summary>Moves time on. Returns the firefly caught in this step, if any.</summary>
    public Firefly? Step(double seconds, Grip? grip)
    {
        if (IsOver)
            return null;

        var dt = Math.Clamp(seconds, 0, 0.25);
        Left = Math.Max(0, Left - dt);
        foreach (var fly in _flies)
            Move(fly, dt);

        if (grip is not { } g)
        {
            _wasClosed = true;
            return null;
        }

        var closing = g.Closed && !_wasClosed;
        _wasClosed = g.Closed;
        if (!closing)
            return null;

        var nearest = _flies
            .Where(f => f.Light > 0.35)
            .Select(f => (Fly: f, Far: Math.Sqrt(Math.Pow((f.X - g.X) * HandPoses.CameraAspect, 2) + Math.Pow(f.Y - g.Y, 2))))
            .OrderBy(f => f.Far)
            .FirstOrDefault();
        if (nearest.Fly is null || nearest.Far > Reach)
            return null;

        Caught++;
        _flies[_flies.IndexOf(nearest.Fly)] = NewFly(g.X, g.Y);
        return nearest.Fly;
    }

    private Firefly NewFly(double awayX, double awayY)
    {
        for (var attempt = 0; ; attempt++)
        {
            var fly = new Firefly
            {
                SeedX = _random.NextDouble() * 100,
                SeedY = _random.NextDouble() * 100,
                Pace = 0.55 + _random.NextDouble() * 0.45
            };
            Move(fly, 0);
            if (attempt > 20 || Math.Abs(fly.X - awayX) + Math.Abs(fly.Y - awayY) > 0.28)
                return fly;
        }
    }

    private static void Move(Firefly fly, double dt)
    {
        fly.Age += dt * fly.Pace;
        fly.Light = Math.Min(1, fly.Age / 0.7);
        fly.X = 0.5 + 0.23 * Math.Sin(fly.SeedX + fly.Age * 0.71) + 0.12 * Math.Sin(fly.SeedY + fly.Age * 1.37);
        fly.Y = 0.47 + 0.19 * Math.Sin(fly.SeedY * 1.7 + fly.Age * 0.83) + 0.10 * Math.Cos(fly.SeedX * 1.3 + fly.Age * 1.61);
    }
}
