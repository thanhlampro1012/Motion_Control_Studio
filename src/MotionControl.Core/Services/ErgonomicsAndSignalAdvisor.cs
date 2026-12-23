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
            return (LightingHealth.Unknown, Say.It("Bật camera thì mới biết phòng đủ sáng chưa.", "Turn the camera on to check the light."));
        }

        var luma = meanLuma.Value;
        if (luma < 42.0)
        {
            return (LightingHealth.TooDark,
                Say.It("Phòng hơi tối. Bật thêm một cái đèn trước mặt.", "It is a bit dark. Turn on a light in front of you."));
        }

        if (luma > 226.0)
        {
            return (LightingHealth.OverexposedOrBacklit,
                Say.It("Hình bị chói. Đừng để cửa sổ hay bóng đèn ở sau lưng.", "The picture is glaring. Keep windows and lamps out from behind you."));
        }

        return (LightingHealth.Good, Say.It("Phòng đủ sáng.", "The light is good."));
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
                AdviceVi: Say.It("Khoảng này cao ngang mặt, giơ lâu sẽ mỏi vai. Nên để thấp xuống.", "This area is at face height, so your shoulder will tire. Lower is better."));
        }

        if (spanX > 0.82)
        {
            return new ErgonomicAdvice(
                IsLowFatigueOptimal: false,
                ComfortScorePercent: 74,
                AdviceVi: Say.It("Khoảng này rộng nên bạn phải với. Thu lại một chút cho đỡ mỏi.", "This area is wide, so you have to reach. A smaller one is easier."));
        }

        return new ErgonomicAdvice(
            IsLowFatigueOptimal: true,
            ComfortScorePercent: 95,
            AdviceVi: Say.It("Khoảng này vừa tay, dùng lâu không mỏi.", "This area is easy on your arm."));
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
