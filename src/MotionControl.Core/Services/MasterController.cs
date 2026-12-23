using MotionControl.Core.Contracts;
using MotionControl.Core.Interfaces;

namespace MotionControl.Core.Services;

public sealed record DryRunPreviewEvent(
    IReadOnlyList<LandmarkPoint3D> Points,
    GestureFsmDecision Decision,
    string ActiveProfileName,
    bool IsSyntheticDemo);

/// <summary>
/// Serialized master lifecycle controller and OS dispatch safety gate (docs/03 & docs/08).
/// Master OFF always wins: closes dispatch gate synchronously (<1 ms) before awaiting worker stop.
/// </summary>
public sealed class MasterController : IAsyncDisposable
{
    public static readonly TimeSpan StartHandshakeTimeout = TimeSpan.FromSeconds(8);
    public static readonly TimeSpan GracefulStopTimeout = TimeSpan.FromSeconds(2);
    public static readonly TimeSpan ForceKillTimeout = TimeSpan.FromSeconds(3);
    public const double WorkerHeartbeatTimeoutMs = 2000.0;
    public const double PingIntervalMs = 2500.0;
    public const int PhysicalMouseOverrideThresholdPx = 22;

    private readonly IClock _clock;
    private readonly IWorkerSessionFactory _workerFactory;
    private readonly IForegroundContext _foregroundContext;
    private readonly IActionDispatcher _dispatcher;
    private readonly IPowerStatusProvider? _powerProvider;
    private readonly ISoundFeedbackPort? _soundFeedback;
    private readonly SemaphoreSlim _lifecycleLock = new(1, 1);
    private readonly object _stateGate = new();
    private readonly GestureFsm _fsm = new();
    private readonly IpcFreshnessTracker _freshness = new();

    private AppSettings _settings;
    private ProfilesDocument _profiles;

    private volatile bool _desiredOn;
    private volatile bool _dispatchEnabled;
    private long _generation;
    private MasterState _state = MasterState.Off;
    private TrackingSubstatus _substatus = TrackingSubstatus.None;
    private ErrorCode _lastError = ErrorCode.None;
    private string _statusTextVi = Say.It("Camera đang tắt.", "The camera is off.");
    private string? _lastActionTextVi;
    private double _lastActionAtMs = -1.0;
    private CoachFeedbackState _coachState = CoachFeedbackState.Ready;
    private GestureId _activeCandidate = GestureId.None;
    private string? _blockedReasonVi;
    private string _activeProfileId = "safe";
    private string _activeProfileName = "An toàn";
    private LightingHealth _lighting = LightingHealth.Unknown;
    private double? _latestMeanLuma;
    private double _holdProgress;
    private double _liveFps;
    private double? _lastCaptureAgeMs;
    private double _lastResultReceiptMs = -1.0;
    private string _coachPracticeProfileId = "coach-all";
    private AppSettings? _dryRunTransientSettings;
    private ProfilesDocument? _dryRunTransientProfiles;
    private RoiBounds? _dryRunDraftRoi;
    private string? _dryRunDraftHand;
    private bool? _dryRunDraftMirror;

    private IWorkerSession? _activeWorker;
    private CancellationTokenSource? _sessionCts;
    private Task? _watchdogTask;
    private long _pingCounter;
    private double _lastWorkerActivityHostMs;
    private double _lastHandSeenHostMs;
    private nint _lastForegroundHwnd;
    private string _lastResolvedProfileId = "safe";
    private ScreenPoint? _lastInjectedCursorPoint;
    private uint? _lastObservedUserInputTick;
    private bool _isBatterySaverActive;
    private double _lastSoundTickHostMs = -1000.0;

    public event Action<MasterStatusSnapshot>? StatusChanged;
    public event Action<DryRunPreviewEvent>? DryRunFrameProcessed;

    /// <summary>Raised for every camera result, also when no hand is visible (0 points). Never stored.</summary>
    public event Action<HandSighting>? HandSeen;
    public event Action<LaserOverlayUpdate>? LaserOverlayUpdated;
    public Func<ActionType, bool>? BrowserExtensionInterceptor { get; set; }

    public MasterController(
        IClock clock,
        IWorkerSessionFactory workerFactory,
        IForegroundContext foregroundContext,
        IActionDispatcher dispatcher,
        AppSettings initialSettings,
        ProfilesDocument initialProfiles,
        IPowerStatusProvider? powerProvider = null,
        ISoundFeedbackPort? soundFeedback = null)
    {
        _clock = clock;
        _workerFactory = workerFactory;
        _foregroundContext = foregroundContext;
        _dispatcher = dispatcher;
        _powerProvider = powerProvider;
        _soundFeedback = soundFeedback;
        _settings = initialSettings.Clone();
        _profiles = initialProfiles.Clone();
    }

    public bool IsDispatchEnabled => _dispatchEnabled;
    public MasterState CurrentState => _state;
    public long CurrentGeneration => Interlocked.Read(ref _generation);

    public MasterStatusSnapshot GetSnapshot()
    {
        lock (_stateGate)
        {
            return new MasterStatusSnapshot(
                State: _state,
                Substatus: _substatus,
                Generation: Interlocked.Read(ref _generation),
                ActiveProfileId: _activeProfileId,
                ActiveProfileName: _activeProfileName,
                LastError: _lastError,
                StatusTextVi: _statusTextVi,
                LastActionTextVi: _lastActionTextVi,
                CoachState: _coachState,
                ActiveCandidate: _activeCandidate,
                BlockedReasonVi: _blockedReasonVi,
                Lighting: _lighting,
                IsTimedDragActive: _fsm.IsTimedDragActive,
                HoldProgress: _holdProgress,
                LiveFps: Math.Round(_liveFps, 1),
                LastIpcRttMs: _freshness.LastRttMs,
                LastCaptureAgeMs: _lastCaptureAgeMs,
                MeanLuma: _latestMeanLuma,
                IsBatterySaverActive: _isBatterySaverActive,
                LastActionAgeMs: _lastActionAtMs < 0 ? double.MaxValue : Math.Max(0, _clock.MonotonicMs() - _lastActionAtMs));
        }
    }

