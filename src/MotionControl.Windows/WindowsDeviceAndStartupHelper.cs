using Microsoft.Win32;

namespace MotionControl.Windows;

public sealed record CameraDeviceInfo(int Index, string DisplayName, string? StableId);

/// <summary>
/// Non-streaming camera enumeration via Windows PnP video capture device registry + per-user HKCU startup opt-in.
/// Never opens a webcam stream or requires administrator privileges (docs/01 & docs/07).
/// </summary>
public static class WindowsDeviceAndStartupHelper
{
    private const string RunRegistryKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string AppRunValueName = "MotionControlStudio";

    private static readonly string[] VideoCaptureClassGuids =
    [
        "{e5323777-f976-4f5b-9b55-b94699c46e44}", // KSCATEGORY_VIDEO_CAMERA
        "{65e8773d-8f56-11d0-a3b9-00a0c9223196}"  // KSCATEGORY_CAPTURE
    ];

    public static IReadOnlyList<CameraDeviceInfo> EnumerateCamerasWithoutStreaming()
    {
        var results = new List<CameraDeviceInfo>();
        var seenIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        try
        {
            foreach (var guid in VideoCaptureClassGuids)
            {
                using var classKey = Registry.LocalMachine.OpenSubKey(
                    $@"SYSTEM\CurrentControlSet\Control\DeviceClasses\{guid}");
                if (classKey is null)
                    continue;

                foreach (var subName in classKey.GetSubKeyNames())
                {
                    using var devKey = classKey.OpenSubKey($@"{subName}\#\Device Parameters");
                    var friendly = devKey?.GetValue("FriendlyName") as string;
                    if (string.IsNullOrWhiteSpace(friendly))
                        continue;

                    if (seenIds.Add(friendly.Trim()))
                    {
                        results.Add(new CameraDeviceInfo(results.Count, friendly.Trim(), subName));
                    }
                }
            }
        }
        catch
        {
            // Fallback cleanly if registry enumeration is restricted
        }

        if (results.Count == 0)
        {
            results.Add(new CameraDeviceInfo(0, "Camera mặc định (Index 0)", null));
        }

        return results;
    }

    public static void SetStartWithWindows(bool enabled, string executablePath)
    {
        try
        {
            using var runKey = Registry.CurrentUser.OpenSubKey(RunRegistryKey, writable: true);
            if (runKey is null)
                return;

            if (enabled && !string.IsNullOrWhiteSpace(executablePath))
            {
                runKey.SetValue(AppRunValueName, $"\"{executablePath}\" --tray");
            }
            else
            {
                runKey.DeleteValue(AppRunValueName, throwOnMissingValue: false);
            }
        }
        catch
        {
            // Best-effort per-user startup registration
        }
    }

    public static void RemoveStartupRegistration()
    {
        SetStartWithWindows(false, string.Empty);
    }

