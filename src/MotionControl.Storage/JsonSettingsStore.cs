using System.Text;
using System.Text.Json;
using MotionControl.Core.Contracts;
using MotionControl.Core.Interfaces;
using MotionControl.Core.Services;

namespace MotionControl.Storage;

public sealed class ConfigBundleDto
{
    public int BundleVersion { get; set; } = 1;
    public AppSettings? Settings { get; set; }
    public ProfilesDocument? Profiles { get; set; }
}

public sealed class ShareableProfilePackDto
{
    public int PackVersion { get; set; } = 1;
    public AppProfile? Profile { get; set; }
}

/// <summary>
/// Atomic UTF-8 JSON configuration store with backup recovery, quarantine, future-version protection,
/// and 256 KiB strict import validation (SYS-03, SYS-06, SYS-09, M-09).
/// </summary>
public sealed class JsonSettingsStore : ISettingsStore
{
    private static readonly Encoding Utf8NoBom = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
    private readonly string _baseDirectory;
    private readonly object _ioLock = new();

    public JsonSettingsStore(string? baseDirectory = null)
    {
        _baseDirectory = string.IsNullOrWhiteSpace(baseDirectory)
            ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MotionControlStudio")
            : Path.GetFullPath(baseDirectory);
    }

    public string BaseDirectory => _baseDirectory;
    public string SettingsPath => Path.Combine(_baseDirectory, "settings.json");
    public string ProfilesPath => Path.Combine(_baseDirectory, "profiles.json");

    public StorageLoadResult<AppSettings> LoadSettings()
    {
        lock (_ioLock)
        {
            return LoadWithBackupAndQuarantine(
                SettingsPath,
                createDefault: () => new AppSettings(),
                validate: SettingsValidator.ValidateSettings,
                getSchemaVersion: s => s.SchemaVersion,
                labelVi: "cài đặt chung");
        }
    }

    public StorageLoadResult<ProfilesDocument> LoadProfiles()
    {
        lock (_ioLock)
        {
            return LoadWithBackupAndQuarantine(
                ProfilesPath,
                createDefault: () => new ProfilesDocument(),
                validate: SettingsValidator.ValidateProfiles,
                getSchemaVersion: p => p.SchemaVersion,
                labelVi: "danh sách profile");
        }
    }

    public void SaveSettings(AppSettings settings)
    {
        var check = SettingsValidator.ValidateSettings(settings);
        if (!check.IsValid)
        {
            throw new InvalidOperationException("Cấu hình không hợp lệ: " + string.Join(" ", check.Errors));
        }

        lock (_ioLock)
        {
            EnsureNotOverwritingNewerVersion(SettingsPath);
            AtomicWriteJson(SettingsPath, settings);
        }
    }

    public void SaveProfiles(ProfilesDocument profiles)
    {
        var check = SettingsValidator.ValidateProfiles(profiles);
        if (!check.IsValid)
        {
            throw new InvalidOperationException("Danh sách profile không hợp lệ: " + string.Join(" ", check.Errors));
        }

        lock (_ioLock)
        {
            EnsureNotOverwritingNewerVersion(ProfilesPath);
            AtomicWriteJson(ProfilesPath, profiles);
        }
    }

    public void ExportBundle(string destinationPath, AppSettings settings, ProfilesDocument profiles)
    {
        var sCheck = SettingsValidator.ValidateSettings(settings);
        if (!sCheck.IsValid)
            throw new InvalidOperationException(string.Join(" ", sCheck.Errors));

        var pCheck = SettingsValidator.ValidateProfiles(profiles);
        if (!pCheck.IsValid)
            throw new InvalidOperationException(string.Join(" ", pCheck.Errors));

        var bundle = new ConfigBundleDto
        {
            BundleVersion = 1,
            Settings = settings,
            Profiles = profiles
        };

        var dir = Path.GetDirectoryName(Path.GetFullPath(destinationPath));
        if (!string.IsNullOrEmpty(dir))
            Directory.CreateDirectory(dir);

        AtomicWriteJson(Path.GetFullPath(destinationPath), bundle);
    }