    public void UpdateConfigurationWhenOff(AppSettings newSettings, ProfilesDocument newProfiles)
    {
        lock (_stateGate)
        {
            if (_state is not MasterState.Off and not MasterState.Error)
            {
                throw new InvalidOperationException(Say.It("Tắt camera trước khi đổi mục này.", "Turn the camera off before changing this."));
            }

            _settings = newSettings.Clone();
            _profiles = newProfiles.Clone();
        }
    }

    /// <summary>
    /// Takes over settings that are safe to change while the camera is on (look, sound, thresholds, privacy timers).
    /// Returns false and changes nothing when the new settings need the camera to be restarted.
    /// </summary>
    public bool TryUpdateWhileRunning(AppSettings newSettings)
    {
        lock (_stateGate)
        {
            if (_state is not MasterState.On and not MasterState.Calibrating || !SameCameraSetup(_settings, newSettings))
                return false;

            _settings = newSettings.Clone();
            return true;
        }
    }

    private static bool SameCameraSetup(AppSettings a, AppSettings b)
    {
        static string Core(AppSettings s) => System.Text.Json.JsonSerializer.Serialize(new
        {
            s.Camera, s.Quality, s.PreferredHand, s.Mirror, s.Calibration.Roi, s.Calibration.MonitorId, s.CustomPoses,
            s.EnableTwoHandGestures, LowLight = s.EnableLowLightBoost ?? true, Battery = s.AutoBatterySaverEnabled ?? true,
            Engine = s.WorkerEngine ?? "auto", s.DefaultProfileId, s.SchemaVersion
        });
        return Core(a) == Core(b);
    }

    /// <summary>
    /// Single master hotkey toggle handler (Ctrl+Alt+M). If ON, Starting, or Calibrating -> immediately OFF.
    /// </summary>
    public async Task ToggleAsync()
    {
        bool shouldTurnOn;
        lock (_stateGate)
        {
            shouldTurnOn = _state is MasterState.Off or MasterState.Error;
            _desiredOn = shouldTurnOn;
            if (!shouldTurnOn)
            {
                ImmediateCutOffDispatch();
                _sessionCts?.Cancel();
            }
        }

        if (shouldTurnOn)
        {
            await StartInternalAsync(dryRunCalibration: false).ConfigureAwait(false);
        }
        else
        {
            await StopAsync("Người dùng tắt bằng phím tắt tổng").ConfigureAwait(false);
        }
    }

    public Task StartTrackingAsync()
    {
        _desiredOn = true;
        return StartInternalAsync(dryRunCalibration: false);
    }

    /// <summary>
    /// Explicit calibration or Gesture Coach webcam mode: camera ON, dry-run ONLY (zero OS input dispatch).
    /// Accepts optional in-memory draft settings/profiles so Cancel (Esc) never persists unsaved changes to disk.
    /// </summary>
    public async Task StartCalibrationAsync(
        AppSettings? transientDraftSettings = null,
        ProfilesDocument? transientDraftProfiles = null)
    {
        if (_state is not MasterState.Off and not MasterState.Error)
        {
            await StopAsync("Tạm dừng để chuyển sang chế độ Hiệu chỉnh / Gesture Coach").ConfigureAwait(false);
        }
        lock (_stateGate)
        {
            _dryRunTransientSettings = transientDraftSettings?.Clone();
            _dryRunTransientProfiles = transientDraftProfiles?.Clone();
        }
        _desiredOn = true;
        await StartInternalAsync(dryRunCalibration: true).ConfigureAwait(false);
    }

    public async Task StopAsync(string reasonVi = "Đã tắt")
    {
        _desiredOn = false;
        ImmediateCutOffDispatch();
        _sessionCts?.Cancel();

        await _lifecycleLock.WaitAsync().ConfigureAwait(false);
        try
        {
            await TearDownWorkerLockedAsync(MasterState.Off, ErrorCode.None, Say.It("Camera đang tắt.", "The camera is off.")).ConfigureAwait(false);
        }
        finally
        {
            _lifecycleLock.Release();
        }
    }

    /// <summary>
    /// Feeds a synthetic landmark frame during Gesture Coach demo without opening any camera or sending OS input.
    /// </summary>
    public GestureFsmDecision StepSyntheticCoachDemo(IReadOnlyList<LandmarkPoint3D> syntheticPoints, string previewProfileId)
    {
        AppSettings settingsCopy;
        AppProfile profile;
        lock (_stateGate)
        {
            settingsCopy = BuildEffectiveDryRunSettings();
            profile = ResolveCoachPracticeProfileLocked(previewProfileId);
        }

        var decision = _fsm.Step(syntheticPoints, settingsCopy.PreferredHand, _clock.MonotonicMs(), settingsCopy, profile);
        DryRunFrameProcessed?.Invoke(new DryRunPreviewEvent(syntheticPoints, decision, profile.Name, IsSyntheticDemo: true));
        return decision;
    }

    public void ResetCoachSandbox() => _fsm.Reset("coach-reset");

    public void SetCoachPracticeProfile(string? profileId)
    {
        lock (_stateGate)
        {
            _coachPracticeProfileId = string.IsNullOrWhiteSpace(profileId) ? "coach-all" : profileId.Trim();
            _fsm.Reset("coach-profile-switch");
        }
    }

    public void UpdateLiveCalibrationDraftInDryRun(RoiBounds? roi, string? preferredHand, bool? mirror)
    {
        lock (_stateGate)
        {
            _dryRunDraftRoi = roi;
            _dryRunDraftHand = preferredHand;
            _dryRunDraftMirror = mirror;
        }
    }

    /// <summary>
    /// Non-throwing synchronous emergency cut-off for crash/exit handlers: locks dispatch, releases injected keys/buttons,
    /// and terminates active worker immediately so hardware is never left open.
    /// </summary>
    public void EmergencyFailClosedShutdown()
    {
        try
        {
            _desiredOn = false;
            ImmediateCutOffDispatch();
            _sessionCts?.Cancel();
            var worker = Interlocked.Exchange(ref _activeWorker, null);
            if (worker is not null)
            {
                worker.StopProcessAsync(TimeSpan.FromMilliseconds(250), TimeSpan.FromMilliseconds(600))
                    .GetAwaiter().GetResult();
            }
        }
        catch
        {
            // Never rethrow inside global crash/exit safety net
        }
    }

