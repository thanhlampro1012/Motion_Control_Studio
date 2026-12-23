using MotionControl.Core.Contracts;

namespace MotionControl.Core.Services;

/// <summary>
/// Dry-run calibration collector computing normalized ROI [0,1] (min 0.25x0.25) from user hand samples.
/// Never dispatches OS input (M-05, M-13).
/// </summary>
public sealed class CalibrationSession
{
    private readonly List<(double X, double Y)> _samples = [];

    public int SampleCount => _samples.Count;

    public void Reset() => _samples.Clear();

    public bool TryAddSample(IReadOnlyList<LandmarkPoint3D> points, bool mirror, string preferredHand, out string? feedbackVi)
    {
        if (!LandmarkGeometry.TryExtractFeatures(points, mirror, null, preferredHand, out var feat, out var err))
        {
            feedbackVi = err ?? Say.It("Chưa thấy rõ tay. Bật thêm đèn hoặc đưa tay vào giữa.", "Your hand is not clear. Add some light or move it to the middle.");
            return false;
        }

        _samples.Add((feat.PalmCenterX, feat.PalmCenterY));
        feedbackVi = Say.It("Cứ đưa tay quanh khoảng bạn thấy thoải mái.", "Keep moving around the area that feels comfortable.");
        return true;
    }

    public RoiBounds ComputeCalibratedRoi()
    {
        if (_samples.Count < 3)
        {
            return new RoiBounds { XMin = 0.15, YMin = 0.15, XMax = 0.85, YMax = 0.85 };
        }

        var minX = _samples.Min(s => s.X) - 0.08;
        var maxX = _samples.Max(s => s.X) + 0.08;
        var minY = _samples.Min(s => s.Y) - 0.08;
        var maxY = _samples.Max(s => s.Y) + 0.08;

        minX = Math.Clamp(minX, 0.02, 0.72);
        minY = Math.Clamp(minY, 0.02, 0.72);
        maxX = Math.Clamp(maxX, minX + 0.26, 0.98);
        maxY = Math.Clamp(maxY, minY + 0.26, 0.98);

        if (maxX - minX < 0.25)
        {
            minX = Math.Max(0.0, maxX - 0.26);
        }
        if (maxY - minY < 0.25)
        {
            minY = Math.Max(0.0, maxY - 0.26);
        }

        return new RoiBounds
        {
            XMin = Math.Round(minX, 3),
            YMin = Math.Round(minY, 3),
            XMax = Math.Round(maxX, 3),
            YMax = Math.Round(maxY, 3)
        };
    }
}
