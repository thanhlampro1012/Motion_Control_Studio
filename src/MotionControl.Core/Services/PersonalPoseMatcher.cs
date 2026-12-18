using MotionControl.Core.Contracts;

namespace MotionControl.Core.Services;

/// <summary>
/// 100% On-Device Few-Shot Personal Pose Trainer & Matcher (0 images stored, <1 KiB normalized 15D vector).
/// Enforces an automatic minimum separation margin against all system poses to preserve the 0-false-click invariant.
/// </summary>
public static class PersonalPoseMatcher
{
    public const int FeatureDimensions = 15;
    public const double MinSystemSeparationDistance = 0.24;
    public const double MaxIntraSampleSpread = 0.16;

    public static bool TryExtractNormalizedSignature(
        IReadOnlyList<LandmarkPoint3D> rawPoints,
        bool mirrorX,
        out double[] signature)
    {
        signature = [];
        if (rawPoints is null || rawPoints.Count != 21)
            return false;

        Span<double> xs = stackalloc double[21];
        Span<double> ys = stackalloc double[21];
        for (var i = 0; i < 21; i++)
        {
            if (!double.IsFinite(rawPoints[i].X) || !double.IsFinite(rawPoints[i].Y) || !double.IsFinite(rawPoints[i].Z))
                return false;
            xs[i] = mirrorX ? (1.0 - rawPoints[i].X) : rawPoints[i].X;
            ys[i] = rawPoints[i].Y;
        }

        var palmSpan = Math.Max(
            LandmarkGeometry.Dist(xs[0], ys[0], xs[9], ys[9]),
            LandmarkGeometry.Dist(xs[5], ys[5], xs[17], ys[17]));

        if (palmSpan is < 0.045 or > 0.85)
            return false;

        var palmCx = (xs[0] + xs[5] + xs[9] + xs[17]) * 0.25;
        var palmCy = (ys[0] + ys[5] + ys[9] + ys[17]) * 0.25;

        int[] tips = [4, 8, 12, 16, 20];
        var vec = new double[FeatureDimensions];
        var idx = 0;

        // 5 wrist-to-tip ratios
        foreach (var t in tips)
        {
            vec[idx++] = Math.Round(LandmarkGeometry.Dist(xs[0], ys[0], xs[t], ys[t]) / palmSpan, 5);
        }

        // 5 palm-center-to-tip ratios
        foreach (var t in tips)
        {
            vec[idx++] = Math.Round(LandmarkGeometry.Dist(palmCx, palmCy, xs[t], ys[t]) / palmSpan, 5);
        }

        // 4 adjacent fingertip spans (4-8, 8-12, 12-16, 16-20)
        for (var i = 0; i < 4; i++)
        {
            vec[idx++] = Math.Round(LandmarkGeometry.Dist(xs[tips[i]], ys[tips[i]], xs[tips[i + 1]], ys[tips[i + 1]]) / palmSpan, 5);
        }

        // 1 thumb-tip to pinky-MCP span (distinguishes shaka / rock-on / three-finger poses cleanly!)
        vec[idx] = Math.Round(LandmarkGeometry.Dist(xs[4], ys[4], xs[17], ys[17]) / palmSpan, 5);

        signature = vec;
        return true;
    }

