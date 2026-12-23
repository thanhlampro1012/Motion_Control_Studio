using MotionControl.Core.Contracts;

namespace MotionControl.Core.Services;

public sealed record ProfilePresetItem(
    string Id,
    string NameVi,
    string SummaryVi,
    Func<AppProfile> Factory);

/// <summary>
/// Zero-jargon 1-click preset library and quick scenario configurator so everyday users never need to know .exe names.
/// </summary>
public static class BuiltInProfileCatalog
{
    public static IReadOnlyList<ProfilePresetItem> GetAllPresets() =>
    [
        new(
            "presentation",
            "Trình chiếu",
            "PowerPoint, WPS, Impress",
            () => new AppProfile
            {
                Id = "presentation",
                Name = "Trình chiếu",
                Enabled = true,
                ProcessNames = ["powerpnt.exe", "wpp.exe", "soffice.bin"],
                EnablePresentationLaser = true,
                Actions = new Dictionary<string, ProfileActionBinding>(StringComparer.Ordinal)
                {
                    ["swipeLeft"] = ProfileActionBinding.Single(ActionType.SlidePrevious),
                    ["swipeRight"] = ProfileActionBinding.Single(ActionType.SlideNext)
                }
            }),
        new(
            "sofa-video",
            "Xem phim",
            "VLC, PotPlayer, MPC, Media Player",
            () => new AppProfile
            {
                Id = "sofa-video",
                Name = "Xem phim",
                Enabled = true,
                ProcessNames = ["vlc.exe", "PotPlayerMini64.exe", "PotPlayerMini.exe", "mpc-hc64.exe", "Microsoft.Media.Player.exe"],
                Actions = new Dictionary<string, ProfileActionBinding>(StringComparer.Ordinal)
                {
                    ["victoryHold"] = ProfileActionBinding.Single(ActionType.MediaPlayPause),
                    ["swipeLeft"] = ProfileActionBinding.Single(ActionType.MediaPrevious),
                    ["swipeRight"] = ProfileActionBinding.Single(ActionType.MediaNext),
                    ["thumbUp"] = ProfileActionBinding.Single(ActionType.VolumeUp),
                    ["thumbDown"] = ProfileActionBinding.Single(ActionType.VolumeDown)
                }
            }),
        new(
            "media",
            "Nghe nhạc",
            "Spotify, Apple Music, foobar2000, AIMP, MusicBee",
            () => new AppProfile
            {
                Id = "media",
                Name = "Nghe nhạc",
                Enabled = true,
                ProcessNames = ["spotify.exe", "AppleMusic.exe", "foobar2000.exe", "AIMP.exe", "MusicBee.exe"],
                Actions = new Dictionary<string, ProfileActionBinding>(StringComparer.Ordinal)
                {
                    ["victoryHold"] = ProfileActionBinding.Single(ActionType.MediaPlayPause),
                    ["swipeLeft"] = ProfileActionBinding.Single(ActionType.MediaPrevious),
                    ["swipeRight"] = ProfileActionBinding.Single(ActionType.MediaNext),
                    ["thumbUp"] = ProfileActionBinding.Single(ActionType.VolumeUp),
                    ["thumbDown"] = ProfileActionBinding.Single(ActionType.VolumeDown)
                }
            }),
        new(
            "browser",
            "Đọc web và PDF",
            "Chrome, Edge, Firefox, Brave, Acrobat, Foxit, SumatraPDF",
            () => new AppProfile
            {
                Id = "browser",
                Name = "Đọc web và PDF",
                Enabled = true,
                ProcessNames = ["chrome.exe", "msedge.exe", "firefox.exe", "brave.exe", "acrobat.exe", "acrord32.exe", "SumatraPDF.exe", "FoxitPDFReader.exe"],
                BrowserMediaEnabled = false,
                Actions = new Dictionary<string, ProfileActionBinding>(StringComparer.Ordinal)
                {
                    ["point"] = ProfileActionBinding.Single(ActionType.MoveCursor),
                    ["pinch"] = ProfileActionBinding.Single(ActionType.LeftClick),
                    ["twoFingerScroll"] = ProfileActionBinding.Pair(ActionType.ScrollUp, ActionType.ScrollDown)
                }
            }),
        new(
            "ebook-reader",
            "Đọc sách",
            "Kindle, calibre",
            () => new AppProfile
            {
                Id = "ebook-reader",
                Name = "Đọc sách",
                Enabled = true,
                ProcessNames = ["Kindle.exe", "ebook-viewer.exe", "calibre.exe"],
                Actions = new Dictionary<string, ProfileActionBinding>(StringComparer.Ordinal)
                {
                    ["swipeLeft"] = ProfileActionBinding.Single(ActionType.SlidePrevious),
                    ["swipeRight"] = ProfileActionBinding.Single(ActionType.SlideNext),
                    ["twoFingerScroll"] = ProfileActionBinding.Pair(ActionType.ScrollUp, ActionType.ScrollDown)
                }
            }),
        new(
            "creator-photo",
            "Xem ảnh",
            "Photos, Lightroom, XnView, Figma",
            () => new AppProfile
            {
                Id = "creator-photo",
                Name = "Xem ảnh",
                Enabled = true,
                ProcessNames = ["Photos.exe", "Lightroom.exe", "XnViewMP.exe", "Figma.exe"],
                Actions = new Dictionary<string, ProfileActionBinding>(StringComparer.Ordinal)
                {
                    ["swipeLeft"] = ProfileActionBinding.Single(ActionType.SlidePrevious),
                    ["swipeRight"] = ProfileActionBinding.Single(ActionType.SlideNext),
                    ["twoFingerScroll"] = ProfileActionBinding.Pair(ActionType.ScrollUp, ActionType.ScrollDown)
                }
            }),
        new(
            "obs-safe",
            "Quay phim OBS",
            "OBS Studio",
            () => new AppProfile
            {
                Id = "obs-safe",
                Name = "Quay phim OBS",
                Enabled = true,
                ProcessNames = ["obs64.exe"],
                Actions = new Dictionary<string, ProfileActionBinding>(StringComparer.Ordinal)
                {
                    ["twoFingerScroll"] = ProfileActionBinding.Pair(ActionType.ScrollUp, ActionType.ScrollDown),
                    ["thumbUp"] = ProfileActionBinding.Single(ActionType.VolumeUp),
                    ["thumbDown"] = ProfileActionBinding.Single(ActionType.VolumeDown)
                }
            }),
        new(
            "desktop",
            "Màn hình và thư mục",
            "Màn hình nền, File Explorer",
            () => new AppProfile
            {
                Id = "desktop",
                Name = "Màn hình và thư mục",
                Enabled = true,
                ProcessNames = ["explorer.exe"],
                Actions = new Dictionary<string, ProfileActionBinding>(StringComparer.Ordinal)
                {
                    ["point"] = ProfileActionBinding.Single(ActionType.MoveCursor),
                    ["pinch"] = ProfileActionBinding.Single(ActionType.LeftClick),
                    ["twoFingerScroll"] = ProfileActionBinding.Pair(ActionType.ScrollUp, ActionType.ScrollDown)
                }
            })
    ];

