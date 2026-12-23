using MotionControl.Core.Services;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text;
using System.Text.Json;
using MotionControl.Core.Contracts;
using MotionControl.Core.Interfaces;

namespace MotionControl.WorkerHost;

/// <summary>
/// Supervises a single stdio JSONL v1 worker subprocess with 16 KiB pre-parse line cap,
/// Windows Job Object kill-on-close ownership, and deterministic 2s graceful + 3s force kill cleanup.
/// </summary>
public sealed class StdioWorkerSession : IWorkerSession
{
    public const int MaxIpcLineBytes = 16 * 1024;
    private static readonly Encoding Utf8NoBom = new UTF8Encoding(false);

    private readonly string _sessionId;
    private readonly WorkerLaunchSpec _launchSpec;
    private readonly IClock _clock;
    private readonly SemaphoreSlim _stdinWriteLock = new(1, 1);
    private readonly ConcurrentDictionary<long, double> _pendingPings = new();

    private Process? _process;
    private WindowsJobObject? _jobObject;
    private CancellationTokenSource? _readerCts;
    private Task? _stdoutTask;
    private Task? _stderrTask;
    private volatile bool _disposed;

    public StdioWorkerSession(string sessionId, WorkerLaunchSpec launchSpec, IClock clock)
    {
        _sessionId = sessionId;
        _launchSpec = launchSpec;
        _clock = clock;
    }

    public string SessionId => _sessionId;
    public bool IsRunning => _process is { HasExited: false };

    public event Action<WorkerReadyEvent>? ReadyReceived;
    public event Action<WorkerResultEvent>? ResultReceived;
    public event Action<WorkerHeartbeatEvent>? HeartbeatReceived;
    public event Action<WorkerPongEvent>? PongReceived;
    public event Action<WorkerErrorEvent>? ErrorReceived;
    public event Action<WorkerStoppedEvent>? StoppedReceived;
    public event Action<int>? ProcessExited;

    public async Task StartProcessAsync(
        CameraSettings camera,
        string preferredHand,
        CancellationToken cancellationToken,
        bool twoHands = false,
        bool lowLightBoost = true)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        var psi = new ProcessStartInfo
        {
            FileName = _launchSpec.ExecutablePath,
            WorkingDirectory = _launchSpec.WorkingDirectory,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardInputEncoding = Utf8NoBom,
            StandardOutputEncoding = Utf8NoBom,
            StandardErrorEncoding = Utf8NoBom
        };

        foreach (var arg in _launchSpec.Arguments)
        {
            psi.ArgumentList.Add(arg);
        }

        var job = new WindowsJobObject();
        var proc = new Process { StartInfo = psi, EnableRaisingEvents = true };

        proc.Exited += (_, _) =>
        {
            int code = -1;
            try { code = proc.ExitCode; } catch { /* ignore */ }
            ProcessExited?.Invoke(code);
        };

        if (!proc.Start())
        {
            job.Dispose();
            proc.Dispose();
            throw new InvalidOperationException(Say.It("Không mở được phần nhìn tay.", "The hand reader did not start."));
        }

        job.TryAssign(proc);
        _jobObject = job;
        _process = proc;
        _readerCts = new CancellationTokenSource();

        _stdoutTask = Task.Run(() => ReadStdoutLoopAsync(proc.StandardOutput.BaseStream, _readerCts.Token));
        _stderrTask = Task.Run(() => DrainStderrLoopAsync(proc.StandardError, _readerCts.Token));

        var startPayload = new
        {
            v = 1,
            type = "start",
            session = _sessionId,
            parentPid = Environment.ProcessId,
            camera = new
            {
                index = camera.Index,
                stableId = camera.StableId,
                width = camera.Width,
                height = camera.Height,
                fps = camera.Fps
            },
            hand = preferredHand,
            twoHands,
            lowLightBoost
        };

