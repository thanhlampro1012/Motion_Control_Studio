using MotionControl.Core.Services;
using System.Text;

namespace MotionControl.Storage;

/// <summary>
/// Privacy-preserving status/error logger strictly capped at 5 MiB total (docs/03_ARCHITECTURE.md).
/// Never records frames, landmark coordinates, window titles, or user document paths.
/// </summary>
public sealed class BoundedDiagnosticLogger
{
    public const long MaxSingleFileBytes = 2_500_000; // 2.5 MB x 2 files <= 5 MiB total cap
    private static readonly Encoding Utf8NoBom = new UTF8Encoding(false);
    private readonly string _logPath;
    private readonly string _archivePath;
    private readonly object _gate = new();

    public BoundedDiagnosticLogger(string? baseDirectory = null)
    {
        var root = string.IsNullOrWhiteSpace(baseDirectory)
            ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MotionControlStudio")
            : Path.GetFullPath(baseDirectory);

        var logDir = Path.Combine(root, "logs");
        Directory.CreateDirectory(logDir);
        _logPath = Path.Combine(logDir, "status.log");
        _archivePath = Path.Combine(logDir, "status.1.log");
    }

    public string LogFilePath => _logPath;

    public void LogEvent(string level, string code, string sanitizedMessage)
    {
        var cleanMsg = (sanitizedMessage ?? string.Empty)
            .Replace('\r', ' ')
            .Replace('\n', ' ');
        if (cleanMsg.Length > 220)
            cleanMsg = cleanMsg[..220];

        var line = $"{DateTimeOffset.UtcNow:O} [{level}] [{code}] {cleanMsg}{Environment.NewLine}";
        var bytes = Utf8NoBom.GetBytes(line);

        lock (_gate)
        {
            try
            {
                if (File.Exists(_logPath) && new FileInfo(_logPath).Length + bytes.Length > MaxSingleFileBytes)
                {
                    File.Move(_logPath, _archivePath, overwrite: true);
                }
                using var fs = new FileStream(_logPath, FileMode.Append, FileAccess.Write, FileShare.Read);
                fs.Write(bytes, 0, bytes.Length);
            }
            catch
            {
                // Logging failure must never crash application or affect hardware safety gate
            }
        }
    }

    /// <summary>
    /// Reads up to <paramref name="maxLines"/> recent log lines with username/local paths scrubbed to placeholders.
    /// Zero network calls; only written when the user explicitly exports an offline diagnostic report.
    /// </summary>
    public IReadOnlyList<string> ReadRecentSanitizedTail(int maxLines = 35)
    {
        lock (_gate)
        {
            try
            {
                if (!File.Exists(_logPath))
                    return [];

                var lines = File.ReadAllLines(_logPath, Encoding.UTF8);
                return lines
                    .TakeLast(Math.Clamp(maxLines, 1, 200))
                    .Select(ScrubPersonalPaths)
                    .ToArray();
            }
            catch
            {
                return [];
            }
        }
    }

    public void ExportSanitizedDiagnosticReport(string destinationPath, string systemSummaryVi)
    {
        var sb = new StringBuilder();
        sb.AppendLine(Say.It("Motion Control Studio, báo cáo lỗi", "Motion Control Studio, problem report"));
        sb.AppendLine(Say.It($"Lúc (UTC): {DateTimeOffset.UtcNow:O}", $"At (UTC): {DateTimeOffset.UtcNow:O}"));
        sb.AppendLine(Say.It($"Windows: {Environment.OSVersion} (64-bit: {Environment.Is64BitProcess})", $"Windows: {Environment.OSVersion} (64-bit: {Environment.Is64BitProcess})"));
        sb.AppendLine($"Runtime .NET: {Environment.Version}");
        sb.AppendLine(Say.It("Trong này không có hình camera, vị trí tay, tên cửa sổ hay tên thư mục của bạn.", "This holds no camera pictures, hand positions, window titles or your folder names."));
        sb.AppendLine();
        sb.AppendLine(Say.It("Kiểm tra máy", "Checks"));
        sb.AppendLine(ScrubPersonalPaths(systemSummaryVi ?? string.Empty));
        sb.AppendLine();
        sb.AppendLine(Say.It("Những việc gần đây", "Recent events"));
        var tail = ReadRecentSanitizedTail(40);
        if (tail.Count == 0)
        {
            sb.AppendLine(Say.It("Chưa có gì.", "Nothing yet."));
        }
        else
        {
            foreach (var line in tail)
                sb.AppendLine(line);
        }

        var fullDest = Path.GetFullPath(destinationPath);
        var parent = Path.GetDirectoryName(fullDest);
        if (!string.IsNullOrEmpty(parent))
            Directory.CreateDirectory(parent);

        File.WriteAllText(fullDest, sb.ToString(), Utf8NoBom);
    }

    public static string ScrubPersonalPaths(string input)
    {
        if (string.IsNullOrEmpty(input))
            return string.Empty;

        var result = input;
        var localApp = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (!string.IsNullOrWhiteSpace(localApp))
            result = result.Replace(localApp, "<LOCALAPPDATA>", StringComparison.OrdinalIgnoreCase);

        var userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (!string.IsNullOrWhiteSpace(userProfile))
            result = result.Replace(userProfile, "<USERPROFILE>", StringComparison.OrdinalIgnoreCase);

        var userName = Environment.UserName;
        if (!string.IsNullOrWhiteSpace(userName) && userName.Length >= 2)
            result = result.Replace($"\\{userName}\\", "\\<USER>\\", StringComparison.OrdinalIgnoreCase);

        return result;
    }
}
