using MotionControl.Core.Contracts;

namespace MotionControl.App.Themes;

/// <summary>
/// Lightweight zero-dependency bilingual UI helper (Vietnamese default per AGENTS.md, instant English switch).
/// </summary>
public static class UiLocalizer
{
    public static bool IsEnglish(AppSettings? settings) =>
        string.Equals(settings?.Language, "en", StringComparison.OrdinalIgnoreCase);

    public static string Pick(bool en, string vi, string english) => en ? english : vi;
}
