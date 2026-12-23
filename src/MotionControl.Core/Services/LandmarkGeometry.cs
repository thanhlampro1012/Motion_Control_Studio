using MotionControl.Core.Contracts;

namespace MotionControl.Core.Services;

public enum DetectedPose
{
    InvalidOrAmbiguous = 0,
    NeutralOpenPalm,
    Fist,
    Point,
    Pinch,
    TwoFingers,
    PalmFourFingersThumbFolded,
    ThumbUp,
    ThumbDown
}

public sealed record HandFeatures(
    DetectedPose Pose,
    double PalmCenterX,
    double PalmCenterY,
    double IndexTipX,
    double IndexTipY,
    double PalmSpan,
    double PinchRatio,
    bool IsThumbFolded,
    bool AllFiveExtended);

/// <summary>
/// Pure 21-point hand landmark geometric feature extractor and time-based EMA smoother.
/// Normalized by palm span (not pixels) and completely independent of OS/UI.
/// </summary>
public static class LandmarkGeometry
{
    public const int ExpectedPoints = 21;

    public static bool TryExtractFeatures(
        IReadOnlyList<LandmarkPoint3D> rawPoints,
        bool mirrorX,
        string? detectedHandedness,
        string preferredHand,
        out HandFeatures features,
        out string? qualityRejectReasonVi,
        double pinchThreshold = 0.20)
    {
        features = default!;

        if (rawPoints is null || rawPoints.Count != ExpectedPoints)
        {
            qualityRejectReasonVi = Say.It("Chưa thấy rõ cả bàn tay.", "Cannot see your whole hand.");
            return false;
        }

        if (!string.IsNullOrEmpty(detectedHandedness) &&
            !string.Equals(detectedHandedness, "unknown", StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(detectedHandedness, preferredHand, StringComparison.OrdinalIgnoreCase))
        {
            qualityRejectReasonVi = Say.It($"Đây là tay bên kia. Đưa {(preferredHand == "left" ? "tay trái" : "tay phải")} lên.", $"That is your other hand. Use your {(preferredHand == "left" ? "left" : "right")} one.");
            return false;
        }

        Span<double> xs = stackalloc double[ExpectedPoints];
        Span<double> ys = stackalloc double[ExpectedPoints];

        for (var i = 0; i < ExpectedPoints; i++)
        {
            var pt = rawPoints[i];
            if (!double.IsFinite(pt.X) || !double.IsFinite(pt.Y) || !double.IsFinite(pt.Z))
            {
                qualityRejectReasonVi = Say.It("Chưa thấy rõ bàn tay.", "Your hand is not clear yet.");
                return false;
            }

            if (pt.X is < -0.15 or > 1.15 || pt.Y is < -0.15 or > 1.15 || Math.Abs(pt.Z) > 1.5)
            {
                qualityRejectReasonVi = Say.It("Tay sắp ra khỏi hình. Đưa vào giữa một chút.", "Your hand is leaving the picture. Move it towards the middle.");
                return false;
            }

            xs[i] = mirrorX ? (1.0 - pt.X) : pt.X;
            ys[i] = pt.Y;
        }

        var wristToMiddleMcp = Dist(xs[0], ys[0], xs[9], ys[9]);
        var indexToPinkyMcp = Dist(xs[5], ys[5], xs[17], ys[17]);
        var palmSpan = Math.Max(wristToMiddleMcp, indexToPinkyMcp);

        if (palmSpan is < 0.045 or > 0.85)
        {
            qualityRejectReasonVi = palmSpan < 0.045
                ? Say.It("Tay ở xa quá. Lại gần hoặc bật thêm đèn.", "Your hand is too far away. Come closer or add some light.")
                : Say.It("Tay sát camera quá. Lùi ra một chút.", "Too close to the camera. Move back a little.");
            return false;
        }

        var palmCenterX = (xs[0] + xs[5] + xs[9] + xs[17]) * 0.25;
        var palmCenterY = (ys[0] + ys[5] + ys[9] + ys[17]) * 0.25;

        var indexExt = IsFingerExtended(xs, ys, mcp: 5, pip: 6, tip: 8, palmSpan);
        var middleExt = IsFingerExtended(xs, ys, mcp: 9, pip: 10, tip: 12, palmSpan);
        var ringExt = IsFingerExtended(xs, ys, mcp: 13, pip: 14, tip: 16, palmSpan);
        var pinkyExt = IsFingerExtended(xs, ys, mcp: 17, pip: 18, tip: 20, palmSpan);

        var indexFold = IsFingerFolded(xs, ys, mcp: 5, pip: 6, tip: 8, palmSpan);
        var middleFold = IsFingerFolded(xs, ys, mcp: 9, pip: 10, tip: 12, palmSpan);
        var ringFold = IsFingerFolded(xs, ys, mcp: 13, pip: 14, tip: 16, palmSpan);
        var pinkyFold = IsFingerFolded(xs, ys, mcp: 17, pip: 18, tip: 20, palmSpan);

        var thumbToIndexMcp = Dist(xs[4], ys[4], xs[5], ys[5]) / palmSpan;
        var thumbToMiddleMcp = Dist(xs[4], ys[4], xs[9], ys[9]) / palmSpan;
        var thumbExtended = thumbToIndexMcp >= 0.42 && thumbToMiddleMcp >= 0.48;
        var thumbFolded = thumbToIndexMcp < 0.34 || thumbToMiddleMcp < 0.38;

        var pinchRatio = Dist(xs[4], ys[4], xs[8], ys[8]) / palmSpan;
        var clampedPinch = Math.Clamp(pinchThreshold, 0.14, 0.28);
        var wristToIndexPip = Dist(xs[0], ys[0], xs[6], ys[6]);
        var wristToIndexTip = Dist(xs[0], ys[0], xs[8], ys[8]);
        var indexCurledIntoPalm = indexFold && wristToIndexTip <= wristToIndexPip + (0.04 * palmSpan);

        DetectedPose pose;
        if (indexExt && middleExt && ringExt && pinkyExt)
        {
            if (thumbExtended)
            {
                pose = DetectedPose.NeutralOpenPalm;
            }
            else if (thumbFolded)
            {
                pose = DetectedPose.PalmFourFingersThumbFolded;
            }
            else
            {
                pose = DetectedPose.InvalidOrAmbiguous;
            }
        }
        else if (!indexCurledIntoPalm && middleFold && ringFold && pinkyFold && pinchRatio < clampedPinch)
        {
            pose = DetectedPose.Pinch;
        }
        else if (indexExt && middleFold && ringFold && pinkyFold && pinchRatio >= clampedPinch + 0.02)
        {
            pose = DetectedPose.Point;
        }
        else if (indexExt && middleExt && ringFold && pinkyFold)
        {
            pose = DetectedPose.TwoFingers;
        }
        else if (indexFold && middleFold && ringFold && pinkyFold)
        {
            var thumbVerticalDelta = (ys[2] - ys[4]) / palmSpan; // positive when thumb tip is above thumb MCP
            var thumbReach = Dist(xs[4], ys[4], xs[2], ys[2]) / palmSpan;
            if (thumbReach >= 0.38 && thumbVerticalDelta >= 0.30)
            {
                pose = DetectedPose.ThumbUp;
            }
            else if (thumbReach >= 0.38 && thumbVerticalDelta <= -0.30)
            {
                pose = DetectedPose.ThumbDown;
            }
            else
            {
                pose = DetectedPose.Fist;
            }
        }
        else
        {
            pose = DetectedPose.InvalidOrAmbiguous;
        }

        features = new HandFeatures(
            Pose: pose,
            PalmCenterX: palmCenterX,
            PalmCenterY: palmCenterY,
            IndexTipX: xs[8],
            IndexTipY: ys[8],
            PalmSpan: palmSpan,
            PinchRatio: pinchRatio,
            IsThumbFolded: thumbFolded,
            AllFiveExtended: pose == DetectedPose.NeutralOpenPalm);

        qualityRejectReasonVi = null;
        return true;
    }

    public static (double NormX, double NormY) MapRoiToUnitScreen(
        double x,
        double y,
        RoiBounds roi,
        double sensitivity)
    {
        var width = Math.Max(0.25, roi.XMax - roi.XMin);
        var height = Math.Max(0.25, roi.YMax - roi.YMin);
        var centerX = (roi.XMin + roi.XMax) * 0.5;
        var centerY = (roi.YMin + roi.YMax) * 0.5;
        var sens = Math.Clamp(sensitivity, 0.5, 1.5);

        var normX = 0.5 + ((x - centerX) / width) * sens;
        var normY = 0.5 + ((y - centerY) / height) * sens;

        return (Math.Clamp(normX, 0.0, 1.0), Math.Clamp(normY, 0.0, 1.0));
    }

    private static bool IsFingerExtended(ReadOnlySpan<double> xs, ReadOnlySpan<double> ys, int mcp, int pip, int tip, double palmSpan)
    {
        var wristToPip = Dist(xs[0], ys[0], xs[pip], ys[pip]);
        var wristToTip = Dist(xs[0], ys[0], xs[tip], ys[tip]);
        var mcpToTip = Dist(xs[mcp], ys[mcp], xs[tip], ys[tip]);
        return wristToTip > wristToPip + (0.16 * palmSpan) && mcpToTip > (0.52 * palmSpan);
    }

    private static bool IsFingerFolded(ReadOnlySpan<double> xs, ReadOnlySpan<double> ys, int mcp, int pip, int tip, double palmSpan)
    {
        var wristToPip = Dist(xs[0], ys[0], xs[pip], ys[pip]);
        var wristToTip = Dist(xs[0], ys[0], xs[tip], ys[tip]);
        var mcpToTip = Dist(xs[mcp], ys[mcp], xs[tip], ys[tip]);
        return wristToTip < wristToPip + (0.08 * palmSpan) || mcpToTip < (0.42 * palmSpan);
    }

    public static double Dist(double x1, double y1, double x2, double y2)
    {
        var dx = x1 - x2;
        var dy = y1 - y2;
        return Math.Sqrt((dx * dx) + (dy * dy));
    }
}

/// <summary>
/// Frame-rate independent exponential moving average smoother with deadzone.
/// </summary>
public sealed class TimeBasedPointSmoother
{
    private readonly double _timeConstantMs;
    private readonly double _deadzone;
    private bool _hasState;
    private double _x;
    private double _y;
    private double _lastTimeMs;

