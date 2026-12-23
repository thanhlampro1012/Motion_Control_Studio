using MotionControl.Core.Contracts;

namespace MotionControl.Core.Services;

public sealed record GestureFsmDecision(
    ActionType Action,
    GestureId FiredGesture,
    GestureId ActiveCandidate,
    CoachFeedbackState CoachState,
    bool IsArmed,
    double? NormalizedCursorX,
    double? NormalizedCursorY,
    string? DiagnosticReasonVi,
    double HoldProgress = 0.0)
{
    public static GestureFsmDecision None(
        CoachFeedbackState coachState,
        bool isArmed,
        GestureId candidate = GestureId.None,
        string? reasonVi = null,
        double holdProgress = 0.0) =>
        new(ActionType.NoAction, GestureId.None, candidate, coachState, isArmed, null, null, reasonVi, Math.Clamp(holdProgress, 0.0, 1.0));
}

/// <summary>
/// Deterministic Gesture State Machine & Action Arbiter per docs/08_CONTRACTS.md and docs/12_MVP_REFINEMENT.md.
/// Priority: safety (disarm/cooldown/freshness) > click > scroll > swipe > media > pointer.
/// </summary>
public sealed class GestureFsm
{
    public const double InitialNeutralArmMs = 300.0;
    public const double PostActionNeutralRearmMs = 200.0;
    public const double FistDisarmMs = 200.0;
    public const double PointHoldMs = 150.0;
    public const double PointerStableDwellForClickMs = 200.0;
    public const double ClickCooldownMs = 350.0;
    public const double DiscreteActionCooldownMs = 700.0;
    public const double VictoryHoldMs = 400.0;
    public const double ThumbHoldMs = 400.0;
    public const double PalmHoldMediaMs = 500.0;
    public const double LostHandDisarmMs = 150.0;
    public const double NoFrameStopInputMs = 500.0;
    public const double ScrollStepIntervalMs = 200.0; // max 5 steps/s
    public const double PointerMinIntervalMs = 50.0;  // max 20 updates/s
    public const double PhysicalMousePauseMs = 500.0;
    public const double KeyboardAutoPauseMs = 1500.0;
    public const double TimedDragHoldEntryMs = 420.0;
    public const double MaxSafeDragDurationMs = 8000.0;
    public const double CustomPoseHoldMs = 400.0;

    private readonly OneEuroPointFilter _oneEuroCursorFilter = new(minCutoffHz: 0.85, beta: 2.40, derivativeCutoffHz: 1.2, microDeadzone: 0.0018);
    private readonly TimeBasedPointSmoother _cursorSmoother = new(timeConstantMs: 42.0, deadzone: 0.003);
    private readonly TimeBasedPointSmoother _palmSmoother = new(timeConstantMs: 35.0, deadzone: 0.002);
    private readonly TwoHandSpatialAnalyzer _twoHandAnalyzer = new();

    private bool _isArmed;
    private bool _requiresNeutralRearm;
    private bool _pinchLatchReleased = true;
    private bool _isTimedDragActive;
    private double _timedDragStartedAtMs = -1.0;
    private double _dragCandidateStartMs = -1.0;
    private string? _customPoseCandidateId;
    private double _customPoseStartMs = -1.0;
    private double _lastValidHandMs = -1.0;
    private double _lastAnyFrameMs = -1.0;
    private double _cooldownUntilMs = -1.0;
    private double _lastClickMs = -1000.0;
    private double _lastScrollStepMs = -1000.0;
    private double _lastPointerEmitMs = -1000.0;
    private double _physicalOverrideUntilMs = -1.0;
    private string _physicalOverrideReasonVi = Say.It("Bạn vừa động vào chuột nên tay tạm nghỉ. Xòe tay để dùng tiếp.", "You touched the mouse, so your hand is resting. Open your palm to carry on.");

    private DetectedPose _currentPose = DetectedPose.InvalidOrAmbiguous;
    private double _poseStartMs;
    private double _poseAnchorPalmX;
    private double _poseAnchorPalmY;
    private double _scrollAnchorY;

    private bool _pointReady;
    private double _pointerStableSinceMs = -1.0;
    private double _lastCursorNormX = 0.5;
    private double _lastCursorNormY = 0.5;

    private double _swipeStartMs = -1.0;
    private double _swipeStartRoiX;
    private double _swipeStartRoiY;
    private bool _swipeEligibleAfterNeutral;

    public bool IsArmed => _isArmed;
    public bool IsTimedDragActive => _isTimedDragActive;

