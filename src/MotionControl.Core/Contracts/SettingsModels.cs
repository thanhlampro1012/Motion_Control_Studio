using System.Text.Json;
using System.Text.Json.Serialization;

namespace MotionControl.Core.Contracts;

public sealed class AppSettings
{
    [JsonPropertyName("schemaVersion")]
    public int SchemaVersion { get; set; } = 1;

    [JsonPropertyName("language")]
    public string Language { get; set; } = "vi";

    [JsonPropertyName("theme")]
    public string Theme { get; set; } = "system";

    [JsonPropertyName("hotkey")]
    public HotkeyConfig Hotkey { get; set; } = new();

    [JsonPropertyName("startWithWindows")]
    public bool StartWithWindows { get; set; } = false;

    [JsonPropertyName("camera")]
    public CameraSettings Camera { get; set; } = new();

    [JsonPropertyName("quality")]
    public string Quality { get; set; } = "balanced";

    [JsonPropertyName("preferredHand")]
    public string PreferredHand { get; set; } = "right";

    [JsonPropertyName("mirror")]
    public bool Mirror { get; set; } = true;

    [JsonPropertyName("calibration")]
    public CalibrationSettings Calibration { get; set; } = new();

    [JsonPropertyName("privacy")]
    public PrivacySettings Privacy { get; set; } = new();

    [JsonPropertyName("defaultProfileId")]
    public string DefaultProfileId { get; set; } = "safe";

    [JsonPropertyName("excludeFullscreenUnknown")]
    public bool ExcludeFullscreenUnknown { get; set; } = true;

