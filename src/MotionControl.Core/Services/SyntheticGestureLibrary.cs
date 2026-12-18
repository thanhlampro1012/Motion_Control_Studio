using MotionControl.Core.Contracts;

namespace MotionControl.Core.Services;

/// <summary>
/// Deterministic 21-point synthetic hand landmark generator for unit tests and
/// Gesture Coach's explicitly labeled [DEMO TỔNG HỢP — KHÔNG DÙNG CAMERA] mode (F-M11, M-04, M-06).
/// Coordinates represent pre-mirror webcam coordinates (mirror=true flips X -> 1.0 - X).
/// </summary>
public static class SyntheticGestureLibrary
{
    public static IReadOnlyList<LandmarkPoint3D> CreateNeutralOpenPalm(double centerX = 0.50, double centerY = 0.55, double scale = 0.22, bool mirror = true)
    {
        var rawCx = mirror ? (1.0 - centerX) : centerX;
        return BuildHand(
            rawCx, centerY, scale, mirror,
            thumbOffset: (-0.65, -0.35),
            indexExt: 1.0, middleExt: 1.05, ringExt: 0.98, pinkyExt: 0.88);
    }

    public static IReadOnlyList<LandmarkPoint3D> CreateFist(double centerX = 0.50, double centerY = 0.55, double scale = 0.22, bool mirror = true)
    {
        var rawCx = mirror ? (1.0 - centerX) : centerX;
        return BuildHand(
            rawCx, centerY, scale, mirror,
            thumbOffset: (-0.12, -0.10),
            indexExt: 0.08, middleExt: 0.08, ringExt: 0.08, pinkyExt: 0.08);
    }

    public static IReadOnlyList<LandmarkPoint3D> CreatePoint(double indexTargetX = 0.50, double indexTargetY = 0.45, double scale = 0.22, bool mirror = true)
    {
        // Offset palm below index tip so index tip lands near (indexTargetX, indexTargetY)
        var centerX = Math.Clamp(indexTargetX + 0.033, 0.15, 0.85);
        var centerY = Math.Clamp(indexTargetY + 0.95 * scale, 0.20, 0.88);
        var rawCx = mirror ? (1.0 - centerX) : centerX;
        return BuildHand(
            rawCx, centerY, scale, mirror,
            thumbOffset: (-0.18, -0.12),
            indexExt: 1.0, middleExt: 0.08, ringExt: 0.08, pinkyExt: 0.08);
    }

    public static IReadOnlyList<LandmarkPoint3D> CreatePinch(double targetX = 0.50, double targetY = 0.45, double scale = 0.22, bool mirror = true)
    {
        var pts = CreatePoint(targetX, targetY, scale, mirror).ToArray();
        // Place thumb tip (4) right next to index tip (8) so pinchRatio < 0.20
        var indexTip = pts[8];
        pts[4] = new LandmarkPoint3D(indexTip.X + 0.008, indexTip.Y + 0.008, indexTip.Z);
        pts[3] = new LandmarkPoint3D((pts[2].X + pts[4].X) * 0.5, (pts[2].Y + pts[4].Y) * 0.5, indexTip.Z);
        return pts;
    }

    public static IReadOnlyList<LandmarkPoint3D> CreateTwoFingers(double centerX = 0.50, double centerY = 0.55, double scale = 0.22, bool mirror = true)
    {
        var rawCx = mirror ? (1.0 - centerX) : centerX;
        return BuildHand(
            rawCx, centerY, scale, mirror,
            thumbOffset: (-0.15, -0.10),
            indexExt: 1.0, middleExt: 1.04, ringExt: 0.08, pinkyExt: 0.08);
    }

    public static IReadOnlyList<LandmarkPoint3D> CreatePalmHoldMedia(double centerX = 0.50, double centerY = 0.55, double scale = 0.22, bool mirror = true)
    {
        var rawCx = mirror ? (1.0 - centerX) : centerX;
        // Four main fingers extended, thumb folded close to index/middle MCP (< 0.34 * palmSpan)
        return BuildHand(
            rawCx, centerY, scale, mirror,
            thumbOffset: (-0.08, -0.22),
            indexExt: 1.0, middleExt: 1.05, ringExt: 0.98, pinkyExt: 0.88);
    }

    public static IReadOnlyList<LandmarkPoint3D> CreateThumbUp(double centerX = 0.50, double centerY = 0.55, double scale = 0.22, bool mirror = true)
    {
        var rawCx = mirror ? (1.0 - centerX) : centerX;
        var pts = BuildHand(
            rawCx, centerY, scale, mirror,
            thumbOffset: (-0.25, -0.80),
            indexExt: 0.08, middleExt: 0.08, ringExt: 0.08, pinkyExt: 0.08).ToArray();
        // Ensure thumb tip (4) is clearly above thumb MCP (2) by > 0.30 * palmSpan
        pts[4] = new LandmarkPoint3D(pts[2].X, pts[2].Y - 0.52 * scale, -0.01);
        pts[3] = new LandmarkPoint3D(pts[2].X, pts[2].Y - 0.26 * scale, -0.01);
        return pts;
    }

