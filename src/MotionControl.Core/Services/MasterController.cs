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
    private string _statusTextVi = "Đã tắt (Camera OFF)";
    private string? _lastActionTextVi;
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
                IsBatterySaverActive: _isBatterySaverActive);
        }
    }

    public void UpdateConfigurationWhenOff(AppSettings newSettings, ProfilesDocument newProfiles)
    {
        lock (_stateGate)
        {
            if (_state is not MasterState.Off and not MasterState.Error)
            {
                throw new InvalidOperationException("Chỉ được cập nhật cấu hình khi trạng thái tổng đang TẮT (OFF).");
            }

            _settings = newSettings.Clone();
            _profiles = newProfiles.Clone();
        }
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
            await TearDownWorkerLockedAsync(MasterState.Off, ErrorCode.None, "Đã tắt (Camera OFF)").ConfigureAwait(false);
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
                await TearDownWorkerLockedAsync(MasterState.Off, ErrorCode.None, "Đã tắt (Camera OFF)").ConfigureAwait(false);
                return;
            }

            if (_activeWorker is not null)
            {
                await TearDownWorkerLockedAsync(MasterState.Off, ErrorCode.None, "Khởi động lại phiên...").ConfigureAwait(false);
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
                dryRunCalibration ? "Đang mở camera (Chế độ tập thử / Hiệu chỉnh)..." : "Đang khởi động nhận diện...");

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
                await TearDownWorkerLockedAsync(MasterState.Off, ErrorCode.None, "Đã hủy khởi động (Camera OFF)").ConfigureAwait(false);
                return;
            }
            catch (Exception ex)
            {
                await TearDownWorkerLockedAsync(
                    MasterState.Error,
                    ErrorCode.WORKER_EXITED,
                    $"Không thể khởi chạy tiến trình worker: {ex.Message}").ConfigureAwait(false);
                return;
            }

            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cts.Token);
            var timeoutTask = _clock.DelayAsync(StartHandshakeTimeout, timeoutCts.Token);
            var completed = await Task.WhenAny(readyTcs.Task, startupErrorTcs.Task, timeoutTask).ConfigureAwait(false);
            timeoutCts.Cancel();

            if (!_desiredOn || cts.IsCancellationRequested || gen != CurrentGeneration)
            {
                await TearDownWorkerLockedAsync(MasterState.Off, ErrorCode.None, "Đã tắt (Camera OFF)").ConfigureAwait(false);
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
                    "Quá thời gian chờ mở camera/model (8s). Đã dừng tiến trình an toàn.").ConfigureAwait(false);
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
                    "Camera ĐANG BẬT — Chế độ Tập thử / Hiệu chỉnh (Không gửi lệnh OS)");
            }
            else
            {
                _dispatchEnabled = true;
                var onMsg = _isBatterySaverActive
                    ? "Đang bật (Camera ON · Tiết kiệm pin 12 FPS) — Đưa bàn tay xòe lên để bắt đầu"
                    : "Đang bật (Camera ON) — Đưa bàn tay xòe lên để bắt đầu";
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
                HandleRuntimeWorkerError(generation, ErrorCode.WORKER_TIMEOUT, "Worker không phản hồi nhịp tim >2s.");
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
                            "Tạm nghỉ nhường bàn phím/chuột (1.5s); xòe tay để dùng lại.");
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
                return _dispatchEnabled && _dispatcher.TryZoom(+1, approvedFg) ? "Phóng to (2 tay)" : null;

            case ActionType.ZoomOut:
                return _dispatchEnabled && _dispatcher.TryZoom(-1, approvedFg) ? "Thu nhỏ (2 tay)" : null;

            case ActionType.SafeDragStart:
            {
                var cursor = _foregroundContext.GetPhysicalCursorPosition();
                if (!_foregroundContext.IsWindowUnderCursorMatchingForeground(approvedFg, cursor))
                {
                    _fsm.Reset("drag-target-mismatch");
                    return "Đã chặn kéo-thả ngoài cửa sổ đang chọn";
                }
                return _dispatchEnabled && _dispatcher.TryBeginTimedDrag(approvedFg, cursor)
                    ? "Đang kéo-thả an toàn (tối đa 8s)"
                    : null;
            }

            case ActionType.SafeDragEnd:
                _ = _dispatcher.TryEndTimedDrag();
                return "Đã nhả kéo-thả";

            case ActionType.LeftClick:
            case ActionType.RightClick:
            case ActionType.DoubleClick:
            {
                var cursor = _foregroundContext.GetPhysicalCursorPosition();
                // Dual-target click guard: both foreground AND window under cursor must match approved target!
                if (!_foregroundContext.IsWindowUnderCursorMatchingForeground(approvedFg, cursor))
                {
                    return "Đã chặn click ngoài cửa sổ đang chọn";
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
                return _dispatchEnabled && _dispatcher.TryScroll(+step, approvedFg) ? "Cuộn lên" : null;
            }

            case ActionType.ScrollDown:
            {
                var step = (int)Math.Round(120.0 * Math.Clamp(settings.ScrollSpeedMultiplier ?? 1.0, 0.5, 2.0));
                return _dispatchEnabled && _dispatcher.TryScroll(-step, approvedFg) ? "Cuộn xuống" : null;
            }

            case ActionType.VolumeUp:
                return _dispatchEnabled && _dispatcher.TryAdjustVolume(+3) ? "Âm lượng +3%" : null;

            case ActionType.VolumeDown:
                return _dispatchEnabled && _dispatcher.TryAdjustVolume(-3) ? "Âm lượng -3%" : null;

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
                    return $"{FormatActionNameVi(decision.Action)} (Tab Trình duyệt)";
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

        HandleRuntimeWorkerError(generation, ErrorCode.WORKER_EXITED, $"Worker kết thúc bất ngờ (mã {exitCode}).");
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
            SetState(MasterState.Stopping, TrackingSubstatus.None, err, "Đang dừng nhận diện và nhả camera...");
            try
            {
                await worker.StopProcessAsync(GracefulStopTimeout, ForceKillTimeout).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                finalState = MasterState.Error;
                err = ErrorCode.WORKER_TIMEOUT;
                statusVi = $"Không thể xác minh tiến trình worker đã đóng sạch: {ex.Message}";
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
                _lastActionTextVi = firedActionLabelVi;

            _statusTextVi = _state == MasterState.Calibrating
                ? "Camera ĐANG BẬT — Tập thử / Hiệu chỉnh (Dry-run)"
                : sub switch
                {
                    TrackingSubstatus.Tracking => $"Đang nhận diện — Profile: {_activeProfileName}",
                    TrackingSubstatus.Blocked => reasonVi ?? "Tạm ngừng thao tác – ứng dụng không hỗ trợ",
                    _ => $"Camera ON (Chưa thấy tay) — Profile: {_activeProfileName}"
                };

            snap = GetSnapshot();
        }
        StatusChanged?.Invoke(snap);
    }

    public static string FormatActionNameVi(ActionType action) => action switch
    {
        ActionType.MoveCursor => "Di chuyển chuột",
        ActionType.LeftClick => "Click chuột trái",
        ActionType.RightClick => "Click chuột phải (Menu)",
        ActionType.DoubleClick => "Nhấp đúp chuột trái",
        ActionType.ScrollUp => "Cuộn lên",
        ActionType.ScrollDown => "Cuộn xuống",
        ActionType.MediaPlayPause => "Phát / Tạm dừng media",
        ActionType.MediaNext => "Bài tiếp theo",
        ActionType.MediaPrevious => "Bài trước đó",
        ActionType.VolumeUp => "Tăng âm lượng",
        ActionType.VolumeDown => "Giảm âm lượng",
        ActionType.SlideNext => "Slide tiếp theo",
        ActionType.SlidePrevious => "Slide trước đó",
        ActionType.LaserPointer => "Tia Laser trình chiếu",
        ActionType.SpotlightPointer => "Đèn rọi Spotlight trình chiếu",
        ActionType.SafeDragStart => "Bắt đầu Kéo-thả an toàn",
        ActionType.SafeDragEnd => "Nhả Kéo-thả",
        ActionType.ZoomIn => "Phóng to 2 tay",
        ActionType.ZoomOut => "Thu nhỏ 2 tay",
        _ => "Không thao tác"
    };

    private static string FormatErrorMessageVi(ErrorCode code, string detail) => code switch
    {
        ErrorCode.CAMERA_BUSY => "Camera đang bận bởi ứng dụng khác. Hãy đóng ứng dụng đang dùng webcam rồi bật lại.",
        ErrorCode.CAMERA_DENIED => "Windows đang chặn quyền truy cập Camera. Hãy bật quyền Camera trong Windows Settings > Privacy.",
        ErrorCode.CAMERA_MISSING => "Không tìm thấy thiết bị webcam đã chọn. Hãy kiểm tra kết nối USB hoặc chọn lại camera.",
        ErrorCode.MODEL_INVALID => "Tệp mô hình nhận diện tay bị thiếu hoặc sai mã băm SHA-256. Vui lòng cài lại gói ứng dụng.",
        ErrorCode.HOTKEY_CONFLICT => "Phím tắt tổng bị trùng với ứng dụng khác. Hãy đổi phím tắt trong Cài đặt hoặc bật từ khay hệ thống.",
        ErrorCode.WORKER_TIMEOUT => "Tiến trình nhận diện phản hồi quá hạn nên đã được đóng an toàn.",
        ErrorCode.PROTOCOL_INVALID => "Dữ liệu giao tiếp nội bộ không hợp lệ; đã khóa thao tác an toàn.",
        _ => string.IsNullOrWhiteSpace(detail) ? "Đã xảy ra lỗi nhận diện; đã dừng camera an toàn." : detail
    };

    public async ValueTask DisposeAsync()
    {
        await StopAsync("Đóng ứng dụng").ConfigureAwait(false);
        _lifecycleLock.Dispose();
    }
}
