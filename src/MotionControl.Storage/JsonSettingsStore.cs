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
                labelVi: Say.It("cài đặt", "settings"));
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
                labelVi: Say.It("ứng dụng", "app list"));
        }
    }

    public void SaveSettings(AppSettings settings)
    {
        var check = SettingsValidator.ValidateSettings(settings);
        if (!check.IsValid)
        {
            throw new InvalidOperationException(Say.It("Cài đặt chưa đúng. ", "These settings are not valid. ") + string.Join(" ", check.Errors));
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
            throw new InvalidOperationException(Say.It("Danh sách ứng dụng chưa đúng. ", "The app list is not valid. ") + string.Join(" ", check.Errors));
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
            throw new InvalidOperationException(Say.It("Tắt camera trước khi nạp.", "Turn the camera off first."));
        }

        var fullPath = Path.GetFullPath(sourcePath);
        var info = new FileInfo(fullPath);
        if (!info.Exists)
        {
            throw new FileNotFoundException(Say.It("Không thấy tệp này.", "File not found."), fullPath);
        }

        if (info.Length > SettingsValidator.MaxImportBytes)
        {
            throw new InvalidOperationException(Say.It("Tệp này lớn quá, chắc không phải của Motion Control.", "This file is too big to be ours."));
        }

        var rawJson = File.ReadAllText(fullPath, Encoding.UTF8);
        ConfigBundleDto? bundle;
        try
        {
            bundle = JsonSerializer.Deserialize<ConfigBundleDto>(rawJson, SettingsJsonContext.DefaultOptions);
        }
        catch (JsonException ex)
        {
            throw new InvalidOperationException(Say.It("Tệp này bị hỏng.", "This file is damaged."), ex);
        }

        if (bundle is null || bundle.BundleVersion != 1 || bundle.Settings is null || bundle.Profiles is null)
        {
            throw new InvalidOperationException(Say.It("Đây không phải tệp cài đặt của Motion Control.", "This is not a Motion Control settings file."));
        }

        // Enforce safe startup default on imported config so importing a file never silently enables auto-start
        bundle.Settings.StartWithWindows = false;

        var sCheck = SettingsValidator.ValidateSettings(bundle.Settings);
        if (!sCheck.IsValid)
        {
            throw new InvalidOperationException(Say.It("Cài đặt trong tệp chưa đúng. ", "The settings in this file are not valid. ") + string.Join(" ", sCheck.Errors));
        }

        var pCheck = SettingsValidator.ValidateProfiles(bundle.Profiles);
        if (!pCheck.IsValid)
        {
            throw new InvalidOperationException(Say.It("Danh sách ứng dụng trong tệp chưa đúng. ", "The app list in this file is not valid. ") + string.Join(" ", pCheck.Errors));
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
            throw new InvalidOperationException(Say.It("Mục này không gửi đi được.", "This one cannot be shared."));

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
            throw new InvalidOperationException(Say.It("Tắt camera trước khi nạp.", "Turn the camera off first."));

        var fullPath = Path.GetFullPath(sourcePath);
        var info = new FileInfo(fullPath);
        if (!info.Exists)
            throw new FileNotFoundException(Say.It("Không thấy tệp này.", "File not found."), fullPath);

        if (info.Length > MaxProfilePackBytes)
            throw new InvalidOperationException(Say.It("Tệp này lớn quá, chắc không phải của Motion Control.", "This file is too big to be ours."));

        var raw = File.ReadAllText(fullPath, Encoding.UTF8);
        var pack = JsonSerializer.Deserialize<ShareableProfilePackDto>(raw, SettingsJsonContext.DefaultOptions);
        if (pack is null || pack.PackVersion != 1 || pack.Profile is null)
            throw new InvalidOperationException(Say.It("Đây không phải tệp ứng dụng của Motion Control.", "This is not a Motion Control app file."));

        if (string.Equals(pack.Profile.Id, "safe", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException(Say.It("Tệp này muốn sửa phần bảo vệ nên không nhận.", "This file tries to change a protected part, so it was refused."));

        // Strip any local trustedPaths and disallow customPoseActions pointing to unknown poses
        pack.Profile.TrustedPaths = null;
        pack.Profile.CustomPoseActions = null;

        var testDoc = new ProfilesDocument
        {
            Profiles = [ProfilesDocument.CreateDefaultProfiles()[0], pack.Profile]
        };
        var check = SettingsValidator.ValidateProfiles(testDoc);
        if (!check.IsValid)
            throw new InvalidOperationException(Say.It("Tệp này có việc không được phép. ", "This file asks for something that is not allowed. ") + string.Join(" ", check.Errors));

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
                Say.It($"Tệp {labelVi} đến từ bản mới hơn (v{rawVersion}). Tệp vẫn nguyên, tạm dùng cài đặt ban đầu.", $"Your {labelVi} file is from a newer version (v{rawVersion}). It is untouched; defaults are used for now."));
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
                Say.It($"Tệp {labelVi} bị lỗi, đã lấy lại từ bản dự phòng.", $"Your {labelVi} file was damaged and has been restored from its backup."));
        }

        var fallback = createDefault();
        try { AtomicWriteJson(filePath, fallback); } catch { /* non-fatal */ }
        return new StorageLoadResult<T>(
            fallback,
            true,
            Say.It($"Tệp {labelVi} bị hỏng và không có bản dự phòng nên đã về ban đầu.", $"Your {labelVi} file was damaged with no backup, so it was reset."));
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
                Say.It($"Tệp đang có đến từ bản mới hơn (v{existingVer}) nên không ghi đè.", $"The existing file is from a newer version (v{existingVer}), so it was not overwritten."));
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
