using System.Text.RegularExpressions;
using MotionControl.Core.Contracts;

namespace MotionControl.Core.Services;

public sealed record ValidationResult(bool IsValid, IReadOnlyList<string> Errors)
{
    public static ValidationResult Success() => new(true, []);
    public static ValidationResult Failure(params string[] errors) => new(false, errors);
}

/// <summary>
/// Validates AppSettings and ProfilesDocument against schema v1 contracts (docs/08_CONTRACTS.md).
/// </summary>
public static partial class SettingsValidator
{
    public const int MaxImportBytes = 256 * 1024;
    public const int MaxProfilesCount = 50;

    private static readonly HashSet<string> AllowedThemes = new(StringComparer.Ordinal) { "system", "light", "dark" };
    private static readonly HashSet<string> AllowedLanguages = new(StringComparer.OrdinalIgnoreCase) { "vi", "en" };
    private static readonly HashSet<string> AllowedQualities = new(StringComparer.Ordinal) { "balanced", "safe" };
    private static readonly HashSet<string> AllowedWorkerEngines = new(StringComparer.OrdinalIgnoreCase) { "auto", "native", "python" };
    private static readonly HashSet<string> AllowedHands = new(StringComparer.Ordinal) { "right", "left" };
    private static readonly HashSet<string> AllowedHudCorners = new(StringComparer.Ordinal)
    {
        "top-right", "top-left", "bottom-right", "bottom-left"
    };
    private static readonly HashSet<string> AllowedHudScales = new(StringComparer.Ordinal)
    {
        "compact", "normal", "large"
    };
    private static readonly HashSet<string> AllowedModifiers = new(StringComparer.Ordinal)
    {
        "Ctrl", "Alt", "Shift", "Win"
    };
    private static readonly HashSet<string> ReservedGestures = new(StringComparer.Ordinal)
    {
        "neutral", "fist"
    };

    private static readonly Dictionary<string, GestureId> GestureNameMap = new(StringComparer.Ordinal)
    {
        ["point"] = GestureId.Point,
        ["pinch"] = GestureId.Pinch,
        ["twoFingerScroll"] = GestureId.TwoFingerScroll,
        ["swipeLeft"] = GestureId.SwipeLeft,
        ["swipeRight"] = GestureId.SwipeRight,
        ["victoryHold"] = GestureId.VictoryHold,
        ["thumbUp"] = GestureId.ThumbUp,
        ["thumbDown"] = GestureId.ThumbDown,
        ["palmHoldMedia"] = GestureId.PalmHoldMedia
    };

    [GeneratedRegex(@"^[A-Za-z0-9._\-]{1,64}$", RegexOptions.CultureInvariant)]
    private static partial Regex SafeIdRegex();