    public double? LatestMeanLuma => _latestMeanLuma;

    private void ImmediateCutOffDispatch()
    {
        _dispatchEnabled = false;
        Interlocked.Increment(ref _generation);
        _fsm.Reset("off-gate");
        _lastInjectedCursorPoint = null;
        _dispatcher.ReleaseAllInjectedInputs();
        LaserOverlayUpdated?.Invoke(new LaserOverlayUpdate(false, new ScreenPoint(0, 0)));
    }

    private async Task StartInternalAsync(bool dryRunCalibration)
    {
        await _lifecycleLock.WaitAsync().ConfigureAwait(false);
        try
        {
            if (!_desiredOn)
            {
                await TearDownWorkerLockedAsync(MasterState.Off, ErrorCode.None, Say.It("Camera đang tắt.", "The camera is off.")).ConfigureAwait(false);
                return;
            }

            if (_activeWorker is not null)
            {
                await TearDownWorkerLockedAsync(MasterState.Off, ErrorCode.None, Say.It("Đang mở lại camera.", "Restarting the camera.")).ConfigureAwait(false);
            }

            var gen = Interlocked.Increment(ref _generation);
            var sessionId = $"S-{gen}-{Guid.NewGuid():N}"[..22];
            var cts = new CancellationTokenSource();
            _sessionCts = cts;
            _freshness.ResetSession(sessionId);
            _fsm.Reset("session-start");
            _lastInjectedCursorPoint = null;
            _lastForegroundHwnd = 0;

            SetState(
                MasterState.Starting,
                TrackingSubstatus.None,
                ErrorCode.None,
                dryRunCalibration ? Say.It("Đang mở camera.", "Opening the camera.") : Say.It("Đang mở camera.", "Opening the camera."));

            AppSettings settingsSnapshot;
            lock (_stateGate)
            {
                settingsSnapshot = (dryRunCalibration && _dryRunTransientSettings is not null
                    ? _dryRunTransientSettings
                    : _settings).Clone();
            }

            if (string.Equals(settingsSnapshot.Quality, "safe", StringComparison.OrdinalIgnoreCase))
            {
                settingsSnapshot.Camera.Width = Math.Min(settingsSnapshot.Camera.Width, 480);
                settingsSnapshot.Camera.Height = Math.Min(settingsSnapshot.Camera.Height, 360);
                settingsSnapshot.Camera.Fps = Math.Clamp(settingsSnapshot.Camera.Fps, 10, 12);
            }

            var worker = _workerFactory.CreateSession(sessionId);
            _activeWorker = worker;

            var readyTcs = new TaskCompletionSource<WorkerReadyEvent>(TaskCreationOptions.RunContinuationsAsynchronously);
            var startupErrorTcs = new TaskCompletionSource<WorkerErrorEvent>(TaskCreationOptions.RunContinuationsAsynchronously);

            void OnReady(WorkerReadyEvent ev)
            {
                if (ev.Session == sessionId)
                    readyTcs.TrySetResult(ev);
            }

            void OnError(WorkerErrorEvent ev)
            {
                if (ev.Session == sessionId)
                {
                    startupErrorTcs.TrySetResult(ev);
                    HandleRuntimeWorkerError(gen, ev.Code, ev.Message);
                }
            }

            void OnResult(WorkerResultEvent ev) => HandleWorkerResult(gen, dryRunCalibration, ev);
            void OnHeartbeat(WorkerHeartbeatEvent ev) => HandleWorkerHeartbeat(gen, ev);
            void OnPong(WorkerPongEvent ev) => HandleWorkerPong(gen, ev);
            void OnExited(int exitCode) => HandleUnexpectedWorkerExit(gen, exitCode);

            worker.ReadyReceived += OnReady;
            worker.ErrorReceived += OnError;
            worker.ResultReceived += OnResult;
            worker.HeartbeatReceived += OnHeartbeat;
            worker.PongReceived += OnPong;
            worker.ProcessExited += OnExited;

            try
            {
                var effectiveCam = new CameraSettings
                {
                    StableId = settingsSnapshot.Camera.StableId,
                    Index = settingsSnapshot.Camera.Index,
                    Width = settingsSnapshot.Camera.Width,
                    Height = settingsSnapshot.Camera.Height,
                    Fps = settingsSnapshot.Camera.Fps
                };

                var power = _powerProvider?.GetPowerStatus() ?? default;
                var batterySaverActive = (settingsSnapshot.AutoBatterySaverEnabled ?? true) && power.IsOnBattery;
                if (batterySaverActive)
                {
                    effectiveCam.Width = Math.Min(effectiveCam.Width, 480);
                    effectiveCam.Height = Math.Min(effectiveCam.Height, 360);
                    effectiveCam.Fps = Math.Min(effectiveCam.Fps, 12);
                }
                lock (_stateGate)
                {
                    _isBatterySaverActive = batterySaverActive;
                }

                await worker.StartProcessAsync(
                        effectiveCam,
                        settingsSnapshot.PreferredHand,
                        cts.Token,
                        twoHands: settingsSnapshot.EnableTwoHandGestures == true,
                        lowLightBoost: settingsSnapshot.EnableLowLightBoost ?? true)
                    .ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                await TearDownWorkerLockedAsync(MasterState.Off, ErrorCode.None, Say.It("Camera đang tắt.", "The camera is off.")).ConfigureAwait(false);
                return;
            }
            catch (Exception ex)
            {
                await TearDownWorkerLockedAsync(
                    MasterState.Error,
                    ErrorCode.WORKER_EXITED,
                    Say.It($"Không mở được phần nhìn tay. {ex.Message}", $"The hand reader did not start. {ex.Message}")).ConfigureAwait(false);
                return;
            }

            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cts.Token);
            var timeoutTask = _clock.DelayAsync(StartHandshakeTimeout, timeoutCts.Token);
            var completed = await Task.WhenAny(readyTcs.Task, startupErrorTcs.Task, timeoutTask).ConfigureAwait(false);
            timeoutCts.Cancel();

            if (!_desiredOn || cts.IsCancellationRequested || gen != CurrentGeneration)
            {
                await TearDownWorkerLockedAsync(MasterState.Off, ErrorCode.None, Say.It("Camera đang tắt.", "The camera is off.")).ConfigureAwait(false);
                return;
            }

            if (completed == startupErrorTcs.Task)
            {
                var err = await startupErrorTcs.Task.ConfigureAwait(false);
                await TearDownWorkerLockedAsync(
                    MasterState.Error,
                    err.Code == ErrorCode.None ? ErrorCode.WORKER_EXITED : err.Code,
                    FormatErrorMessageVi(err.Code, err.Message)).ConfigureAwait(false);
                return;
            }

            if (completed != readyTcs.Task)
            {
                await TearDownWorkerLockedAsync(
                    MasterState.Error,
                    ErrorCode.WORKER_TIMEOUT,
                    Say.It("Camera mở lâu quá nên đã dừng. Thử bật lại.", "The camera took too long, so it was stopped. Try again.")).ConfigureAwait(false);
                return;
            }

            var nowMs = _clock.MonotonicMs();
            _lastWorkerActivityHostMs = nowMs;
            _lastHandSeenHostMs = nowMs;

            // Send initial freshness ping right away; dispatch waits until first valid pong sync!
            var pingId = Interlocked.Increment(ref _pingCounter);
            await worker.SendPingAsync(pingId, _clock.MonotonicMs(), cts.Token).ConfigureAwait(false);

            if (dryRunCalibration)
            {
                _dispatchEnabled = false;
                SetState(
                    MasterState.Calibrating,
                    TrackingSubstatus.NoHand,
                    ErrorCode.None,
                    Say.It("Camera đang bật để tập. Tay chưa điều khiển gì trên máy.", "The camera is on for practice. Nothing on your PC is controlled."));
            }
            else
            {
                _dispatchEnabled = true;
                var onMsg = _isBatterySaverActive
                    ? Say.It("Camera đang bật, chạy nhẹ cho đỡ tốn pin. Xòe tay để bắt đầu.", "The camera is on, running light to save battery. Open your palm to start.")
                    : Say.It("Camera đang bật. Xòe tay để bắt đầu.", "The camera is on. Open your palm to start.");
                SetState(
                    MasterState.On,
                    TrackingSubstatus.NoHand,
                    ErrorCode.None,
                    onMsg);
                if (settingsSnapshot.SoundFeedbackEnabled == true)
                {
                    _soundFeedback?.PlayMasterOn();
                }
            }

            _watchdogTask = Task.Run(() => WatchdogLoopAsync(gen, worker, cts.Token));
        }
        finally
        {
            _lifecycleLock.Release();
        }
    }

    private async Task WatchdogLoopAsync(long generation, IWorkerSession worker, CancellationToken ct)
    {
        var lastPingMs = _clock.MonotonicMs();
        while (!ct.IsCancellationRequested && generation == CurrentGeneration)
        {
            try
            {
                await _clock.DelayAsync(TimeSpan.FromMilliseconds(250), ct).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                break;
            }

            if (generation != CurrentGeneration || ct.IsCancellationRequested)
                break;

            var nowMs = _clock.MonotonicMs();
            if (nowMs - _lastWorkerActivityHostMs > WorkerHeartbeatTimeoutMs)
            {
                HandleRuntimeWorkerError(generation, ErrorCode.WORKER_TIMEOUT, Say.It("Phần nhìn tay không trả lời.", "The hand reader stopped answering."));
                break;
            }

            var noFrameCheck = _fsm.EvaluateNoFrameTimeout(nowMs);
            if (noFrameCheck.CoachState == CoachFeedbackState.Blocked && noFrameCheck.DiagnosticReasonVi is not null)
            {
                _dispatcher.ReleaseAllInjectedInputs();
            }

            AppSettings settingsSnap;
            lock (_stateGate)
            {
                settingsSnap = _settings;
            }

            if (!IsCalibratingState() &&
                settingsSnap.Privacy.IdleOffEnabled &&
                (nowMs - _lastHandSeenHostMs) > (settingsSnap.Privacy.IdleOffMinutes * 60_000.0))
            {
                _ = Task.Run(() => StopAsync("Tự động tắt camera do không thấy tay trong thời gian nghỉ đã cài"));
                break;
            }

            var effectivePingIntervalMs = _freshness.IsSynced(nowMs) ? PingIntervalMs : 300.0;
            if (nowMs - lastPingMs >= effectivePingIntervalMs)
            {
                lastPingMs = nowMs;
                var pid = Interlocked.Increment(ref _pingCounter);
                try
                {
                    await worker.SendPingAsync(pid, _clock.MonotonicMs(), ct).ConfigureAwait(false);
                }
                catch
                {
                    // Watchdog timeout will clean up if pipe broke
                }
            }
        }
    }

    private bool IsCalibratingState()
    {
        lock (_stateGate)
        {
            return _state == MasterState.Calibrating;
        }
    }

    private AppSettings BuildEffectiveDryRunSettings()
    {
        var baseSettings = _dryRunTransientSettings ?? _settings;
        if (_dryRunDraftRoi is null && _dryRunDraftHand is null && _dryRunDraftMirror is null)
            return baseSettings;

        var copy = baseSettings.Clone();
        if (_dryRunDraftRoi is not null)
            copy.Calibration.Roi = _dryRunDraftRoi;
        if (!string.IsNullOrWhiteSpace(_dryRunDraftHand))
            copy.PreferredHand = _dryRunDraftHand;
        if (_dryRunDraftMirror.HasValue)
            copy.Mirror = _dryRunDraftMirror.Value;
        return copy;
    }

    private AppProfile ResolveCoachPracticeProfileLocked(string? requestedId)
    {
        if (string.IsNullOrWhiteSpace(requestedId) ||
            string.Equals(requestedId, "coach-all", StringComparison.OrdinalIgnoreCase))
        {
            return BuiltInProfileCatalog.CreateAllGestureCoachSandboxProfile();
        }
        if (string.Equals(requestedId, Lessons.VictoryProfile, StringComparison.OrdinalIgnoreCase))
            return BuiltInProfileCatalog.CreateVictoryPracticeProfile();

        var sourceProfiles = _dryRunTransientProfiles ?? _profiles;
        return sourceProfiles.Profiles.FirstOrDefault(p =>
                   string.Equals(p.Id, requestedId, StringComparison.OrdinalIgnoreCase))
               ?? BuiltInProfileCatalog.CreateAllGestureCoachSandboxProfile();
    }

    private void HandleWorkerPong(long generation, WorkerPongEvent ev)
    {
        if (generation != CurrentGeneration)
            return;

        _lastWorkerActivityHostMs = ev.HostReceiptMs;
        _freshness.TryRecordPong(ev, out _);
    }

    private void HandleWorkerHeartbeat(long generation, WorkerHeartbeatEvent ev)
    {
        if (generation != CurrentGeneration)
            return;

        if (_freshness.ValidateHeartbeatSequence(ev))
        {
            _lastWorkerActivityHostMs = ev.HostReceiptMs;
        }
    }

    private void HandleWorkerResult(long generation, bool dryRunCalibration, WorkerResultEvent ev)
    {
        if (generation != CurrentGeneration)
            return;

        var hostNowMs = _clock.MonotonicMs();
        _lastWorkerActivityHostMs = ev.HostReceiptMs;

        if (!_freshness.TryValidateFreshResult(ev, hostNowMs, out _, out var staleReason))
        {
            _fsm.Reset("stale-ipc");
            _dispatcher.ReleaseAllInjectedInputs();
            UpdateSubstatus(TrackingSubstatus.Blocked, CoachFeedbackState.Blocked, GestureId.None, staleReason);
            return;
        }

        _lastCaptureAgeMs = Math.Round(ev.CaptureAgeMs, 1);
        if (_lastResultReceiptMs > 0)
        {
            var dt = ev.HostReceiptMs - _lastResultReceiptMs;
            if (dt is >= 10.0 and <= 1500.0)
            {
                var instFps = 1000.0 / dt;
                _liveFps = _liveFps <= 0.1 ? instFps : (_liveFps * 0.75 + instFps * 0.25);
            }
        }
        _lastResultReceiptMs = ev.HostReceiptMs;

        if (ev.MeanLuma.HasValue)
        {
            _latestMeanLuma = ev.MeanLuma.Value;
            _lighting = ErgonomicsAndSignalAdvisor.EvaluateLighting(ev.MeanLuma).Health;
        }

        if (ev.Points.Count == 21)
        {
            _lastHandSeenHostMs = hostNowMs;
        }

        AppSettings settingsSnap;
        ProfilesDocument profilesSnap;
        lock (_stateGate)
        {
            settingsSnap = _settings;
            profilesSnap = _profiles;
        }

        HandSeen?.Invoke(new HandSighting(ev.Points, _dryRunDraftMirror ?? settingsSnap.Mirror, ev.SecondPoints));

        if (dryRunCalibration)
        {
            AppSettings drySettings;
            AppProfile coachProfile;
            lock (_stateGate)
            {
                drySettings = BuildEffectiveDryRunSettings();
                coachProfile = ResolveCoachPracticeProfileLocked(_coachPracticeProfileId);
            }

            var dryDecision = _fsm.Step(ev.Points, ev.Hand, hostNowMs, drySettings, coachProfile, null, ev.SecondPoints);
            UpdateSubstatus(
                ev.Points.Count == 21 ? TrackingSubstatus.Tracking : TrackingSubstatus.NoHand,
                dryDecision.CoachState,
                dryDecision.ActiveCandidate,
                dryDecision.DiagnosticReasonVi,
                coachProfile.Id,
                coachProfile.Name,
                holdProgress: dryDecision.HoldProgress);
            DryRunFrameProcessed?.Invoke(new DryRunPreviewEvent(ev.Points, dryDecision, coachProfile.Name, IsSyntheticDemo: false));
            return;
        }

        if (!_dispatchEnabled || !_desiredOn || generation != CurrentGeneration)
            return;

        var fg = _foregroundContext.GetCurrentForeground();
        var resolved = ProfileResolver.Resolve(fg, profilesSnap, settingsSnap);

        if (fg.WindowHandle != _lastForegroundHwnd ||
            !string.Equals(resolved.Profile.Id, _lastResolvedProfileId, StringComparison.Ordinal))
        {
            _lastForegroundHwnd = fg.WindowHandle;
            _lastResolvedProfileId = resolved.Profile.Id;
            _lastInjectedCursorPoint = null;
            _fsm.Reset("foreground-context-changed");
            _dispatcher.ReleaseAllInjectedInputs();
            LaserOverlayUpdated?.Invoke(new LaserOverlayUpdate(false, new ScreenPoint(0, 0)));
        }

        if (settingsSnap.KeyboardAutoPauseEnabled ?? true)
        {
            var currentInputTick = _foregroundContext.GetLastUserInputTickMs();
            if (currentInputTick.HasValue)
            {
                if (_lastObservedUserInputTick.HasValue && currentInputTick.Value != _lastObservedUserInputTick.Value)
                {
                    var selfTick = _dispatcher.LastSelfInjectedTickMs;
                    var isSelfEcho = selfTick.HasValue &&
                        (unchecked(currentInputTick.Value - selfTick.Value) <= 90u ||
                         unchecked(selfTick.Value - currentInputTick.Value) <= 90u);
                    // Ignore echoes from our own SendInput calls (±90ms); pause on genuine physical typing/input!
                    if (!isSelfEcho)
                    {
                        _lastInjectedCursorPoint = null;
                        _dispatcher.ReleaseAllInjectedInputs();
                        _fsm.NotifyPhysicalInputOverride(
                            hostNowMs,
                            GestureFsm.KeyboardAutoPauseMs,
                            Say.It("Bạn đang gõ phím nên tay tạm nghỉ. Xòe tay để dùng tiếp.", "You are typing, so your hand is resting. Open your palm to carry on."));
                    }
                }
                _lastObservedUserInputTick = currentInputTick.Value;
            }
        }

        if (_lastInjectedCursorPoint.HasValue)
        {
            var actualCursor = _foregroundContext.GetPhysicalCursorPosition();
            var deltaPx = Math.Abs(actualCursor.X - _lastInjectedCursorPoint.Value.X) +
                          Math.Abs(actualCursor.Y - _lastInjectedCursorPoint.Value.Y);
            if (deltaPx > PhysicalMouseOverrideThresholdPx)
            {
                _lastInjectedCursorPoint = null;
                _fsm.NotifyPhysicalMouseOverride(hostNowMs);
            }
        }

        var contextBlock = resolved.IsBlockedTarget ? resolved.BlockedReasonVi : null;
        var decision = _fsm.Step(ev.Points, ev.Hand, hostNowMs, settingsSnap, resolved.Profile, contextBlock, ev.SecondPoints);

        var substatus = resolved.IsBlockedTarget
            ? TrackingSubstatus.Blocked
            : (ev.Points.Count == 21 ? TrackingSubstatus.Tracking : TrackingSubstatus.NoHand);

        // Final atomic safety gate check right before native OS call
        if (!_dispatchEnabled || !_desiredOn || generation != CurrentGeneration)
            return;

        // Hide presentation laser/spotlight whenever not actively pointing
        if (decision.Action is not ActionType.LaserPointer and not ActionType.SpotlightPointer &&
            decision.ActiveCandidate != GestureId.Point)
        {
            LaserOverlayUpdated?.Invoke(new LaserOverlayUpdate(false, new ScreenPoint(0, 0)));
        }

        string? actionLabelVi = null;
        if (decision.Action != ActionType.NoAction && !resolved.IsBlockedTarget && resolved.Profile.Id != "safe")
        {
            actionLabelVi = DispatchApprovedAction(generation, decision, settingsSnap, fg);
            if (actionLabelVi is not null &&
                settingsSnap.SoundFeedbackEnabled == true &&
                decision.Action is not ActionType.MoveCursor and not ActionType.LaserPointer and not ActionType.SpotlightPointer &&
                (hostNowMs - _lastSoundTickHostMs) >= 180.0)
            {
                _lastSoundTickHostMs = hostNowMs;
                _soundFeedback?.PlayActionTick();
            }
        }

        UpdateSubstatus(
            substatus,
            decision.CoachState,
            decision.ActiveCandidate,
            resolved.BlockedReasonVi ?? decision.DiagnosticReasonVi,
            resolved.Profile.Id,
            resolved.Profile.Name,
            actionLabelVi,
            decision.HoldProgress);
    }

    private string? DispatchApprovedAction(
        long generation,
        GestureFsmDecision decision,
        AppSettings settings,
        ForegroundSnapshot approvedFg)
    {
        if (!_dispatchEnabled || !_desiredOn || generation != CurrentGeneration)
            return null;

        // Re-verify foreground did not switch to a different window right before dispatch
        var liveFg = _foregroundContext.GetCurrentForeground();
        if (liveFg.WindowHandle != approvedFg.WindowHandle ||
            liveFg.ProcessId != approvedFg.ProcessId ||
            liveFg.IsElevated || liveFg.IsSecureOrLockedDesktop || liveFg.IsOwnApplication)
        {
            _fsm.Reset("foreground-race-rejected");
            return null;
        }

        switch (decision.Action)
        {
            case ActionType.MoveCursor when decision.NormalizedCursorX.HasValue && decision.NormalizedCursorY.HasValue:
            {
                var rect = _foregroundContext.GetMonitorWorkArea(settings.Calibration.MonitorId);
                var px = rect.Left + (int)Math.Round(decision.NormalizedCursorX.Value * Math.Max(1, rect.Width - 1));
                var py = rect.Top + (int)Math.Round(decision.NormalizedCursorY.Value * Math.Max(1, rect.Height - 1));
                px = Math.Clamp(px, rect.Left, Math.Max(rect.Left, rect.Right - 1));
                py = Math.Clamp(py, rect.Top, Math.Max(rect.Top, rect.Bottom - 1));
                var target = new ScreenPoint(px, py);
                if (_dispatchEnabled && _dispatcher.TryMoveCursor(target))
                {
                    _lastInjectedCursorPoint = target;
                }
                return null;
            }

            case ActionType.LaserPointer or ActionType.SpotlightPointer
                when decision.NormalizedCursorX.HasValue && decision.NormalizedCursorY.HasValue:
            {
                var rect = _foregroundContext.GetMonitorWorkArea(settings.Calibration.MonitorId);
                var px = rect.Left + (int)Math.Round(decision.NormalizedCursorX.Value * Math.Max(1, rect.Width - 1));
                var py = rect.Top + (int)Math.Round(decision.NormalizedCursorY.Value * Math.Max(1, rect.Height - 1));
                px = Math.Clamp(px, rect.Left, Math.Max(rect.Left, rect.Right - 1));
                py = Math.Clamp(py, rect.Top, Math.Max(rect.Top, rect.Bottom - 1));
                var isSpot = decision.Action == ActionType.SpotlightPointer;
                var spotRadius = Math.Clamp(settings.SpotlightRadiusDip ?? 118, 80, 200);
                LaserOverlayUpdated?.Invoke(new LaserOverlayUpdate(true, new ScreenPoint(px, py), IsSpotlightMode: isSpot, SpotlightRadiusDip: spotRadius));
                return null;
            }

            case ActionType.ZoomIn:
                return _dispatchEnabled && _dispatcher.TryZoom(+1, approvedFg) ? Say.It("Phóng to", "Zoomed in") : null;

            case ActionType.ZoomOut:
                return _dispatchEnabled && _dispatcher.TryZoom(-1, approvedFg) ? Say.It("Thu nhỏ", "Zoomed out") : null;

            case ActionType.SafeDragStart:
            {
                var cursor = _foregroundContext.GetPhysicalCursorPosition();
                if (!_foregroundContext.IsWindowUnderCursorMatchingForeground(approvedFg, cursor))
                {
                    _fsm.Reset("drag-target-mismatch");
                    return Say.It("Chỗ đó thuộc cửa sổ khác nên không kéo", "That belongs to another window, so no drag");
                }
                return _dispatchEnabled && _dispatcher.TryBeginTimedDrag(approvedFg, cursor)
                    ? Say.It("Đang kéo", "Dragging")
                    : null;
            }

            case ActionType.SafeDragEnd:
                _ = _dispatcher.TryEndTimedDrag();
                return Say.It("Đã thả ra", "Dropped");

            case ActionType.LeftClick:
            case ActionType.RightClick:
            case ActionType.DoubleClick:
            {
                var cursor = _foregroundContext.GetPhysicalCursorPosition();
                // Dual-target click guard: both foreground AND window under cursor must match approved target!
                if (!_foregroundContext.IsWindowUnderCursorMatchingForeground(approvedFg, cursor))
                {
                    return Say.It("Chỗ đó thuộc cửa sổ khác nên không bấm", "That belongs to another window, so no click");
                }

                bool clicked = decision.Action switch
                {
                    ActionType.RightClick => _dispatchEnabled && _dispatcher.TryRightClick(approvedFg, cursor),
                    ActionType.DoubleClick => _dispatchEnabled && _dispatcher.TryDoubleClick(approvedFg, cursor),
                    _ => _dispatchEnabled && _dispatcher.TryLeftClick(approvedFg, cursor)
                };

                if (!clicked)
                    return null;

                if (settings.Privacy.ShowActionFeedback && settings.ReducedMotion != true)
                {
                    LaserOverlayUpdated?.Invoke(new LaserOverlayUpdate(true, cursor, IsClickRipple: true));
                }

                return FormatActionNameVi(decision.Action);
            }

            case ActionType.ScrollUp:
            {
                var step = (int)Math.Round(120.0 * Math.Clamp(settings.ScrollSpeedMultiplier ?? 1.0, 0.5, 2.0));
                return _dispatchEnabled && _dispatcher.TryScroll(+step, approvedFg) ? Say.It("Cuộn lên", "Scrolled up") : null;
            }

            case ActionType.ScrollDown:
            {
                var step = (int)Math.Round(120.0 * Math.Clamp(settings.ScrollSpeedMultiplier ?? 1.0, 0.5, 2.0));
                return _dispatchEnabled && _dispatcher.TryScroll(-step, approvedFg) ? Say.It("Cuộn xuống", "Scrolled down") : null;
            }

            case ActionType.VolumeUp:
                return _dispatchEnabled && _dispatcher.TryAdjustVolume(+3) ? Say.It("To tiếng hơn", "Louder") : null;

            case ActionType.VolumeDown:
                return _dispatchEnabled && _dispatcher.TryAdjustVolume(-3) ? Say.It("Nhỏ tiếng hơn", "Quieter") : null;

            case ActionType.MediaPlayPause:
            case ActionType.MediaNext:
            case ActionType.MediaPrevious:
            case ActionType.SlideNext:
            case ActionType.SlidePrevious:
            {
                if (settings.EnableBrowserExtensionBridge == true &&
                    BrowserExtensionInterceptor is not null &&
                    BrowserExtensionInterceptor(decision.Action))
                {
                    return Say.It($"{FormatActionNameVi(decision.Action)} trong trình duyệt", $"{FormatActionNameVi(decision.Action)} in the browser");
                }

                return _dispatchEnabled && _dispatcher.TryMediaOrSlideAction(decision.Action, approvedFg)
                    ? FormatActionNameVi(decision.Action)
                    : null;
            }

            default:
                return null;
        }
    }

    private void HandleRuntimeWorkerError(long generation, ErrorCode code, string message)
    {
        if (generation != CurrentGeneration)
            return;

        ImmediateCutOffDispatch();
        _ = Task.Run(async () =>
        {
            await _lifecycleLock.WaitAsync().ConfigureAwait(false);
            try
            {
                if (_state is MasterState.Off)
                    return;
                var effectiveCode = code == ErrorCode.None ? ErrorCode.WORKER_EXITED : code;
                await TearDownWorkerLockedAsync(
                    MasterState.Error,
                    effectiveCode,
                    FormatErrorMessageVi(effectiveCode, message)).ConfigureAwait(false);
            }
            finally
            {
                _lifecycleLock.Release();
            }
        });
    }

    private void HandleUnexpectedWorkerExit(long generation, int exitCode)
    {
        if (generation != CurrentGeneration || !_desiredOn)
            return;

        HandleRuntimeWorkerError(generation, ErrorCode.WORKER_EXITED, Say.It($"Phần nhìn tay tự dừng (mã {exitCode}).", $"The hand reader quit (code {exitCode})."));
    }

    private async Task TearDownWorkerLockedAsync(MasterState finalState, ErrorCode err, string statusVi)
    {
        var wasActiveOn = _state == MasterState.On;
        var shouldPlayOffSound = wasActiveOn && finalState == MasterState.Off && _settings.SoundFeedbackEnabled == true;
        _dispatchEnabled = false;
        _isBatterySaverActive = false;
        _dispatcher.ReleaseAllInjectedInputs();
        LaserOverlayUpdated?.Invoke(new LaserOverlayUpdate(false, new ScreenPoint(0, 0)));
        _fsm.Reset("teardown");
        _lastInjectedCursorPoint = null;
        _latestMeanLuma = null;
        _lighting = LightingHealth.Unknown;
        _dryRunDraftRoi = null;
        _dryRunDraftHand = null;
        _dryRunDraftMirror = null;

        var cts = _sessionCts;
        _sessionCts = null;
        cts?.Cancel();

        var worker = _activeWorker;
        _activeWorker = null;

        if (worker is not null)
        {
            SetState(MasterState.Stopping, TrackingSubstatus.None, err, Say.It("Đang tắt camera.", "Turning the camera off."));
            try
            {
                await worker.StopProcessAsync(GracefulStopTimeout, ForceKillTimeout).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                finalState = MasterState.Error;
                err = ErrorCode.WORKER_TIMEOUT;
                statusVi = Say.It($"Không chắc camera đã tắt hẳn. Thoát ứng dụng rồi mở lại. {ex.Message}", $"Not sure the camera is fully off. Quit the app and open it again. {ex.Message}");
            }
            finally
            {
                await worker.DisposeAsync().ConfigureAwait(false);
            }
        }

        if (_watchdogTask is not null)
        {
            try { await _watchdogTask.ConfigureAwait(false); } catch { /* canceled */ }
            _watchdogTask = null;
        }

        cts?.Dispose();
        SetState(finalState, TrackingSubstatus.None, err, statusVi);
        if (shouldPlayOffSound)
        {
            _soundFeedback?.PlayMasterOff();
        }
    }

    private void SetState(MasterState state, TrackingSubstatus sub, ErrorCode err, string textVi)
    {
        MasterStatusSnapshot snap;
        lock (_stateGate)
        {
            _state = state;
            _substatus = sub;
            _lastError = err;
            _statusTextVi = textVi;
            if (state is MasterState.Off or MasterState.Error or MasterState.Stopping)
            {
                _activeProfileId = "safe";
                _activeProfileName = "An toàn";
                _activeCandidate = GestureId.None;
                _coachState = CoachFeedbackState.Ready;
                _blockedReasonVi = null;
                _holdProgress = 0.0;
                _lastActionTextVi = null;
                _lastActionAtMs = -1.0;
                _liveFps = 0.0;
                _lastCaptureAgeMs = null;
                _lastResultReceiptMs = -1.0;
                _lastObservedUserInputTick = null;
                if (state is MasterState.Off or MasterState.Error)
                {
                    _dryRunTransientSettings = null;
                    _dryRunTransientProfiles = null;
                }
            }
            snap = GetSnapshot();
        }
        StatusChanged?.Invoke(snap);
    }

    private void UpdateSubstatus(
        TrackingSubstatus sub,
        CoachFeedbackState coach,
        GestureId candidate,
        string? reasonVi,
        string? profileId = null,
        string? profileName = null,
        string? firedActionLabelVi = null,
        double holdProgress = 0.0)
    {
        MasterStatusSnapshot snap;
        lock (_stateGate)
        {
            if (_state is not MasterState.On and not MasterState.Calibrating)
                return;

            _substatus = sub;
            _coachState = coach;
            _activeCandidate = candidate;
            _blockedReasonVi = reasonVi;
            _holdProgress = Math.Clamp(holdProgress, 0.0, 1.0);
            if (profileId is not null)
                _activeProfileId = profileId;
            if (profileName is not null)
                _activeProfileName = profileName;
            if (firedActionLabelVi is not null)
            {
                _lastActionTextVi = firedActionLabelVi;
                _lastActionAtMs = _clock.MonotonicMs();
            }

            _statusTextVi = _state == MasterState.Calibrating
                ? Say.It("Camera đang bật để tập. Tay chưa điều khiển gì trên máy.", "The camera is on for practice. Nothing on your PC is controlled.")
                : sub switch
                {
                    TrackingSubstatus.Tracking => Say.It("Đang thấy tay bạn.", "I can see your hand."),
                    TrackingSubstatus.Blocked => reasonVi ?? Say.It("Ứng dụng này chưa được bật.", "This app is not turned on."),
                    _ => Say.It("Chưa thấy tay. Đưa tay vào trước camera.", "No hand yet. Hold one up to the camera.")
                };

            snap = GetSnapshot();
        }
        StatusChanged?.Invoke(snap);
    }

    public static string FormatActionNameVi(ActionType action) => action switch
    {
        ActionType.MoveCursor => Say.It("Di chuột", "Move the pointer"),
        ActionType.LeftClick => Say.It("Bấm chuột", "Click"),
        ActionType.RightClick => Say.It("Bấm chuột phải", "Right-click"),
        ActionType.DoubleClick => Say.It("Bấm đúp", "Double-click"),
        ActionType.ScrollUp => Say.It("Cuộn lên", "Scrolled up"),
        ActionType.ScrollDown => Say.It("Cuộn xuống", "Scrolled down"),
        ActionType.MediaPlayPause => Say.It("Phát hoặc dừng", "Play or pause"),
        ActionType.MediaNext => Say.It("Bài kế", "Next track"),
        ActionType.MediaPrevious => Say.It("Bài trước", "Previous track"),
        ActionType.VolumeUp => Say.It("To tiếng hơn", "Louder"),
        ActionType.VolumeDown => Say.It("Nhỏ tiếng hơn", "Quieter"),
        ActionType.SlideNext => Say.It("Trang kế", "Next page"),
        ActionType.SlidePrevious => Say.It("Trang trước", "Previous page"),
        ActionType.LaserPointer => Say.It("Chấm đỏ", "Red dot"),
        ActionType.SpotlightPointer => Say.It("Đèn rọi", "Spotlight"),
        ActionType.SafeDragStart => Say.It("Bắt đầu kéo", "Start dragging"),
        ActionType.SafeDragEnd => Say.It("Thả ra", "Drop"),
        ActionType.ZoomIn => Say.It("Phóng to", "Zoom in"),
        ActionType.ZoomOut => Say.It("Thu nhỏ", "Zoom out"),
        _ => Say.It("Không làm gì", "Nothing")
    };

    private static string FormatErrorMessageVi(ErrorCode code, string detail) => code switch
    {
        ErrorCode.CAMERA_BUSY => Say.It("Ứng dụng khác đang dùng camera. Đóng nó rồi bật lại.", "Another app is using the camera. Close it and try again."),
        ErrorCode.CAMERA_DENIED => Say.It("Windows đang không cho dùng camera.", "Windows is blocking the camera."),
        ErrorCode.CAMERA_MISSING => Say.It("Không thấy camera đâu. Xem lại dây cắm hoặc chọn camera khác.", "No camera found. Check the cable or choose another camera."),
        ErrorCode.MODEL_INVALID => Say.It("Bộ cài bị thiếu tệp nhìn tay. Giải nén lại bản tải về.", "The hand model file is missing or damaged. Unzip the download again."),
        ErrorCode.HOTKEY_CONFLICT => Say.It("Phím tắt đang bị ứng dụng khác dùng.", "Another app is using this shortcut."),
        ErrorCode.WORKER_TIMEOUT => Say.It("Camera đứng hình nên đã tắt.", "The camera froze, so it was turned off."),
        ErrorCode.PROTOCOL_INVALID => Say.It("Phần nhìn tay gửi dữ liệu lạ nên đã tắt.", "The hand reader sent bad data, so it was turned off."),
        _ => string.IsNullOrWhiteSpace(detail) ? Say.It("Có lỗi nên camera đã tắt.", "Something went wrong, so the camera was turned off.") : detail
    };

    public async ValueTask DisposeAsync()
    {
        await StopAsync("Đóng ứng dụng").ConfigureAwait(false);
        _lifecycleLock.Dispose();
    }
}