    public void Reset(string? reason = null)
    {
        _isArmed = false;
        _requiresNeutralRearm = false;
        _pinchLatchReleased = true;
        _isTimedDragActive = false;
        _timedDragStartedAtMs = -1.0;
        _dragCandidateStartMs = -1.0;
        _customPoseCandidateId = null;
        _customPoseStartMs = -1.0;
        _lastValidHandMs = -1.0;
        _currentPose = DetectedPose.InvalidOrAmbiguous;
        _poseStartMs = 0;
        _pointReady = false;
        _pointerStableSinceMs = -1.0;
        _swipeStartMs = -1.0;
        _swipeEligibleAfterNeutral = false;
        _oneEuroCursorFilter.Reset();
        _cursorSmoother.Reset();
        _palmSmoother.Reset();
        _twoHandAnalyzer.Reset();

        if (reason is null or "session-start" or "off-gate" or "teardown" or "coach-reset")
        {
            _lastAnyFrameMs = -1.0;
            _cooldownUntilMs = -1.0;
            _lastClickMs = -1000.0;
            _lastScrollStepMs = -1000.0;
            _lastPointerEmitMs = -1000.0;
            _physicalOverrideUntilMs = -1.0;
        }
    }

    public void NotifyPhysicalMouseOverride(double nowMs) =>
        NotifyPhysicalInputOverride(nowMs, PhysicalMousePauseMs, Say.It("Bạn vừa động vào chuột nên tay tạm nghỉ. Xòe tay để dùng tiếp.", "You touched the mouse, so your hand is resting. Open your palm to carry on."));

    public void NotifyPhysicalInputOverride(double nowMs, double pauseMs, string? reasonVi = null)
    {
        Reset("physical-input-override");
        _physicalOverrideUntilMs = Math.Max(_physicalOverrideUntilMs, nowMs + Math.Clamp(pauseMs, 250.0, 5000.0));
        if (!string.IsNullOrWhiteSpace(reasonVi))
            _physicalOverrideReasonVi = reasonVi;
    }

    public GestureFsmDecision EvaluateNoFrameTimeout(double nowMs)
    {
        if (_lastAnyFrameMs >= 0 && (nowMs - _lastAnyFrameMs) > NoFrameStopInputMs)
        {
            Reset("no-frame-timeout");
            return GestureFsmDecision.None(CoachFeedbackState.Blocked, false, GestureId.None, Say.It("Camera chưa gửi hình mới. Đợi một chút.", "No new picture from the camera yet. One moment."));
        }
        return GestureFsmDecision.None(_isArmed ? CoachFeedbackState.Armed : CoachFeedbackState.Ready, _isArmed);
    }

