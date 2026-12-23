using MotionControl.Core.Services;
using System.Security.Cryptography;
using System.Text.Json;

namespace MotionControl.WorkerHost;

public sealed record SelfCheckItem(string NameVi, bool Passed, string DetailVi);

public sealed record SelfCheckReport(bool AllCriticalPassed, IReadOnlyList<SelfCheckItem> Items)
{
    public string ToSummaryTextVi() =>
        string.Join(Environment.NewLine, Items.Select(i => Say.It($"{i.NameVi}: {i.DetailVi}", $"{i.NameVi}: {i.DetailVi}")));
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
            items.Add(new SelfCheckItem(Say.It("Chỗ lưu cài đặt", "Settings folder"), true, Say.It("ghi được", "writable")));
        }
        catch (Exception ex)
        {
            allCriticalOk = false;
            items.Add(new SelfCheckItem(Say.It("Chỗ lưu cài đặt", "Settings folder"), false, Say.It($"không ghi được. {ex.Message}", $"not writable. {ex.Message}")));
        }

        // 2. Worker executable locator
        WorkerLaunchSpec? spec = null;
        try
        {
            spec = WorkerExecutableLocator.ResolveDefault(baseDirectoryOverride);
            items.Add(new SelfCheckItem(Say.It("Phần nhìn tay", "Hand reader"), true, Say.It("có đủ", "found")));
        }
        catch (Exception ex)
        {
            allCriticalOk = false;
            items.Add(new SelfCheckItem(Say.It("Phần nhìn tay", "Hand reader"), false, ex.Message));
        }

        // 3. Model manifest + SHA-256 integrity check
        try
        {
            var manifestPath = FindModelManifestPath(spec, baseDirectoryOverride);
            if (manifestPath is null)
            {
                allCriticalOk = false;
                items.Add(new SelfCheckItem(Say.It("Tệp nhận dạng bàn tay", "Hand model file"), false, Say.It("thiếu tệp mô tả", "its description file is missing")));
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
                    items.Add(new SelfCheckItem(Say.It("Tệp nhận dạng bàn tay", "Hand model file"), false, Say.It("thiếu. Giải nén lại bản tải về", "missing. Unzip the download again")));
                }
                else
                {
                    using var stream = File.OpenRead(modelFullPath);
                    var actualSha = Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant();
                    if (actualSha == expectedSha)
                    {
                        var sizeMiB = stream.Length / (1024.0 * 1024.0);
                        items.Add(new SelfCheckItem(Say.It("Tệp nhận dạng bàn tay", "Hand model file"), true, Say.It($"nguyên vẹn ({sizeMiB:F1} MB)", $"intact ({sizeMiB:F1} MB)")));
                    }
                    else
                    {
                        allCriticalOk = false;
                        items.Add(new SelfCheckItem(Say.It("Tệp nhận dạng bàn tay", "Hand model file"), false, Say.It("bị sửa hoặc hỏng. Giải nén lại bản tải về", "changed or damaged. Unzip the download again")));
                    }
                }
            }
        }
        catch (Exception ex)
        {
            allCriticalOk = false;
            items.Add(new SelfCheckItem(Say.It("Tệp nhận dạng bàn tay", "Hand model file"), false, Say.It($"không kiểm tra được. {ex.Message}", $"could not be checked. {ex.Message}")));
        }

        // 4. Master Hotkey status
        items.Add(isHotkeyRegistered
            ? new SelfCheckItem(Say.It("Phím tắt", "Shortcut"), true, Say.It($"{hotkeyLabel} dùng được", $"{hotkeyLabel} works"))
            : new SelfCheckItem(Say.It("Phím tắt", "Shortcut"), false, Say.It($"{hotkeyLabel} đang bị ứng dụng khác dùng", $"{hotkeyLabel} is taken by another app")));

        // 5. Camera PnP enumeration (non-streaming)
        items.Add(detectedCameraCount > 0
            ? new SelfCheckItem(Say.It("Camera", "Camera"), true, Say.It($"thấy {detectedCameraCount} cái", $"{detectedCameraCount} found"))
            : new SelfCheckItem(Say.It("Camera", "Camera"), false, Say.It("chưa thấy cái nào", "none found")));

        // 6. Display work area
        items.Add(new SelfCheckItem(Say.It("Màn hình", "Displays"), detectedMonitorCount > 0, Say.It($"{Math.Max(1, detectedMonitorCount)}", $"{Math.Max(1, detectedMonitorCount)}")));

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