    public static AppProfile? CreateFactoryProfileById(string profileId, bool preserveEnabled = true, bool currentEnabled = false)
    {
        var baseDefault = ProfilesDocument.CreateDefaultProfiles()
            .FirstOrDefault(p => string.Equals(p.Id, profileId, StringComparison.OrdinalIgnoreCase));
        if (baseDefault is not null)
        {
            if (preserveEnabled && !string.Equals(baseDefault.Id, "safe", StringComparison.OrdinalIgnoreCase))
                baseDefault.Enabled = currentEnabled;
            return baseDefault;
        }

        var preset = GetAllPresets()
            .FirstOrDefault(p => string.Equals(p.Id, profileId, StringComparison.OrdinalIgnoreCase));
        if (preset is not null)
        {
            var built = preset.Factory();
            if (preserveEnabled)
                built.Enabled = currentEnabled;
            return built;
        }

        return null;
    }

    public static void UpsertPreset(ProfilesDocument doc, string presetId, bool enableImmediately = true)
    {
        var item = GetAllPresets().FirstOrDefault(p =>
            string.Equals(p.Id, presetId, StringComparison.OrdinalIgnoreCase));
        if (item is null)
            return;

        var built = item.Factory();
        built.Enabled = enableImmediately;

        var existingIdx = doc.Profiles.FindIndex(p =>
            string.Equals(p.Id, built.Id, StringComparison.OrdinalIgnoreCase));

        if (existingIdx >= 0)
        {
            doc.Profiles[existingIdx] = built;
        }
        else if (doc.Profiles.Count < SettingsValidator.MaxProfilesCount)
        {
            doc.Profiles.Add(built);
        }
    }

    /// <summary>
    /// Applies a 1-click user goal bundle ("presenter", "sofa", "reader") while keeping the single master hotkey invariant.
    /// </summary>
    public static string ApplyQuickScenario(ProfilesDocument doc, string scenarioKey)
    {
        foreach (var p in doc.Profiles.Where(p => !string.Equals(p.Id, "safe", StringComparison.OrdinalIgnoreCase)))
        {
            p.Enabled = false;
        }

        switch (scenarioKey.ToLowerInvariant())
        {
            case "presenter":
                UpsertPreset(doc, "presentation", enableImmediately: true);
                UpsertPreset(doc, "browser", enableImmediately: true);
                return Say.It("Đã bật Trình chiếu và Đọc web.", "Slides and Web are on.");

            case "sofa":
                UpsertPreset(doc, "sofa-video", enableImmediately: true);
                UpsertPreset(doc, "media", enableImmediately: true);
                UpsertPreset(doc, "browser", enableImmediately: true);
                var browser = doc.Profiles.First(p => p.Id == "browser");
                browser.SetBrowserMediaOptIn(true);
                return Say.It("Đã bật Xem phim, Nghe nhạc và trình duyệt.", "Movies, Music and Web are on.");

            case "reader":
            default:
                UpsertPreset(doc, "browser", enableImmediately: true);
                UpsertPreset(doc, "ebook-reader", enableImmediately: true);
                UpsertPreset(doc, "desktop", enableImmediately: true);
                return Say.It("Đã bật Đọc web, Đọc sách và Màn hình.", "Web, E-books and Desktop are on.");
        }
    }

