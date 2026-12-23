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
            return new ProfileResolution(safeProfile, true, Say.It("Máy đang khóa.", "The PC is locked."));
        }

        if (foreground.IsOwnApplication)
        {
            return new ProfileResolution(safeProfile, true, Say.It("Đang ở trong Motion Control. Mở ứng dụng khác để dùng tay.", "You are in Motion Control. Switch to another app to use your hand."));
        }

        if (foreground.IsElevated)
        {
            return new ProfileResolution(safeProfile, true, Say.It("Ứng dụng này chạy quyền quản trị nên Windows không cho điều khiển.", "This app runs as administrator, so Windows will not allow it."));
        }

        if (foreground.WindowHandle == 0 || string.IsNullOrWhiteSpace(foreground.ProcessName))
        {
            return new ProfileResolution(safeProfile, true, Say.It("Chưa có cửa sổ nào đang mở.", "No window is active."));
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
                    Say.It("Ứng dụng toàn màn hình này chưa được bật.", "This full-screen app is not turned on."));
            }

            return new ProfileResolution(
                safeProfile,
                false,
                Say.It("Ứng dụng này chưa được bật.", "This app is not turned on."));
        }

        if (!matchedProfile.Enabled)
        {
            return new ProfileResolution(
                safeProfile,
                false,
                Say.It($"\"{BuiltInProfileCatalog.DisplayName(matchedProfile)}\" đang tắt.", $"\"{BuiltInProfileCatalog.DisplayName(matchedProfile)}\" is off."));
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