    /// <summary>
    /// Lists non-system running user application .exe basenames that currently own a visible main window.
    /// Strictly privacy-safe: never reads MainWindowTitle or document names!
    /// </summary>
    public static IReadOnlyList<string> EnumerateRunningVisibleAppProcessNames()
    {
        var excluded = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "MotionControlStudio.exe", "motion_worker.exe", "ApplicationFrameHost.exe",
            "TextInputHost.exe", "SystemSettings.exe", "ShellExperienceHost.exe",
            "SearchHost.exe", "StartMenuExperienceHost.exe", "Widgets.exe", "Taskmgr.exe"
        };

        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            foreach (var proc in System.Diagnostics.Process.GetProcesses())
            {
                try
                {
                    if (proc.Id == Environment.ProcessId || proc.MainWindowHandle == 0)
                        continue;

                    var exeName = proc.ProcessName.Trim() + ".exe";
                    if (!excluded.Contains(exeName))
                    {
                        names.Add(exeName);
                    }
                }
                catch
                {
                    // Skip inaccessible elevated/system processes
                }
                finally
                {
                    proc.Dispose();
                }
            }
        }
        catch
        {
            // Ignore enumeration restrictions
        }

        return names.OrderBy(n => n, StringComparer.OrdinalIgnoreCase).ToList();
    }

    public const string BrowserNativeHostName = "com.motioncontrolstudio.bridge";

    /// <summary>
    /// Creates non-admin per-user Start Menu (and optional Desktop) .lnk shortcuts using Windows WScript.Shell COM.
    /// </summary>
    public static bool TryCreatePerUserShortcuts(string executablePath, bool includeDesktop, out string statusVi)
    {
        if (string.IsNullOrWhiteSpace(executablePath) || !File.Exists(executablePath))
        {
            statusVi = "Không tìm thấy tệp thực thi MotionControlStudio.exe để tạo lối tắt.";
            return false;
        }

        try
        {
            var startMenuDir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.Programs),
                "Motion Control Studio");
            Directory.CreateDirectory(startMenuDir);

            CreateWindowsShortcut(
                Path.Combine(startMenuDir, "Motion Control Studio.lnk"),
                executablePath,
                "Điều khiển Windows bằng cử chỉ tay qua webcam (100% Offline)");

            if (includeDesktop)
            {
                var desktopDir = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
                if (!string.IsNullOrEmpty(desktopDir))
                {
                    CreateWindowsShortcut(
                        Path.Combine(desktopDir, "Motion Control Studio.lnk"),
                        executablePath,
                        "Điều khiển Windows bằng cử chỉ tay qua webcam (100% Offline)");
                }
            }

            statusVi = includeDesktop
                ? "Đã tạo lối tắt trong Start Menu và ngoài màn hình Desktop (không cần quyền Admin)."
                : "Đã tạo lối tắt trong Windows Start Menu.";
            return true;
        }
        catch (Exception ex)
        {
            statusVi = $"Không thể tạo lối tắt: {ex.Message}";
            return false;
        }
    }

    public static string RemovePerUserShortcutsAndRegistrations()
    {
        RemoveStartupRegistration();
        UnregisterBrowserNativeMessagingHost();

        try
        {
            var startMenuDir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.Programs),
                "Motion Control Studio");
            if (Directory.Exists(startMenuDir))
                Directory.Delete(startMenuDir, recursive: true);

            var desktopLnk = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
                "Motion Control Studio.lnk");
            if (File.Exists(desktopLnk))
                File.Delete(desktopLnk);
        }
        catch
        {
            // Best-effort per-user cleanup
        }

        return "Đã gỡ sạch lối tắt Start Menu, Desktop, tự khởi động và đăng ký tiện ích trình duyệt (vẫn giữ an toàn cấu hình người dùng).";
    }

    /// <summary>
    /// Registers Chrome & Edge Native Messaging Host under HKCU (non-admin, 0 network ports).
    /// </summary>
    public static bool TryRegisterBrowserNativeMessagingHost(
        string storageDirectory,
        string executablePath,
        string extensionId,
        out string statusVi)
    {
        var cleanId = (extensionId ?? string.Empty).Trim().ToLowerInvariant();
        if (cleanId.Length != 32 || !cleanId.All(c => c is >= 'a' and <= 'p'))
        {
            statusVi = "Extension ID phải gồm đúng 32 ký tự chữ cái (a–p) hiển thị tại trang chrome://extensions hoặc edge://extensions.";
            return false;
        }

        try
        {
            var fullExePath = Path.GetFullPath(executablePath);
            if (!File.Exists(fullExePath))
            {
                statusVi = "Không tìm thấy MotionControlStudio.exe tại đường dẫn hiện tại.";
                return false;
            }

            Directory.CreateDirectory(storageDirectory);
            // Remove legacy ASCII .cmd wrapper if present; point Chromium UTF-8 JSON directly to MotionControlStudio.exe!
            var legacyBatPath = Path.Combine(storageDirectory, "mcs-browser-host.cmd");
            if (File.Exists(legacyBatPath))
            {
                try { File.Delete(legacyBatPath); } catch { /* ignore */ }
            }

            var manifestPath = Path.Combine(storageDirectory, "browser-native-host.json");
            var manifestObj = new
            {
                name = BrowserNativeHostName,
                description = "Motion Control Studio Local Native Messaging Bridge (Zero Network Ports, UTF-8 Native EXE)",
                path = fullExePath,
                type = "stdio",
                allowed_origins = new[] { $"chrome-extension://{cleanId}/" }
            };
            var json = System.Text.Json.JsonSerializer.Serialize(
                manifestObj,
                new System.Text.Json.JsonSerializerOptions { WriteIndented = true });
            File.WriteAllText(manifestPath, json, new System.Text.UTF8Encoding(false));

            string[] regRoots =
            [
                $@"Software\Microsoft\Edge\NativeMessagingHosts\{BrowserNativeHostName}",
                $@"Software\Google\Chrome\NativeMessagingHosts\{BrowserNativeHostName}"
            ];

            foreach (var regPath in regRoots)
            {
                using var key = Registry.CurrentUser.CreateSubKey(regPath);
                key?.SetValue(null, manifestPath);
            }

            statusVi = $"Đã đăng ký cầu nối Native Messaging cục bộ cho Extension ID '{cleanId}' trên Edge & Chrome (0 mở cổng mạng).";
            return true;
        }
        catch (Exception ex)
        {
            statusVi = $"Lỗi đăng ký Native Messaging: {ex.Message}";
            return false;
        }
    }

    public static void UnregisterBrowserNativeMessagingHost()
    {
        string[] regRoots =
        [
            $@"Software\Microsoft\Edge\NativeMessagingHosts\{BrowserNativeHostName}",
            $@"Software\Google\Chrome\NativeMessagingHosts\{BrowserNativeHostName}"
        ];

        foreach (var regPath in regRoots)
        {
            try { Registry.CurrentUser.DeleteSubKeyTree(regPath, throwOnMissingSubKey: false); } catch { /* ignore */ }
        }
    }

    private static void CreateWindowsShortcut(string lnkPath, string targetExe, string description)
    {
        var shellType = Type.GetTypeFromProgID("WScript.Shell")
                        ?? throw new PlatformNotSupportedException("WScript.Shell unavailable");
        dynamic shell = Activator.CreateInstance(shellType)!;
        dynamic shortcut = shell.CreateShortcut(lnkPath);
        shortcut.TargetPath = targetExe;
        shortcut.WorkingDirectory = Path.GetDirectoryName(targetExe);
        shortcut.Description = description;
        shortcut.Save();
    }
}
