using System.Collections.Concurrent;
using System.Text;
using MotionControl.Core.Contracts;
using MotionControl.Core.Interfaces;
using MotionControl.Core.Services;
using MotionControl.Storage;
using Xunit;

namespace MotionControl.Core.Tests;

public sealed class StorageAndMasterLifecycleTests : IDisposable
{
    private readonly string _tempDir = Path.Combine(Path.GetTempPath(), "mcs-core-tests-" + Guid.NewGuid().ToString("N")[..10]);

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_tempDir))
                Directory.Delete(_tempDir, recursive: true);
        }
        catch
        {
            // Best-effort temp cleanup
        }
    }

    [Fact]
    public void JsonSettingsStore_RecoversFromBackupOnCorruption_ProtectsNewerSchema_AndCapsImportSize()
    {
        var store = new JsonSettingsStore(_tempDir);

        var initial = store.LoadSettings();
        Assert.False(initial.RecoveredFromBackupOrDefault);

        var modified = initial.Document.Clone();
        modified.Theme = "dark";
        store.SaveSettings(modified);

        // Second save creates .bak with Theme="dark"
        modified.Quality = "safe";
        modified.Camera.Fps = 12;
        store.SaveSettings(modified);

        // Corrupt primary settings.json -> must quarantine and recover from .bak!
        File.WriteAllText(store.SettingsPath, "{corrupt-json!!!", Encoding.UTF8);
        var recovered = store.LoadSettings();
        Assert.True(recovered.RecoveredFromBackupOrDefault);
        Assert.Equal("dark", recovered.Document.Theme);
        Assert.NotEmpty(Directory.GetFiles(_tempDir, "settings.json.corrupt.*"));

        // Future schemaVersion=99 -> must NOT overwrite or delete file
        var futureJson = """{"schemaVersion": 99, "futureField": true}""";
        File.WriteAllText(store.SettingsPath, futureJson, Encoding.UTF8);
        var futureLoad = store.LoadSettings();
        Assert.True(futureLoad.RecoveredFromBackupOrDefault);
        Assert.Throws<InvalidOperationException>(() => store.SaveSettings(new AppSettings()));
        Assert.Contains("\"schemaVersion\": 99", File.ReadAllText(store.SettingsPath));

        // Oversize >256 KiB import or import while ON -> rejected
        var hugeFile = Path.Combine(_tempDir, "huge.json");
        File.WriteAllText(hugeFile, new string('x', SettingsValidator.MaxImportBytes + 100));
        Assert.Throws<InvalidOperationException>(() => store.ImportBundle(hugeFile, isMasterOff: false));
        Assert.Throws<InvalidOperationException>(() => store.ImportBundle(hugeFile, isMasterOff: true));
    }

    [Fact]
    public async Task MasterController_50RapidToggles_SingleWorkerMax_AndZeroActionsAfterOffGate()
    {
        var clock = new FakeClock();
        var factory = new FakeWorkerSessionFactory(clock);
        var fg = new FakeForegroundContext();
        var dispatcher = new RecordingDispatcher();
        dispatcher.BindCursor(fg);

        var settings = new AppSettings();
        var profiles = new ProfilesDocument();
        profiles.Profiles.First(p => p.Id == "presentation").Enabled = true;

        await using var ctrl = new MasterController(clock, factory, fg, dispatcher, settings, profiles);
        Assert.Equal(MasterState.Off, ctrl.CurrentState);
        Assert.Equal(0, factory.TotalCreated);

        // Fire 50 rapid toggles
        for (var i = 0; i < 50; i++)
        {
            await ctrl.ToggleAsync();
            Assert.True(factory.PeakConcurrentRunning <= 1, $"Concurrent workers exceeded 1: {factory.PeakConcurrentRunning}");
        }

        await ctrl.StopAsync("Final stop check");
        Assert.Equal(MasterState.Off, ctrl.CurrentState);
        Assert.Equal(0, factory.CurrentlyRunning);
        Assert.False(ctrl.IsDispatchEnabled);

        // Attempting to push a late frame from last worker after OFF must produce 0 dispatches
        var actionsBefore = dispatcher.Events.Count;
        factory.LastSession?.EmitResult(10, SyntheticGestureLibrary.CreateNeutralOpenPalm());
        Assert.Equal(actionsBefore, dispatcher.Events.Count);
    }

    [Fact]
    public async Task MasterController_AppliesLooksWhileRunning_ButRefusesCameraChanges_AndShowsTheHandOnlyWhileOn()
    {
        var clock = new FakeClock();
        var factory = new FakeWorkerSessionFactory(clock);
        var fg = new FakeForegroundContext();
        var settings = new AppSettings();
        await using var ctrl = new MasterController(clock, factory, fg, new RecordingDispatcher(), settings, new ProfilesDocument());
        var seen = 0;
        ctrl.HandSeen += hand => { Assert.Equal(21, hand.Points.Count); seen++; };

        Assert.False(ctrl.TryUpdateWhileRunning(settings)); // off: the ordinary path applies

        await ctrl.ToggleAsync();
        await Task.Delay(60);
        factory.LastSession!.EmitPongForLatestPing();
        factory.LastSession.EmitResultNext(SyntheticGestureLibrary.CreateNeutralOpenPalm());
        Assert.Equal(1, seen);

        var looks = settings.Clone();
        (looks.Theme, looks.PinchThreshold) = ("dark", 0.24);
        Assert.True(ctrl.TryUpdateWhileRunning(looks));
        Assert.Equal(1, factory.TotalCreated);

        var camera = looks.Clone();
        camera.Mirror = !camera.Mirror;
        Assert.False(ctrl.TryUpdateWhileRunning(camera));
        Assert.Equal(1, factory.CurrentlyRunning);

        await ctrl.StopAsync("done");
        factory.LastSession.EmitResultNext(SyntheticGestureLibrary.CreateNeutralOpenPalm());
        Assert.Equal(1, seen);
    }

    [Fact]
    public async Task MasterController_EnforcesDualTargetClickGuard_ContextReset_PhysicalMouseOverride_AndDryRun()
    {
        var clock = new FakeClock();
        var factory = new FakeWorkerSessionFactory(clock);
        var fg = new FakeForegroundContext
        {
            Snapshot = new ForegroundSnapshot(101, 4242, "chrome.exe", @"C:\Program Files\Google\Chrome\Application\chrome.exe", false, false, false, false),
            CursorMatchesForeground = false // Cursor hovering over different window!
        };
        var dispatcher = new RecordingDispatcher();
        dispatcher.BindCursor(fg);

        var settings = new AppSettings();
        var profiles = new ProfilesDocument();
        profiles.Profiles.First(p => p.Id == "browser").Enabled = true;

        await using var ctrl = new MasterController(clock, factory, fg, dispatcher, settings, profiles);

        // 1. Calibration Dry-Run mode must NEVER send OS actions
        await ctrl.StartCalibrationAsync();
        Assert.Equal(MasterState.Calibrating, ctrl.CurrentState);
        var calWorker = factory.LastSession!;
        calWorker.EmitHeartbeatNext();
        FeedNeutralPointPinchSequence(clock, calWorker);
        Assert.All(dispatcher.Events, e => Assert.Equal("RELEASE", e));
        await ctrl.StopAsync();
        Assert.Equal(MasterState.Off, ctrl.CurrentState);

        // 2. Real ON mode with mismatched cursor window -> MoveCursor works, LeftClick BLOCKED by dual-target guard!
        dispatcher.Events.Clear();
        await ctrl.StartTrackingAsync();
        Assert.Equal(MasterState.On, ctrl.CurrentState);
        var liveWorker = factory.LastSession!;
        FeedNeutralPointPinchSequence(clock, liveWorker);

        Assert.Contains(dispatcher.Events, e => e.StartsWith("MOVE:"));
        Assert.DoesNotContain("LEFT_CLICK", dispatcher.Events);

        // 3. Now align window under cursor with foreground -> LeftClick succeeds!
        fg.CursorMatchesForeground = true;
        clock.Advance(450);
        liveWorker.EmitPongForLatestPing();
        FeedNeutralPointPinchSequence(clock, liveWorker);
        Assert.Contains("LEFT_CLICK", dispatcher.Events);

        // 4. Physical mouse override (>22px delta) pauses pointer and disarms
        var movesBeforeOverride = dispatcher.Events.Count(e => e.StartsWith("MOVE:"));
        fg.PhysicalCursor = new ScreenPoint(fg.PhysicalCursor.X + 120, fg.PhysicalCursor.Y + 80);
        clock.Advance(60);
        liveWorker.EmitResultNext(SyntheticGestureLibrary.CreatePoint(0.5, 0.5));
        var movesDuringPause = dispatcher.Events.Count(e => e.StartsWith("MOVE:"));
        Assert.Equal(movesBeforeOverride, movesDuringPause);

        // 5. Switch foreground to elevated window -> blocked!
        fg.Snapshot = new ForegroundSnapshot(202, 9999, "cmd.exe", @"C:\Windows\System32\cmd.exe", IsElevated: true, false, false, false);
        clock.Advance(600);
        liveWorker.EmitPongForLatestPing();
        liveWorker.EmitResultNext(SyntheticGestureLibrary.CreateNeutralOpenPalm());
        Assert.Equal(TrackingSubstatus.Blocked, ctrl.GetSnapshot().Substatus);

        // 6. Camera busy / unexpected worker crash transitions cleanly to Error and disables dispatch
        liveWorker.EmitRuntimeError(ErrorCode.CAMERA_BUSY, "Simulated busy webcam");
        var waitDeadline = DateTime.UtcNow.AddSeconds(2);
        while (DateTime.UtcNow < waitDeadline && ctrl.CurrentState != MasterState.Error)
        {
            await Task.Delay(20);
        }
        Assert.Equal(MasterState.Error, ctrl.CurrentState);
        Assert.Equal(ErrorCode.CAMERA_BUSY, ctrl.GetSnapshot().LastError);
        Assert.False(ctrl.IsDispatchEnabled);
    }

    private static void FeedNeutralPointPinchSequence(FakeClock clock, FakeWorkerSession worker)
    {
        worker.EmitPongForLatestPing();
        var neutral = SyntheticGestureLibrary.CreateNeutralOpenPalm();
        for (var i = 0; i < 8; i++)
        {
            clock.Advance(50);
            worker.EmitResultNext(neutral);
        }

        var pt = SyntheticGestureLibrary.CreatePoint(0.52, 0.48);
        for (var i = 0; i < 7; i++)
        {
            clock.Advance(50);
            worker.EmitResultNext(pt);
        }

        clock.Advance(55);
        worker.EmitResultNext(SyntheticGestureLibrary.CreatePinch(0.52, 0.48));
    }

    private sealed class FakeClock : IClock
    {
        private double _nowMs = 1000.0;
        public double MonotonicMs() => _nowMs;
        public DateTimeOffset UtcNow => DateTimeOffset.UtcNow;
        public void Advance(double ms) => _nowMs += ms;
        public async Task DelayAsync(TimeSpan delay, CancellationToken cancellationToken = default)
        {
            await Task.Delay(15, cancellationToken);
        }
    }

    private sealed class FakeForegroundContext : IForegroundContext
    {
        public ForegroundSnapshot Snapshot { get; set; } =
            new(55, 1111, "powerpnt.exe", @"C:\Program Files\Microsoft Office\root\Office16\POWERPNT.EXE", false, false, false, false);
        public ScreenPoint PhysicalCursor { get; set; } = new(500, 400);
        public bool CursorMatchesForeground { get; set; } = true;

        public ForegroundSnapshot GetCurrentForeground() => Snapshot;
        public ScreenRect GetMonitorWorkArea(string? monitorId) => new(0, 0, 1920, 1080);
        public ScreenPoint GetPhysicalCursorPosition() => PhysicalCursor;
        public bool IsWindowUnderCursorMatchingForeground(ForegroundSnapshot expectedForeground, ScreenPoint cursorPoint) =>
            CursorMatchesForeground;
    }

    private sealed class RecordingDispatcher : IActionDispatcher
    {
        public ConcurrentQueue<string> Events { get; } = new();
        private FakeForegroundContext? _fg;

        public void BindCursor(FakeForegroundContext fg) => _fg = fg;

        public bool TryMoveCursor(ScreenPoint target)
        {
            if (_fg is not null) _fg.PhysicalCursor = target;
            Events.Enqueue($"MOVE:{target.X},{target.Y}");
            return true;
        }

        public bool TryLeftClick(ForegroundSnapshot approvedForeground, ScreenPoint expectedCursor)
        {
            Events.Enqueue("LEFT_CLICK");
            return true;
        }

        public bool TryBeginTimedDrag(ForegroundSnapshot approvedForeground, ScreenPoint expectedCursor)
        {
            Events.Enqueue("DRAG_START");
            return true;
        }

        public bool TryEndTimedDrag()
        {
            Events.Enqueue("DRAG_END");
            return true;
        }

        public bool TryScroll(int wheelDelta, ForegroundSnapshot approvedForeground)
        {
            Events.Enqueue($"SCROLL:{wheelDelta}");
            return true;
        }

        public bool TryZoom(int zoomStepsDelta, ForegroundSnapshot approvedForeground)
        {
            Events.Enqueue($"ZOOM:{zoomStepsDelta}");
            return true;
        }

        public bool TryMediaOrSlideAction(ActionType action, ForegroundSnapshot approvedForeground)
        {
            Events.Enqueue($"ACTION:{action}");
            return true;
        }

        public bool TryAdjustVolume(int deltaPercent)
        {
            Events.Enqueue($"VOL:{deltaPercent}");
            return true;
        }

        public void ReleaseAllInjectedInputs() => Events.Enqueue("RELEASE");
    }

    private sealed class FakeWorkerSessionFactory(FakeClock clock) : IWorkerSessionFactory
    {
        private int _running;
        public int TotalCreated;
        public int PeakConcurrentRunning;
        public int CurrentlyRunning => Volatile.Read(ref _running);
        public FakeWorkerSession? LastSession { get; private set; }

        public IWorkerSession CreateSession(string sessionId)
        {
            Interlocked.Increment(ref TotalCreated);
            var s = new FakeWorkerSession(sessionId, clock, delta =>
            {
                var cur = Interlocked.Add(ref _running, delta);
                int prevPeak;
                while (cur > (prevPeak = Volatile.Read(ref PeakConcurrentRunning)))
                {
                    Interlocked.CompareExchange(ref PeakConcurrentRunning, cur, prevPeak);
                }
            });
            LastSession = s;
            return s;
        }
    }

    private sealed class FakeWorkerSession(string sessionId, FakeClock clock, Action<int> onRunDelta) : IWorkerSession
    {
        private long _seq;
        private long _lastPingId;
        private double _lastPingHostSendMs;
        private bool _countedRunning;

        public string SessionId => sessionId;
        public bool IsRunning => _countedRunning;

        public event Action<WorkerReadyEvent>? ReadyReceived;
        public event Action<WorkerResultEvent>? ResultReceived;
        public event Action<WorkerHeartbeatEvent>? HeartbeatReceived;
        public event Action<WorkerPongEvent>? PongReceived;
        public event Action<WorkerErrorEvent>? ErrorReceived;
        public event Action<WorkerStoppedEvent>? StoppedReceived;
        public event Action<int>? ProcessExited;

        public Task StartProcessAsync(
            CameraSettings camera,
            string preferredHand,
            CancellationToken cancellationToken,
            bool twoHands = false,
            bool lowLightBoost = true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!_countedRunning)
            {
                _countedRunning = true;
                onRunDelta(+1);
            }
            ReadyReceived?.Invoke(new WorkerReadyEvent(sessionId, camera.Width, camera.Height, camera.Fps, clock.MonotonicMs()));
            return Task.CompletedTask;
        }

        public Task SendPingAsync(long pingId, double hostSendMs, CancellationToken cancellationToken)
        {
            _lastPingId = pingId;
            _lastPingHostSendMs = hostSendMs;
            var now = clock.MonotonicMs();
            PongReceived?.Invoke(new WorkerPongEvent(sessionId, pingId, now, now + 0.2, hostSendMs, now + 0.5));
            return Task.CompletedTask;
        }

        public void EmitPongForLatestPing()
        {
            var now = clock.MonotonicMs();
            PongReceived?.Invoke(new WorkerPongEvent(sessionId, _lastPingId, now, now + 0.1, now - 1.0, now));
        }

        public void EmitResultNext(IReadOnlyList<LandmarkPoint3D> points) =>
            EmitResult(Interlocked.Increment(ref _seq), points);

        public void EmitHeartbeatNext()
        {
            var now = clock.MonotonicMs();
            HeartbeatReceived?.Invoke(new WorkerHeartbeatEvent(sessionId, Interlocked.Increment(ref _seq), now, now));
        }

        public void EmitRuntimeError(ErrorCode code, string message)
        {
            ErrorReceived?.Invoke(new WorkerErrorEvent(sessionId, code, message, clock.MonotonicMs()));
            ProcessExited?.Invoke(1);
        }

        public void EmitResult(long seq, IReadOnlyList<LandmarkPoint3D> points)
        {
            var now = clock.MonotonicMs();
            ResultReceived?.Invoke(new WorkerResultEvent(sessionId, seq, now, 12.0, "right", points, 0.96, now));
        }

        public Task StopProcessAsync(TimeSpan gracefulTimeout, TimeSpan forceKillTimeout)
        {
            if (_countedRunning)
            {
                _countedRunning = false;
                onRunDelta(-1);
                StoppedReceived?.Invoke(new WorkerStoppedEvent(sessionId, clock.MonotonicMs()));
            }
            return Task.CompletedTask;
        }

        public ValueTask DisposeAsync()
        {
            if (_countedRunning)
            {
                _countedRunning = false;
                onRunDelta(-1);
            }
            return ValueTask.CompletedTask;
        }
    }
}
