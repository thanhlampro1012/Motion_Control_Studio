using MotionControl.Core.Contracts;

namespace MotionControl.Core.Services;

public sealed record ProfileResolution(
    AppProfile Profile,
    bool IsBlockedTarget,
    string? BlockedReasonVi);

/// <summary>
/// Resolves foreground process identity to an explicitly user-enabled AppProfile or Safe fallback.
/// Never inspects window titles, browser tabs, or document content (docs/08_CONTRACTS.md).
/// </summary>
public static class ProfileResolver
{
    private static readonly AppProfile BuiltInSafe = new()
    {
        Id = "safe",
        Name = "An toàn",
        Enabled = true,
        ProcessNames = [],
        Actions = new Dictionary<string, ProfileActionBinding>(StringComparer.Ordinal)
    };

    public static ProfileResolution Resolve(
        ForegroundSnapshot foreground,
        ProfilesDocument profilesDoc,
        AppSettings settings)
    {
        var safeProfile = profilesDoc.Profiles.FirstOrDefault(p =>
            string.Equals(p.Id, "safe", StringComparison.OrdinalIgnoreCase)) ?? BuiltInSafe;

        if (foreground.IsSecureOrLockedDesktop)
        {
            return new ProfileResolution(safeProfile, true, "Tạm ngừng thao tác – màn hình bảo mật / khóa máy.");
        }

        if (foreground.IsOwnApplication)
        {
            return new ProfileResolution(safeProfile, true, "Tạm ngừng thao tác trên cửa sổ cấu hình Motion Control Studio.");
        }

        if (foreground.IsElevated)
        {
            return new ProfileResolution(safeProfile, true, "Tạm ngừng thao tác – ứng dụng quyền quản trị (UIPI).");
        }

        if (foreground.WindowHandle == 0 || string.IsNullOrWhiteSpace(foreground.ProcessName))
        {
            return new ProfileResolution(safeProfile, true, "Không xác định được cửa sổ đang hoạt động.");
        }

        var baseName = NormalizeProcessBaseName(foreground.ProcessName);
        AppProfile? matchedProfile = null;

        foreach (var candidate in profilesDoc.Profiles)
        {
            if (string.Equals(candidate.Id, "safe", StringComparison.OrdinalIgnoreCase))
                continue;

            var nameMatch = candidate.ProcessNames.Any(p =>
                string.Equals(NormalizeProcessBaseName(p), baseName, StringComparison.OrdinalIgnoreCase));

            if (!nameMatch)
                continue;

            if (candidate.TrustedPaths is { Count: > 0 })
            {
                if (string.IsNullOrWhiteSpace(foreground.ExecutablePath))
                    continue;

                var fullExe = foreground.ExecutablePath.Trim();
                var pathAllowed = candidate.TrustedPaths.Any(tp =>
                    fullExe.StartsWith(tp.Trim(), StringComparison.OrdinalIgnoreCase));
                if (!pathAllowed)
                    continue;
            }

            matchedProfile = candidate;
            break;
        }

        if (matchedProfile is null)
        {
            if (foreground.IsFullscreen && settings.ExcludeFullscreenUnknown)
            {
                return new ProfileResolution(
                    safeProfile,
                    true,
                    "Tạm ngừng thao tác – ứng dụng toàn màn hình / trò chơi chưa được cấp phép.");
            }

            return new ProfileResolution(
                safeProfile,
                false,
                "Ứng dụng chưa nằm trong danh sách cho phép (chế độ An toàn).");
        }

        if (!matchedProfile.Enabled)
        {
            return new ProfileResolution(
                safeProfile,
                false,
                $"Profile '{matchedProfile.Name}' đang tắt – không gửi thao tác OS.");
        }

        return new ProfileResolution(matchedProfile, false, null);
    }

    private static string NormalizeProcessBaseName(string raw)
    {
        var trimmed = Path.GetFileName(raw.Trim());
        return (trimmed.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ||
                trimmed.EndsWith(".bin", StringComparison.OrdinalIgnoreCase))
            ? trimmed
            : trimmed + ".exe";
    }
}
