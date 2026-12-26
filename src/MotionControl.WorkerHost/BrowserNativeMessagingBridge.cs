using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.IO.Pipes;
using System.Text;
using System.Text.Json;
using MotionControl.Core.Contracts;

namespace MotionControl.WorkerHost;

/// <summary>
/// Zero-port local IPC bridge between the running MotionControlStudio tray instance and Chrome/Edge Native Messaging.
/// Uses a local Windows Named Pipe + Chromium's 32-bit length-prefixed stdio framing (0 TCP/HTTP sockets, SYS-07 safe).
/// </summary>
public sealed class BrowserBridgePipeServer : IAsyncDisposable
{
    public static string DefaultPipeName =>
        $"MotionControlStudio.BrowserBridge.s{System.Diagnostics.Process.GetCurrentProcess().SessionId}.v1";

    private static readonly Encoding Utf8NoBom = new UTF8Encoding(false);

    private readonly string _pipeName;
    private readonly CancellationTokenSource _cts = new();
    private readonly ConcurrentDictionary<Guid, StreamWriter> _clients = new();
    private readonly ManualResetEventSlim _listeningReady = new(false);
    private Task? _acceptLoop;

    public BrowserBridgePipeServer(string? pipeName = null)
    {
        _pipeName = string.IsNullOrWhiteSpace(pipeName) ? DefaultPipeName : pipeName;
    }

    public int ConnectedClientCount => _clients.Count;
    public bool HasConnectedExtension => !_clients.IsEmpty;

    public void Start()
    {
        if (_acceptLoop is not null)
            return;

        _acceptLoop = Task.Run(() => AcceptLoopAsync(_cts.Token));
        _listeningReady.Wait(TimeSpan.FromSeconds(1));
    }

    public bool TryBroadcastAction(ActionType action)
    {
        if (_clients.IsEmpty)
            return false;

        var payload = JsonSerializer.Serialize(new
        {
            v = 1,
            type = "gesture_action",
            action = action.ToString()
        });

        var deliveredAny = false;
        foreach (var (id, writer) in _clients.ToArray())
        {
            try
            {
                lock (writer)
                {
                    writer.WriteLine(payload);
                    writer.Flush();
                }
                deliveredAny = true;
            }
            catch
            {
                _clients.TryRemove(id, out _);
            }
        }

        return deliveredAny;
    }

    private async Task AcceptLoopAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            NamedPipeServerStream? server = null;
            try
            {
                server = new NamedPipeServerStream(
                    _pipeName,
                    PipeDirection.InOut,
                    maxNumberOfServerInstances: 4,
                    PipeTransmissionMode.Byte,
                    PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);

                _listeningReady.Set();
                await server.WaitForConnectionAsync(ct).ConfigureAwait(false);
                _ = Task.Run(() => HandleClientAsync(server, ct), ct);
            }
            catch (OperationCanceledException)
            {
                server?.Dispose();
                break;
            }
            catch
            {
                server?.Dispose();
                try { await Task.Delay(300, ct).ConfigureAwait(false); } catch { break; }
            }
        }
    }

    private async Task HandleClientAsync(NamedPipeServerStream pipe, CancellationToken ct)
    {
        var id = Guid.NewGuid();
        using (pipe)
        using (var reader = new StreamReader(pipe, Utf8NoBom, detectEncodingFromByteOrderMarks: false, bufferSize: 4096, leaveOpen: true))
        using (var writer = new StreamWriter(pipe, Utf8NoBom, bufferSize: 4096, leaveOpen: true))
        {
            _clients[id] = writer;
            try
            {
                while (!ct.IsCancellationRequested && pipe.IsConnected)
                {
                    var line = await reader.ReadLineAsync(ct).ConfigureAwait(false);
                    if (line is null)
                        break;
                    // Extension status pings kept minimal; never logs tab URLs or page titles!
                }
            }
            catch
            {
                // Client disconnected
            }
            finally
            {
                _clients.TryRemove(id, out _);
            }
        }
    }

    public async ValueTask DisposeAsync()
    {
        _cts.Cancel();
        _clients.Clear();
        if (_acceptLoop is not null)
        {
            try { await _acceptLoop.ConfigureAwait(false); } catch { /* ignore */ }
        }
        _cts.Dispose();
        _listeningReady.Dispose();
    }
}

/// <summary>
/// Chromium Native Messaging stdio adapter (4-byte little-endian length prefix + UTF-8 JSON <= 16 KiB).
/// Forwards commands from BrowserBridgePipeServer to Chrome/Edge extension background worker.
/// </summary>
public static class BrowserNativeMessagingStdioRelay
{
    public const int MaxNativeMessageBytes = 16 * 1024;