        await WriteJsonLineAsync(startPayload, cancellationToken).ConfigureAwait(false);
    }

    public async Task SendPingAsync(long pingId, double hostSendMs, CancellationToken cancellationToken)
    {
        if (_pendingPings.Count > 32)
            _pendingPings.Clear();

        _pendingPings[pingId] = hostSendMs;
        var payload = new
        {
            v = 1,
            type = "ping",
            session = _sessionId,
            pingId
        };
        await WriteJsonLineAsync(payload, cancellationToken).ConfigureAwait(false);
    }

    public async Task StopProcessAsync(TimeSpan gracefulTimeout, TimeSpan forceKillTimeout)
    {
        var proc = _process;
        if (proc is null)
            return;

        try
        {
            if (!proc.HasExited)
            {
                try
                {
                    using var writeCts = new CancellationTokenSource(TimeSpan.FromMilliseconds(400));
                    await WriteJsonLineAsync(new { v = 1, type = "stop", session = _sessionId }, writeCts.Token)
                        .ConfigureAwait(false);
                }
                catch
                {
                    // Pipe may already be closed; proceed to wait/kill
                }

                using var gracefulCts = new CancellationTokenSource(gracefulTimeout);
                try
                {
                    await proc.WaitForExitAsync(gracefulCts.Token).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    // Did not exit within 2s -> force kill own worker tree
                    try
                    {
                        proc.Kill(entireProcessTree: true);
                    }
                    catch
                    {
                        // May have exited concurrently
                    }

                    using var forceCts = new CancellationTokenSource(forceKillTimeout);
                    await proc.WaitForExitAsync(forceCts.Token).ConfigureAwait(false);
                }
            }
        }
        finally
        {
            _readerCts?.Cancel();
            _jobObject?.Dispose();
            _jobObject = null;

            if (!proc.HasExited)
            {
                throw new TimeoutException("Worker process did not terminate within forced cleanup window.");
            }
        }
    }

    private async Task WriteJsonLineAsync<T>(T payload, CancellationToken ct)
    {
        var proc = _process;
        if (proc is null || proc.HasExited)
            return;

        var json = JsonSerializer.Serialize(payload);
        var bytes = Utf8NoBom.GetBytes(json + "\n");
        if (bytes.Length > MaxIpcLineBytes)
            throw new InvalidOperationException("Outgoing IPC message exceeded 16 KiB limit.");

        await _stdinWriteLock.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            var baseIn = proc.StandardInput.BaseStream;
            await baseIn.WriteAsync(bytes, ct).ConfigureAwait(false);
            await baseIn.FlushAsync(ct).ConfigureAwait(false);
        }
        finally
        {
            _stdinWriteLock.Release();
        }
    }

    private async Task ReadStdoutLoopAsync(Stream stdout, CancellationToken ct)
    {
        var readBuf = new byte[4096];
        var lineBuf = new byte[MaxIpcLineBytes + 1];
        var lineLen = 0;
        var discardingOversize = false;

        try
        {
            while (!ct.IsCancellationRequested)
            {
                var n = await stdout.ReadAsync(readBuf, ct).ConfigureAwait(false);
                if (n == 0)
                    break;

                for (var i = 0; i < n; i++)
                {
                    var b = readBuf[i];
                    if (b == (byte)'\n')
                    {
                        var receiptMs = _clock.MonotonicMs();
                        if (discardingOversize)
                        {
                            discardingOversize = false;
                            lineLen = 0;
                            ErrorReceived?.Invoke(new WorkerErrorEvent(
                                _sessionId,
                                ErrorCode.PROTOCOL_INVALID,
                                "IPC line from worker exceeded 16 KiB cap.",
                                receiptMs));
                            return;
                        }

                        if (lineLen > 0)
                        {
                            ProcessCompleteLine(lineBuf.AsSpan(0, lineLen), receiptMs);
                            lineLen = 0;
                        }
                    }
                    else if (b != (byte)'\r')
                    {
                        if (!discardingOversize)
                        {
                            if (lineLen < MaxIpcLineBytes)
                            {
                                lineBuf[lineLen++] = b;
                            }
                            else
                            {
                                discardingOversize = true;
                            }
                        }
                    }
                }
            }
        }
        catch (OperationCanceledException)
        {
            // Normal shutdown
        }
        catch (Exception ex)
        {
            if (!ct.IsCancellationRequested)
            {
                ErrorReceived?.Invoke(new WorkerErrorEvent(
                    _sessionId,
                    ErrorCode.PROTOCOL_INVALID,
                    $"IPC stdout reader failed: {ex.GetType().Name}",
                    _clock.MonotonicMs()));
            }
        }
    }

    private void ProcessCompleteLine(ReadOnlySpan<byte> utf8Line, double receiptMs)
    {
        try
        {
            using var doc = JsonDocument.Parse(utf8Line.ToArray());
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
                throw new JsonException("Root not object");

            if (!root.TryGetProperty("v", out var vProp) || vProp.GetInt32() != 1)
                throw new JsonException("Invalid protocol version");

            var session = root.GetProperty("session").GetString() ?? string.Empty;
            var msgType = root.GetProperty("type").GetString() ?? string.Empty;

            switch (msgType)
            {
                case "ready":
                {
                    var w = root.GetProperty("width").GetInt32();
                    var h = root.GetProperty("height").GetInt32();
                    var fps = root.GetProperty("fps").GetDouble();
                    ReadyReceived?.Invoke(new WorkerReadyEvent(session, w, h, fps, receiptMs));
                    break;
                }

                case "pong":
                {
                    var pingId = root.GetProperty("pingId").GetInt64();
                    var wRecv = root.GetProperty("workerRecvMs").GetDouble();
                    var wSend = root.GetProperty("workerSendMs").GetDouble();
                    if (_pendingPings.TryRemove(pingId, out var hSend))
                    {
                        PongReceived?.Invoke(new WorkerPongEvent(session, pingId, wRecv, wSend, hSend, receiptMs));
                    }
                    break;
                }

                case "heartbeat":
                {
                    var seq = root.GetProperty("seq").GetInt64();
                    var tMs = root.GetProperty("tMs").GetDouble();
                    HeartbeatReceived?.Invoke(new WorkerHeartbeatEvent(session, seq, tMs, receiptMs));
                    break;
                }

                case "result":
                {
                    var seq = root.GetProperty("seq").GetInt64();
                    var tMs = root.GetProperty("tMs").GetDouble();
                    var capAge = root.GetProperty("captureAgeMs").GetDouble();
                    var hand = root.TryGetProperty("hand", out var hEl) && hEl.ValueKind == JsonValueKind.String
                        ? hEl.GetString()
                        : null;

                    double? handednessScore = null;
                    if (root.TryGetProperty("handednessScore", out var hsEl) && hsEl.ValueKind == JsonValueKind.Number)
                    {
                        handednessScore = hsEl.GetDouble();
                    }

                    double? meanLuma = null;
                    if (root.TryGetProperty("luma", out var lumaEl) && lumaEl.ValueKind == JsonValueKind.Number)
                    {
                        var lv = lumaEl.GetDouble();
                        if (double.IsFinite(lv) && lv is >= 0.0 and <= 255.0)
                            meanLuma = lv;
                    }

                    LandmarkPoint3D[] pts = ParsePointsArray(root.GetProperty("points"));
                    LandmarkPoint3D[]? secondPts = null;
                    if (root.TryGetProperty("secondPoints", out var spEl) && spEl.ValueKind == JsonValueKind.Array)
                    {
                        var parsedSecond = ParsePointsArray(spEl);
                        if (parsedSecond.Length == 21)
                            secondPts = parsedSecond;
                    }

                    ResultReceived?.Invoke(new WorkerResultEvent(
                        Session: session,
                        Seq: seq,
                        WorkerSendMs: tMs,
                        CaptureAgeMs: capAge,
                        Hand: hand,
                        Points: pts,
                        HandednessScore: handednessScore,
                        HostReceiptMs: receiptMs,
                        MeanLuma: meanLuma,
                        SecondPoints: secondPts));
                    break;
                }

                case "error":
                {
                    var rawCode = root.TryGetProperty("code", out var cEl) ? cEl.GetString() : null;
                    if (!Enum.TryParse<ErrorCode>(rawCode, ignoreCase: true, out var code))
                        code = ErrorCode.WORKER_EXITED;
                    var msg = root.TryGetProperty("message", out var mEl) ? (mEl.GetString() ?? string.Empty) : string.Empty;
                    ErrorReceived?.Invoke(new WorkerErrorEvent(session, code, msg, receiptMs));
                    break;
                }

                case "stopped":
                    StoppedReceived?.Invoke(new WorkerStoppedEvent(session, receiptMs));
                    break;

                default:
                    throw new JsonException($"Unknown worker message type '{msgType}'");
            }
        }
        catch
        {
            // Fail closed on malformed worker output per docs/03_ARCHITECTURE.md
            ErrorReceived?.Invoke(new WorkerErrorEvent(
                _sessionId,
                ErrorCode.PROTOCOL_INVALID,
                "Malformed JSONL message from worker.",
                receiptMs));
        }
    }

    private static LandmarkPoint3D[] ParsePointsArray(JsonElement ptsEl)
    {
        if (ptsEl.ValueKind != JsonValueKind.Array)
            throw new JsonException("points must be array");

        var count = ptsEl.GetArrayLength();
        if (count != 0 && count != 21)
            throw new JsonException("points length must be 0 or 21");

        if (count == 0)
            return [];

        var pts = new LandmarkPoint3D[21];
        var idx = 0;
        foreach (var p in ptsEl.EnumerateArray())
        {
            if (p.ValueKind != JsonValueKind.Array || p.GetArrayLength() != 3)
                throw new JsonException("Invalid point tuple");
            var e = p.EnumerateArray();
            e.MoveNext(); var x = e.Current.GetDouble();
            e.MoveNext(); var y = e.Current.GetDouble();
            e.MoveNext(); var z = e.Current.GetDouble();
            if (!double.IsFinite(x) || !double.IsFinite(y) || !double.IsFinite(z))
                throw new JsonException("Non-finite coordinate");
            pts[idx++] = new LandmarkPoint3D(x, y, z);
        }
        return pts;
    }

    private static async Task DrainStderrLoopAsync(StreamReader stderr, CancellationToken ct)
    {
        try
        {
            while (!ct.IsCancellationRequested)
            {
                var line = await stderr.ReadLineAsync(ct).ConfigureAwait(false);
                if (line is null)
                    break;
                // Intentionally discarded after drain so pipe buffer never blocks; raw worker text never persisted
            }
        }
        catch
        {
            // Ignore shutdown cancellation
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (_disposed)
            return;
        _disposed = true;

        try
        {
            await StopProcessAsync(TimeSpan.FromMilliseconds(800), TimeSpan.FromSeconds(2)).ConfigureAwait(false);
        }
        catch
        {
            // Best-effort final cleanup
        }

        _readerCts?.Cancel();
        if (_stdoutTask is not null)
        {
            try { await _stdoutTask.ConfigureAwait(false); } catch { /* ignore */ }
        }
        if (_stderrTask is not null)
        {
            try { await _stderrTask.ConfigureAwait(false); } catch { /* ignore */ }
        }

        _readerCts?.Dispose();
        _jobObject?.Dispose();
        _process?.Dispose();
        _stdinWriteLock.Dispose();
    }
}

public sealed class StdioWorkerSessionFactory : IWorkerSessionFactory
{
    private readonly IClock _clock;
    private readonly Func<WorkerLaunchSpec> _specResolver;

    public StdioWorkerSessionFactory(IClock clock, Func<WorkerLaunchSpec>? specResolver = null)
    {
        _clock = clock;
        _specResolver = specResolver ?? (() => WorkerExecutableLocator.ResolveDefault());
    }

    public IWorkerSession CreateSession(string sessionId) =>
        new StdioWorkerSession(sessionId, _specResolver(), _clock);
}
