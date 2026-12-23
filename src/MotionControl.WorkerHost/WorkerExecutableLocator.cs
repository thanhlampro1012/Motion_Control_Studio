using MotionControl.Core.Services;
namespace MotionControl.WorkerHost;

public sealed record WorkerLaunchSpec(
    string ExecutablePath,
    IReadOnlyList<string> Arguments,
    string WorkingDirectory,
    string EngineKind = "python");

/// <summary>
/// Locates the app-owned worker executable from verified bundle locations (never user-configured shell paths).
/// Supports dual backend selection: Native C++20 ONNX Runtime worker ("native") and Python MediaPipe CPU worker ("python").
/// </summary>
public static class WorkerExecutableLocator
{
    public static WorkerLaunchSpec ResolveDefault(string? baseDirectoryOverride = null) =>
        ResolveForEngine("auto", baseDirectoryOverride);

    public static bool TryResolveNative(out WorkerLaunchSpec? spec, string? baseDirectoryOverride = null)
    {
        var appBase = Path.GetFullPath(baseDirectoryOverride ?? AppContext.BaseDirectory);
        string[] nativeCandidates =
        [
            Path.Combine(appBase, "native-worker", "motion_worker_native.exe"),
            Path.Combine(appBase, "worker", "motion_worker_native.exe"),
            Path.Combine(appBase, "motion_worker_native.exe")
        ];

        foreach (var candidate in nativeCandidates)
        {
            if (HasNativeExecutableAndModels(candidate))
            {
                spec = new WorkerLaunchSpec(candidate, [], Path.GetDirectoryName(candidate)!, "native");
                return true;
            }
        }

        // Developer repository layout (native-worker/build/Release/motion_worker_native.exe)
        var dir = new DirectoryInfo(appBase);
        for (var depth = 0; depth < 6 && dir is not null; depth++, dir = dir.Parent)
        {
            var devCandidate = Path.Combine(dir.FullName, "native-worker", "build", "Release", "motion_worker_native.exe");
            if (HasNativeExecutableAndModels(devCandidate))
            {
                spec = new WorkerLaunchSpec(devCandidate, [], Path.GetDirectoryName(devCandidate)!, "native");
                return true;
            }
        }

        spec = null;
        return false;
    }

    public static bool IsNativeWorkerAvailable(string? baseDirectoryOverride = null) =>
        TryResolveNative(out _, baseDirectoryOverride);

    public static WorkerLaunchSpec ResolveForEngine(string? requestedEngine, string? baseDirectoryOverride = null)
    {
        var mode = (requestedEngine ?? "auto").Trim().ToLowerInvariant();

        if (mode is "auto" or "native")
        {
            if (TryResolveNative(out var nativeSpec, baseDirectoryOverride) && nativeSpec is not null)
            {
                return nativeSpec;
            }

            if (mode == "native")
            {
                throw new FileNotFoundException(
                    Say.It("Bản này không kèm bộ nhìn tay C++. Đổi sang \"Tự chọn\" trong Tay và camera.", "This build has no C++ hand reader. Choose \"Automatic\" under Hand and camera."));
            }
        }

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
                return new WorkerLaunchSpec(candidate, [], Path.GetDirectoryName(candidate)!, "python");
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
                return new WorkerLaunchSpec(venvPython, ["-m", "worker"], dir.FullName, "python");
            }
        }

        throw new FileNotFoundException(
            Say.It("Thiếu phần nhìn tay đi kèm. Giải nén lại bản tải về.", "The hand reader is missing. Unzip the download again."));
    }

    private static bool HasNativeExecutableAndModels(string exePath)
    {
        if (!File.Exists(exePath))
            return false;

        var dir = Path.GetDirectoryName(exePath);
        if (string.IsNullOrEmpty(dir))
            return false;

        var modelsDir = Path.Combine(dir, "models");
        if (File.Exists(Path.Combine(modelsDir, "hand_detector.onnx")) &&
            File.Exists(Path.Combine(modelsDir, "hand_landmarks_detector.onnx")))
        {
            return true;
        }

        // Also support dev build dir where models live two levels up (native-worker/models/)
        var parent2 = Directory.GetParent(dir)?.Parent?.FullName;
        if (!string.IsNullOrEmpty(parent2))
        {
            var devModels = Path.Combine(parent2, "models");
            if (File.Exists(Path.Combine(devModels, "hand_detector.onnx")) &&
                File.Exists(Path.Combine(devModels, "hand_landmarks_detector.onnx")))
            {
                return true;
            }
        }

        return false;
    }
}
