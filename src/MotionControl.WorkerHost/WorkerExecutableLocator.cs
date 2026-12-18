namespace MotionControl.WorkerHost;

public sealed record WorkerLaunchSpec(
    string ExecutablePath,
    IReadOnlyList<string> Arguments,
    string WorkingDirectory);

/// <summary>
/// Locates the app-owned worker executable from verified bundle locations (never user-configured shell paths).
/// </summary>
public static class WorkerExecutableLocator
{
    public static WorkerLaunchSpec ResolveDefault(string? baseDirectoryOverride = null)
    {
        var appBase = Path.GetFullPath(baseDirectoryOverride ?? AppContext.BaseDirectory);

        // 1. Packaged PyInstaller --onedir layouts next to MotionControlStudio.exe
        string[] packagedCandidates =
        [
            Path.Combine(appBase, "worker", "motion_worker", "motion_worker.exe"),
            Path.Combine(appBase, "motion_worker", "motion_worker.exe")
        ];

        foreach (var candidate in packagedCandidates)
        {
            if (File.Exists(candidate))
            {
                return new WorkerLaunchSpec(candidate, [], Path.GetDirectoryName(candidate)!);
            }
        }

        // 2. Local developer repository layout (.venv + worker/__main__.py)
        var dir = new DirectoryInfo(appBase);
        for (var depth = 0; depth < 6 && dir is not null; depth++, dir = dir.Parent)
        {
            var workerMain = Path.Combine(dir.FullName, "worker", "__main__.py");
            var venvPython = Path.Combine(dir.FullName, ".venv", "Scripts", "python.exe");
            if (File.Exists(workerMain) && File.Exists(venvPython))
            {
                return new WorkerLaunchSpec(venvPython, ["-m", "worker"], dir.FullName);
            }
        }

        throw new FileNotFoundException(
            "Không tìm thấy gói worker nhận diện đi kèm ứng dụng (worker/motion_worker/motion_worker.exe).");
    }
}
