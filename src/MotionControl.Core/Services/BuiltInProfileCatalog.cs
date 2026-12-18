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
            "Trình chiếu & Giảng dạy (PowerPoint / WPS / Impress)",
            "Vuốt trái/phải chuyển slide từ xa + tùy chọn Tia Laser chỉ biểu đồ không lộ chuột.",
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
            "Xem Phim Từ Xa Trên Sofa (VLC / PotPlayer / Media Player)",
            "Giữ chữ V Phát/Dừng, Vuốt qua bài, Ngón cái tăng/giảm âm lượng từ khoảng cách 2 mét.",
            () => new AppProfile
            {
                Id = "sofa-video",
                Name = "Xem phim Sofa",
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
            "Nghe Nhạc Rảnh Tay (Spotify / Apple Music / Foobar / AIMP)",
            "Điều khiển nhạc và âm lượng nhanh không cần chuyển cửa sổ.",
            () => new AppProfile
            {
                Id = "media",
                Name = "Nhạc",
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
            "Đọc Web & Tài Liệu PDF (Chrome / Edge / Firefox / Acrobat / Sumatra)",
            "Cuộn 2 ngón mượt mà, di chuột bộ lọc 1-Euro và tùy chọn Media không trùng cuộn.",
            () => new AppProfile
            {
                Id = "browser",
                Name = "Trình duyệt / PDF",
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
            "Đọc Sách Ebook Rảnh Tay (Kindle / Calibre Viewer)",
            "Vuốt nhẹ trái/phải để lật trang sách khi đang uống trà hoặc ghi chép.",
            () => new AppProfile
            {
                Id = "ebook-reader",
                Name = "Đọc Ebook",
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
            "Duyệt Ảnh & Thiết Kế (Windows Photos / Lightroom / Figma / XnView)",
            "Vuốt chuyển ảnh trước/sau nhanh chóng và cuộn danh sách.",
            () => new AppProfile
            {
                Id = "creator-photo",
                Name = "Duyệt Ảnh & Thiết kế",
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
            "Quay Video & Studio An Toàn (OBS Studio)",
            "Chỉ cho phép cuộn và chỉnh âm lượng an toàn — không click nhầm nút Dừng quay.",
            () => new AppProfile
            {
                Id = "obs-safe",
                Name = "OBS Studio (An toàn)",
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
            "Màn Hình Desktop & File Explorer",
            "Di chuột chính xác bằng bộ lọc 1-Euro, Click chống trượt tâm và Cuộn thư mục.",
            () => new AppProfile
            {
                Id = "desktop",
                Name = "Desktop",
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
                return "Đã bật gói 'Thuyết trình & Giảng dạy' (Slide + Tia Laser + PDF/Web). Nhấn phím tắt tổng để bắt đầu.";

            case "sofa":
                UpsertPreset(doc, "sofa-video", enableImmediately: true);
                UpsertPreset(doc, "media", enableImmediately: true);
                UpsertPreset(doc, "browser", enableImmediately: true);
                var browser = doc.Profiles.First(p => p.Id == "browser");
                browser.SetBrowserMediaOptIn(true);
                return "Đã bật gói 'Giải trí Sofa & Âm nhạc từ xa' (VLC/PotPlayer + Spotify + Media Trình duyệt).";

            case "reader":
            default:
                UpsertPreset(doc, "browser", enableImmediately: true);
                UpsertPreset(doc, "ebook-reader", enableImmediately: true);
                UpsertPreset(doc, "desktop", enableImmediately: true);
                return "Đã bật gói 'Đọc Web, PDF, Ebook & Điều khiển Chuột 1-Euro'.";
        }
    }

    /// <summary>
    /// Built-in dry-run-only practice profile combining all disjoint core gestures so first-time users
    /// can test cursor, click, scroll, slide swipe, volume, and media in Gesture Coach immediately.
    /// Never persisted to profiles.json and never used for live OS dispatch.
    /// </summary>
    public static AppProfile CreateAllGestureCoachSandboxProfile() => new()
    {
        Id = "coach-all",
        Name = "Phòng tập tổng hợp (Mọi cử chỉ)",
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
