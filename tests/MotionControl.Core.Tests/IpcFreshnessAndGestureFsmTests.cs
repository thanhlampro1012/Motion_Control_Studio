using MotionControl.Core.Contracts;
using MotionControl.Core.Services;
using Xunit;

namespace MotionControl.Core.Tests;

public sealed class IpcFreshnessAndGestureFsmTests
{
    [Fact]
    public void IpcFreshness_RequiresPongSync_BoundsClockOffset_AndRejectsStaleOrHighRtt()
    {
        var tracker = new IpcFreshnessTracker();
        tracker.ResetSession("S-test");

        var pts = SyntheticGestureLibrary.CreateNeutralOpenPalm();
        // 1. Before pong sync -> must reject
        var preSync = new WorkerResultEvent("S-test", 1, WorkerSendMs: 50_100, CaptureAgeMs: 18, "right", pts, 0.95, HostReceiptMs: 1100);
        Assert.False(tracker.TryValidateFreshResult(preSync, hostDispatchNowMs: 1105, out _, out _));

        // 2. High RTT (>100ms) pong -> rejected
        var slowPong = new WorkerPongEvent("S-test", 1, WorkerRecvMs: 50_150, WorkerSendMs: 50_151, HostSendMs: 1100, HostReceiptMs: 1230);
        Assert.False(tracker.TryRecordPong(slowPong, out _));

        // 3. Valid low-RTT pong (host=1300..1308, worker=50_304..50_305 -> offset around -49,000 ms)
        var goodPong = new WorkerPongEvent("S-test", 2, WorkerRecvMs: 50_304, WorkerSendMs: 50_305, HostSendMs: 1300, HostReceiptMs: 1308);
        Assert.True(tracker.TryRecordPong(goodPong, out var err), err);

        // 4. Fresh frame (workerSend=50_400, captureAge=22, hostNow=1412 -> upper age ~40ms <= 250ms)
        var fresh = new WorkerResultEvent("S-test", 2, WorkerSendMs: 50_400, CaptureAgeMs: 22, "right", pts, 0.95, HostReceiptMs: 1410);
        Assert.True(tracker.TryValidateFreshResult(fresh, hostDispatchNowMs: 1412, out var ageMs, out err), err);
        Assert.InRange(ageMs, 20.0, 60.0);

        // 5. Stale frame (>250ms upper age) -> rejected
        var stale = new WorkerResultEvent("S-test", 3, WorkerSendMs: 50_450, CaptureAgeMs: 40, "right", pts, 0.95, HostReceiptMs: 1750);
        Assert.False(tracker.TryValidateFreshResult(stale, hostDispatchNowMs: 1760, out _, out _));

        // 6. Duplicate/non-increasing sequence -> rejected
        var dupSeq = new WorkerResultEvent("S-test", 3, WorkerSendMs: 50_800, CaptureAgeMs: 15, "right", pts, 0.95, HostReceiptMs: 1805);
        Assert.False(tracker.TryValidateFreshResult(dupSeq, hostDispatchNowMs: 1806, out _, out _));
    }

