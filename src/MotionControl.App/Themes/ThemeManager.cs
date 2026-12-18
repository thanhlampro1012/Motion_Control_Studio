using System.Windows;
using System.Windows.Media;
using Microsoft.Win32;

namespace MotionControl.App.Themes;

/// <summary>
/// Semantic color tokens matching docs/02_UX.md (Segoe UI, #247A79 teal accent, >=4.5:1 text contrast, Light/Dark/System).
/// </summary>
public static class ThemeManager
{
    public static void ApplyTheme(ResourceDictionary resources, string themePreference)
    {
        var useDark = themePreference?.ToLowerInvariant() switch
        {
            "dark" => true,
            "light" => false,
            _ => IsSystemDarkTheme()
        };

        if (useDark)
        {
            SetBrush(resources, "BgPrimaryBrush", "#11161B");
            SetBrush(resources, "BgSurfaceBrush", "#1A222A");
            SetBrush(resources, "BgSubtleBrush", "#232E38");
            SetBrush(resources, "BorderBrushToken", "#33414F");
            SetBrush(resources, "TextPrimaryBrush", "#F1F5F9");
            SetBrush(resources, "TextSecondaryBrush", "#B6C2CF");
            SetBrush(resources, "AccentBrush", "#2E9B99");
            SetBrush(resources, "AccentForegroundBrush", "#081C1C");
            SetBrush(resources, "StatusOnBgBrush", "#123829");
            SetBrush(resources, "StatusOnFgBrush", "#6EE7B7");
            SetBrush(resources, "StatusWarnBgBrush", "#3B2A10");
            SetBrush(resources, "StatusWarnFgBrush", "#FCD34D");
            SetBrush(resources, "StatusErrorBgBrush", "#3F1518");
            SetBrush(resources, "StatusErrorFgBrush", "#FCA5A5");
        }
        else
        {
            SetBrush(resources, "BgPrimaryBrush", "#F6F8FA");
            SetBrush(resources, "BgSurfaceBrush", "#FFFFFF");
            SetBrush(resources, "BgSubtleBrush", "#EBF0F4");
            SetBrush(resources, "BorderBrushToken", "#CBD5E1");
            SetBrush(resources, "TextPrimaryBrush", "#0F172A");
            SetBrush(resources, "TextSecondaryBrush", "#475569");
            SetBrush(resources, "AccentBrush", "#247A79");
            SetBrush(resources, "AccentForegroundBrush", "#FFFFFF");
            SetBrush(resources, "StatusOnBgBrush", "#DCFCE7");
            SetBrush(resources, "StatusOnFgBrush", "#166534");
            SetBrush(resources, "StatusWarnBgBrush", "#FEF3C7");
            SetBrush(resources, "StatusWarnFgBrush", "#92400E");
            SetBrush(resources, "StatusErrorBgBrush", "#FEE2E2");
            SetBrush(resources, "StatusErrorFgBrush", "#991B1B");
        }
    }

    public static void ApplyLanguage(ResourceDictionary resources, string? languagePreference)
    {
        var isEn = string.Equals(languagePreference, "en", StringComparison.OrdinalIgnoreCase);
        var uriStr = isEn
            ? "pack://application:,,,/MotionControlStudio;component/Resources/Strings.en.xaml"
            : "pack://application:,,,/MotionControlStudio;component/Resources/Strings.vi.xaml";
        var targetUri = new Uri(uriStr, UriKind.Absolute);

        for (var i = resources.MergedDictionaries.Count - 1; i >= 0; i--)
        {
            var src = resources.MergedDictionaries[i].Source?.OriginalString;
            if (!string.IsNullOrEmpty(src) && src.Contains("/Resources/Strings.", StringComparison.OrdinalIgnoreCase))
            {
                if (string.Equals(src, uriStr, StringComparison.OrdinalIgnoreCase))
                    return;
                resources.MergedDictionaries.RemoveAt(i);
            }
        }

        resources.MergedDictionaries.Add(new ResourceDictionary { Source = targetUri });
    }

    public static bool IsReducedMotionEnabled(MotionControl.Core.Contracts.AppSettings? settings) =>
        settings?.ReducedMotion ?? !SystemParameters.ClientAreaAnimation;

    public static double ResolveUiTextScale(MotionControl.Core.Contracts.AppSettings? settings) =>
        Math.Clamp(settings?.UiTextScale ?? 1.0, 0.90, 1.35);

    private static bool IsSystemDarkTheme()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            var val = key?.GetValue("AppsUseLightTheme");
            if (val is int intVal)
            {
                return intVal == 0;
            }
        }
        catch
        {
            // Default light if unreadable
        }
        return false;
    }

    private static void SetBrush(ResourceDictionary dict, string key, string hex)
    {
        var color = (Color)ColorConverter.ConvertFromString(hex);
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        dict[key] = brush;
    }
}