    public (AppSettings Settings, ProfilesDocument Profiles) ImportBundle(string sourcePath, bool isMasterOff)
    {
        if (!isMasterOff)
        {
            throw new InvalidOperationException("Chỉ được phép nhập cấu hình khi ứng dụng đang ở trạng thái TẮT (OFF).");
        }

        var fullPath = Path.GetFullPath(sourcePath);
        var info = new FileInfo(fullPath);
        if (!info.Exists)
        {
            throw new FileNotFoundException("Không tìm thấy tệp cấu hình cần nhập.", fullPath);
        }

        if (info.Length > SettingsValidator.MaxImportBytes)
        {
            throw new InvalidOperationException($"Tệp nhập vượt quá giới hạn an toàn {SettingsValidator.MaxImportBytes / 1024} KiB.");
        }

        var rawJson = File.ReadAllText(fullPath, Encoding.UTF8);
        ConfigBundleDto? bundle;
        try
        {
            bundle = JsonSerializer.Deserialize<ConfigBundleDto>(rawJson, SettingsJsonContext.DefaultOptions);
        }
        catch (JsonException ex)
        {
            throw new InvalidOperationException("Tệp JSON nhập bị hỏng hoặc sai cú pháp.", ex);
        }

        if (bundle is null || bundle.BundleVersion != 1 || bundle.Settings is null || bundle.Profiles is null)
        {
            throw new InvalidOperationException("Phiên bản gói cấu hình không hợp lệ hoặc thiếu mục settings/profiles.");
        }

        // Enforce safe startup default on imported config so importing a file never silently enables auto-start
        bundle.Settings.StartWithWindows = false;

        var sCheck = SettingsValidator.ValidateSettings(bundle.Settings);
        if (!sCheck.IsValid)
        {
            throw new InvalidOperationException("Settings nhập không hợp lệ: " + string.Join(" ", sCheck.Errors));
        }

        var pCheck = SettingsValidator.ValidateProfiles(bundle.Profiles);
        if (!pCheck.IsValid)
        {
            throw new InvalidOperationException("Profiles nhập không hợp lệ: " + string.Join(" ", pCheck.Errors));
        }

        lock (_ioLock)
        {
            Directory.CreateDirectory(_baseDirectory);
            if (File.Exists(SettingsPath))
                File.Copy(SettingsPath, SettingsPath + ".preimport.bak", overwrite: true);
            if (File.Exists(ProfilesPath))
                File.Copy(ProfilesPath, ProfilesPath + ".preimport.bak", overwrite: true);

            AtomicWriteJson(SettingsPath, bundle.Settings);
            AtomicWriteJson(ProfilesPath, bundle.Profiles);
        }

        return (bundle.Settings, bundle.Profiles);
    }

    public const int MaxProfilePackBytes = 64 * 1024;