    public static bool TryTrainPose(
        string poseId,
        string displayNameVi,
        IReadOnlyList<IReadOnlyList<LandmarkPoint3D>> samples,
        bool mirrorX,
        out PersonalPoseDefinition? trainedPose,
        out string feedbackVi)
    {
        trainedPose = null;
        if (samples is null || samples.Count < 3)
        {
            feedbackVi = "Cần ghi ít nhất 3 mẫu bàn tay ổn định để huấn luyện tư thế riêng.";
            return false;
        }

        var vectors = new List<double[]>(samples.Count);
        foreach (var s in samples)
        {
            if (!TryExtractNormalizedSignature(s, mirrorX, out var v))
            {
                feedbackVi = "Một trong các mẫu ghi chưa rõ đủ 21 khớp tay; hãy thử lại dưới ánh sáng đủ.";
                return false;
            }
            vectors.Add(v);
        }

        var centroid = new double[FeatureDimensions];
        foreach (var v in vectors)
        {
            for (var d = 0; d < FeatureDimensions; d++)
                centroid[d] += v[d];
        }
        for (var d = 0; d < FeatureDimensions; d++)
            centroid[d] = Math.Round(centroid[d] / vectors.Count, 5);

        var maxSpread = vectors.Max(v => EuclideanDistance(v, centroid));
        if (maxSpread > MaxIntraSampleSpread)
        {
            feedbackVi = $"Các mẫu ghi chưa đồng nhất (độ lệch {maxSpread:F2} > {MaxIntraSampleSpread:F2}). Hãy giữ nguyên một tư thế tay khi bấm lấy mẫu.";
            return false;
        }

        // Safety separation check against all built-in system poses to prevent false triggers!
        foreach (var (sysName, sysPts) in GetSystemReferencePoses(mirrorX))
        {
            if (TryExtractNormalizedSignature(sysPts, mirrorX, out var sysVec))
            {
                var dist = EuclideanDistance(centroid, sysVec);
                if (dist < MinSystemSeparationDistance)
                {
                    feedbackVi = $"Tư thế này quá giống cử chỉ hệ thống '{sysName}' (khoảng cách {dist:F2} < {MinSystemSeparationDistance:F2}) nên đã từ chối để bảo đảm 0 kích hoạt nhầm.";
                    return false;
                }
            }
        }

        var tightThreshold = Math.Clamp(Math.Max(0.11, maxSpread * 1.45), 0.10, 0.17);
        trainedPose = new PersonalPoseDefinition
        {
            Id = poseId,
            Name = string.IsNullOrWhiteSpace(displayNameVi) ? "Tư thế cá nhân" : displayNameVi.Trim(),
            CentroidVector = [.. centroid],
            MatchThreshold = Math.Round(tightThreshold, 4)
        };
        feedbackVi = $"Đã huấn luyện thành công tư thế '{trainedPose.Name}' (ngưỡng khớp an toàn {trainedPose.MatchThreshold:F2}).";
        return true;
    }

    public static bool TryMatchPersonalPose(
        IReadOnlyList<LandmarkPoint3D> points,
        bool mirrorX,
        IReadOnlyList<PersonalPoseDefinition>? definitions,
        out PersonalPoseDefinition? matched)
    {
        matched = null;
        if (definitions is null || definitions.Count == 0)
            return false;

        if (!TryExtractNormalizedSignature(points, mirrorX, out var liveVec))
            return false;

        var bestDist = double.PositiveInfinity;
        PersonalPoseDefinition? bestPose = null;

        foreach (var def in definitions)
        {
            if (def.CentroidVector is null || def.CentroidVector.Count != FeatureDimensions)
                continue;

            var dist = EuclideanDistance(liveVec, def.CentroidVector);
            if (dist <= def.MatchThreshold && dist < bestDist)
            {
                bestDist = dist;
                bestPose = def;
            }
        }

        matched = bestPose;
        return matched is not null;
    }

    public static double EuclideanDistance(IReadOnlyList<double> a, IReadOnlyList<double> b)
    {
        var sumSq = 0.0;
        for (var i = 0; i < FeatureDimensions; i++)
        {
            var diff = a[i] - b[i];
            sumSq += diff * diff;
        }
        return Math.Sqrt(sumSq);
    }

    private static IEnumerable<(string NameVi, IReadOnlyList<LandmarkPoint3D> Points)> GetSystemReferencePoses(bool mirror)
    {
        yield return ("Xòe bàn tay (Neutral)", SyntheticGestureLibrary.CreateNeutralOpenPalm(mirror: mirror));
        yield return ("Nắm tay (Fist)", SyntheticGestureLibrary.CreateFist(mirror: mirror));
        yield return ("Trỏ 1 ngón (Point)", SyntheticGestureLibrary.CreatePoint(mirror: mirror));
        yield return ("Chụm click (Pinch)", SyntheticGestureLibrary.CreatePinch(mirror: mirror));
        yield return ("Hai ngón (Scroll/Victory)", SyntheticGestureLibrary.CreateTwoFingers(mirror: mirror));
        yield return ("Bàn tay 4 ngón Media", SyntheticGestureLibrary.CreatePalmHoldMedia(mirror: mirror));
        yield return ("Ngón cái lên", SyntheticGestureLibrary.CreateThumbUp(mirror: mirror));
        yield return ("Ngón cái xuống", SyntheticGestureLibrary.CreateThumbDown(mirror: mirror));
    }
}
