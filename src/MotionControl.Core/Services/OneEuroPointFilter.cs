namespace MotionControl.Core.Services;

/// <summary>
/// 1€ Filter (Casiez, Roussel, Vogel — CHI 2012) with optional Precision Pinch Slow-Zone damping.
/// Eliminates jitter when holding still (low minCutoff) while keeping near-zero lag during fast sweeps (beta).
/// </summary>
public sealed class OneEuroPointFilter
{
    private readonly double _minCutoffHz;
    private readonly double _beta;
    private readonly double _derivativeCutoffHz;
    private readonly double _microDeadzone;

    private bool _initialized;
    private double _x;
    private double _y;
    private double _dx;
    private double _dy;
    private double _lastTimeMs;

    public OneEuroPointFilter(
        double minCutoffHz = 0.85,
        double beta = 2.40,
        double derivativeCutoffHz = 1.2,
        double microDeadzone = 0.0018)
    {
        _minCutoffHz = Math.Max(0.05, minCutoffHz);
        _beta = Math.Max(0.0, beta);
        _derivativeCutoffHz = Math.Max(0.1, derivativeCutoffHz);
        _microDeadzone = Math.Max(0.0, microDeadzone);
    }

    public void Reset()
    {
        _initialized = false;
        _dx = 0;
        _dy = 0;
    }

    public (double X, double Y, double SpeedPerSec) Update(
        double rawX,
        double rawY,
        double nowMs,
        double? pinchRatio = null,
        bool enablePinchSlowZone = true)
    {
        if (!_initialized || nowMs <= _lastTimeMs)
        {
            _initialized = true;
            _x = rawX;
            _y = rawY;
            _dx = 0;
            _dy = 0;
            _lastTimeMs = nowMs;
            return (_x, _y, 0.0);
        }

        var dtSec = Math.Clamp((nowMs - _lastTimeMs) / 1000.0, 0.001, 0.25);
        _lastTimeMs = nowMs;

        var rawDist = LandmarkGeometry.Dist(rawX, rawY, _x, _y);
        if (rawDist <= _microDeadzone)
        {
            _dx *= 0.5;
            _dy *= 0.5;
            return (_x, _y, 0.0);
        }

        var rawVx = (rawX - _x) / dtSec;
        var rawVy = (rawY - _y) / dtSec;

        var alphaD = ComputeAlpha(dtSec, _derivativeCutoffHz);
        _dx = LowPass(rawVx, _dx, alphaD);
        _dy = LowPass(rawVy, _dy, alphaD);

        var filteredSpeed = Math.Sqrt((_dx * _dx) + (_dy * _dy));
        var adaptiveCutoff = _minCutoffHz + (_beta * filteredSpeed);
        var alpha = ComputeAlpha(dtSec, adaptiveCutoff);

        var nextX = LowPass(rawX, _x, alpha);
        var nextY = LowPass(rawY, _y, alpha);

        // Precision Pinch Slow-Zone: when thumb approaches index finger (0.20..0.31), damp cursor drift by 75%
        if (enablePinchSlowZone && pinchRatio.HasValue && pinchRatio.Value is >= 0.18 and < 0.31)
        {
            const double damping = 0.25;
            nextX = _x + (nextX - _x) * damping;
            nextY = _y + (nextY - _y) * damping;
        }

        var outSpeed = LandmarkGeometry.Dist(nextX, nextY, _x, _y) / dtSec;
        _x = Math.Clamp(nextX, 0.0, 1.0);
        _y = Math.Clamp(nextY, 0.0, 1.0);
        return (_x, _y, outSpeed);
    }

    private static double ComputeAlpha(double dtSec, double cutoffHz)
    {
        var tau = 1.0 / (2.0 * Math.PI * cutoffHz);
        return 1.0 / (1.0 + (tau / dtSec));
    }

    private static double LowPass(double raw, double prev, double alpha) =>
        prev + alpha * (raw - prev);
}