    public void ExportSingleProfilePack(string destinationPath, AppProfile profile)
    {
        if (string.Equals(profile.Id, "safe", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Không xuất profile hệ thống 'safe'.");

        var tempDoc = new ProfilesDocument { Profiles = [ProfilesDocument.CreateDefaultProfiles()[0], profile.CloneProfile()] };
        var check = SettingsValidator.ValidateProfiles(tempDoc);
        if (!check.IsValid)
            throw new InvalidOperationException(string.Join(" ", check.Errors));

        var pack = new ShareableProfilePackDto { PackVersion = 1, Profile = profile.CloneProfile() };
        pack.Profile.TrustedPaths = null; // Never export machine-local paths in community packs
        AtomicWriteJson(Path.GetFullPath(destinationPath), pack);
    }

    public AppProfile ImportSingleProfilePack(string sourcePath, bool isMasterOff)
    {
        if (!isMasterOff)
            throw new InvalidOperationException("Chỉ được nhập gói .mcsprofile khi ứng dụng đang TẮT (OFF).");

        var fullPath = Path.GetFullPath(sourcePath);
        var info = new FileInfo(fullPath);
        if (!info.Exists)
            throw new FileNotFoundException("Không tìm thấy tệp .mcsprofile.", fullPath);

        if (info.Length > MaxProfilePackBytes)
            throw new InvalidOperationException("Tệp .mcsprofile vượt giới hạn an toàn 64 KiB.");

        var raw = File.ReadAllText(fullPath, Encoding.UTF8);
        var pack = JsonSerializer.Deserialize<ShareableProfilePackDto>(raw, SettingsJsonContext.DefaultOptions);
        if (pack is null || pack.PackVersion != 1 || pack.Profile is null)
            throw new InvalidOperationException("Định dạng gói .mcsprofile không hợp lệ.");

        if (string.Equals(pack.Profile.Id, "safe", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Gói .mcsprofile không được phép ghi đè profile hệ thống 'safe'.");

        // Strip any local trustedPaths and disallow customPoseActions pointing to unknown poses
        pack.Profile.TrustedPaths = null;
        pack.Profile.CustomPoseActions = null;

        var testDoc = new ProfilesDocument
        {
            Profiles = [ProfilesDocument.CreateDefaultProfiles()[0], pack.Profile]
        };
        var check = SettingsValidator.ValidateProfiles(testDoc);
        if (!check.IsValid)
            throw new InvalidOperationException("Gói .mcsprofile vi phạm allowlist an toàn: " + string.Join(" ", check.Errors));

        return pack.Profile;
    }

    private StorageLoadResult<T> LoadWithBackupAndQuarantine<T>(
        string filePath,
        Func<T> createDefault,
        Func<T?, ValidationResult> validate,
        Func<T, int> getSchemaVersion,
        string labelVi)
    {
        Directory.CreateDirectory(_baseDirectory);

        if (!File.Exists(filePath))
        {
            var fresh = createDefault();
            AtomicWriteJson(filePath, fresh);
            return new StorageLoadResult<T>(fresh, false, null);
        }

        if (TryReadSchemaVersion(filePath, out var rawVersion) && rawVersion > 1)
        {
            // Newer version file: do NOT overwrite or quarantine! Run in-memory defaults safely.
            return new StorageLoadResult<T>(
                createDefault(),
                true,
                $"Tệp {labelVi} thuộc phiên bản mới hơn (v{rawVersion}); giữ nguyên tệp gốc và dùng cấu hình mặc định tạm thời.");
        }

        if (TryLoadAndValidate(filePath, validate, out var loaded))
        {
            return new StorageLoadResult<T>(loaded, false, null);
        }

        // Primary file corrupt -> quarantine without deleting user's raw bytes
        var quarantinePath = $"{filePath}.corrupt.{DateTime.UtcNow:yyyyMMddHHmmss}";
        try
        {
            File.Move(filePath, quarantinePath, overwrite: true);
        }
        catch
        {
            // Best-effort quarantine if file is locked
        }

        var backupPath = filePath + ".bak";
        if (File.Exists(backupPath) && TryLoadAndValidate(backupPath, validate, out var fromBackup))
        {
            try { AtomicWriteJson(filePath, fromBackup); } catch { /* non-fatal */ }
            return new StorageLoadResult<T>(
                fromBackup,
                true,
                $"Tệp {labelVi} bị lỗi nên đã tự động khôi phục từ bản sao lưu an toàn.");
        }

        var fallback = createDefault();
        try { AtomicWriteJson(filePath, fallback); } catch { /* non-fatal */ }
        return new StorageLoadResult<T>(
            fallback,
            true,
            $"Tệp {labelVi} bị hỏng và không có bản sao lưu hợp lệ; đã đặt lại mặc định an toàn (Camera OFF).");
    }

    private static bool TryLoadAndValidate<T>(string path, Func<T?, ValidationResult> validate, out T result)
    {
        result = default!;
        try
        {
            var info = new FileInfo(path);
            if (info.Length > SettingsValidator.MaxImportBytes)
                return false;

            var json = File.ReadAllText(path, Encoding.UTF8);
            var parsed = JsonSerializer.Deserialize<T>(json, SettingsJsonContext.DefaultOptions);
            if (parsed is null)
                return false;

            var check = validate(parsed);
            if (!check.IsValid)
                return false;

            result = parsed;
            return true;
        }
        catch
        {
            return false;
        }
    }

    private static bool TryReadSchemaVersion(string path, out int schemaVersion)
    {
        schemaVersion = 0;
        try
        {
            var rawText = File.ReadAllText(path, Encoding.UTF8);
            using var doc = JsonDocument.Parse(rawText);
            if (doc.RootElement.ValueKind == JsonValueKind.Object &&
                doc.RootElement.TryGetProperty("schemaVersion", out var prop) &&
                prop.TryGetInt32(out var v))
            {
                schemaVersion = v;
                return true;
            }
        }
        catch
        {
            // Handled by main validator
        }
        return false;
    }

    private static void EnsureNotOverwritingNewerVersion(string path)
    {
        if (File.Exists(path) && TryReadSchemaVersion(path, out var existingVer) && existingVer > 1)
        {
            throw new InvalidOperationException(
                $"Không ghi đè tệp cấu hình thuộc phiên bản mới hơn (schemaVersion={existingVer}).");
        }
    }

    private static void AtomicWriteJson<T>(string destinationPath, T document)
    {
        var dir = Path.GetDirectoryName(destinationPath)!;
        Directory.CreateDirectory(dir);

        var tempPath = Path.Combine(dir, $"{Path.GetFileName(destinationPath)}.tmp.{Guid.NewGuid():N}");
        var backupPath = destinationPath + ".bak";
        var json = JsonSerializer.Serialize(document, SettingsJsonContext.DefaultOptions);
        var bytes = Utf8NoBom.GetBytes(json);

        try
        {
            using (var fs = new FileStream(tempPath, FileMode.CreateNew, FileAccess.Write, FileShare.None, 4096, FileOptions.WriteThrough))
            {
                fs.Write(bytes, 0, bytes.Length);
                fs.Flush(flushToDisk: true);
            }

            if (File.Exists(destinationPath))
            {
                File.Replace(tempPath, destinationPath, backupPath, ignoreMetadataErrors: true);
            }
            else
            {
                File.Move(tempPath, destinationPath);
            }
        }
        finally
        {
            if (File.Exists(tempPath))
            {
                try { File.Delete(tempPath); } catch { /* ignore */ }
            }
        }
    }
}

internal static class ProfileCloneHelper
{
    public static AppProfile CloneProfile(this AppProfile profile)
    {
        var json = JsonSerializer.Serialize(profile, SettingsJsonContext.DefaultOptions);
        return JsonSerializer.Deserialize<AppProfile>(json, SettingsJsonContext.DefaultOptions)!;
    }
}