    [Fact]
    public void GestureFsm_EnforcesNeutralClutch_PointDwell_AtomicPinchClick_AndFistDisarm()
    {
        var fsm = new GestureFsm();
        var settings = new AppSettings();
        var desktop = new ProfilesDocument().Profiles.First(p => p.Id == "desktop");
        desktop.Enabled = true;

        var point = SyntheticGestureLibrary.CreatePoint(0.55, 0.45);
        var pinch = SyntheticGestureLibrary.CreatePinch(0.55, 0.45);
        var neutral = SyntheticGestureLibrary.CreateNeutralOpenPalm();
        var fist = SyntheticGestureLibrary.CreateFist();

        // Unarmed point + pinch for 1 second must NEVER move or click
        for (double t = 0; t <= 1000; t += 50)
        {
            var d = fsm.Step(t < 500 ? point : pinch, "right", t, settings, desktop);
            Assert.Equal(ActionType.NoAction, d.Action);
            Assert.False(d.IsArmed);
        }

        // Arm via Neutral >= 300ms
        for (double t = 1050; t <= 1400; t += 50)
        {
            fsm.Step(neutral, "right", t, settings, desktop);
        }
        Assert.True(fsm.IsArmed);

        // Immediate pinch right after neutral WITHOUT stable Point dwell >=200ms -> NO CLICK!
        var prematureClick = fsm.Step(pinch, "right", 1450, settings, desktop);
        Assert.Equal(ActionType.NoAction, prematureClick.Action);

        // Hold stable Point for >= 250ms -> emits MoveCursor and satisfies pointer dwell
        var moveCount = 0;
        for (double t = 1500; t <= 1850; t += 50)
        {
            var d = fsm.Step(point, "right", t, settings, desktop);
            if (d.Action == ActionType.MoveCursor)
                moveCount++;
        }
        Assert.True(moveCount >= 3);

        // Now Pinch triggers single atomic LeftClick
        var clickDecision = fsm.Step(pinch, "right", 1900, settings, desktop);
        Assert.Equal(ActionType.LeftClick, clickDecision.Action);

        // Holding pinch across subsequent frames must NOT repeat click
        Assert.Equal(ActionType.NoAction, fsm.Step(pinch, "right", 1960, settings, desktop).Action);
        Assert.Equal(ActionType.NoAction, fsm.Step(pinch, "right", 2300, settings, desktop).Action);

        // Fist >= 200ms disarms immediately
        fsm.Step(fist, "right", 2400, settings, desktop);
        var disarmed = fsm.Step(fist, "right", 2620, settings, desktop);
        Assert.False(disarmed.IsArmed);
    }

    [Fact]
    public void GestureFsm_PresentationSwipe_MediaPoses_AndBrowserPalmHold_RequireNeutralRearm()
    {
        var fsm = new GestureFsm();
        var settings = new AppSettings();
        var docs = new ProfilesDocument();
        var pres = docs.Profiles.First(p => p.Id == "presentation");
        pres.Enabled = true;

        // Arm neutral at x=0.35
        var startPalm = SyntheticGestureLibrary.CreateNeutralOpenPalm(centerX: 0.35, centerY: 0.52);
        for (double t = 0; t <= 350; t += 50)
        {
            fsm.Step(startPalm, "right", t, settings, pres);
        }
        Assert.True(fsm.IsArmed);

        // Sweep right to x=0.68 over 300ms -> SlideNext ONCE
        ActionType fired = ActionType.NoAction;
        for (int step = 1; step <= 6; step++)
        {
            var cx = 0.35 + (0.33 * step / 6.0);
            var d = fsm.Step(SyntheticGestureLibrary.CreateNeutralOpenPalm(cx, 0.52), "right", 350 + step * 50, settings, pres);
            if (d.Action != ActionType.NoAction)
            {
                Assert.Equal(ActionType.NoAction, fired); // Only fires once
                fired = d.Action;
            }
        }
        Assert.Equal(ActionType.SlideNext, fired);

        // Browser opt-in PalmHoldMedia vs Neutral open palm
        var browser = docs.Profiles.First(p => p.Id == "browser");
        browser.Enabled = true;
        browser.SetBrowserMediaOptIn(true);
        fsm.Reset();

        var neutral = SyntheticGestureLibrary.CreateNeutralOpenPalm();
        // Holding open palm for 3 seconds in browser must NEVER trigger media play/pause
        for (double t = 0; t <= 3000; t += 50)
        {
            Assert.Equal(ActionType.NoAction, fsm.Step(neutral, "right", t, settings, browser).Action);
        }

        // Transition to 4-fingers + thumb folded for >=500ms -> MediaPlayPause once
        var palmMedia = SyntheticGestureLibrary.CreatePalmHoldMedia();
        ActionType mediaFired = ActionType.NoAction;
        for (double t = 3050; t <= 3650; t += 50)
        {
            var d = fsm.Step(palmMedia, "right", t, settings, browser);
            if (d.Action != ActionType.NoAction)
                mediaFired = d.Action;
        }
        Assert.Equal(ActionType.MediaPlayPause, mediaFired);

        // Media profile VictoryHold & ThumbUp
        var mediaProf = docs.Profiles.First(p => p.Id == "media");
        mediaProf.Enabled = true;
        fsm.Reset();
        for (double t = 0; t <= 350; t += 50)
            fsm.Step(neutral, "right", t, settings, mediaProf);

        var thumbUp = SyntheticGestureLibrary.CreateThumbUp();
        ActionType volFired = ActionType.NoAction;
        for (double t = 400; t <= 860; t += 50)
        {
            var d = fsm.Step(thumbUp, "right", t, settings, mediaProf);
            if (d.Action != ActionType.NoAction)
                volFired = d.Action;
        }
        Assert.Equal(ActionType.VolumeUp, volFired);
    }

