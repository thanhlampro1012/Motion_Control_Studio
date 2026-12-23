using System.Windows;
using System.Windows.Media;
using Microsoft.Win32;
using MotionControl.Core.Contracts;

namespace MotionControl.App;

/// <summary>Colours of the app. The wall keeps its own colours in both themes; only the paper below it changes.</summary>
public static class Look
{
    public static readonly Color Wall = C("#E9532F");
    public static readonly Color WallDark = C("#261728");
    public static readonly Color WallDusk = C("#4A1D2E");
    public static readonly Color Ink = C("#2A0E08");
    public static readonly Color Lamp = C("#FFEDB0");
    public static readonly Color LampDusk = C("#8A4440");

    public static readonly Brush InkBrush = Frozen(Ink);
    public static readonly Brush LampBrush = Frozen(Lamp);

    private static readonly Dictionary<string, (string Light, string Dark)> Paper = new()
    {
        ["PanelBrush"] = ("#FBFAFC", "#1A111C"),
        ["FieldBrush"] = ("#EFECF1", "#2B1F2E"),
        ["FieldHoverBrush"] = ("#E2DDE6", "#3A2B3E"),
        ["LineBrush"] = ("#D3CCD8", "#4A3A4F"),
        ["TextBrush"] = ("#261728", "#F6EFF3"),
        ["MutedBrush"] = ("#655A6A", "#B9AABD"),
        ["AccentBrush"] = ("#B0330F", "#FF9270"),
        ["OnTextBrush"] = ("#FBFAFC", "#1A111C")
    };

    public static bool IsDark(string? theme) => theme?.ToLowerInvariant() switch
    {
        "dark" => true,
        "light" => false,
        _ => WindowsPrefersDark()
    };

    public static void ApplyTheme(ResourceDictionary into, string? theme)
    {
        var dark = IsDark(theme);
        foreach (var (key, pair) in Paper)
            into[key] = Frozen(C(dark ? pair.Dark : pair.Light));
        into["SwitchOnBrush"] = Frozen(Wall);
        into["LampBrush"] = LampBrush;
        into["InkBrush"] = InkBrush;

        if (!SystemParameters.HighContrast)
            return;
        into["PanelBrush"] = into["FieldBrush"] = into["OnTextBrush"] = SystemColors.WindowBrush;
        into["TextBrush"] = into["MutedBrush"] = into["AccentBrush"] = into["LineBrush"] = SystemColors.WindowTextBrush;
        into["FieldHoverBrush"] = SystemColors.ControlBrush;
    }

    public static bool IsStill(AppSettings settings) => settings.ReducedMotion ?? !SystemParameters.ClientAreaAnimation;

    public static Color Mix(Color a, Color b, double t)
    {
        t = Math.Clamp(t, 0, 1);
        byte M(byte x, byte y) => (byte)Math.Round(x + (y - x) * t);
        return Color.FromArgb(M(a.A, b.A), M(a.R, b.R), M(a.G, b.G), M(a.B, b.B));
    }

    public static double Contrast(Color a, Color b)
    {
        static double L(Color c)
        {
            static double F(byte v) { var s = v / 255.0; return s <= 0.03928 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4); }
            return 0.2126 * F(c.R) + 0.7152 * F(c.G) + 0.0722 * F(c.B);
        }
        var (x, y) = (L(a), L(b));
        return (Math.Max(x, y) + 0.05) / (Math.Min(x, y) + 0.05);
    }

    public static Brush Frozen(Color c)
    {
        var b = new SolidColorBrush(c);
        b.Freeze();
        return b;
    }

    public static Color C(string hex) => (Color)ColorConverter.ConvertFromString(hex);

    private static bool WindowsPrefersDark()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            return key?.GetValue("AppsUseLightTheme") is int light && light == 0;
        }
        catch
        {
            return false;
        }
    }
}