    [JsonPropertyName("useOneEuroFilter")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? UseOneEuroFilter { get; set; }

    [JsonPropertyName("precisionPinchAssist")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? PrecisionPinchAssist { get; set; }

    [JsonPropertyName("customPoses")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<PersonalPoseDefinition>? CustomPoses { get; set; }

    [JsonPropertyName("enableTwoHandGestures")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? EnableTwoHandGestures { get; set; }

    [JsonPropertyName("enableLowLightBoost")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? EnableLowLightBoost { get; set; }

    [JsonPropertyName("enableBrowserExtensionBridge")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? EnableBrowserExtensionBridge { get; set; }

    [JsonPropertyName("uiTextScale")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public double? UiTextScale { get; set; }

    [JsonPropertyName("reducedMotion")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? ReducedMotion { get; set; }

    [JsonPropertyName("keyboardAutoPauseEnabled")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? KeyboardAutoPauseEnabled { get; set; }

    [JsonPropertyName("pinchThreshold")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public double? PinchThreshold { get; set; }

    [JsonPropertyName("swipeDistanceThreshold")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public double? SwipeDistanceThreshold { get; set; }

    [JsonPropertyName("scrollSpeedMultiplier")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public double? ScrollSpeedMultiplier { get; set; }

    [JsonPropertyName("spotlightRadiusDip")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? SpotlightRadiusDip { get; set; }

    [JsonPropertyName("soundFeedbackEnabled")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? SoundFeedbackEnabled { get; set; }

    [JsonPropertyName("autoBatterySaverEnabled")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? AutoBatterySaverEnabled { get; set; }

    [JsonPropertyName("workerEngine")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? WorkerEngine { get; set; }

    [JsonPropertyName("practice")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public PracticeRecord? Practice { get; set; }

    public AppSettings Clone()
    {
        var json = JsonSerializer.Serialize(this, SettingsJsonContext.DefaultOptions);
        return JsonSerializer.Deserialize<AppSettings>(json, SettingsJsonContext.DefaultOptions) ?? new AppSettings();
    }
}

/// <summary>What the person has learned so far: finished lessons and their best firefly round.</summary>
public sealed class PracticeRecord
{
    [JsonPropertyName("learned")]
    public List<string> Learned { get; set; } = [];

    [JsonPropertyName("bestFireflies")]
    public int BestFireflies { get; set; }
}

public sealed class HotkeyConfig
{
    [JsonPropertyName("modifiers")]
    public List<string> Modifiers { get; set; } = ["Ctrl", "Alt"];

    [JsonPropertyName("key")]
    public string Key { get; set; } = "M";

    public string ToDisplayString() => string.Join(" + ", Modifiers.Concat([Key]));
}

public sealed class CameraSettings
{
    [JsonPropertyName("stableId")]
    public string? StableId { get; set; }

    [JsonPropertyName("index")]
    public int Index { get; set; } = 0;

    [JsonPropertyName("width")]
    public int Width { get; set; } = 640;

    [JsonPropertyName("height")]
    public int Height { get; set; } = 480;

    [JsonPropertyName("fps")]
    public int Fps { get; set; } = 15;
}

public sealed class CalibrationSettings
{
    [JsonPropertyName("completed")]
    public bool Completed { get; set; } = false;

    [JsonPropertyName("monitorId")]
    public string? MonitorId { get; set; }

    [JsonPropertyName("roi")]
    public RoiBounds Roi { get; set; } = new();

    [JsonPropertyName("sensitivity")]
    public double Sensitivity { get; set; } = 1.0;
}

public sealed class RoiBounds
{
    [JsonPropertyName("xMin")]
    public double XMin { get; set; } = 0.15;

    [JsonPropertyName("yMin")]
    public double YMin { get; set; } = 0.15;

    [JsonPropertyName("xMax")]
    public double XMax { get; set; } = 0.85;

    [JsonPropertyName("yMax")]
    public double YMax { get; set; } = 0.85;
}

public sealed class PrivacySettings
{
    [JsonPropertyName("idleOffEnabled")]
    public bool IdleOffEnabled { get; set; } = false;

    [JsonPropertyName("idleOffMinutes")]
    public int IdleOffMinutes { get; set; } = 5;

    [JsonPropertyName("hudCorner")]
    public string HudCorner { get; set; } = "top-right";

    [JsonPropertyName("showActionFeedback")]
    public bool ShowActionFeedback { get; set; } = true;

    [JsonPropertyName("trayLeftClickToggles")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? TrayLeftClickToggles { get; set; }

    [JsonPropertyName("hudScale")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? HudScale { get; set; }
}

public sealed class ProfilesDocument
{
    [JsonPropertyName("schemaVersion")]
    public int SchemaVersion { get; set; } = 1;

    [JsonPropertyName("profiles")]
    public List<AppProfile> Profiles { get; set; } = CreateDefaultProfiles();

    public ProfilesDocument Clone()
    {
        var json = JsonSerializer.Serialize(this, SettingsJsonContext.DefaultOptions);
        return JsonSerializer.Deserialize<ProfilesDocument>(json, SettingsJsonContext.DefaultOptions) ?? new ProfilesDocument();
    }

    public static List<AppProfile> CreateDefaultProfiles() =>
    [
        new AppProfile
        {
            Id = "safe",
            Name = "An toàn",
            Enabled = true,
            ProcessNames = [],
            Actions = new Dictionary<string, ProfileActionBinding>(StringComparer.Ordinal)
        },
        new AppProfile
        {
            Id = "desktop",
            Name = "Desktop",
            Enabled = false,
            ProcessNames = ["explorer.exe"],
            Actions = new Dictionary<string, ProfileActionBinding>(StringComparer.Ordinal)
            {
                ["point"] = ProfileActionBinding.Single(ActionType.MoveCursor),
                ["pinch"] = ProfileActionBinding.Single(ActionType.LeftClick),
                ["twoFingerScroll"] = ProfileActionBinding.Pair(ActionType.ScrollUp, ActionType.ScrollDown)
            }
        },
        new AppProfile
        {
            Id = "browser",
            Name = "Trình duyệt / PDF",
            Enabled = false,
            ProcessNames = ["chrome.exe", "msedge.exe", "firefox.exe", "acrord32.exe", "acrobat.exe"],
            Actions = new Dictionary<string, ProfileActionBinding>(StringComparer.Ordinal)
            {
                ["point"] = ProfileActionBinding.Single(ActionType.MoveCursor),
                ["pinch"] = ProfileActionBinding.Single(ActionType.LeftClick),
                ["twoFingerScroll"] = ProfileActionBinding.Pair(ActionType.ScrollUp, ActionType.ScrollDown)
            },
            BrowserMediaEnabled = false
        },
        new AppProfile
        {
            Id = "media",
            Name = "Nhạc",
            Enabled = false,
            ProcessNames = ["spotify.exe"],
            Actions = new Dictionary<string, ProfileActionBinding>(StringComparer.Ordinal)
            {
                ["swipeLeft"] = ProfileActionBinding.Single(ActionType.MediaPrevious),
                ["swipeRight"] = ProfileActionBinding.Single(ActionType.MediaNext),
                ["victoryHold"] = ProfileActionBinding.Single(ActionType.MediaPlayPause),
                ["thumbUp"] = ProfileActionBinding.Single(ActionType.VolumeUp),
                ["thumbDown"] = ProfileActionBinding.Single(ActionType.VolumeDown)
            }
        },
        new AppProfile
        {
            Id = "presentation",
            Name = "Trình chiếu",
            Enabled = false,
            ProcessNames = ["powerpnt.exe"],
            Actions = new Dictionary<string, ProfileActionBinding>(StringComparer.Ordinal)
            {
                ["swipeLeft"] = ProfileActionBinding.Single(ActionType.SlidePrevious),
                ["swipeRight"] = ProfileActionBinding.Single(ActionType.SlideNext)
            }
        }
    ];
}

public sealed class AppProfile
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = string.Empty;

    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    [JsonPropertyName("enabled")]
    public bool Enabled { get; set; }

    [JsonPropertyName("processNames")]
    public List<string> ProcessNames { get; set; } = [];

    [JsonPropertyName("trustedPaths")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<string>? TrustedPaths { get; set; }

    [JsonPropertyName("actions")]
    public Dictionary<string, ProfileActionBinding> Actions { get; set; } = new(StringComparer.Ordinal);

    [JsonPropertyName("browserMediaEnabled")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? BrowserMediaEnabled { get; set; }

    [JsonPropertyName("allowSafeTimedDrag")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? AllowSafeTimedDrag { get; set; }

    [JsonPropertyName("enablePresentationLaser")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? EnablePresentationLaser { get; set; }

    [JsonPropertyName("presentationPointerMode")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? PresentationPointerMode { get; set; }

    [JsonPropertyName("allowTwoHandZoom")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? AllowTwoHandZoom { get; set; }

    [JsonPropertyName("customPoseActions")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Dictionary<string, ActionType>? CustomPoseActions { get; set; }

    /// <summary>
    /// Applies or removes the explicit opt-in browser global media template per docs/08_CONTRACTS.md.
    /// </summary>
    public void SetBrowserMediaOptIn(bool enabled)
    {
        BrowserMediaEnabled = enabled;
        if (enabled)
        {
            Actions.Remove("victoryHold"); // Disjoint from twoFingerScroll
            Actions["swipeLeft"] = ProfileActionBinding.Single(ActionType.MediaPrevious);
            Actions["swipeRight"] = ProfileActionBinding.Single(ActionType.MediaNext);
            Actions["thumbUp"] = ProfileActionBinding.Single(ActionType.VolumeUp);
            Actions["thumbDown"] = ProfileActionBinding.Single(ActionType.VolumeDown);
            Actions["palmHoldMedia"] = ProfileActionBinding.Single(ActionType.MediaPlayPause);
        }
        else
        {
            Actions.Remove("swipeLeft");
            Actions.Remove("swipeRight");
            Actions.Remove("thumbUp");
            Actions.Remove("thumbDown");
            Actions.Remove("palmHoldMedia");
        }
    }
}

[JsonConverter(typeof(ProfileActionBindingJsonConverter))]
public sealed record ProfileActionBinding(ActionType Primary, ActionType? Secondary = null)
{
    public bool IsDirectionalPair => Secondary.HasValue;
    public static ProfileActionBinding Single(ActionType action) => new(action, null);
    public static ProfileActionBinding Pair(ActionType upOrFirst, ActionType downOrSecond) => new(upOrFirst, downOrSecond);
}

public sealed class ProfileActionBindingJsonConverter : JsonConverter<ProfileActionBinding>
{
    public override ProfileActionBinding Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.String)
        {
            var raw = reader.GetString();
            if (!Enum.TryParse<ActionType>(raw, ignoreCase: false, out var single))
            {
                throw new JsonException($"Action '{raw}' is not in the typed allowlist.");
            }
            return ProfileActionBinding.Single(single);
        }

        if (reader.TokenType == JsonTokenType.StartArray)
        {
            var items = new List<ActionType>(2);
            while (reader.Read() && reader.TokenType != JsonTokenType.EndArray)
            {
                if (reader.TokenType != JsonTokenType.String)
                {
                    throw new JsonException("Directional action binding must contain action strings.");
                }
                var raw = reader.GetString();
                if (!Enum.TryParse<ActionType>(raw, ignoreCase: false, out var parsed))
                {
                    throw new JsonException($"Action '{raw}' is not in the typed allowlist.");
                }
                items.Add(parsed);
            }

            if (items.Count != 2)
            {
                throw new JsonException("Directional action array must contain exactly 2 typed actions.");
            }
            return ProfileActionBinding.Pair(items[0], items[1]);
        }

        throw new JsonException("Invalid action binding JSON token.");
    }

    public override void Write(Utf8JsonWriter writer, ProfileActionBinding value, JsonSerializerOptions options)
    {
        if (value.Secondary.HasValue)
        {
            writer.WriteStartArray();
            writer.WriteStringValue(value.Primary.ToString());
            writer.WriteStringValue(value.Secondary.Value.ToString());
            writer.WriteEndArray();
        }
        else
        {
            writer.WriteStringValue(value.Primary.ToString());
        }
    }
}

public static class SettingsJsonContext
{
    public static readonly JsonSerializerOptions DefaultOptions = new()
    {
        WriteIndented = true,
        AllowTrailingCommas = false,
        ReadCommentHandling = JsonCommentHandling.Disallow
    };
}

/// <summary>
/// Normalized 15-feature geometric signature for an on-device Few-Shot Personal Pose (0 images stored).
/// </summary>
public sealed class PersonalPoseDefinition
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = string.Empty;

    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    [JsonPropertyName("centroidVector")]
    public List<double> CentroidVector { get; set; } = [];

    [JsonPropertyName("matchThreshold")]
    public double MatchThreshold { get; set; } = 0.14;
}
