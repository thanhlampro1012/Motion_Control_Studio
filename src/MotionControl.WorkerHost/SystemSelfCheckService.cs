using System.Security.Cryptography;
using System.Text.Json;

namespace MotionControl.WorkerHost;

public sealed record SelfCheckItem(string NameVi, bool Passed, string DetailVi);

public sealed record SelfCheckReport(bool AllCriticalPassed, IReadOnlyList<SelfCheckItem> Items)
{
    public string ToSummaryTextVi() =>
        string.Join(Environment.NewLine, Items.Select(i => $"{(i.Passed ? "[OK]" : "[CẦN LƯU Ý]")} {i.NameVi}: {i.DetailVi}"));
}

/// <summary>
/// 100% offline, non-streaming system health verifier checking worker bundle, SHA-256 model integrity,
/// and local appdata write access without opening any webcam.
/// </summary>
public static class SystemSelfCheckService
{
    public static SelfCheckReport RunOfflineHealthCheck(
        string storageDirectory,
        bool isHotkeyRegistered,
        string hotkeyLabel,
        int detectedCameraCount,
        int detectedMonitorCount,
        string? baseDirectoryOverride = null)
    {
        var items = new List<SelfCheckItem>();
        var allCriticalOk = true;

        // 1. Storage write permission check
        try
        {
            Directory.CreateDirectory(storageDirectory);
            var probe = Path.Combine(storageDirectory, $".write-probe-{Guid.NewGuid():N}");
            File.WriteAllText(probe, "ok");
            File.Delete(probe);
            items.Add(new SelfCheckItem("Lưu trữ cấu hình (%LOCALAPPDATA%)", true, "Đọc/ghi nguyên tử hoạt động bình thường."));
        }
        catch (Exception ex)
        {
            allCriticalOk = false;
            items.Add(new SelfCheckItem("Lưu trữ cấu hình (%LOCALAPPDATA%)", false, $"Không thể ghi thư mục dữ liệu: {ex.Message}"));
        }

        // 2. Worker executable locator
        WorkerLaunchSpec? spec = null;
        try
        {
            spec = WorkerExecutableLocator.ResolveDefault(baseDirectoryOverride);
            items.Add(new SelfCheckItem("Gói tiến trình nhận diện (Worker)", true, $"Sẵn sàng ({Path.GetFileName(spec.ExecutablePath)})."));
        }
        catch (Exception ex)
        {
            allCriticalOk = false;
            items.Add(new SelfCheckItem("Gói tiến trình nhận diện (Worker)", false, ex.Message));
        }

        // 3. Model manifest + SHA-256 integrity check
        try
        {
            var manifestPath = FindModelManifestPath(spec, baseDirectoryOverride);
            if (manifestPath is null)
            {
                allCriticalOk = false;
                items.Add(new SelfCheckItem("Mô hình AI (hand_landmarker.task)", false, "Không tìm thấy tệp manifest.json của mô hình."));
            }
            else
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(manifestPath));
                var modelFile = doc.RootElement.GetProperty("modelFile").GetString() ?? "hand_landmarker.task";
                var expectedSha = (doc.RootElement.GetProperty("sha256").GetString() ?? string.Empty).Trim().ToLowerInvariant();
                var modelFullPath = Path.Combine(Path.GetDirectoryName(manifestPath)!, modelFile);

                if (!File.Exists(modelFullPath))
                {
                    allCriticalOk = false;
                    items.Add(new SelfCheckItem("Mô hình AI (hand_landmarker.task)", false, "Thiếu tệp mô hình đi kèm gói ứng dụng."));
                }
                else
                {
                    using var stream = File.OpenRead(modelFullPath);
                    var actualSha = Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant();
                    if (actualSha == expectedSha)
                    {
                        var sizeMiB = stream.Length / (1024.0 * 1024.0);
                        items.Add(new SelfCheckItem("Mô hình AI (hand_landmarker.task)", true, $"Khớp mã băm SHA-256 ({sizeMiB:F2} MiB · Offline CPU)."));
                    }
                    else
                    {
                        allCriticalOk = false;
                        items.Add(new SelfCheckItem("Mô hình AI (hand_landmarker.task)", false, "Sai mã băm SHA-256! Vui lòng giải nén lại gói cài đặt gốc."));
                    }
                }
            }
        }
        catch (Exception ex)
        {
            allCriticalOk = false;
            items.Add(new SelfCheckItem("Mô hình AI (hand_landmarker.task)", false, $"Lỗi kiểm tra mô hình: {ex.Message}"));
        }

        // 4. Master Hotkey status
        items.Add(isHotkeyRegistered
            ? new SelfCheckItem("Phím tắt tổng duy nhất", true, $"Đã đăng ký '{hotkeyLabel}'.")
            : new SelfCheckItem("Phím tắt tổng duy nhất", false, $"Phím '{hotkeyLabel}' đang trùng với ứng dụng khác — hãy đổi phím tắt hoặc bật từ khay hệ thống."));

        // 5. Camera PnP enumeration (non-streaming)
        items.Add(detectedCameraCount > 0
            ? new SelfCheckItem("Thiết bị Camera (liệt kê không mở luồng)", true, $"Phát hiện {detectedCameraCount} mục thiết bị video.")
            : new SelfCheckItem("Thiết bị Camera (liệt kê không mở luồng)", false, "Chưa thấy webcam kết nối."));

        // 6. Display work area
        items.Add(new SelfCheckItem("Màn hình hiển thị & DPI", detectedMonitorCount > 0, $"Sẵn sàng ({Math.Max(1, detectedMonitorCount)} màn hình · Per-Monitor DPI V2)."));

        return new SelfCheckReport(allCriticalOk, items);
    }

    private static string? FindModelManifestPath(WorkerLaunchSpec? spec, string? baseDirectoryOverride)
    {
        var candidates = new List<string>();
        if (spec is not null)
        {
            candidates.Add(Path.Combine(spec.WorkingDirectory, "_internal", "worker", "models", "manifest.json"));
            candidates.Add(Path.Combine(spec.WorkingDirectory, "worker", "models", "manifest.json"));
        }

        var appBase = Path.GetFullPath(baseDirectoryOverride ?? AppContext.BaseDirectory);
        candidates.Add(Path.Combine(appBase, "worker", "motion_worker", "_internal", "worker", "models", "manifest.json"));
        candidates.Add(Path.Combine(appBase, "motion_worker", "_internal", "worker", "models", "manifest.json"));

        var dir = new DirectoryInfo(appBase);
        for (var i = 0; i < 6 && dir is not null; i++, dir = dir.Parent)
        {
            candidates.Add(Path.Combine(dir.FullName, "worker", "models", "manifest.json"));
        }

        return candidates.FirstOrDefault(File.Exists);
    }
}
