using MotionControl.Core.Contracts;

namespace MotionControl.Core.Services;

public sealed record ErgonomicAdvice(
    bool IsLowFatigueOptimal,
    int ComfortScorePercent,
    string AdviceVi);

/// <summary>
/// Evaluates scalar ambient lighting health (zero images stored/transmitted) and ROI shoulder-fatigue ergonomics.
/// </summary>
public static class ErgonomicsAndSignalAdvisor
{
    public static (LightingHealth Health, string AdviceVi) EvaluateLighting(double? meanLuma)
    {
        if (!meanLuma.HasValue || !double.IsFinite(meanLuma.Value))
        {
            return (LightingHealth.Unknown, "Chưa đo độ sáng môi trường (Camera đang tắt hoặc chế độ Demo).");
        }

        var luma = meanLuma.Value;
        if (luma < 42.0)
        {
            return (LightingHealth.TooDark,
                $"Ánh sáng hơi tối ({luma:F0}/255) — hãy bật thêm đèn trước mặt để tránh mất dấu khớp tay.");
        }

        if (luma > 226.0)
        {
            return (LightingHealth.OverexposedOrBacklit,
                $"Khung hình hơi chói/ngược sáng ({luma:F0}/255) — hãy tránh hướng thẳng camera vào cửa sổ hoặc bóng đèn.");
        }

        return (LightingHealth.Good, $"Ánh sáng phòng tốt ({luma:F0}/255) · Tín hiệu nhận diện ổn định.");
    }

    public static ErgonomicAdvice EvaluateRoiComfort(RoiBounds roi)
    {
        var centerY = (roi.YMin + roi.YMax) * 0.5;
        var spanX = roi.XMax - roi.XMin;

        // Higher Y in camera coordinates means lower physical hand position (closer to desk/lap -> far less shoulder fatigue!)
        if (centerY < 0.38)
        {
            return new ErgonomicAdvice(
                IsLowFatigueOptimal: false,
                ComfortScorePercent: 58,
                AdviceVi: "Vùng tay đang đặt hơi cao ngang mặt dễ gây mỏi vai sau vài phút. Bấm 'Đặt vùng tay thấp chống mỏi' để thao tác thoải mái ngay tầm ngực/bàn phím.");
        }

        if (spanX > 0.82)
        {
            return new ErgonomicAdvice(
                IsLowFatigueOptimal: false,
                ComfortScorePercent: 74,
                AdviceVi: "Khung di chuyển hơi rộng khiến bạn phải vươn tay xa. Thu gọn nhẹ vùng ROI giúp cổ tay ít phải di chuyển hơn.");
        }

        return new ErgonomicAdvice(
            IsLowFatigueOptimal: true,
            ComfortScorePercent: 95,
            AdviceVi: "Tư thế tối ưu chống mỏi (vùng tay thấp, biên độ gọn) — thoải mái khi thuyết trình hoặc đọc tài liệu lâu.");
    }

    /// <summary>
    /// Low-desk comfort ROI preset: keeps elbow resting near desk/armrest while maintaining >=0.25x0.25 contract bounds.
    /// </summary>
    public static RoiBounds CreateComfortLowDeskRoi() => new()
    {
        XMin = 0.22,
        YMin = 0.32,
        XMax = 0.78,
        YMax = 0.90
    };
}