    public GestureFsmDecision Step(
        IReadOnlyList<LandmarkPoint3D> points,
        string? detectedHandedness,
        double nowMs,
        AppSettings settings,
        AppProfile activeProfile,
        string? contextBlockedReasonVi = null,
        IReadOnlyList<LandmarkPoint3D>? secondHandPoints = null)
    {
        _lastAnyFrameMs = nowMs;

        if (!string.IsNullOrEmpty(contextBlockedReasonVi))
        {
            Reset("blocked-context");
            return GestureFsmDecision.None(CoachFeedbackState.Blocked, false, GestureId.None, contextBlockedReasonVi);
        }

        if (nowMs < _physicalOverrideUntilMs)
        {
            return GestureFsmDecision.None(
                CoachFeedbackState.Ready,
                false,
                GestureId.None,
                _physicalOverrideReasonVi);
        }

        if (points is null || points.Count == 0)
        {
            if (_isTimedDragActive)
            {
                _isTimedDragActive = false;
                _dragCandidateStartMs = -1.0;
                Reset("drag-lost-hand");
                return new GestureFsmDecision(
                    ActionType.SafeDragEnd, GestureId.None, GestureId.None,
                    CoachFeedbackState.Blocked, false, null, null,
                    Say.It("Không thấy tay nữa nên đã thả ra.", "Lost sight of your hand, so the drag was dropped."));
            }

            if (_lastValidHandMs >= 0 && (nowMs - _lastValidHandMs) > LostHandDisarmMs)
            {
                Reset("lost-hand");
            }
            return GestureFsmDecision.None(CoachFeedbackState.Blocked, _isArmed, GestureId.None, Say.It("Chưa thấy tay. Đưa tay vào trước camera.", "No hand yet. Hold one up to the camera."));
        }

        var pinchThreshold = Math.Clamp(settings.PinchThreshold ?? 0.20, 0.14, 0.28);
        var pinchReleaseThreshold = Math.Clamp(pinchThreshold + 0.10, 0.24, 0.38);
        var swipeDistanceThreshold = Math.Clamp(settings.SwipeDistanceThreshold ?? 0.22, 0.16, 0.34);

        if (!LandmarkGeometry.TryExtractFeatures(
                points,
                settings.Mirror,
                detectedHandedness,
                settings.PreferredHand,
                out var feat,
                out var rejectReason,
                pinchThreshold))
        {
            if (_isTimedDragActive)
            {
                _isTimedDragActive = false;
                _dragCandidateStartMs = -1.0;
                Reset("drag-quality-lost");
                return new GestureFsmDecision(
                    ActionType.SafeDragEnd, GestureId.None, GestureId.None,
                    CoachFeedbackState.Blocked, false, null, null,
                    Say.It("Tay nhìn không rõ nên đã thả ra.", "Your hand got blurry, so the drag was dropped."));
            }

            if (_lastValidHandMs >= 0 && (nowMs - _lastValidHandMs) > LostHandDisarmMs)
            {
                Reset("quality-lost");
            }
            return GestureFsmDecision.None(CoachFeedbackState.Blocked, _isArmed, GestureId.None, rejectReason);
        }

        _lastValidHandMs = nowMs;

        // Opt-in Two-Hand Spatial Zoom (when both hands present & enabled in settings + profile)
        if (settings.EnableTwoHandGestures == true &&
            (activeProfile.AllowTwoHandZoom == true || activeProfile.Id == "coach-all") &&
            secondHandPoints is { Count: 21 })
        {
            var zoomAct = _twoHandAnalyzer.Evaluate(points, secondHandPoints, settings.Mirror, nowMs);
            if (zoomAct is ActionType.ZoomIn or ActionType.ZoomOut)
            {
                return new GestureFsmDecision(
                    zoomAct,
                    GestureId.TwoHandPinchZoom,
                    GestureId.TwoHandPinchZoom,
                    CoachFeedbackState.Armed,
                    true,
                    null,
                    null,
                    zoomAct == ActionType.ZoomIn ? Say.It("Phóng to.", "Zoomed in.") : Say.It("Thu nhỏ.", "Zoomed out."));
            }
        }
        else
        {
            _twoHandAnalyzer.Reset();
        }

        // Active Safe Timed Drag lifecycle: enforce 8s safety fuse & immediate release when pinch opens
        if (_isTimedDragActive)
        {
            if ((nowMs - _timedDragStartedAtMs) >= MaxSafeDragDurationMs ||
                feat.Pose == DetectedPose.Fist ||
                feat.PinchRatio > (pinchThreshold + 0.08))
            {
                _isTimedDragActive = false;
                _dragCandidateStartMs = -1.0;
                _pinchLatchReleased = feat.PinchRatio > (pinchThreshold + 0.08);
                _lastClickMs = nowMs;
                return new GestureFsmDecision(
                    ActionType.SafeDragEnd,
                    GestureId.Pinch,
                    GestureId.None,
                    CoachFeedbackState.Armed,
                    _isArmed,
                    _lastCursorNormX,
                    _lastCursorNormY,
                    Say.It("Đã thả ra.", "Dropped."));
            }

            var (dragMapX, dragMapY) = LandmarkGeometry.MapRoiToUnitScreen(
                feat.IndexTipX,
                feat.IndexTipY,
                settings.Calibration.Roi,
                settings.Calibration.Sensitivity);

            var (dragX, dragY, _) = UpdatePointerFilter(dragMapX, dragMapY, nowMs, null, settings);
            _lastCursorNormX = dragX;
            _lastCursorNormY = dragY;
            var remainingRatio = Math.Clamp(1.0 - (nowMs - _timedDragStartedAtMs) / MaxSafeDragDurationMs, 0.0, 1.0);

            if (nowMs - _lastPointerEmitMs >= PointerMinIntervalMs)
            {
                _lastPointerEmitMs = nowMs;
                return new GestureFsmDecision(
                    ActionType.MoveCursor,
                    GestureId.Pinch,
                    GestureId.Pinch,
                    CoachFeedbackState.Armed,
                    true,
                    dragX,
                    dragY,
                    Say.It("Đang kéo. Mở ngón tay để thả.", "Dragging. Open your fingers to drop."),
                    remainingRatio);
            }

            return GestureFsmDecision.None(CoachFeedbackState.Armed, true, GestureId.Pinch, Say.It("Đang kéo. Mở ngón tay để thả.", "Dragging. Open your fingers to drop."), remainingRatio);
        }

        // If user was tapping a short pinch (<420ms) in AllowSafeTimedDrag mode and just released pinch -> fire atomic Pinch action!
        if (_dragCandidateStartMs >= 0 && feat.Pose != DetectedPose.Pinch && feat.PinchRatio > 0.24)
        {
            var heldMs = nowMs - _dragCandidateStartMs;
            _dragCandidateStartMs = -1.0;
            if (heldMs < TimedDragHoldEntryMs && (nowMs - _lastClickMs) >= ClickCooldownMs &&
                activeProfile.Actions.TryGetValue("pinch", out var tapBind) &&
                tapBind.Primary is ActionType.LeftClick or ActionType.RightClick or ActionType.DoubleClick)
            {
                _lastClickMs = nowMs;
                return new GestureFsmDecision(
                    tapBind.Primary,
                    GestureId.Pinch,
                    GestureId.Pinch,
                    CoachFeedbackState.Armed,
                    true,
                    _lastCursorNormX,
                    _lastCursorNormY,
                    MasterController.FormatActionNameVi(tapBind.Primary) + ".");
            }
        }

        if (feat.PinchRatio > pinchReleaseThreshold)
        {
            _pinchLatchReleased = true;
        }

        var (smoothPalmX, smoothPalmY, palmSpeed) = _palmSmoother.Update(feat.PalmCenterX, feat.PalmCenterY, nowMs);
        var roi = settings.Calibration.Roi;
        var roiWidth = Math.Max(0.25, roi.XMax - roi.XMin);
        var roiHeight = Math.Max(0.25, roi.YMax - roi.YMin);

        if (feat.Pose != _currentPose)
        {
            var previousPose = _currentPose;
            _currentPose = feat.Pose;
            _poseStartMs = nowMs;
            _poseAnchorPalmX = smoothPalmX;
            _poseAnchorPalmY = smoothPalmY;
            _scrollAnchorY = smoothPalmY;

            if (previousPose == DetectedPose.NeutralOpenPalm && _isArmed && !_requiresNeutralRearm)
            {
                _swipeStartMs = nowMs;
                _swipeStartRoiX = smoothPalmX;
                _swipeStartRoiY = smoothPalmY;
                _swipeEligibleAfterNeutral = true;
            }
        }

        var poseHoldMs = nowMs - _poseStartMs;

        // 1. Safety priority: Fist always disarms
        if (feat.Pose == DetectedPose.Fist)
        {
            _pointReady = false;
            if (poseHoldMs >= FistDisarmMs)
            {
                Reset("fist-disarm");
                return GestureFsmDecision.None(CoachFeedbackState.Ready, false, GestureId.Fist, Say.It("Đang nghỉ. Xòe tay để dùng tiếp.", "Resting. Open your palm to carry on."), 1.0);
            }
            return GestureFsmDecision.None(
                _isArmed ? CoachFeedbackState.Armed : CoachFeedbackState.Ready,
                _isArmed,
                GestureId.Fist,
                Say.It("Nắm thêm chút nữa để nghỉ.", "Hold the fist a little longer to rest."),
                poseHoldMs / FistDisarmMs);
        }

        // 2. Neutral open palm: arms initially (>=300ms) or rearms after discrete action (>=200ms)
        if (feat.Pose == DetectedPose.NeutralOpenPalm)
        {
            _pointReady = false;
            _pointerStableSinceMs = -1.0;
            var neededMs = _isArmed ? PostActionNeutralRearmMs : InitialNeutralArmMs;
            var neutralProgress = _isArmed && !_requiresNeutralRearm
                ? 1.0
                : Math.Clamp(poseHoldMs / neededMs, 0.0, 1.0);

            if (palmSpeed < 0.45)
            {
                if (poseHoldMs >= neededMs)
                {
                    var wasDisarmedOrRearming = !_isArmed || _requiresNeutralRearm;
                    _isArmed = true;
                    _requiresNeutralRearm = false;

                    if (wasDisarmedOrRearming || palmSpeed < 0.08 || !_swipeEligibleAfterNeutral)
                    {
                        _swipeStartMs = nowMs;
                        _swipeStartRoiX = smoothPalmX;
                        _swipeStartRoiY = smoothPalmY;
                        _swipeEligibleAfterNeutral = true;
                    }

                    if (wasDisarmedOrRearming || palmSpeed < 0.08)
                    {
                        return GestureFsmDecision.None(CoachFeedbackState.Armed, true, GestureId.Neutral, Say.It("Sẵn sàng.", "Ready."), 1.0);
                    }
                }
            }

            // Even while in open-palm pose, check if user is performing a clean horizontal swipe after already armed!
            if (_isArmed && !_requiresNeutralRearm && _swipeEligibleAfterNeutral && nowMs >= _cooldownUntilMs)
            {
                var swipeDecision = TryEvaluateSwipe(smoothPalmX, smoothPalmY, roiWidth, roiHeight, nowMs, activeProfile, swipeDistanceThreshold);
                if (swipeDecision is not null)
                {
                    return swipeDecision;
                }
            }

            return GestureFsmDecision.None(
                _isArmed && !_requiresNeutralRearm ? CoachFeedbackState.Armed : CoachFeedbackState.Ready,
                _isArmed,
                GestureId.Neutral,
                _isArmed ? Say.It("Sẵn sàng.", "Ready.") : Say.It("Giữ bàn tay xòe thêm chút nữa.", "Keep your palm open a moment longer."),
                neutralProgress);
        }

        // Must be armed before any non-neutral gesture can act
        if (!_isArmed)
        {
            return GestureFsmDecision.None(
                CoachFeedbackState.Ready,
                false,
                GestureId.None,
                Say.It("Xòe bàn tay ra trước đã.", "Open your palm first."));
        }

        // Check active swipe window right after leaving neutral (200..600 ms)
        if (!_requiresNeutralRearm && _swipeEligibleAfterNeutral && nowMs >= _cooldownUntilMs &&
            feat.Pose is not DetectedPose.Point and not DetectedPose.Pinch and not DetectedPose.TwoFingers)
        {
            var swipeDecision = TryEvaluateSwipe(smoothPalmX, smoothPalmY, roiWidth, roiHeight, nowMs, activeProfile, swipeDistanceThreshold);
            if (swipeDecision is not null)
            {
                return swipeDecision;
            }
        }

        if (_requiresNeutralRearm)
        {
            return GestureFsmDecision.None(
                CoachFeedbackState.Ready,
                true,
                GestureId.None,
                Say.It("Xòe tay lại rồi làm động tác kế tiếp.", "Open your palm again before the next move."));
        }

        // 3. Click / Safe Timed Drag priority (Pinch from stable armed Point)
        if (feat.Pose == DetectedPose.Pinch)
        {
            if (!activeProfile.Actions.TryGetValue("pinch", out var pinchBind) ||
                pinchBind.Primary is not (ActionType.LeftClick or ActionType.RightClick or ActionType.DoubleClick))
            {
                return GestureFsmDecision.None(CoachFeedbackState.Armed, true, GestureId.Pinch, Say.It("Ứng dụng này chưa dùng động tác chụm.", "Pinching is not used in this app."));
            }

            if (activeProfile.AllowSafeTimedDrag == true)
            {
                if (_dragCandidateStartMs < 0)
                {
                    var pointerStableForDrag = _pointReady && _pointerStableSinceMs >= 0 &&
                                               (nowMs - _pointerStableSinceMs) >= PointerStableDwellForClickMs;
                    if (!pointerStableForDrag || !_pinchLatchReleased)
                    {
                        return GestureFsmDecision.None(CoachFeedbackState.Armed, true, GestureId.Pinch, Say.It("Giữ yên ngón trỏ một chút rồi hãy chụm.", "Hold your finger still for a moment, then pinch."));
                    }
                    _dragCandidateStartMs = nowMs;
                    return GestureFsmDecision.None(CoachFeedbackState.Armed, true, GestureId.Pinch, Say.It("Mở ra ngay là bấm, giữ thêm là kéo.", "Let go now to click, keep holding to drag."));
                }

                var dragHoldRatio = Math.Clamp((nowMs - _dragCandidateStartMs) / TimedDragHoldEntryMs, 0.0, 1.0);
                if ((nowMs - _dragCandidateStartMs) >= TimedDragHoldEntryMs)
                {
                    _dragCandidateStartMs = -1.0;
                    _pinchLatchReleased = false;
                    _isTimedDragActive = true;
                    _timedDragStartedAtMs = nowMs;
                    return new GestureFsmDecision(
                        ActionType.SafeDragStart,
                        GestureId.Pinch,
                        GestureId.Pinch,
                        CoachFeedbackState.Armed,
                        true,
                        _lastCursorNormX,
                        _lastCursorNormY,
                        Say.It("Bắt đầu kéo.", "Drag started."),
                        1.0);
                }

                return GestureFsmDecision.None(CoachFeedbackState.Armed, true, GestureId.Pinch, Say.It("Giữ thêm chút nữa để kéo.", "Hold a little longer to drag."), dragHoldRatio);
            }

            // Default P0 atomic LeftClick mode (pointer updates suppressed during pinch)
            var pointerWasStable = _pointReady && _pointerStableSinceMs >= 0 &&
                                   (nowMs - _pointerStableSinceMs) >= PointerStableDwellForClickMs;

            if (!_pinchLatchReleased)
            {
                return GestureFsmDecision.None(CoachFeedbackState.Armed, true, GestureId.Pinch, Say.It("Mở hai ngón ra rồi chụm lại lần nữa.", "Open your fingers, then pinch again."));
            }

            if (!pointerWasStable)
            {
                return GestureFsmDecision.None(CoachFeedbackState.Armed, true, GestureId.Pinch, Say.It("Giữ yên ngón trỏ một chút rồi hãy chụm.", "Hold your finger still for a moment, then pinch."));
            }

            if (nowMs - _lastClickMs < ClickCooldownMs)
            {
                return GestureFsmDecision.None(CoachFeedbackState.Armed, true, GestureId.Pinch, Say.It("Chậm lại một nhịp.", "Slow down a beat."));
            }

            _pinchLatchReleased = false;
            _lastClickMs = nowMs;
            return new GestureFsmDecision(
                Action: pinchBind.Primary,
                FiredGesture: GestureId.Pinch,
                ActiveCandidate: GestureId.Pinch,
                CoachState: CoachFeedbackState.Armed,
                IsArmed: true,
                NormalizedCursorX: _lastCursorNormX,
                NormalizedCursorY: _lastCursorNormY,
                DiagnosticReasonVi: MasterController.FormatActionNameVi(pinchBind.Primary) + ".");
        }

        // 4. Scroll / VictoryHold (TwoFingers pose — disjoint by profile & movement)
        if (feat.Pose == DetectedPose.TwoFingers)
        {
            _pointReady = false;
            _swipeEligibleAfterNeutral = false;

            var hasScroll = activeProfile.Actions.TryGetValue("twoFingerScroll", out var scrollBind) && scrollBind.IsDirectionalPair;
            var hasVictory = activeProfile.Actions.TryGetValue("victoryHold", out var victoryBind) && !victoryBind.IsDirectionalPair;

            if (hasScroll && hasVictory)
            {
                // Fail closed on ambiguous configuration
                return GestureFsmDecision.None(CoachFeedbackState.Blocked, true, GestureId.None, Say.It("Hai ngón đang được giao hai việc. Vào chỉnh lại ứng dụng này.", "Two fingers have two jobs here. Edit this app to pick one."));
            }

            if (hasScroll)
            {
                var dyNorm = (smoothPalmY - _scrollAnchorY) / roiHeight;
                const double scrollDeadzone = 0.055;
                if (Math.Abs(dyNorm) >= scrollDeadzone && (nowMs - _lastScrollStepMs) >= ScrollStepIntervalMs)
                {
                    _lastScrollStepMs = nowMs;
                    _scrollAnchorY = smoothPalmY;
                    var scrollAct = dyNorm < 0 ? scrollBind!.Primary : scrollBind!.Secondary!.Value;
                    return new GestureFsmDecision(
                        Action: scrollAct,
                        FiredGesture: GestureId.TwoFingerScroll,
                        ActiveCandidate: GestureId.TwoFingerScroll,
                        CoachState: CoachFeedbackState.Armed,
                        IsArmed: true,
                        NormalizedCursorX: null,
                        NormalizedCursorY: null,
                        DiagnosticReasonVi: scrollAct == ActionType.ScrollUp ? Say.It("Cuộn lên.", "Scrolled up.") : Say.It("Cuộn xuống.", "Scrolled down."));
                }

                return GestureFsmDecision.None(CoachFeedbackState.Armed, true, GestureId.TwoFingerScroll, Say.It("Đưa hai ngón lên hoặc xuống để cuộn.", "Move two fingers up or down to scroll."));
            }

            if (hasVictory && nowMs >= _cooldownUntilMs)
            {
                var drift = LandmarkGeometry.Dist(smoothPalmX, smoothPalmY, _poseAnchorPalmX, _poseAnchorPalmY);
                if (drift > 0.045)
                {
                    _poseStartMs = nowMs;
                    _poseAnchorPalmX = smoothPalmX;
                    _poseAnchorPalmY = smoothPalmY;
                }
                else if (poseHoldMs >= VictoryHoldMs)
                {
                    return FireDiscrete(victoryBind!.Primary, GestureId.VictoryHold, nowMs, Say.It("Phát hoặc dừng.", "Played or paused."));
                }

                return GestureFsmDecision.None(CoachFeedbackState.Armed, true, GestureId.VictoryHold, Say.It("Giữ yên chữ V thêm chút nữa.", "Keep the V still a little longer."), poseHoldMs / VictoryHoldMs);
            }
        }

        // 5. Media & discrete poses (PalmHoldMedia, ThumbUp, ThumbDown)
        if (feat.Pose == DetectedPose.PalmFourFingersThumbFolded)
        {
            _pointReady = false;
            if (activeProfile.BrowserMediaEnabled == true &&
                activeProfile.Actions.TryGetValue("palmHoldMedia", out var palmBind) &&
                nowMs >= _cooldownUntilMs)
            {
                var drift = LandmarkGeometry.Dist(smoothPalmX, smoothPalmY, _poseAnchorPalmX, _poseAnchorPalmY);
                if (drift > 0.045)
                {
                    // Ambiguity with swipe -> reset hold timer; no action until stable or next neutral
                    _poseStartMs = nowMs;
                    _poseAnchorPalmX = smoothPalmX;
                    _poseAnchorPalmY = smoothPalmY;
                    return GestureFsmDecision.None(CoachFeedbackState.Armed, true, GestureId.PalmHoldMedia, Say.It("Giữ yên bốn ngón, đừng đưa tay đi.", "Keep your four fingers still."), 0.0);
                }

                if (poseHoldMs >= PalmHoldMediaMs)
                {
                    return FireDiscrete(palmBind.Primary, GestureId.PalmHoldMedia, nowMs, Say.It("Phát hoặc dừng.", "Played or paused."));
                }

                return GestureFsmDecision.None(CoachFeedbackState.Armed, true, GestureId.PalmHoldMedia, Say.It("Giữ yên bốn ngón thêm chút nữa.", "Keep your four fingers still a little longer."), poseHoldMs / PalmHoldMediaMs);
            }
        }

        if (feat.Pose is DetectedPose.ThumbUp or DetectedPose.ThumbDown)
        {
            _pointReady = false;
            _swipeEligibleAfterNeutral = false;
            var key = feat.Pose == DetectedPose.ThumbUp ? "thumbUp" : "thumbDown";
            var gid = feat.Pose == DetectedPose.ThumbUp ? GestureId.ThumbUp : GestureId.ThumbDown;

            if (activeProfile.Actions.TryGetValue(key, out var thumbBind) && nowMs >= _cooldownUntilMs)
            {
                if (poseHoldMs >= ThumbHoldMs)
                {
                    return FireDiscrete(
                        thumbBind.Primary,
                        gid,
                        nowMs,
                        feat.Pose == DetectedPose.ThumbUp ? Say.It("To tiếng hơn.", "Louder.") : Say.It("Nhỏ tiếng hơn.", "Quieter."));
                }
                return GestureFsmDecision.None(CoachFeedbackState.Armed, true, gid, Say.It("Giữ ngón cái thêm chút nữa.", "Keep your thumb there a little longer."), poseHoldMs / ThumbHoldMs);
            }
        }

        // 6. Continuous pointer or Presentation Virtual Laser priority (Point pose)
        if (feat.Pose == DetectedPose.Point)
        {
            _swipeEligibleAfterNeutral = false;
            _customPoseCandidateId = null;

            var hasMoveCursor = activeProfile.Actions.TryGetValue("point", out var pointBind) &&
                                pointBind.Primary == ActionType.MoveCursor;
            var pointerMode = activeProfile.PresentationPointerMode?.ToLowerInvariant();
            var isSpotlight = !hasMoveCursor && string.Equals(pointerMode, "spotlight", StringComparison.Ordinal);
            var isLaser = !hasMoveCursor && !isSpotlight &&
                          (string.Equals(pointerMode, "laser", StringComparison.Ordinal) || activeProfile.EnablePresentationLaser == true);

            if (!hasMoveCursor && !isLaser && !isSpotlight)
            {
                return GestureFsmDecision.None(CoachFeedbackState.Armed, true, GestureId.Point, Say.It("Ứng dụng này chưa dùng động tác trỏ.", "Pointing is not used in this app."));
            }

            var (mappedX, mappedY) = LandmarkGeometry.MapRoiToUnitScreen(
                feat.IndexTipX,
                feat.IndexTipY,
                roi,
                settings.Calibration.Sensitivity);

            var (smoothX, smoothY, cursorSpeed) = UpdatePointerFilter(mappedX, mappedY, nowMs, feat.PinchRatio, settings);
            _lastCursorNormX = smoothX;
            _lastCursorNormY = smoothY;

            if (cursorSpeed <= 0.38)
            {
                if (_pointerStableSinceMs < 0)
                    _pointerStableSinceMs = nowMs;
            }
            else
            {
                _pointerStableSinceMs = nowMs;
            }

            if (poseHoldMs < PointHoldMs)
            {
                return GestureFsmDecision.None(CoachFeedbackState.Armed, true, GestureId.Point, Say.It("Trỏ và giữ yên một chút.", "Point and hold still for a moment."), poseHoldMs / PointHoldMs);
            }

            _pointReady = true;
            if (nowMs - _lastPointerEmitMs >= PointerMinIntervalMs)
            {
                _lastPointerEmitMs = nowMs;
                var outAction = isSpotlight
                    ? ActionType.SpotlightPointer
                    : (isLaser ? ActionType.LaserPointer : ActionType.MoveCursor);
                var diag = isSpotlight
                    ? Say.It("Đang rọi đèn.", "Spotlight is on.")
                    : (isLaser ? Say.It("Đang chỉ chấm đỏ.", "Red dot is on.") : Say.It("Đang di chuột.", "Moving the pointer."));
                return new GestureFsmDecision(
                    Action: outAction,
                    FiredGesture: GestureId.Point,
                    ActiveCandidate: GestureId.Point,
                    CoachState: CoachFeedbackState.Armed,
                    IsArmed: true,
                    NormalizedCursorX: smoothX,
                    NormalizedCursorY: smoothY,
                    DiagnosticReasonVi: diag);
            }

            return GestureFsmDecision.None(CoachFeedbackState.Armed, true, GestureId.Point);
        }

        // 7. Few-Shot Personal Pose evaluation (only on distinct non-system poses when configured)
        if (feat.Pose == DetectedPose.InvalidOrAmbiguous &&
            nowMs >= _cooldownUntilMs &&
            activeProfile.CustomPoseActions is { Count: > 0 } &&
            PersonalPoseMatcher.TryMatchPersonalPose(points, settings.Mirror, settings.CustomPoses, out var matchedCustom) &&
            matchedCustom is not null &&
            activeProfile.CustomPoseActions.TryGetValue(matchedCustom.Id, out var customAct) &&
            customAct != ActionType.NoAction)
        {
            if (!string.Equals(_customPoseCandidateId, matchedCustom.Id, StringComparison.Ordinal))
            {
                _customPoseCandidateId = matchedCustom.Id;
                _customPoseStartMs = nowMs;
            }
            else if ((nowMs - _customPoseStartMs) >= CustomPoseHoldMs)
            {
                _customPoseCandidateId = null;
                return FireDiscrete(customAct, GestureId.CustomPersonalPose, nowMs, Say.It($"{matchedCustom.Name}.", $"{matchedCustom.Name}."));
            }

            return GestureFsmDecision.None(
                CoachFeedbackState.Armed,
                true,
                GestureId.CustomPersonalPose,
                Say.It($"Giữ yên \"{matchedCustom.Name}\" thêm chút nữa.", $"Keep \"{matchedCustom.Name}\" still a little longer."),
                (nowMs - _customPoseStartMs) / CustomPoseHoldMs);
        }

        _customPoseCandidateId = null;
        return GestureFsmDecision.None(CoachFeedbackState.Armed, true, GestureId.None);
    }