    private static readonly Dictionary<string, (string Vi, string En)> Names = new(StringComparer.OrdinalIgnoreCase)
    {
        ["safe"] = ("An toàn", "Not turned on"),
        ["presentation"] = ("Trình chiếu", "Slides"),
        ["sofa-video"] = ("Xem phim", "Movies"),
        ["media"] = ("Nghe nhạc", "Music"),
        ["browser"] = ("Đọc web và PDF", "Web and PDF"),
        ["ebook-reader"] = ("Đọc sách", "E-books"),
        ["creator-photo"] = ("Xem ảnh", "Photos"),
        ["obs-safe"] = ("Quay phim OBS", "OBS recording"),
        ["desktop"] = ("Màn hình và thư mục", "Desktop and folders")
    };

    private static readonly HashSet<string> OldNames = new(StringComparer.Ordinal)
    {
        "An toàn", "Trình chiếu", "Xem phim Sofa", "Nhạc", "Trình duyệt / PDF", "Đọc Ebook",
        "Duyệt Ảnh & Thiết kế", "OBS Studio (An toàn)", "Desktop"
    };

    /// <summary>The name to show: a name the user typed wins, otherwise the built-in one in their language.</summary>
    public static string DisplayName(AppProfile profile)
    {
        if (!Names.TryGetValue(profile.Id, out var name))
            return profile.Name;
        return string.IsNullOrWhiteSpace(profile.Name) || OldNames.Contains(profile.Name) || profile.Name == name.Vi || profile.Name == name.En
            ? Say.It(name.Vi, name.En)
            : profile.Name;
    }

    /// <summary>
    /// Turns one app group on or off. A group the user never edited gets the full preset (more apps, red dot for slides);
    /// one they changed keeps their choices.
    /// </summary>
    public static void SetEnabled(ProfilesDocument doc, string profileId, bool enabled)
    {
        var existing = doc.Profiles.FirstOrDefault(p => string.Equals(p.Id, profileId, StringComparison.OrdinalIgnoreCase));
        if (enabled && (existing is null || IsUntouchedDefault(existing)))
            UpsertPreset(doc, profileId, enableImmediately: true);
        else if (existing is not null)
            existing.Enabled = enabled;
    }

    private static bool IsUntouchedDefault(AppProfile profile)
    {
        var original = ProfilesDocument.CreateDefaultProfiles().FirstOrDefault(p => p.Id == profile.Id);
        if (original is null)
            return false;
        original.Enabled = profile.Enabled;
        return System.Text.Json.JsonSerializer.Serialize(original) == System.Text.Json.JsonSerializer.Serialize(profile);
    }

    /// <summary>Practice only: the V sign cannot share a profile with two-finger scrolling.</summary>
    public static AppProfile CreateVictoryPracticeProfile()
    {
        var profile = CreateAllGestureCoachSandboxProfile();
        profile.Id = Lessons.VictoryProfile;
        profile.Actions.Remove("twoFingerScroll");
        profile.Actions["victoryHold"] = ProfileActionBinding.Single(ActionType.MediaPlayPause);
        return profile;
    }

    /// <summary>
    /// Built-in dry-run-only practice profile combining all disjoint core gestures so first-time users
    /// can test cursor, click, scroll, slide swipe, volume, and media in Gesture Coach immediately.
    /// Never persisted to profiles.json and never used for live OS dispatch.
    /// </summary>
    public static AppProfile CreateAllGestureCoachSandboxProfile() => new()
    {
        Id = "coach-all",
        Name = "Tập",
        Enabled = true,
        BrowserMediaEnabled = true,
        ProcessNames = [],
        Actions = new Dictionary<string, ProfileActionBinding>(StringComparer.Ordinal)
        {
            ["point"] = ProfileActionBinding.Single(ActionType.MoveCursor),
            ["pinch"] = ProfileActionBinding.Single(ActionType.LeftClick),
            ["twoFingerScroll"] = ProfileActionBinding.Pair(ActionType.ScrollUp, ActionType.ScrollDown),
            ["swipeLeft"] = ProfileActionBinding.Single(ActionType.SlidePrevious),
            ["swipeRight"] = ProfileActionBinding.Single(ActionType.SlideNext),
            ["thumbUp"] = ProfileActionBinding.Single(ActionType.VolumeUp),
            ["thumbDown"] = ProfileActionBinding.Single(ActionType.VolumeDown),
            ["palmHoldMedia"] = ProfileActionBinding.Single(ActionType.MediaPlayPause)
        }
    };
}