    public TimeBasedPointSmoother(double timeConstantMs = 45.0, double deadzone = 0.0035)
    {
        _timeConstantMs = Math.Max(5.0, timeConstantMs);
        _deadzone = Math.Max(0.0, deadzone);
    }

    public void Reset() => _hasState = false;

    public (double X, double Y, double SpeedPerSec) Update(double rawX, double rawY, double nowMs)
    {
        if (!_hasState || nowMs <= _lastTimeMs)
        {
            _hasState = true;
            _x = rawX;
            _y = rawY;
            _lastTimeMs = nowMs;
            return (_x, _y, 0.0);
        }

        var dtMs = Math.Clamp(nowMs - _lastTimeMs, 1.0, 250.0);
        _lastTimeMs = nowMs;

        var delta = LandmarkGeometry.Dist(rawX, rawY, _x, _y);
        if (delta <= _deadzone)
        {
            return (_x, _y, 0.0);
        }

        var alpha = 1.0 - Math.Exp(-dtMs / _timeConstantMs);
        var prevX = _x;
        var prevY = _y;
        _x = prevX + alpha * (rawX - prevX);
        _y = prevY + alpha * (rawY - prevY);
        var speed = LandmarkGeometry.Dist(_x, _y, prevX, prevY) / (dtMs / 1000.0);
        return (_x, _y, speed);
    }
}