    private (double X, double Y, double Speed) UpdatePointerFilter(
        double mappedX,
        double mappedY,
        double nowMs,
        double? pinchRatio,
        AppSettings settings)
    {
        if (settings.UseOneEuroFilter ?? true)
        {
            return _oneEuroCursorFilter.Update(
                mappedX,
                mappedY,
                nowMs,
                pinchRatio,
                enablePinchSlowZone: settings.PrecisionPinchAssist ?? true);
        }

        return _cursorSmoother.Update(mappedX, mappedY, nowMs);
    }

    private GestureFsmDecision? TryEvaluateSwipe(
        double smoothPalmX,
        double smoothPalmY,
        double roiWidth,
        double roiHeight,
        double nowMs,
        AppProfile activeProfile,
        double swipeDistanceThreshold = 0.22)
    {
        if (_swipeStartMs < 0)
        {
            return null;
        }

        var dtMs = nowMs - _swipeStartMs;
        if (dtMs > 600.0)
        {
            _swipeEligibleAfterNeutral = false;
            return null;
        }

        if (dtMs < 180.0)
        {
            return null;
        }

        var dxNorm = (smoothPalmX - _swipeStartRoiX) / roiWidth;
        var dyNorm = (smoothPalmY - _swipeStartRoiY) / roiHeight;

        if (Math.Abs(dxNorm) <= swipeDistanceThreshold)
        {
            return null;
        }

        // Reject vertical or diagonal ambiguous motion
        if (Math.Abs(dxNorm) < 1.75 * Math.Abs(dyNorm))
        {
            _swipeEligibleAfterNeutral = false;
            return null;
        }

        var isRight = dxNorm > 0;
        var key = isRight ? "swipeRight" : "swipeLeft";
        var gid = isRight ? GestureId.SwipeRight : GestureId.SwipeLeft;
        _swipeEligibleAfterNeutral = false;

        if (!activeProfile.Actions.TryGetValue(key, out var bind) || bind.Primary == ActionType.NoAction)
        {
            return GestureFsmDecision.None(CoachFeedbackState.Armed, true, gid, Say.It("Ứng dụng này chưa dùng động tác vẫy.", "Waving is not used in this app."));
        }

        return FireDiscrete(bind.Primary, gid, nowMs, isRight ? Say.It("Vẫy sang phải.", "Waved right.") : Say.It("Vẫy sang trái.", "Waved left."));
    }

    private GestureFsmDecision FireDiscrete(ActionType action, GestureId gesture, double nowMs, string labelVi)
    {
        _cooldownUntilMs = nowMs + DiscreteActionCooldownMs;
        _requiresNeutralRearm = true;
        _swipeEligibleAfterNeutral = false;
        _pointReady = false;

        return new GestureFsmDecision(
            Action: action,
            FiredGesture: gesture,
            ActiveCandidate: gesture,
            CoachState: CoachFeedbackState.Ready,
            IsArmed: true,
            NormalizedCursorX: null,
            NormalizedCursorY: null,
            DiagnosticReasonVi: labelVi,
            HoldProgress: 1.0);
    }
}