    public static async Task<int> RunRelayAsync(
        Stream browserStdin,
        Stream browserStdout,
        string? pipeName = null,
        CancellationToken cancellationToken = default)
    {
        var targetPipe = string.IsNullOrWhiteSpace(pipeName) ? BrowserBridgePipeServer.DefaultPipeName : pipeName;
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        using var pipe = new NamedPipeClientStream(".", targetPipe, PipeDirection.InOut, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);

        try
        {
            await pipe.ConnectAsync(2500, cts.Token).ConfigureAwait(false);
        }
        catch
        {
            await WriteNativeMessageAsync(
                browserStdout,
                """{"v":1,"type":"bridge_offline","message":"MotionControlStudio tray app is not running or bridge disabled."}""",
                CancellationToken.None).ConfigureAwait(false);
            return 0;
        }

        await WriteNativeMessageAsync(
            browserStdout,
            """{"v":1,"type":"bridge_ready"}""",
            cts.Token).ConfigureAwait(false);

        using var pipeReader = new StreamReader(pipe, Encoding.UTF8, false, 4096, leaveOpen: true);
        using var pipeWriter = new StreamWriter(pipe, new UTF8Encoding(false), 4096, leaveOpen: true) { AutoFlush = true };

        var pipeToBrowser = Task.Run(async () =>
        {
            try
            {
                while (!cts.IsCancellationRequested && pipe.IsConnected)
                {
                    var line = await pipeReader.ReadLineAsync(cts.Token).ConfigureAwait(false);
                    if (line is null)
                        break;
                    if (line.Length <= MaxNativeMessageBytes)
                    {
                        await WriteNativeMessageAsync(browserStdout, line, cts.Token).ConfigureAwait(false);
                    }
                }
            }
            catch
            {
                // Pipe closed
            }
            finally
            {
                cts.Cancel();
            }
        }, cts.Token);

        var browserToPipe = Task.Run(async () =>
        {
            try
            {
                while (!cts.IsCancellationRequested)
                {
                    var msg = await ReadNativeMessageAsync(browserStdin, cts.Token).ConfigureAwait(false);
                    if (msg is null)
                        break;
                    await pipeWriter.WriteLineAsync(msg).ConfigureAwait(false);
                }
            }
            catch
            {
                // Browser closed native port
            }
            finally
            {
                cts.Cancel();
            }
        }, cts.Token);

        await Task.WhenAny(pipeToBrowser, browserToPipe).ConfigureAwait(false);
        cts.Cancel();
        return 0;
    }

    public static async Task<string?> ReadNativeMessageAsync(Stream input, CancellationToken ct)
    {
        var lenBuf = new byte[4];
        var readHeader = await ReadExactAsync(input, lenBuf, ct).ConfigureAwait(false);
        if (readHeader == 0)
            return null;
        if (readHeader < 4)
            throw new InvalidDataException("Truncated Native Messaging header.");

        var length = BinaryPrimitives.ReadInt32LittleEndian(lenBuf);
        if (length <= 0 || length > MaxNativeMessageBytes)
            throw new InvalidDataException($"Native Messaging payload length {length} out of allowed (1..16384) range.");

        var payload = new byte[length];
        var readBody = await ReadExactAsync(input, payload, ct).ConfigureAwait(false);
        if (readBody < length)
            throw new InvalidDataException("Truncated Native Messaging payload.");

        return Encoding.UTF8.GetString(payload);
    }

    public static async Task WriteNativeMessageAsync(Stream output, string utf8Json, CancellationToken ct)
    {
        var bytes = Encoding.UTF8.GetBytes(utf8Json);
        if (bytes.Length > MaxNativeMessageBytes)
            throw new InvalidOperationException("Native Messaging response exceeds 16 KiB.");

        var header = new byte[4];
        BinaryPrimitives.WriteInt32LittleEndian(header, bytes.Length);
        await output.WriteAsync(header, ct).ConfigureAwait(false);
        await output.WriteAsync(bytes, ct).ConfigureAwait(false);
        await output.FlushAsync(ct).ConfigureAwait(false);
    }

    private static async Task<int> ReadExactAsync(Stream stream, byte[] buffer, CancellationToken ct)
    {
        var total = 0;
        while (total < buffer.Length)
        {
            var n = await stream.ReadAsync(buffer.AsMemory(total, buffer.Length - total), ct).ConfigureAwait(false);
            if (n == 0)
                break;
            total += n;
        }
        return total;
    }
}
