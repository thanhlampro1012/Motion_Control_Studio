using MotionControl.Core.Contracts;

namespace MotionControl.Core.Services;

/// <summary>
/// Deterministic two-hand spatial pinch-zoom analyzer (opt-in only; max 4 steps/sec; instant reset when either hand drops).
/// </summary>
public sealed class TwoHandSpatialAnalyzer
{
    public const double HoldBeforeActiveMs = 120.0;
    public const double StepIntervalMs = 250.0; // max 4 zoom steps/sec
    public const double NormalizedGapDeltaThreshold = 0.28;

    private bool _trackingPair;
    private double _pairStartedMs;
    private double _anchorNormalizedGap;
    private double _lastEmitMs = -1000.0;

    public void Reset()
    {
        _trackingPair = false;
        _pairStartedMs = 0;
        _anchorNormalizedGap = 0;
    }

    public ActionType Evaluate(
        IReadOnlyList<LandmarkPoint3D>? primaryPoints,
        IReadOnlyList<LandmarkPoint3D>? secondaryPoints,
        bool mirrorX,
        double nowMs)
    {
        if (primaryPoints is not { Count: 21 } || secondaryPoints is not { Count: 21 })
        {
            Reset();
            return ActionType.NoAction;
        }

        if (!LandmarkGeometry.TryExtractFeatures(primaryPoints, mirrorX, null, "right", out var h1, out _) ||
            !LandmarkGeometry.TryExtractFeatures(secondaryPoints, mirrorX, null, "right", out var h2, out _))
        {
            Reset();
            return ActionType.NoAction;
        }

        // Require intentional pinch or two-finger zoom grip on BOTH hands so casual two-hand talking never zooms!
        var h1ZoomGrip = h1.PinchRatio < 0.30 || h1.Pose is DetectedPose.Pinch or DetectedPose.Point;
        var h2ZoomGrip = h2.PinchRatio < 0.30 || h2.Pose is DetectedPose.Pinch or DetectedPose.Point;
        if (!h1ZoomGrip || !h2ZoomGrip)
        {
            Reset();
            return ActionType.NoAction;
        }

        var avgPalmSpan = Math.Max(0.05, (h1.PalmSpan + h2.PalmSpan) * 0.5);
        var centerDist = LandmarkGeometry.Dist(h1.PalmCenterX, h1.PalmCenterY, h2.PalmCenterX, h2.PalmCenterY);
        if (centerDist < avgPalmSpan * 0.45)
        {
            // Reject duplicate detection of the same single hand
            Reset();
            return ActionType.NoAction;
        }

        var normalizedGap = centerDist / avgPalmSpan;

        if (!_trackingPair)
        {
            _trackingPair = true;
            _pairStartedMs = nowMs;
            _anchorNormalizedGap = normalizedGap;
            return ActionType.NoAction;
        }

        if ((nowMs - _pairStartedMs) < HoldBeforeActiveMs)
        {
            _anchorNormalizedGap = (_anchorNormalizedGap * 0.5) + (normalizedGap * 0.5);
            return ActionType.NoAction;
        }

        var delta = normalizedGap - _anchorNormalizedGap;
        if (Math.Abs(delta) >= NormalizedGapDeltaThreshold && (nowMs - _lastEmitMs) >= StepIntervalMs)
        {
            _lastEmitMs = nowMs;
            _anchorNormalizedGap = normalizedGap;
            return delta > 0 ? ActionType.ZoomIn : ActionType.ZoomOut;
        }

        return ActionType.NoAction;
    }
}