    public static IReadOnlyList<LandmarkPoint3D> CreateThumbDown(double centerX = 0.50, double centerY = 0.45, double scale = 0.22, bool mirror = true)
    {
        var rawCx = mirror ? (1.0 - centerX) : centerX;
        var pts = BuildHand(
            rawCx, centerY, scale, mirror,
            thumbOffset: (-0.25, 0.80),
            indexExt: 0.08, middleExt: 0.08, ringExt: 0.08, pinkyExt: 0.08).ToArray();
        // Ensure thumb tip (4) is clearly below thumb MCP (2) by > 0.30 * palmSpan
        pts[4] = new LandmarkPoint3D(pts[2].X, pts[2].Y + 0.52 * scale, -0.01);
        pts[3] = new LandmarkPoint3D(pts[2].X, pts[2].Y + 0.26 * scale, -0.01);
        return pts;
    }

    /// <summary>
    /// Distinct "Shaka" (Thumb + Pinky extended, Index/Middle/Ring folded) pose for Few-Shot Personal Pose testing.
    /// Guaranteed disjoint from all built-in system poses.
    /// </summary>
    public static IReadOnlyList<LandmarkPoint3D> CreateShakaPersonalPose(double centerX = 0.50, double centerY = 0.55, double scale = 0.22, bool mirror = true)
    {
        var rawCx = mirror ? (1.0 - centerX) : centerX;
        return BuildHand(
            rawCx, centerY, scale, mirror,
            thumbOffset: (-0.72, -0.25),
            indexExt: 0.08, middleExt: 0.08, ringExt: 0.08, pinkyExt: 0.96);
    }

    private static IReadOnlyList<LandmarkPoint3D> BuildHand(
        double rawCx,
        double cy,
        double scale,
        bool mirror,
        (double Dx, double Dy) thumbOffset,
        double indexExt,
        double middleExt,
        double ringExt,
        double pinkyExt)
    {
        var dir = mirror ? 1.0 : -1.0; // Compensate X offsets so post-mirror hand geometry stays natural
        var pts = new LandmarkPoint3D[21];

        var wristY = cy + 0.42 * scale;
        pts[0] = new LandmarkPoint3D(rawCx, wristY, 0.0); // Wrist

        // Thumb (1..4)
        pts[1] = new LandmarkPoint3D(rawCx + dir * (-0.22 * scale), cy + 0.24 * scale, -0.01);
        pts[2] = new LandmarkPoint3D(rawCx + dir * (-0.30 * scale), cy + 0.06 * scale, -0.01);
        var thumbTipX = rawCx + dir * (thumbOffset.Dx * scale);
        var thumbTipY = cy + thumbOffset.Dy * scale;
        pts[3] = new LandmarkPoint3D((pts[2].X + thumbTipX) * 0.5, (pts[2].Y + thumbTipY) * 0.5, -0.015);
        pts[4] = new LandmarkPoint3D(thumbTipX, thumbTipY, -0.02);

        // 4 main fingers: MCP row at cy - 0.18 * scale
        SetFinger(pts, startIdx: 5, mcpX: rawCx + dir * (-0.20 * scale), mcpY: cy - 0.18 * scale, scale, indexExt);
        SetFinger(pts, startIdx: 9, mcpX: rawCx + dir * (-0.06 * scale), mcpY: cy - 0.22 * scale, scale, middleExt);
        SetFinger(pts, startIdx: 13, mcpX: rawCx + dir * (0.08 * scale), mcpY: cy - 0.20 * scale, scale, ringExt);
        SetFinger(pts, startIdx: 17, mcpX: rawCx + dir * (0.22 * scale), mcpY: cy - 0.15 * scale, scale, pinkyExt);

        return pts;
    }

    private static void SetFinger(LandmarkPoint3D[] pts, int startIdx, double mcpX, double mcpY, double scale, double ext)
    {
        pts[startIdx] = new LandmarkPoint3D(mcpX, mcpY, 0.0); // MCP
        pts[startIdx + 1] = new LandmarkPoint3D(mcpX, mcpY - 0.24 * scale, -0.005); // PIP
        if (ext >= 0.5)
        {
            pts[startIdx + 2] = new LandmarkPoint3D(mcpX, mcpY - (0.50 * ext) * scale, -0.01);
            pts[startIdx + 3] = new LandmarkPoint3D(mcpX, mcpY - (0.78 * ext) * scale, -0.015);
        }
        else
        {
            // Folded finger curls back toward palm below PIP
            pts[startIdx + 2] = new LandmarkPoint3D(mcpX, mcpY - 0.12 * scale, -0.02);
            pts[startIdx + 3] = new LandmarkPoint3D(mcpX, mcpY + 0.05 * scale, -0.025);
        }
    }
}