    [GeneratedRegex(@"^[A-Za-z0-9._\- ]+\.(exe|bin)$", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex SafeProcessNameRegex();

    public static bool TryMapGestureKey(string key, out GestureId gestureId) =>
        GestureNameMap.TryGetValue(key, out gestureId);

    public static string? ToGestureKey(GestureId id) =>
        GestureNameMap.FirstOrDefault(kv => kv.Value == id).Key;

    public static ValidationResult ValidateSettings(AppSettings? settings)
    {
        if (settings is null)
        {
            return ValidationResult.Failure("Cấu hình settings rỗng.");
        }

        var errors = new List<string>();
        if (settings.SchemaVersion != 1)
        {
            errors.Add($"Phiên bản schema settings ({settings.SchemaVersion}) không được hỗ trợ.");
        }

        if (!AllowedThemes.Contains(settings.Theme))
        {
            errors.Add("Giá trị theme không hợp lệ.");
        }

        if (string.IsNullOrWhiteSpace(settings.Language) || !AllowedLanguages.Contains(settings.Language))
        {
            errors.Add("Ngôn ngữ giao diện chỉ hỗ trợ 'vi' hoặc 'en'.");
        }

        if (!AllowedQualities.Contains(settings.Quality))
        {
            errors.Add("Chế độ chất lượng phải là 'balanced' hoặc 'safe'.");
        }

        if (!AllowedHands.Contains(settings.PreferredHand))
        {
            errors.Add("Tay thuận phải là 'right' hoặc 'left'.");
        }

        ValidateHotkey(settings.Hotkey, errors);

        if (settings.Camera is null)
        {
            errors.Add("Thiếu cấu hình camera.");
        }
        else
        {
            if (settings.Camera.Index is < 0 or > 32)
                errors.Add("Chỉ số camera nằm ngoài phạm vi [0..32].");
            if (settings.Camera.Width is < 160 or > 1920 || settings.Camera.Height is < 120 or > 1080)
                errors.Add("Độ phân giải camera không hợp lệ.");
            if (settings.Camera.Fps is < 10 or > 20)
                errors.Add("FPS mục tiêu phải nằm trong khoảng [10..20].");
        }

        if (settings.Calibration?.Roi is null)
        {
            errors.Add("Thiếu cấu hình hiệu chỉnh vùng làm việc (ROI).");
        }
        else
        {
            var roi = settings.Calibration.Roi;
            if (!IsFiniteInUnitRange(roi.XMin) || !IsFiniteInUnitRange(roi.XMax) ||
                !IsFiniteInUnitRange(roi.YMin) || !IsFiniteInUnitRange(roi.YMax))
            {
                errors.Add("Tọa độ ROI phải là số hữu hạn trong đoạn [0, 1].");
            }
            else if (roi.XMax - roi.XMin < 0.25 - 1e-6 || roi.YMax - roi.YMin < 0.25 - 1e-6)
            {
                errors.Add("Kích thước ROI tối thiểu phải đạt 0.25 × 0.25.");
            }

            if (!double.IsFinite(settings.Calibration.Sensitivity) ||
                settings.Calibration.Sensitivity is < 0.5 or > 1.5)
            {
                errors.Add("Độ nhạy (sensitivity) phải nằm trong đoạn [0.5, 1.5].");
            }
        }

        if (settings.Privacy is null)
        {
            errors.Add("Thiếu cấu hình quyền riêng tư.");
        }
        else
        {
            if (!AllowedHudCorners.Contains(settings.Privacy.HudCorner))
                errors.Add("Vị trí góc HUD không hợp lệ.");
            if (settings.Privacy.HudScale is not null && !AllowedHudScales.Contains(settings.Privacy.HudScale))
                errors.Add("Kích thước HUD phải là 'compact', 'normal' hoặc 'large'.");
            if (settings.Privacy.IdleOffMinutes is < 1 or > 120)
                errors.Add("Thời gian tự tắt khi nhàn rỗi phải từ 1 đến 120 phút.");
        }

        if (settings.UiTextScale.HasValue &&
            (!double.IsFinite(settings.UiTextScale.Value) || settings.UiTextScale.Value is < 0.90 or > 1.35))
        {
            errors.Add("Tỷ lệ cỡ chữ giao diện phải nằm trong khoảng [0.90, 1.35].");
        }

        if (settings.PinchThreshold.HasValue &&
            (!double.IsFinite(settings.PinchThreshold.Value) || settings.PinchThreshold.Value is < 0.14 or > 0.28))
        {
            errors.Add("Ngưỡng chụm Pinch phải nằm trong khoảng [0.14, 0.28].");
        }

        if (settings.SwipeDistanceThreshold.HasValue &&
            (!double.IsFinite(settings.SwipeDistanceThreshold.Value) || settings.SwipeDistanceThreshold.Value is < 0.16 or > 0.34))
        {
            errors.Add("Ngưỡng quãng đường vuốt (Swipe) phải nằm trong khoảng [0.16, 0.34].");
        }

        if (settings.ScrollSpeedMultiplier.HasValue &&
            (!double.IsFinite(settings.ScrollSpeedMultiplier.Value) || settings.ScrollSpeedMultiplier.Value is < 0.50 or > 2.00))
        {
            errors.Add("Hệ số tốc độ cuộn phải nằm trong khoảng [0.50, 2.00].");
        }

        if (settings.SpotlightRadiusDip.HasValue && settings.SpotlightRadiusDip.Value is < 80 or > 200)
        {
            errors.Add("Bán kính Đèn rọi Spotlight phải nằm trong khoảng [80, 200] DIP.");
        }

        if (settings.WorkerEngine is not null && !AllowedWorkerEngines.Contains(settings.WorkerEngine))
        {
            errors.Add("Bộ máy nhận diện (workerEngine) chỉ chấp nhận 'auto', 'native' hoặc 'python'.");
        }

        if (settings.DefaultProfileId != "safe")
        {
            errors.Add("Profile mặc định cho ứng dụng lạ bắt buộc phải là 'safe'.");
        }

        if (settings.CustomPoses is not null)
        {
            if (settings.CustomPoses.Count > 10)
            {
                errors.Add(Say.It("Chỉ dạy được tối đa 10 kiểu tay.", "You can teach up to 10 poses."));
            }

            foreach (var cp in settings.CustomPoses)
            {
                if (string.IsNullOrWhiteSpace(cp.Id) || !SafeIdRegex().IsMatch(cp.Id) ||
                    cp.CentroidVector is null || cp.CentroidVector.Count != PersonalPoseMatcher.FeatureDimensions ||
                    cp.CentroidVector.Any(v => !double.IsFinite(v)) ||
                    !double.IsFinite(cp.MatchThreshold) || cp.MatchThreshold is < 0.05 or > 0.30)
                {
                    errors.Add($"Định nghĩa tư thế cá nhân '{cp?.Id}' không hợp lệ.");
                }
            }
        }

        return errors.Count == 0 ? ValidationResult.Success() : new ValidationResult(false, errors);
    }

    public static ValidationResult ValidateHotkey(HotkeyConfig? hotkey)
    {
        var errors = new List<string>();
        ValidateHotkey(hotkey, errors);
        return errors.Count == 0 ? ValidationResult.Success() : new ValidationResult(false, errors);
    }

    private static void ValidateHotkey(HotkeyConfig? hotkey, List<string> errors)
    {
        if (hotkey is null || hotkey.Modifiers is null || hotkey.Modifiers.Count == 0)
        {
            errors.Add(Say.It("Phím tắt cần có Ctrl, Alt, Shift hoặc Win đi kèm.", "The shortcut needs Ctrl, Alt, Shift or Win."));
            return;
        }

        if (hotkey.Modifiers.Distinct(StringComparer.Ordinal).Count() != hotkey.Modifiers.Count ||
            hotkey.Modifiers.Any(m => !AllowedModifiers.Contains(m)))
        {
            errors.Add(Say.It("Phím tắt này không dùng được.", "That shortcut cannot be used."));
        }

        if (string.IsNullOrWhiteSpace(hotkey.Key))
        {
            errors.Add(Say.It("Phím tắt còn thiếu một chữ, số hoặc F1 đến F12.", "The shortcut still needs a letter, a number or F1 to F12."));
            return;
        }

        var key = hotkey.Key.Trim().ToUpperInvariant();
        var validKey = (key.Length == 1 && char.IsLetterOrDigit(key[0])) ||
                       (key.StartsWith('F') && int.TryParse(key[1..], out var fn) && fn is >= 1 and <= 12);
        if (!validKey)
        {
            errors.Add(Say.It("Chỉ dùng được chữ, số và F1 đến F12.", "Only letters, numbers and F1 to F12 work."));
        }
    }

    public static ValidationResult ValidateProfiles(ProfilesDocument? doc)
    {
        if (doc is null || doc.Profiles is null)
        {
            return ValidationResult.Failure("Tài liệu profiles rỗng.");
        }

        var errors = new List<string>();
        if (doc.SchemaVersion != 1)
        {
            errors.Add($"Phiên bản schema profiles ({doc.SchemaVersion}) không được hỗ trợ.");
        }

        if (doc.Profiles.Count is 0 or > MaxProfilesCount)
        {
            errors.Add(Say.It($"Danh sách chỉ chứa được {MaxProfilesCount} ứng dụng.", $"The list holds up to {MaxProfilesCount} apps."));
        }

        var seenIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        AppProfile? safeProfile = null;

        foreach (var profile in doc.Profiles)
        {
            if (string.IsNullOrWhiteSpace(profile.Id) || !SafeIdRegex().IsMatch(profile.Id))
            {
                errors.Add($"ID profile '{profile.Id}' không hợp lệ.");
                continue;
            }

            if (!seenIds.Add(profile.Id))
            {
                errors.Add($"Trùng lặp ID profile '{profile.Id}'.");
            }

            if (string.IsNullOrWhiteSpace(profile.Name) || profile.Name.Length > 80)
            {
                errors.Add(Say.It("Tên của mục này trống hoặc dài quá.", "This name is empty or too long."));
            }

            if (string.Equals(profile.Id, "safe", StringComparison.OrdinalIgnoreCase))
            {
                safeProfile = profile;
                if (!profile.Enabled || profile.Actions.Count > 0)
                {
                    errors.Add("Profile 'safe' bắt buộc luôn bật và không được gán hành động OS.");
                }
            }

            foreach (var proc in profile.ProcessNames ?? [])
            {
                if (!SafeProcessNameRegex().IsMatch(proc))
                {
                    errors.Add(Say.It($"\"{proc}\" chưa đúng. Tên tệp phải kết thúc bằng .exe, ví dụ notepad.exe.", $"\"{proc}\" is not right. It must end in .exe, like notepad.exe."));
                }
            }

            if (profile.TrustedPaths is not null)
            {
                foreach (var path in profile.TrustedPaths)
                {
                    if (string.IsNullOrWhiteSpace(path) || path.Length > 260 || path.Contains("..", StringComparison.Ordinal))
                    {
                        errors.Add($"Đường dẫn tin cậy trong profile '{profile.Id}' không hợp lệ.");
                    }
                }
            }

            ValidateProfileBindings(profile, errors);
        }

        if (safeProfile is null)
        {
            errors.Add("Thiếu profile mặc định bắt buộc 'safe'.");
        }

        return errors.Count == 0 ? ValidationResult.Success() : new ValidationResult(false, errors);
    }

    private static void ValidateProfileBindings(AppProfile profile, List<string> errors)
    {
        if (profile.Actions is null)
        {
            errors.Add($"Bảng hành động của profile '{profile.Id}' bị null.");
            return;
        }

        var hasTwoFingerScroll = profile.Actions.ContainsKey("twoFingerScroll");
        var hasVictoryHold = profile.Actions.ContainsKey("victoryHold");
        if (hasTwoFingerScroll && hasVictoryHold)
        {
            errors.Add(Say.It("Hai ngón và chữ V trông giống nhau, chỉ dùng được một trong hai (twoFingerScroll, victoryHold).", "Two fingers and the V look alike, so use only one (twoFingerScroll, victoryHold)."));
        }

        var browserMediaOptIn = profile.BrowserMediaEnabled == true;
        if (string.Equals(profile.Id, "browser", StringComparison.OrdinalIgnoreCase) && !browserMediaOptIn)
        {
            if (profile.Actions.ContainsKey("palmHoldMedia"))
            {
                errors.Add("Cử chỉ 'palmHoldMedia' chỉ được phép khi bật tùy chọn media cho trình duyệt (browserMediaEnabled=true).");
            }
        }

        foreach (var (gestureKey, binding) in profile.Actions)
        {
            if (ReservedGestures.Contains(gestureKey))
            {
                errors.Add($"Cử chỉ khóa an toàn '{gestureKey}' không được phép gán hành động.");
                continue;
            }

            if (!GestureNameMap.TryGetValue(gestureKey, out var gestureId))
            {
                errors.Add($"Cử chỉ '{gestureKey}' trong profile '{profile.Id}' không tồn tại.");
                continue;
            }

            if (!IsCompatibleBinding(gestureId, binding, browserMediaOptIn))
            {
                errors.Add(Say.It($"Động tác \"{gestureKey}\" không làm được việc này.", $"\"{gestureKey}\" cannot do that."));
            }
        }

        if (profile.CustomPoseActions is not null)
        {
            foreach (var (poseId, act) in profile.CustomPoseActions)
            {
                if (string.IsNullOrWhiteSpace(poseId) || !SafeIdRegex().IsMatch(poseId))
                {
                    errors.Add($"ID tư thế cá nhân '{poseId}' trong profile '{profile.Id}' không hợp lệ.");
                }

                if (act is ActionType.MoveCursor or ActionType.LeftClick or ActionType.SafeDragStart or ActionType.SafeDragEnd or ActionType.LaserPointer or ActionType.SpotlightPointer)
                {
                    errors.Add($"Tư thế cá nhân '{poseId}' chỉ được gán cho các hành động rời rạc an toàn (Slide/Media/Volume/Scroll/Zoom).");
                }
            }
        }
    }

    public static bool IsCompatibleBinding(GestureId gesture, ProfileActionBinding binding, bool browserMediaOptIn)
    {
        if (gesture == GestureId.TwoFingerScroll)
        {
            return binding.IsDirectionalPair &&
                   binding.Primary == ActionType.ScrollUp &&
                   binding.Secondary == ActionType.ScrollDown;
        }

        if (binding.IsDirectionalPair)
        {
            return false;
        }

        var action = binding.Primary;
        if (action == ActionType.NoAction)
        {
            return true;
        }

        return gesture switch
        {
            GestureId.Point => action == ActionType.MoveCursor,
            GestureId.Pinch => action is ActionType.LeftClick or ActionType.RightClick or ActionType.DoubleClick,
            GestureId.SwipeLeft => action is ActionType.MediaPrevious or ActionType.SlidePrevious,
            GestureId.SwipeRight => action is ActionType.MediaNext or ActionType.SlideNext,
            GestureId.VictoryHold => action is ActionType.MediaPlayPause or ActionType.RightClick or ActionType.DoubleClick,
            GestureId.ThumbUp => action is ActionType.VolumeUp or ActionType.MediaNext or ActionType.RightClick,
            GestureId.ThumbDown => action is ActionType.VolumeDown or ActionType.MediaPrevious or ActionType.DoubleClick,
            GestureId.PalmHoldMedia => browserMediaOptIn && action == ActionType.MediaPlayPause,
            _ => false
        };
    }

    private static bool IsFiniteInUnitRange(double v) => double.IsFinite(v) && v >= 0.0 && v <= 1.0;
}
