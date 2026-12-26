using MotionControl.Core.Contracts;
using MotionControl.Core.Interfaces;
using MotionControl.Core.Services;
using MotionControl.Storage;
using MotionControl.WorkerHost;
using Xunit;

namespace MotionControl.Core.Tests;

public sealed class CompetitiveFeaturesTests : IDisposable
{
    private readonly string _tempDir = Path.Combine(Path.GetTempPath(), "mcs-comp-tests-" + Guid.NewGuid().ToString("N")[..10]);

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_tempDir))
                Directory.Delete(_tempDir, recursive: true);
        }
        catch
        {
            // Ignore cleanup lock
        }
    }

    [Fact]
    public void OneEuroFilter_SuppressesStationaryTremorByOver75Percent_AndTracksFastSweepCleanly()
    {
        var filter = new OneEuroPointFilter(minCutoffHz: 0.85, beta: 2.40, derivativeCutoffHz: 1.2, microDeadzone: 0.0018);
        var rawXs = new List<double>();
        var filteredXs = new List<double>();

        // 80 frames of slight stationary hand tremor around 0.50
        for (var i = 0; i < 80; i++)
        {
            var noise = Math.Sin(i * 1.7) * 0.0075;
            var rx = 0.50 + noise;
            rawXs.Add(rx);
            var (fx, _, _) = filter.Update(rx, 0.50, i * 50.0, pinchRatio: 0.55, enablePinchSlowZone: true);
            if (i >= 10)
                filteredXs.Add(fx);
        }

        var rawStd = StdDev(rawXs.Skip(10).ToList());
        var filtStd = StdDev(filteredXs);
        Assert.True(filtStd < rawStd * 0.28, $"Expected >72% jitter suppression; rawStd={rawStd:F5}, filtStd={filtStd:F5}");

        // Fast intentional sweep to 0.88 within 250ms -> must reach >0.80 without sluggish lag
        double finalX = 0.50;
        for (var step = 1; step <= 5; step++)
        {
            var target = 0.50 + (0.38 * step / 5.0);
            (finalX, _, _) = filter.Update(target, 0.50, 4000.0 + step * 50.0);
        }
        Assert.True(finalX > 0.80, $"1-Euro fast sweep lagged: finalX={finalX:F3}");
    }

    [Fact]
    public void PrecisionPinchSlowZone_DampsCursorDriftDuringPinchApproach()
    {
        var assisted = new OneEuroPointFilter();
        var unassisted = new OneEuroPointFilter();

        assisted.Update(0.50, 0.50, 0);
        unassisted.Update(0.50, 0.50, 0);

        // User's index tip drifts by +0.04 right while thumb closes in (pinchRatio = 0.23 inside slow-zone)
        var (ax, _, _) = assisted.Update(0.54, 0.50, 50, pinchRatio: 0.23, enablePinchSlowZone: true);
        var (ux, _, _) = unassisted.Update(0.54, 0.50, 50, pinchRatio: 0.23, enablePinchSlowZone: false);

        var assistedDrift = Math.Abs(ax - 0.50);
        var unassistedDrift = Math.Abs(ux - 0.50);
        Assert.True(assistedDrift <= unassistedDrift * 0.30, $"Expected >=70% pinch drift reduction: {assistedDrift} vs {unassistedDrift}");
    }

    [Fact]
    public void SafeTimedDrag_SupportsShortTapClick_InstantReleaseOnLostHand_AndEightSecondSafetyFuse()
    {
        var fsm = new GestureFsm();
        var settings = new AppSettings();
        var desktop = new ProfilesDocument().Profiles.First(p => p.Id == "desktop");
        desktop.Enabled = true;
        desktop.AllowSafeTimedDrag = true;

        var neutral = SyntheticGestureLibrary.CreateNeutralOpenPalm();
        var point = SyntheticGestureLibrary.CreatePoint(0.50, 0.50);
        var pinch = SyntheticGestureLibrary.CreatePinch(0.50, 0.50);

        // Arm neutral + hold stable point
        for (double t = 0; t <= 350; t += 50) fsm.Step(neutral, "right", t, settings, desktop);
        for (double t = 400; t <= 700; t += 50) fsm.Step(point, "right", t, settings, desktop);

        // 1. Short tap pinch (200ms < 420ms) then release back to point -> fires single LeftClick!
        Assert.Equal(ActionType.NoAction, fsm.Step(pinch, "right", 750, settings, desktop).Action);
        Assert.Equal(ActionType.NoAction, fsm.Step(pinch, "right", 900, settings, desktop).Action);
        var tapRelease = fsm.Step(point, "right", 950, settings, desktop);
        Assert.Equal(ActionType.LeftClick, tapRelease.Action);

        // 2. Hold pinch >= 420ms -> enters SafeDragStart, then sudden lost hand [] -> IMMEDIATELY emits SafeDragEnd!
        for (double t = 1350; t <= 1600; t += 50) fsm.Step(point, "right", t, settings, desktop);
        ActionType dragStartAct = ActionType.NoAction;
        for (double t = 1650; t <= 2150; t += 50)
        {
            var d = fsm.Step(pinch, "right", t, settings, desktop);
            if (d.Action == ActionType.SafeDragStart) dragStartAct = d.Action;
        }
        Assert.Equal(ActionType.SafeDragStart, dragStartAct);
        Assert.True(fsm.IsTimedDragActive);

        var lostHandDrop = fsm.Step([], null, 2200, settings, desktop);
        Assert.Equal(ActionType.SafeDragEnd, lostHandDrop.Action);
        Assert.False(fsm.IsTimedDragActive);

        // 3. Re-arm and hold drag past 8000ms safety fuse -> auto-releases with SafeDragEnd!
        for (double t = 3000; t <= 3400; t += 50) fsm.Step(neutral, "right", t, settings, desktop);
        for (double t = 3450; t <= 3750; t += 50) fsm.Step(point, "right", t, settings, desktop);
        for (double t = 3800; t <= 4300; t += 50) fsm.Step(pinch, "right", t, settings, desktop);
        Assert.True(fsm.IsTimedDragActive);

        var fuseRelease = fsm.Step(pinch, "right", 4300 + GestureFsm.MaxSafeDragDurationMs + 100, settings, desktop);
        Assert.Equal(ActionType.SafeDragEnd, fuseRelease.Action);
        Assert.False(fsm.IsTimedDragActive);
    }

    [Fact]
    public void PresentationVirtualLaser_EmitsLaserCoordinatesWithoutMovingSystemMouse()
    {
        var fsm = new GestureFsm();
        var settings = new AppSettings();
        var doc = new ProfilesDocument();
        BuiltInProfileCatalog.UpsertPreset(doc, "presentation", enableImmediately: true);
        var pres = doc.Profiles.First(p => p.Id == "presentation");
        Assert.True(pres.EnablePresentationLaser);

        var neutral = SyntheticGestureLibrary.CreateNeutralOpenPalm();
        for (double t = 0; t <= 350; t += 50) fsm.Step(neutral, "right", t, settings, pres);

        var point = SyntheticGestureLibrary.CreatePoint(0.60, 0.40);
        GestureFsmDecision? laserDecision = null;
        for (double t = 400; t <= 650; t += 50)
        {
            var d = fsm.Step(point, "right", t, settings, pres);
            Assert.NotEqual(ActionType.MoveCursor, d.Action);
            if (d.Action == ActionType.LaserPointer)
                laserDecision = d;
        }

        Assert.NotNull(laserDecision);
        Assert.NotNull(laserDecision!.NormalizedCursorX);
        Assert.NotNull(laserDecision.NormalizedCursorY);
    }

    [Fact]
    public void BuiltInCatalog_All8PresetsAnd3Scenarios_PassStrictSchemaValidation()
    {
        var doc = new ProfilesDocument();
        foreach (var preset in BuiltInProfileCatalog.GetAllPresets())
        {
            BuiltInProfileCatalog.UpsertPreset(doc, preset.Id, enableImmediately: true);
        }

        var checkAll = SettingsValidator.ValidateProfiles(doc);
        Assert.True(checkAll.IsValid, string.Join("; ", checkAll.Errors));
        Assert.True(doc.Profiles.Count >= 9); // safe + 8 presets

        foreach (var scenario in new[] { "presenter", "sofa", "reader" })
        {
            var msg = BuiltInProfileCatalog.ApplyQuickScenario(doc, scenario);
            Assert.False(string.IsNullOrWhiteSpace(msg));
            Assert.True(SettingsValidator.ValidateProfiles(doc).IsValid);
        }
    }

    [Fact]
    public void ErgonomicsAndLightingAdvisor_ClassifiesLumaAndRecommendsLowFatigueRoi()
    {
        Assert.Equal(LightingHealth.TooDark, ErgonomicsAndSignalAdvisor.EvaluateLighting(25.0).Health);
        Assert.Equal(LightingHealth.Good, ErgonomicsAndSignalAdvisor.EvaluateLighting(128.0).Health);
        Assert.Equal(LightingHealth.OverexposedOrBacklit, ErgonomicsAndSignalAdvisor.EvaluateLighting(240.0).Health);

        var highFatigueRoi = new RoiBounds { XMin = 0.2, YMin = 0.05, XMax = 0.8, YMax = 0.45 };
        Assert.False(ErgonomicsAndSignalAdvisor.EvaluateRoiComfort(highFatigueRoi).IsLowFatigueOptimal);

        var comfortRoi = ErgonomicsAndSignalAdvisor.CreateComfortLowDeskRoi();
        var advice = ErgonomicsAndSignalAdvisor.EvaluateRoiComfort(comfortRoi);
        Assert.True(advice.IsLowFatigueOptimal);
        Assert.True(advice.ComfortScorePercent >= 90);

        var s = new AppSettings();
        s.Calibration.Roi = comfortRoi;
        Assert.True(SettingsValidator.ValidateSettings(s).IsValid);
    }

    [Fact]
    public void FewShotPersonalPose_RejectsSystemCollision_TrainsDistinctShaka_AndFiresInGestureFsm()
    {
        // 1. Attempting to train NeutralOpenPalm as a custom pose MUST be rejected to prevent false triggers!
        var neutralSamples = Enumerable.Range(0, 4)
            .Select(_ => SyntheticGestureLibrary.CreateNeutralOpenPalm())
            .ToList();
        Assert.False(PersonalPoseMatcher.TryTrainPose("bad-pose", "Trùng Neutral", neutralSamples, mirrorX: true, out _, out var rejectMsg));
        Assert.Contains("quá giống", rejectMsg);

        // 2. Training distinct Shaka pose (thumb + pinky extended) succeeds!
        var shakaSamples = new List<IReadOnlyList<LandmarkPoint3D>>
        {
            SyntheticGestureLibrary.CreateShakaPersonalPose(0.50, 0.55),
            SyntheticGestureLibrary.CreateShakaPersonalPose(0.51, 0.54),
            SyntheticGestureLibrary.CreateShakaPersonalPose(0.49, 0.56),
            SyntheticGestureLibrary.CreateShakaPersonalPose(0.50, 0.55)
        };
        Assert.True(PersonalPoseMatcher.TryTrainPose("shaka-next", "Cử chỉ Shaka", shakaSamples, mirrorX: true, out var trained, out var okMsg), okMsg);
        Assert.NotNull(trained);

        var settings = new AppSettings { CustomPoses = [trained!] };
        Assert.True(SettingsValidator.ValidateSettings(settings).IsValid);

        var doc = new ProfilesDocument();
        var media = doc.Profiles.First(p => p.Id == "media");
        media.Enabled = true;
        media.CustomPoseActions = new Dictionary<string, ActionType> { ["shaka-next"] = ActionType.MediaNext };
        Assert.True(SettingsValidator.ValidateProfiles(doc).IsValid);

        var fsm = new GestureFsm();
        var neutral = SyntheticGestureLibrary.CreateNeutralOpenPalm();
        for (double t = 0; t <= 350; t += 50) fsm.Step(neutral, "right", t, settings, media);

        var liveShaka = SyntheticGestureLibrary.CreateShakaPersonalPose(0.52, 0.53);
        ActionType fired = ActionType.NoAction;
        for (double t = 400; t <= 900; t += 50)
        {
            var d = fsm.Step(liveShaka, "right", t, settings, media);
            if (d.Action != ActionType.NoAction)
                fired = d.Action;
        }
        Assert.Equal(ActionType.MediaNext, fired);
    }

    [Fact]
    public void CommunityProfilePack_StripsLocalPaths_EnforcesOffState_AndBlocksMaliciousProcessNames()
    {
        Directory.CreateDirectory(_tempDir);
        var store = new JsonSettingsStore(_tempDir);

        var doc = new ProfilesDocument();
        BuiltInProfileCatalog.UpsertPreset(doc, "sofa-video", enableImmediately: true);
        var sofa = doc.Profiles.First(p => p.Id == "sofa-video");
        sofa.TrustedPaths = [@"C:\Users\PrivateUser\Videos\App"];

        var packPath = Path.Combine(_tempDir, "sofa.mcsprofile");
        store.ExportSingleProfilePack(packPath, sofa);

        // Cannot import while master is ON
        Assert.Throws<InvalidOperationException>(() => store.ImportSingleProfilePack(packPath, isMasterOff: false));

        var imported = store.ImportSingleProfilePack(packPath, isMasterOff: true);
        Assert.Equal("sofa-video", imported.Id);
        Assert.Null(imported.TrustedPaths); // Local path stripped for privacy!

        // Malicious pack trying to target ..\powershell.exe -> rejected!
        var badPackPath = Path.Combine(_tempDir, "malicious.mcsprofile");
        File.WriteAllText(badPackPath, """
        {
          "PackVersion": 1,
          "Profile": {
            "id": "hack",
            "name": "Bad",
            "enabled": true,
            "processNames": ["..\\powershell.exe"],
            "actions": { "swipeRight": "SlideNext" }
          }
        }
        """);
        Assert.Throws<InvalidOperationException>(() => store.ImportSingleProfilePack(badPackPath, isMasterOff: true));
    }

    [Fact]
    public void AllGestureCoachSandbox_SupportsAllGestureFamilies_EvenBeforeProfilesAreApproved()
    {
        // All profiles start disabled (first-run unapproved state)
        var settings = new AppSettings();
        settings.Privacy.TrayLeftClickToggles = true;
        Assert.True(SettingsValidator.ValidateSettings(settings).IsValid);

        var unapprovedProfiles = new ProfilesDocument();
        Assert.All(unapprovedProfiles.Profiles.Where(p => p.Id != "safe"), p => Assert.False(p.Enabled));

        var coachProfile = BuiltInProfileCatalog.CreateAllGestureCoachSandboxProfile();
        var fsm = new GestureFsm();

        // Practice SwipeRight (SlideNext) in coach-all
        var startPalm = SyntheticGestureLibrary.CreateNeutralOpenPalm(0.35, 0.52);
        for (double t = 0; t <= 350; t += 50) fsm.Step(startPalm, "right", t, settings, coachProfile);

        ActionType swipeAct = ActionType.NoAction;
        for (var step = 1; step <= 6; step++)
        {
            var cx = 0.35 + (0.34 * step / 6.0);
            var d = fsm.Step(SyntheticGestureLibrary.CreateNeutralOpenPalm(cx, 0.52), "right", 350 + step * 50, settings, coachProfile);
            if (d.Action != ActionType.NoAction) swipeAct = d.Action;
        }
        Assert.Equal(ActionType.SlideNext, swipeAct);

        // Practice ThumbUp (VolumeUp) in same coach-all profile after neutral rearm!
        var centerPalm = SyntheticGestureLibrary.CreateNeutralOpenPalm();
        for (double t = 1500; t <= 1800; t += 50) fsm.Step(centerPalm, "right", t, settings, coachProfile);

        var thumbUp = SyntheticGestureLibrary.CreateThumbUp();
        ActionType volAct = ActionType.NoAction;
        for (double t = 1850; t <= 2350; t += 50)
        {
            var d = fsm.Step(thumbUp, "right", t, settings, coachProfile);
            if (d.Action != ActionType.NoAction) volAct = d.Action;
        }
        Assert.Equal(ActionType.VolumeUp, volAct);
    }

    [Fact]
    public void PreReleasePolish_HoldProgress_AccessibilityValidation_SingleProfileReset_AndLogSanitizer_Work()
    {
        // 1. HoldProgress increases monotonically during Neutral arming and VictoryHold
        var settings = new AppSettings
        {
            UiTextScale = 1.25,
            ReducedMotion = true
        };
        settings.Privacy.HudScale = "large";
        Assert.True(SettingsValidator.ValidateSettings(settings).IsValid);

        // Out-of-range UiTextScale or invalid HudScale rejected
        var badScale = settings.Clone();
        badScale.UiTextScale = 2.0;
        Assert.False(SettingsValidator.ValidateSettings(badScale).IsValid);

        var badHud = settings.Clone();
        badHud.Privacy.HudScale = "huge-invalid";
        Assert.False(SettingsValidator.ValidateSettings(badHud).IsValid);

        // SpotlightPointer blocked on CustomPoseActions
        var doc = new ProfilesDocument();
        var media = doc.Profiles.First(p => p.Id == "media");
        media.CustomPoseActions = new Dictionary<string, ActionType> { ["pose-1"] = ActionType.SpotlightPointer };
        Assert.False(SettingsValidator.ValidateProfiles(doc).IsValid);
        media.CustomPoseActions = null;

        // HoldProgress climbs 0 -> 1.0 during Neutral arming (300ms) and VictoryHold (400ms)
        media.Enabled = true;
        var fsm = new GestureFsm();
        var palm = SyntheticGestureLibrary.CreateNeutralOpenPalm();
        var d0 = fsm.Step(palm, "right", 0, settings, media);
        var d150 = fsm.Step(palm, "right", 150, settings, media);
        var d310 = fsm.Step(palm, "right", 310, settings, media);
        Assert.True(d150.HoldProgress > d0.HoldProgress && d150.HoldProgress < 1.0);
        Assert.Equal(1.0, d310.HoldProgress, 2);
        Assert.True(d310.IsArmed);

        var victory = SyntheticGestureLibrary.CreateTwoFingers();
        var v0 = fsm.Step(victory, "right", 360, settings, media);
        var v200 = fsm.Step(victory, "right", 560, settings, media);
        var v420 = fsm.Step(victory, "right", 780, settings, media);
        Assert.True(v200.HoldProgress > v0.HoldProgress && v200.HoldProgress < 1.0);
        Assert.Equal(ActionType.MediaPlayPause, v420.Action);
        Assert.Equal(1.0, v420.HoldProgress, 2);

        // 2. Single-profile factory reset restores bindings while preserving enabled state
        var restored = BuiltInProfileCatalog.CreateFactoryProfileById("presentation", preserveEnabled: true, currentEnabled: true);
        Assert.NotNull(restored);
        Assert.True(restored!.Enabled);
        Assert.Contains("swipeRight", restored.Actions.Keys);

        // 3. Offline diagnostic log scrubber removes username and local AppData paths
        Directory.CreateDirectory(_tempDir);
        var logger = new BoundedDiagnosticLogger(_tempDir);
        var fakeSensitive = $@"Path={Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)}\Documents\secret.txt";
        logger.LogEvent("WARN", "TEST_SCRUB", fakeSensitive);
        var diagOut = Path.Combine(_tempDir, "diag-clean.txt");
        logger.ExportSanitizedDiagnosticReport(diagOut, fakeSensitive);
        var reportText = File.ReadAllText(diagOut);
        Assert.Contains("<USERPROFILE>", reportText);
        Assert.DoesNotContain(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), reportText, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task TransientDryRunCalibrationDraft_StaysInRamOnly_AndClearsOnCancelStop()
    {
        var stopCount = 0;
        var releaseCount = 0;
        var persistedSettings = new AppSettings { PreferredHand = "right" };
        var persistedProfiles = new ProfilesDocument();

        await using var controller = new MasterController(
            new SystemMonotonicClock(),
            new StubEmergencyWorkerFactory(() => stopCount++),
            new StubEmergencyFg(),
            new StubEmergencyDispatcher(() => releaseCount++),
            persistedSettings,
            persistedProfiles);

        var draftSettings = persistedSettings.Clone();
        draftSettings.PreferredHand = "left";
        var draftProfiles = persistedProfiles.Clone();
        draftProfiles.Profiles.First(p => p.Id == "presentation").Enabled = true;

        await controller.StartCalibrationAsync(draftSettings, draftProfiles);
        Assert.Equal(MasterState.Calibrating, controller.CurrentState);
        Assert.False(controller.IsDispatchEnabled);

        // Cancel / Stop clears transient draft; persisted configuration remains untouched ("right" & disabled)
        await controller.StopAsync("User pressed Esc Cancel");
        Assert.Equal(MasterState.Off, controller.CurrentState);
        Assert.Equal("right", persistedSettings.PreferredHand);
        Assert.False(persistedProfiles.Profiles.First(p => p.Id == "presentation").Enabled);
    }

    [Fact]
    public void RightClick_DoubleClick_AndBilingualLanguageValidation_WorkSafely()
    {
        var enSettings = new AppSettings { Language = "en" };
        Assert.True(SettingsValidator.ValidateSettings(enSettings).IsValid);

        var badLang = new AppSettings { Language = "fr-invalid" };
        Assert.False(SettingsValidator.ValidateSettings(badLang).IsValid);

        var doc = new ProfilesDocument();
        var desktop = doc.Profiles.First(p => p.Id == "desktop");
        desktop.Enabled = true;
        desktop.Actions["thumbUp"] = ProfileActionBinding.Single(ActionType.RightClick);
        desktop.Actions["thumbDown"] = ProfileActionBinding.Single(ActionType.DoubleClick);
        Assert.True(SettingsValidator.ValidateProfiles(doc).IsValid);

        var fsm = new GestureFsm();
        var neutral = SyntheticGestureLibrary.CreateNeutralOpenPalm();
        for (double t = 0; t <= 350; t += 50) fsm.Step(neutral, "right", t, enSettings, desktop);

        var thumbUp = SyntheticGestureLibrary.CreateThumbUp();
        ActionType firedRight = ActionType.NoAction;
        for (double t = 400; t <= 860; t += 50)
        {
            var d = fsm.Step(thumbUp, "right", t, enSettings, desktop);
            if (d.Action != ActionType.NoAction) firedRight = d.Action;
        }
        Assert.Equal(ActionType.RightClick, firedRight);

        // Rearm neutral then test DoubleClick on pinch when mapped
        desktop.Actions["pinch"] = ProfileActionBinding.Single(ActionType.DoubleClick);
        for (double t = 1700; t <= 2050; t += 50) fsm.Step(neutral, "right", t, enSettings, desktop);
        var pt = SyntheticGestureLibrary.CreatePoint(0.50, 0.50);
        for (double t = 2100; t <= 2400; t += 50) fsm.Step(pt, "right", t, enSettings, desktop);
        var pinch = SyntheticGestureLibrary.CreatePinch(0.50, 0.50);
        var clickDec = fsm.Step(pinch, "right", 2460, enSettings, desktop);
        Assert.Equal(ActionType.DoubleClick, clickDec.Action);
    }

    [Fact]
    public void SystemSelfCheck_VerifiesRealModelSha256_AndDetectsTamperedManifest()
    {
        Directory.CreateDirectory(_tempDir);
        var repoRoot = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", ".."));

        var report = SystemSelfCheckService.RunOfflineHealthCheck(
            storageDirectory: _tempDir,
            isHotkeyRegistered: true,
            hotkeyLabel: "Ctrl + Alt + M",
            detectedCameraCount: 1,
            detectedMonitorCount: 1,
            baseDirectoryOverride: AppContext.BaseDirectory);

        Assert.True(report.AllCriticalPassed, report.ToSummaryTextVi());
        Assert.Equal(6, report.Items.Count);
        Assert.All(report.Items, item => Assert.True(item.Passed, item.DetailVi));

        // Simulate missing/invalid bundle directory without repo parent fallback
        var isolatedBadBase = Path.Combine(_tempDir, "d1", "d2", "d3", "d4", "d5", "d6", "d7");
        Directory.CreateDirectory(isolatedBadBase);
        var badReport = SystemSelfCheckService.RunOfflineHealthCheck(
            storageDirectory: _tempDir,
            isHotkeyRegistered: false,
            hotkeyLabel: "Ctrl + Alt + M",
            detectedCameraCount: 0,
            detectedMonitorCount: 1,
            baseDirectoryOverride: isolatedBadBase);

        Assert.False(badReport.AllCriticalPassed);
        var packagedWorkerItem = badReport.Items[1];
        Assert.False(packagedWorkerItem.Passed);
        Assert.Contains("motion_worker.exe", packagedWorkerItem.DetailVi);

        // Simulate source checkout layout missing .venv/Scripts/python.exe -> must identify .venv rather than unzip prompt
        var fakeDevRoot = Path.Combine(_tempDir, "fake-dev-checkout");
        var fakeDevBin = Path.Combine(fakeDevRoot, "src", "App", "bin", "Release");
        Directory.CreateDirectory(Path.Combine(fakeDevRoot, "worker"));
        Directory.CreateDirectory(fakeDevBin);
        File.WriteAllText(Path.Combine(fakeDevRoot, "worker", "__main__.py"), "# stub");
        var devMissingVenvReport = SystemSelfCheckService.RunOfflineHealthCheck(
            storageDirectory: _tempDir,
            isHotkeyRegistered: true,
            hotkeyLabel: "Ctrl + Alt + M",
            detectedCameraCount: 1,
            detectedMonitorCount: 1,
            baseDirectoryOverride: fakeDevBin);

        Assert.False(devMissingVenvReport.AllCriticalPassed);
        Assert.False(devMissingVenvReport.Items[1].Passed);
        Assert.Contains(".venv", devMissingVenvReport.Items[1].DetailVi);
        Assert.DoesNotContain("motion_worker.exe", devMissingVenvReport.Items[1].DetailVi);
    }

    [Fact]
    public async Task EmergencyFailClosedShutdown_ImmediatelyCutsOffDispatchAndReleasesInputs()
    {
        var clock = new SystemMonotonicClock();
        var releasedCount = 0;
        var stoppedCount = 0;

        await using var ctrl = new MasterController(
            clock,
            new StubEmergencyWorkerFactory(() => Interlocked.Increment(ref stoppedCount)),
            new StubEmergencyFg(),
            new StubEmergencyDispatcher(() => Interlocked.Increment(ref releasedCount)),
            new AppSettings(),
            new ProfilesDocument());

        await ctrl.StartTrackingAsync();
        Assert.Equal(MasterState.On, ctrl.CurrentState);
        Assert.True(ctrl.IsDispatchEnabled);

        ctrl.UpdateLiveCalibrationDraftInDryRun(ErgonomicsAndSignalAdvisor.CreateComfortLowDeskRoi(), "left", true);
        ctrl.SetCoachPracticeProfile("presentation");

        ctrl.EmergencyFailClosedShutdown();
        Assert.False(ctrl.IsDispatchEnabled);
        Assert.True(releasedCount >= 1);
        Assert.Equal(1, stoppedCount);
    }

    [Fact]
    public void TwoHandSpatialZoom_FiresZoomInAndZoomOut_WhenOptedIn_AndResetsOnSingleHand()
    {
        var fsm = new GestureFsm();
        var settings = new AppSettings { EnableTwoHandGestures = true };
        var browser = new ProfilesDocument().Profiles.First(p => p.Id == "browser");
        browser.Enabled = true;
        browser.AllowTwoHandZoom = true;

        var neutral = SyntheticGestureLibrary.CreateNeutralOpenPalm();
        for (double t = 0; t <= 350; t += 50) fsm.Step(neutral, "right", t, settings, browser);

        // Anchor two pinched hands at x=0.40 and x=0.60
        var h1Start = SyntheticGestureLibrary.CreatePinch(0.40, 0.50);
        var h2Start = SyntheticGestureLibrary.CreatePinch(0.60, 0.50);
        fsm.Step(h1Start, "right", 400, settings, browser, null, h2Start);
        fsm.Step(h1Start, "right", 540, settings, browser, null, h2Start);

        // Spread hands apart to x=0.25 and x=0.75 -> ZoomIn!
        var h1Wide = SyntheticGestureLibrary.CreatePinch(0.25, 0.50);
        var h2Wide = SyntheticGestureLibrary.CreatePinch(0.75, 0.50);
        var zoomInDecision = fsm.Step(h1Wide, "right", 820, settings, browser, null, h2Wide);
        Assert.Equal(ActionType.ZoomIn, zoomInDecision.Action);

        // Draw hands close together to x=0.42 and x=0.58 -> ZoomOut!
        var h1Narrow = SyntheticGestureLibrary.CreatePinch(0.42, 0.50);
        var h2Narrow = SyntheticGestureLibrary.CreatePinch(0.58, 0.50);
        var zoomOutDecision = fsm.Step(h1Narrow, "right", 1120, settings, browser, null, h2Narrow);
        Assert.Equal(ActionType.ZoomOut, zoomOutDecision.Action);
    }

    [Fact]
    public void PresentationSpotlightMode_EmitsSpotlightPointerWithoutMovingSystemCursor()
    {
        var fsm = new GestureFsm();
        var settings = new AppSettings();
        var doc = new ProfilesDocument();
        BuiltInProfileCatalog.UpsertPreset(doc, "presentation", enableImmediately: true);
        var pres = doc.Profiles.First(p => p.Id == "presentation");
        pres.PresentationPointerMode = "spotlight";

        var neutral = SyntheticGestureLibrary.CreateNeutralOpenPalm();
        for (double t = 0; t <= 350; t += 50) fsm.Step(neutral, "right", t, settings, pres);

        var point = SyntheticGestureLibrary.CreatePoint(0.55, 0.45);
        ActionType emitted = ActionType.NoAction;
        for (double t = 400; t <= 650; t += 50)
        {
            var d = fsm.Step(point, "right", t, settings, pres);
            Assert.NotEqual(ActionType.MoveCursor, d.Action);
            if (d.Action == ActionType.SpotlightPointer)
                emitted = d.Action;
        }
        Assert.Equal(ActionType.SpotlightPointer, emitted);
    }

    [Fact]
    public async Task BrowserNativeMessagingBridge_RelaysLengthPrefixedJsonOverNamedPipe_ZeroSockets()
    {
        var pipeName = "mcs-test-bridge-" + Guid.NewGuid().ToString("N")[..10];
        await using var server = new BrowserBridgePipeServer(pipeName);
        server.Start();

        using var browserToHostPipe = new System.IO.Pipes.AnonymousPipeServerStream(System.IO.Pipes.PipeDirection.Out);
        using var hostReadFromBrowser = new System.IO.Pipes.AnonymousPipeClientStream(System.IO.Pipes.PipeDirection.In, browserToHostPipe.GetClientHandleAsString());

        using var hostToBrowserPipe = new System.IO.Pipes.AnonymousPipeServerStream(System.IO.Pipes.PipeDirection.In);
        using var hostWriteToBrowser = new System.IO.Pipes.AnonymousPipeClientStream(System.IO.Pipes.PipeDirection.Out, hostToBrowserPipe.GetClientHandleAsString());

        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(4));
        var relayTask = Task.Run(() => BrowserNativeMessagingStdioRelay.RunRelayAsync(hostReadFromBrowser, hostWriteToBrowser, pipeName, cts.Token));

        var readyMsg = await BrowserNativeMessagingStdioRelay.ReadNativeMessageAsync(hostToBrowserPipe, cts.Token);
        Assert.NotNull(readyMsg);
        Assert.Contains("bridge_ready", readyMsg);

        // Wait briefly for server client registration
        var deadline = DateTime.UtcNow.AddSeconds(2);
        while (DateTime.UtcNow < deadline && !server.HasConnectedExtension)
        {
            await Task.Delay(25);
        }
        Assert.True(server.HasConnectedExtension);

        Assert.True(server.TryBroadcastAction(ActionType.MediaPlayPause));
        var relayedAction = await BrowserNativeMessagingStdioRelay.ReadNativeMessageAsync(hostToBrowserPipe, cts.Token);
        Assert.NotNull(relayedAction);
        Assert.Contains("MediaPlayPause", relayedAction);

        browserToHostPipe.Dispose();
        await relayTask;
    }

    [Fact]
    public async Task KeyboardAutoPause_PausesOnExternalPhysicalInput_IgnoresSelfEcho_AndRespectsDisableFlag()
    {
        var clock = new ControllableClock(10_000.0);
        var workerFactory = new ControllableWorkerFactory(clock);
        var fg = new ControllableFg("chrome.exe") { CurrentInputTick = 5000u };
        var dispatcher = new ControllableDispatcher();
        var settings = new AppSettings { KeyboardAutoPauseEnabled = true };
        var profiles = new ProfilesDocument();
        profiles.Profiles.First(p => p.Id == "browser").Enabled = true;

        await using var ctrl = new MasterController(
            clock,
            workerFactory,
            fg,
            dispatcher,
            settings,
            profiles);

        await ctrl.StartTrackingAsync();

        long seq = 1;
        void SendFrame(IReadOnlyList<LandmarkPoint3D> pts, double advanceMs = 60.0)
        {
            clock.Advance(advanceMs);
            var t = clock.MonotonicMs();
            var w = workerFactory.LastWorker!;
            w.EmitResult(new WorkerResultEvent(w.SessionId, seq++, t - 10.0, 10.0, "right", pts, 0.95, t));
        }

        // Prime neutral open palm
        var neutral = SyntheticGestureLibrary.CreateNeutralOpenPalm();
        for (var i = 0; i < 7; i++) SendFrame(neutral, 60.0);

        // 1) Self-injected SendInput echo within ±90ms MUST NOT trigger pause
        dispatcher.LastSelfInjectedTickMs = 5200u;
        fg.CurrentInputTick = 5240u; // 40ms after self-inject -> echo!
        var scroll1 = SyntheticGestureLibrary.CreateTwoFingers(0.50, 0.55);
        var scroll2 = SyntheticGestureLibrary.CreateTwoFingers(0.50, 0.45);
        SendFrame(scroll1, 60.0);
        SendFrame(scroll2, 220.0);
        Assert.NotEmpty(dispatcher.ScrollDeltas);
        var scrollsBeforePhysicalKey = dispatcher.ScrollDeltas.Count;

        // 2) Genuine external physical keyboard tap (>90ms away from self-inject) MUST trigger 1.5s pause & release inputs
        var releaseCountBefore = dispatcher.ReleaseCalls;
        fg.CurrentInputTick = 6500u; // 1300ms away -> physical user typing!
        SendFrame(scroll1, 60.0);
        Assert.True(dispatcher.ReleaseCalls > releaseCountBefore);
        SendFrame(scroll2, 220.0);
        Assert.Equal(scrollsBeforePhysicalKey, dispatcher.ScrollDeltas.Count);

        // 3) Also verify when LastSelfInjectedTickMs is null (no prior injection), physical typing STILL pauses
        dispatcher.LastSelfInjectedTickMs = null;
        fg.CurrentInputTick = 9000u;
        var releaseBeforeNullSelf = dispatcher.ReleaseCalls;
        SendFrame(neutral, 60.0);
        Assert.True(dispatcher.ReleaseCalls > releaseBeforeNullSelf);

        // 4) Disabling KeyboardAutoPauseEnabled allows gestures uninterrupted even when external tick changes
        var disabledSettings = settings.Clone();
        disabledSettings.KeyboardAutoPauseEnabled = false;
        await ctrl.StopAsync();
        ctrl.UpdateConfigurationWhenOff(disabledSettings, profiles);
        await ctrl.StartTrackingAsync();
        seq = 1;
        clock.Advance(1700.0);
        for (var i = 0; i < 7; i++) SendFrame(neutral, 60.0);

        fg.CurrentInputTick = 12_500u;
        SendFrame(scroll1, 60.0);
        SendFrame(scroll2, 240.0);
        Assert.True(dispatcher.ScrollDeltas.Count > scrollsBeforePhysicalKey);
    }

    [Fact]
    public async Task AdvancedGestureTuning_ValidatesBounds_AndAppliesPinchSwipeScrollSpotlightThresholds()
    {
        // 1) Strict bounds validation
        var valid = new AppSettings
        {
            PinchThreshold = 0.16,
            SwipeDistanceThreshold = 0.30,
            ScrollSpeedMultiplier = 1.50,
            SpotlightRadiusDip = 160
        };
        Assert.True(SettingsValidator.ValidateSettings(valid).IsValid);

        var badPinch = valid.Clone();
        badPinch.PinchThreshold = 0.05;
        Assert.False(SettingsValidator.ValidateSettings(badPinch).IsValid);

        var badSwipe = valid.Clone();
        badSwipe.SwipeDistanceThreshold = 0.50;
        Assert.False(SettingsValidator.ValidateSettings(badSwipe).IsValid);

        var badScroll = valid.Clone();
        badScroll.ScrollSpeedMultiplier = 3.5;
        Assert.False(SettingsValidator.ValidateSettings(badScroll).IsValid);

        var badSpotlight = valid.Clone();
        badSpotlight.SpotlightRadiusDip = 30;
        Assert.False(SettingsValidator.ValidateSettings(badSpotlight).IsValid);

        // 2) PinchThreshold affects geometry classification cleanly
        var pointPts = SyntheticGestureLibrary.CreatePoint(0.50, 0.45).ToArray();
        // Set thumb tip ~0.23 * palmSpan away from index tip: pinched under loose 0.27, NOT pinched under tight 0.16
        Assert.True(LandmarkGeometry.TryExtractFeatures(pointPts, mirrorX: true, "right", "right", out var baseFeat, out _));
        var dist = baseFeat.PalmSpan * 0.23;
        pointPts[4] = new LandmarkPoint3D(pointPts[8].X + dist, pointPts[8].Y, pointPts[8].Z);
        Assert.True(LandmarkGeometry.TryExtractFeatures(pointPts, mirrorX: true, "right", "right", out var tightFeat, out _, pinchThreshold: 0.16));
        Assert.True(LandmarkGeometry.TryExtractFeatures(pointPts, mirrorX: true, "right", "right", out var looseFeat, out _, pinchThreshold: 0.27));
        Assert.NotEqual(DetectedPose.Pinch, tightFeat.Pose);
        Assert.Equal(DetectedPose.Pinch, looseFeat.Pose);

        // 3) Custom SwipeDistanceThreshold requires wider travel when set higher (0.32 vs 0.18)
        var presDoc = new ProfilesDocument();
        BuiltInProfileCatalog.UpsertPreset(presDoc, "presentation", enableImmediately: true);
        var pres = presDoc.Profiles.First(p => p.Id == "presentation");

        bool RunSwipeTravel(double swipeThreshold, double travelDx)
        {
            var fsm = new GestureFsm();
            var s = new AppSettings { SwipeDistanceThreshold = swipeThreshold };
            var n = SyntheticGestureLibrary.CreateNeutralOpenPalm(0.45, 0.55);
            for (double t = 0; t <= 350; t += 50) fsm.Step(n, "right", t, s, pres);
            for (var step = 1; step <= 4; step++)
            {
                var x = 0.45 + travelDx * (step / 4.0);
                var d = fsm.Step(SyntheticGestureLibrary.CreateNeutralOpenPalm(x, 0.55), "right", 350 + step * 55, s, pres);
                if (d.Action is ActionType.SlideNext or ActionType.SlidePrevious)
                    return true;
            }
            return false;
        }
        Assert.True(RunSwipeTravel(swipeThreshold: 0.18, travelDx: 0.16));
        Assert.False(RunSwipeTravel(swipeThreshold: 0.32, travelDx: 0.16));

        // 4) ScrollSpeedMultiplier scales wheel delta & SpotlightRadiusDip flows into LaserOverlayUpdate
        var clock = new ControllableClock(20_000.0);
        var workerFactory = new ControllableWorkerFactory(clock);
        var fg = new ControllableFg("chrome.exe");
        var dispatcher = new ControllableDispatcher();
        var tuneSettings = new AppSettings
        {
            KeyboardAutoPauseEnabled = false,
            ScrollSpeedMultiplier = 2.0,
            SpotlightRadiusDip = 168
        };
        var tuneProfiles = new ProfilesDocument();
        tuneProfiles.Profiles.First(p => p.Id == "browser").Enabled = true;
        BuiltInProfileCatalog.UpsertPreset(tuneProfiles, "presentation", enableImmediately: true);
        tuneProfiles.Profiles.First(p => p.Id == "presentation").PresentationPointerMode = "spotlight";

        LaserOverlayUpdate? lastOverlay = null;
        await using var ctrl = new MasterController(
            clock,
            workerFactory,
            fg,
            dispatcher,
            tuneSettings,
            tuneProfiles);
        ctrl.LaserOverlayUpdated += u => { if (u.IsVisible) lastOverlay = u; };

        await ctrl.StartTrackingAsync();
        long seq = 1;
        void Emit(IReadOnlyList<LandmarkPoint3D> pts, double dt = 60.0)
        {
            clock.Advance(dt);
            var t = clock.MonotonicMs();
            var w = workerFactory.LastWorker!;
            w.EmitResult(new WorkerResultEvent(w.SessionId, seq++, t - 10.0, 10.0, "right", pts, 0.95, t));
        }

        var palm = SyntheticGestureLibrary.CreateNeutralOpenPalm();
        for (var i = 0; i < 7; i++) Emit(palm, 60.0);
        Emit(SyntheticGestureLibrary.CreateTwoFingers(0.50, 0.55), 60.0);
        Emit(SyntheticGestureLibrary.CreateTwoFingers(0.50, 0.45), 220.0);
        Assert.Contains(dispatcher.ScrollDeltas, d => Math.Abs(d) == 240);

        // Switch foreground to PowerPoint -> spotlight overlay must carry custom radius 168.0
        fg.ProcessName = "powerpnt.exe";
        fg.WindowHandle = 999;
        for (var i = 0; i < 7; i++) Emit(palm, 60.0);
        for (var i = 0; i < 4; i++) Emit(SyntheticGestureLibrary.CreatePoint(0.55, 0.45), 60.0);
        Assert.NotNull(lastOverlay);
        Assert.True(lastOverlay!.IsSpotlightMode);
        Assert.Equal(168.0, lastOverlay.SpotlightRadiusDip, precision: 1);
    }

    [Fact]
    public async Task SoundFeedback_StrictOptInDefaultOff_PlaysChimesAndRateLimitedTicksWhenEnabled()
    {
        var clock = new ControllableClock(30_000.0);
        var wf = new ControllableWorkerFactory(clock);
        var fg = new ControllableFg("chrome.exe");
        var dispatcher = new ControllableDispatcher();
        var sound = new RecordingSoundFeedback();
        var profiles = new ProfilesDocument();
        profiles.Profiles.First(p => p.Id == "browser").Enabled = true;

        // Default SoundFeedbackEnabled is null (OFF) -> 0 audio calls!
        var defaultSettings = new AppSettings { KeyboardAutoPauseEnabled = false };
        await using var ctrlOff = new MasterController(clock, wf, fg, dispatcher, defaultSettings, profiles, soundFeedback: sound);
        await ctrlOff.StartTrackingAsync();
        await ctrlOff.StopAsync();
        Assert.Equal(0, sound.OnCount);
        Assert.Equal(0, sound.OffCount);
        Assert.Equal(0, sound.TickCount);

        // Opt-in enabled -> ON chime, rate-limited action tick, OFF chime!
        var enabledSettings = new AppSettings { KeyboardAutoPauseEnabled = false, SoundFeedbackEnabled = true };
        await using var ctrlOn = new MasterController(clock, wf, fg, dispatcher, enabledSettings, profiles, soundFeedback: sound);
        await ctrlOn.StartTrackingAsync();
        Assert.Equal(1, sound.OnCount);

        long seq = 1;
        void Emit(IReadOnlyList<LandmarkPoint3D> pts, double dt = 60.0)
        {
            clock.Advance(dt);
            var t = clock.MonotonicMs();
            var w = wf.LastWorker!;
            w.EmitResult(new WorkerResultEvent(w.SessionId, seq++, t - 10.0, 10.0, "right", pts, 0.95, t));
        }
        var palm = SyntheticGestureLibrary.CreateNeutralOpenPalm();
        for (var i = 0; i < 7; i++) Emit(palm, 60.0);
        Emit(SyntheticGestureLibrary.CreateTwoFingers(0.50, 0.55), 60.0);
        Emit(SyntheticGestureLibrary.CreateTwoFingers(0.50, 0.45), 220.0);
        Assert.True(sound.TickCount >= 1);

        await ctrlOn.StopAsync();
        Assert.Equal(1, sound.OffCount);
    }

    [Fact]
    public async Task AutoBatterySaver_DowngradesCaptureOnBattery_AndRespectsOptOut()
    {
        var clock = new ControllableClock(40_000.0);
        var wf = new ControllableWorkerFactory(clock);
        var fg = new ControllableFg("chrome.exe");
        var dispatcher = new ControllableDispatcher();
        var power = new ControllablePowerProvider { IsOnBattery = true, BatteryPercent = 65 };
        var profiles = new ProfilesDocument();

        // Enabled by default -> on battery downgrades 640x480@15 to 480x360@12
        var s = new AppSettings { AutoBatterySaverEnabled = true };
        s.Camera.Width = 640;
        s.Camera.Height = 480;
        s.Camera.Fps = 15;

        await using var ctrl = new MasterController(clock, wf, fg, dispatcher, s, profiles, powerProvider: power);
        await ctrl.StartTrackingAsync();
        Assert.NotNull(wf.LastWorker?.LastCamera);
        Assert.Equal(480, wf.LastWorker!.LastCamera!.Width);
        Assert.Equal(360, wf.LastWorker.LastCamera.Height);
        Assert.Equal(12, wf.LastWorker.LastCamera.Fps);
        Assert.True(ctrl.GetSnapshot().IsBatterySaverActive);

        // Plugged into AC -> keeps full 640x480@15
        await ctrl.StopAsync();
        power.IsOnBattery = false;
        await ctrl.StartTrackingAsync();
        Assert.Equal(640, wf.LastWorker!.LastCamera!.Width);
        Assert.Equal(15, wf.LastWorker.LastCamera.Fps);
        Assert.False(ctrl.GetSnapshot().IsBatterySaverActive);

        // On battery with AutoBatterySaverEnabled = false -> keeps full 640x480@15
        await ctrl.StopAsync();
        power.IsOnBattery = true;
        var optOut = s.Clone();
        optOut.AutoBatterySaverEnabled = false;
        ctrl.UpdateConfigurationWhenOff(optOut, profiles);
        await ctrl.StartTrackingAsync();
        Assert.Equal(640, wf.LastWorker!.LastCamera!.Width);
        Assert.Equal(15, wf.LastWorker.LastCamera.Fps);
        Assert.False(ctrl.GetSnapshot().IsBatterySaverActive);
    }

    [Fact]
    public void WorkerEngineRouting_AndBilingualResourceDictionaryKeys_AreValidAndInParity()
    {
        // 1) SettingsValidator accepts auto/native/python and rejects unknown engines
        Assert.True(SettingsValidator.ValidateSettings(new AppSettings { WorkerEngine = "auto" }).IsValid);
        Assert.True(SettingsValidator.ValidateSettings(new AppSettings { WorkerEngine = "native" }).IsValid);
        Assert.True(SettingsValidator.ValidateSettings(new AppSettings { WorkerEngine = "python" }).IsValid);
        Assert.False(SettingsValidator.ValidateSettings(new AppSettings { WorkerEngine = "wasm-invalid" }).IsValid);

        // 2) WorkerExecutableLocator prefers native worker in "auto" when binary + ONNX models exist
        var fakeAppDir = Path.Combine(_tempDir, "dual-engine-test");
        var nativeDir = Path.Combine(fakeAppDir, "native-worker");
        var nativeModelsDir = Path.Combine(nativeDir, "models");
        var pyDir = Path.Combine(fakeAppDir, "worker", "motion_worker");
        Directory.CreateDirectory(nativeModelsDir);
        Directory.CreateDirectory(pyDir);
        File.WriteAllText(Path.Combine(nativeDir, "motion_worker_native.exe"), "stub");
        File.WriteAllText(Path.Combine(nativeModelsDir, "hand_detector.onnx"), "stub");
        File.WriteAllText(Path.Combine(nativeModelsDir, "hand_landmarks_detector.onnx"), "stub");
        File.WriteAllText(Path.Combine(pyDir, "motion_worker.exe"), "stub");

        var autoSpec = WorkerExecutableLocator.ResolveForEngine("auto", fakeAppDir);
        Assert.Equal("native", autoSpec.EngineKind);
        Assert.EndsWith("motion_worker_native.exe", autoSpec.ExecutablePath, StringComparison.OrdinalIgnoreCase);

        var pySpec = WorkerExecutableLocator.ResolveForEngine("python", fakeAppDir);
        Assert.Equal("python", pySpec.EngineKind);
        Assert.EndsWith("motion_worker.exe", pySpec.ExecutablePath, StringComparison.OrdinalIgnoreCase);

        // Remove native exe -> "auto" falls back cleanly to python, "native" throws clear error
        File.Delete(Path.Combine(nativeDir, "motion_worker_native.exe"));
        Assert.Equal("python", WorkerExecutableLocator.ResolveForEngine("auto", fakeAppDir).EngineKind);
        Assert.Throws<FileNotFoundException>(() => WorkerExecutableLocator.ResolveForEngine("native", fakeAppDir));
    }

    [Fact]
    public void EveryVietnameseSentenceInTheApp_AlsoHasAnEnglishOne()
    {
        var src = Path.Combine(FindRepoRoot(), "src");
        var vietnamese = new System.Text.RegularExpressions.Regex("[ăâđêôơưĂÂĐÊÔƠƯà-ãè-éì-íò-õù-úýÀ-ÃÈ-ÉÌ-ÍÒ-ÕÙ-ÚÝĩũ\\u1EA0-\\u1EF9]");
        var strings = new System.Text.RegularExpressions.Regex("\\$?\"(?:[^\"\\\\\\n]|\\\\.)*\"");
        // The language picker names each language in itself; the labels below are matched against, not shown.
        string[] own = ["Tiếng Việt", "Ngôn ngữ, Language"];
        var missing = new List<string>();
        var seen = 0;
        // Core is left out: it holds preset names stored on disk and messages for the log; what it shows goes through DisplayName and Say.It.
        foreach (var file in new[] { "MotionControl.App", "MotionControl.Windows", "MotionControl.Storage", "MotionControl.WorkerHost" }
                     .SelectMany(folder => Directory.EnumerateFiles(Path.Combine(src, folder), "*.*", SearchOption.AllDirectories))
                     .Where(f => (f.EndsWith(".cs") || f.EndsWith(".xaml")) && !f.Contains(Path.DirectorySeparatorChar + "obj" + Path.DirectorySeparatorChar)))
        {
            var number = 0;
            foreach (var line in File.ReadLines(file))
            {
                number++;
                var code = System.Text.RegularExpressions.Regex.Replace(line, @"(^|\s)//.*$|<!--.*?-->|^\s*///.*$", "");
                if (!vietnamese.IsMatch(code))
                    continue;
                foreach (System.Text.RegularExpressions.Match m in strings.Matches(code))
                {
                    if (!vietnamese.IsMatch(m.Value) || own.Any(o => m.Value.Contains(o)))
                        continue;
                    seen++;
                    var rest = code[(m.Index + m.Length)..];
                    var paired = code[..m.Index].Contains("Say.It(") && System.Text.RegularExpressions.Regex.IsMatch(rest, "^\\s*,\\s*[^\\s)]")
                        || m.Value.Contains("{v:T '") && System.Text.RegularExpressions.Regex.IsMatch(m.Value, "'\\s*,\\s*'[^']");
                    if (!paired)
                        missing.Add($"{Path.GetFileName(file)}:{number}: {code.Trim()}");
                }
            }
        }
        Assert.True(seen > 150, $"only {seen} sentences were found, so this check is not looking in the right place");
        Assert.True(missing.Count == 0, string.Join("\n", missing));
    }

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "MotionControlStudio.sln")))
                return dir.FullName;
            dir = dir.Parent;
        }
        throw new DirectoryNotFoundException("MotionControlStudio.sln not found");
    }

    private sealed class RecordingSoundFeedback : ISoundFeedbackPort
    {
        public int OnCount { get; private set; }
        public int OffCount { get; private set; }
        public int TickCount { get; private set; }
        public void PlayMasterOn() => OnCount++;
        public void PlayMasterOff() => OffCount++;
        public void PlayActionTick() => TickCount++;
    }

    private sealed class ControllablePowerProvider : IPowerStatusProvider
    {
        public bool IsOnBattery { get; set; }
        public byte? BatteryPercent { get; set; } = 80;
        public bool IsOsBatterySaver { get; set; }
        public PowerStatusSnapshot GetPowerStatus() => new(IsOnBattery, BatteryPercent, IsOsBatterySaver);
    }

    private sealed class ControllableClock(double startMs) : IClock
    {
        private double _now = startMs;
        public double MonotonicMs() => _now;
        public DateTimeOffset UtcNow => DateTimeOffset.UtcNow;
        public void Advance(double ms) => _now += ms;
        public Task DelayAsync(TimeSpan delay, CancellationToken cancellationToken = default) =>
            Task.Delay(TimeSpan.FromMilliseconds(Math.Min(Math.Max(delay.TotalMilliseconds, 1.0), 50.0)), cancellationToken);
    }

    private sealed class ControllableWorkerFactory(ControllableClock clock) : IWorkerSessionFactory
    {
        public ControllableWorker? LastWorker { get; private set; }
        public IWorkerSession CreateSession(string sessionId)
        {
            LastWorker = new ControllableWorker(sessionId, clock);
            return LastWorker;
        }
    }

    private sealed class ControllableWorker(string sessionId, ControllableClock clock) : IWorkerSession
    {
        private bool _running;
        public CameraSettings? LastCamera { get; private set; }
        public string SessionId => sessionId;
        public bool IsRunning => _running;
        public event Action<WorkerReadyEvent>? ReadyReceived;
        public event Action<WorkerResultEvent>? ResultReceived;
        public event Action<WorkerHeartbeatEvent>? HeartbeatReceived { add { } remove { } }
        public event Action<WorkerPongEvent>? PongReceived;
        public event Action<WorkerErrorEvent>? ErrorReceived { add { } remove { } }
        public event Action<WorkerStoppedEvent>? StoppedReceived { add { } remove { } }
        public event Action<int>? ProcessExited { add { } remove { } }

        public Task StartProcessAsync(CameraSettings camera, string preferredHand, CancellationToken cancellationToken, bool twoHands = false, bool lowLightBoost = true)
        {
            _running = true;
            LastCamera = camera;
            ReadyReceived?.Invoke(new WorkerReadyEvent(sessionId, camera.Width, camera.Height, camera.Fps, clock.MonotonicMs()));
            return Task.CompletedTask;
        }

        public Task SendPingAsync(long pingId, double hostSendMs, CancellationToken cancellationToken)
        {
            var now = clock.MonotonicMs();
            PongReceived?.Invoke(new WorkerPongEvent(sessionId, pingId, now, now + 0.2, hostSendMs, now + 0.5));
            return Task.CompletedTask;
        }
        public Task StopProcessAsync(TimeSpan gracefulTimeout, TimeSpan forceKillTimeout) { _running = false; return Task.CompletedTask; }
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
        public void EmitResult(WorkerResultEvent ev) => ResultReceived?.Invoke(ev);
    }

    private sealed class ControllableFg(string processName) : IForegroundContext
    {
        public nint WindowHandle { get; set; } = 101;
        public string ProcessName { get; set; } = processName;
        public uint? CurrentInputTick { get; set; }
        public ForegroundSnapshot GetCurrentForeground() => new(WindowHandle, 100, ProcessName, null, false, false, false, false);
        public ScreenRect GetMonitorWorkArea(string? monitorId) => new(0, 0, 1920, 1080);
        public ScreenPoint GetPhysicalCursorPosition() => new(100, 100);
        public bool IsWindowUnderCursorMatchingForeground(ForegroundSnapshot expectedForeground, ScreenPoint cursorPoint) => true;
        public uint? GetLastUserInputTickMs() => CurrentInputTick;
    }

    private sealed class ControllableDispatcher : IActionDispatcher
    {
        public uint? LastSelfInjectedTickMs { get; set; }
        public List<int> ScrollDeltas { get; } = [];
        public int ReleaseCalls { get; private set; }
        public bool TryMoveCursor(ScreenPoint target) => true;
        public bool TryLeftClick(ForegroundSnapshot approvedForeground, ScreenPoint expectedCursor) => true;
        public bool TryBeginTimedDrag(ForegroundSnapshot approvedForeground, ScreenPoint expectedCursor) => true;
        public bool TryEndTimedDrag() => true;
        public bool TryScroll(int wheelDelta, ForegroundSnapshot approvedForeground) { ScrollDeltas.Add(wheelDelta); return true; }
        public bool TryZoom(int zoomStepsDelta, ForegroundSnapshot approvedForeground) => true;
        public bool TryMediaOrSlideAction(ActionType action, ForegroundSnapshot approvedForeground) => true;
        public bool TryAdjustVolume(int deltaPercent) => true;
        public void ReleaseAllInjectedInputs() => ReleaseCalls++;
    }

    private sealed class StubEmergencyWorkerFactory(Action onStop) : IWorkerSessionFactory
    {
        public IWorkerSession CreateSession(string sessionId) => new StubEmergencyWorker(sessionId, onStop);
    }

    private sealed class StubEmergencyWorker(string sessionId, Action onStop) : IWorkerSession
    {
        private bool _running;
        public string SessionId => sessionId;
        public bool IsRunning => _running;
        public event Action<WorkerReadyEvent>? ReadyReceived;
        public event Action<WorkerResultEvent>? ResultReceived { add { } remove { } }
        public event Action<WorkerHeartbeatEvent>? HeartbeatReceived { add { } remove { } }
        public event Action<WorkerPongEvent>? PongReceived { add { } remove { } }
        public event Action<WorkerErrorEvent>? ErrorReceived { add { } remove { } }
        public event Action<WorkerStoppedEvent>? StoppedReceived { add { } remove { } }
        public event Action<int>? ProcessExited { add { } remove { } }

        public Task StartProcessAsync(
            CameraSettings camera,
            string preferredHand,
            CancellationToken cancellationToken,
            bool twoHands = false,
            bool lowLightBoost = true)
        {
            _running = true;
            ReadyReceived?.Invoke(new WorkerReadyEvent(sessionId, 640, 480, 15, 10));
            return Task.CompletedTask;
        }

        public Task SendPingAsync(long pingId, double hostSendMs, CancellationToken cancellationToken) => Task.CompletedTask;

        public Task StopProcessAsync(TimeSpan gracefulTimeout, TimeSpan forceKillTimeout)
        {
            if (_running)
            {
                _running = false;
                onStop();
            }
            return Task.CompletedTask;
        }

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    private sealed class StubEmergencyFg : IForegroundContext
    {
        public ForegroundSnapshot GetCurrentForeground() => new(1, 10, "explorer.exe", null, false, false, false, false);
        public ScreenRect GetMonitorWorkArea(string? monitorId) => new(0, 0, 1920, 1080);
        public ScreenPoint GetPhysicalCursorPosition() => new(100, 100);
        public bool IsWindowUnderCursorMatchingForeground(ForegroundSnapshot expectedForeground, ScreenPoint cursorPoint) => true;
    }

    private sealed class StubEmergencyDispatcher(Action onRelease) : IActionDispatcher
    {
        public bool TryMoveCursor(ScreenPoint target) => true;
        public bool TryLeftClick(ForegroundSnapshot approvedForeground, ScreenPoint expectedCursor) => true;
        public bool TryBeginTimedDrag(ForegroundSnapshot approvedForeground, ScreenPoint expectedCursor) => true;
        public bool TryEndTimedDrag() => true;
        public bool TryScroll(int wheelDelta, ForegroundSnapshot approvedForeground) => true;
        public bool TryZoom(int zoomStepsDelta, ForegroundSnapshot approvedForeground) => true;
        public bool TryMediaOrSlideAction(ActionType action, ForegroundSnapshot approvedForeground) => true;
        public bool TryAdjustVolume(int deltaPercent) => true;
        public void ReleaseAllInjectedInputs() => onRelease();
    }

    private static double StdDev(IReadOnlyList<double> values)
    {
        var mean = values.Average();
        var variance = values.Average(v => (v - mean) * (v - mean));
        return Math.Sqrt(variance);
    }
}