    [Theory]
    [InlineData(0.13, "right", true)]
    [InlineData(0.22, "right", false)]
    [InlineData(0.34, "left", true)]
    public void GestureFsm_NormalizesAcrossHandSizesDistancesAndLeftRightMirror(double handScale, string hand, bool mirror)
    {
        var fsm = new GestureFsm();
        var settings = new AppSettings { PreferredHand = hand, Mirror = mirror };
        var mediaProf = new ProfilesDocument().Profiles.First(p => p.Id == "media");
        mediaProf.Enabled = true;

        var neutral = SyntheticGestureLibrary.CreateNeutralOpenPalm(scale: handScale, mirror: mirror);
        for (double t = 0; t <= 350; t += 50)
            fsm.Step(neutral, hand, t, settings, mediaProf);

        Assert.True(fsm.IsArmed);

        var victory = SyntheticGestureLibrary.CreateTwoFingers(scale: handScale, mirror: mirror);
        ActionType fired = ActionType.NoAction;
        for (double t = 400; t <= 860; t += 50)
        {
            var d = fsm.Step(victory, hand, t, settings, mediaProf);
            if (d.Action != ActionType.NoAction)
                fired = d.Action;
        }
        Assert.Equal(ActionType.MediaPlayPause, fired);
    }

    [Fact]
    public void GestureFsm_TenMinuteNeutralTypingAndOcclusionSimulation_ZeroFalseClicks()
    {
        // M-10 Synthetic Gate: 10 full minutes (600,000 ms @ 20 FPS = 12,000 frames) of hands out-of-frame,
        // typing fists, brief transient poses (<120ms), and wrong-hand crossings -> 0 accidental clicks!
        var fsm = new GestureFsm();
        var settings = new AppSettings();
        var desktop = new ProfilesDocument().Profiles.First(p => p.Id == "desktop");
        desktop.Enabled = true;

        var fist = SyntheticGestureLibrary.CreateFist(0.48, 0.72);
        var briefPinchNoise = SyntheticGestureLibrary.CreatePinch(0.50, 0.68);
        var wrongHandPalm = SyntheticGestureLibrary.CreateNeutralOpenPalm();

        var accidentalClicks = 0;
        var unintendedActions = 0;

        for (var frame = 0; frame < 12_000; frame++)
        {
            var nowMs = frame * 50.0;
            var cycle = frame % 200;

            IReadOnlyList<LandmarkPoint3D> pts;
            string? hand = "right";

            if (cycle < 110)
            {
                // Hands on physical keyboard out of camera view
                pts = [];
                hand = null;
            }
            else if (cycle < 165)
            {
                // Typing / resting closed hands near bottom of frame
                pts = fist;
            }
            else if (cycle < 167)
            {
                // Transient 2-frame (100ms < 300ms clutch) open hand flash while talking
                pts = SyntheticGestureLibrary.CreateNeutralOpenPalm(0.45, 0.60);
            }
            else if (cycle < 175)
            {
                // Transient pinch-like finger motion while gesturing conversationally (unarmed!)
                pts = briefPinchNoise;
            }
            else
            {
                // Non-preferred left hand crossing frame
                pts = wrongHandPalm;
                hand = "left";
            }

            var decision = fsm.Step(pts, hand, nowMs, settings, desktop);
            if (decision.Action == ActionType.LeftClick)
                accidentalClicks++;
            else if (decision.Action != ActionType.NoAction)
                unintendedActions++;
        }

        Assert.Equal(0, accidentalClicks);
        Assert.Equal(0, unintendedActions);
    }
}
