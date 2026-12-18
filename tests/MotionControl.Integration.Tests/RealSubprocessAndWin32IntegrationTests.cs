using System.Collections.Concurrent;
using MotionControl.Core.Contracts;
using MotionControl.Core.Interfaces;
using MotionControl.Core.Services;
using MotionControl.Storage;
using MotionControl.Windows;
using MotionControl.WorkerHost;
using Xunit;

namespace MotionControl.Integration.Tests;

public sealed class RealSubprocessAndWin32IntegrationTests
{
    private static string RepoRoot =>
        Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", ".."));

    private static string VenvPython =>
        Path.Combine(RepoRoot, ".venv", "Scripts", "python.exe");

    [Fact]
    public async Task RealPythonSubprocess_FullStdioHandshake_PingPong_SwipeDispatch_AndCleanJobShutdown()
    {
        Assert.True(File.Exists(VenvPython), $"Missing dev Python venv at {VenvPython}");

        // Launch real worker/runtime.py inside a real Python 3.12 child process with synthetic frames over stdio
        const string inlineWorkerScript = """
import sys, time
import numpy as np
from worker.runtime import WorkerRuntime
from worker.landmarker import HandInferenceOutput
from worker.protocol import CameraRequest

class SyntheticSwipeCam:
    def open(self, req: CameraRequest):
        return req.width, req.height, float(req.fps)
    def read_rgb(self, w: int, h: int):
        time.sleep(0.04)
        return np.full((32, 32, 3), 128, dtype=np.uint8)
    def close(self):
        pass

class SyntheticSwipeEngine:
    def __init__(self):
        self.frame = 0
    def open(self):
        pass
    def detect_video(self, rgb, ts_ms: int):
        self.frame += 1
        # Repeating 26-frame cycle so slow CI VMs still see a full Neutral -> SwipeRight after pong sync
        phase = ((self.frame - 1) % 26) + 1
        if phase <= 10:
            raw_cx = 0.65
        elif phase <= 18:
            raw_cx = 0.65 - (0.35 * (phase - 10) / 8.0)
        else:
            raw_cx = 0.30
        cy, s = 0.52, 0.22
        pts = [
            [raw_cx, cy + 0.42*s, 0.0],
            [raw_cx - 0.22*s, cy + 0.24*s, -0.01],
            [raw_cx - 0.30*s, cy + 0.06*s, -0.01],
            [raw_cx - 0.47*s, cy - 0.14*s, -0.015],
            [raw_cx - 0.65*s, cy - 0.35*s, -0.02],
        ]
        for mcp_dx, mcp_dy, ext in [(-0.20, -0.18, 1.0), (-0.06, -0.22, 1.05), (0.08, -0.20, 0.98), (0.22, -0.15, 0.88)]:
            mx, my = raw_cx + mcp_dx*s, cy + mcp_dy*s
            pts.extend([
                [mx, my, 0.0],
                [mx, my - 0.24*s, -0.005],
                [mx, my - 0.50*ext*s, -0.01],
                [mx, my - 0.78*ext*s, -0.015],
            ])
        return HandInferenceOutput(hand="right", points=pts, handedness_score=0.98)
    def close(self):
        pass

raise SystemExit(WorkerRuntime(sys.stdin.buffer, sys.stdout.buffer, sys.stderr.buffer, SyntheticSwipeCam, SyntheticSwipeEngine).run())
""";

        var clock = new SystemMonotonicClock();
        var spec = new WorkerLaunchSpec(VenvPython, ["-c", inlineWorkerScript], RepoRoot);
        var factory = new StdioWorkerSessionFactory(clock, () => spec);
        var fg = new StubPowerPointForeground();
        var recorder = new SubprocessActionRecorder();

        var settings = new AppSettings();
        var profiles = new ProfilesDocument();
        profiles.Profiles.First(p => p.Id == "presentation").Enabled = true;

        await using var controller = new MasterController(clock, factory, fg, recorder, settings, profiles);
        await controller.StartTrackingAsync();
        Assert.Equal(MasterState.On, controller.CurrentState);

        var deadline = DateTime.UtcNow.AddSeconds(7.5);
        while (DateTime.UtcNow < deadline && !recorder.Actions.Contains(ActionType.SlideNext))
        {
            await Task.Delay(50);
        }

        Assert.Contains(ActionType.SlideNext, recorder.Actions);

        await controller.StopAsync("Integration test complete");
        Assert.Equal(MasterState.Off, controller.CurrentState);
        Assert.False(controller.IsDispatchEnabled);
    }

    [Fact]
    public async Task StdioWorkerSession_Oversized16KiBOutput_FailsClosedPreParse()
    {
        Assert.True(File.Exists(VenvPython));

        const string rogueScript = """
import sys
sys.stdin.readline()
sys.stdout.write('{"v":1,"pad":"' + ('A' * 20000) + '"}\n')
sys.stdout.flush()
""";

        var clock = new SystemMonotonicClock();
        var spec = new WorkerLaunchSpec(VenvPython, ["-c", rogueScript], RepoRoot);
        await using var session = new StdioWorkerSession("S-rogue", spec, clock);

        var errTcs = new TaskCompletionSource<WorkerErrorEvent>(TaskCreationOptions.RunContinuationsAsynchronously);
        session.ErrorReceived += ev => errTcs.TrySetResult(ev);

        await session.StartProcessAsync(new CameraSettings(), "right", CancellationToken.None);
        var completed = await Task.WhenAny(errTcs.Task, Task.Delay(3000));
        Assert.Same(errTcs.Task, completed);

        var err = await errTcs.Task;
        Assert.Equal(ErrorCode.PROTOCOL_INVALID, err.Code);
        await session.StopProcessAsync(TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(2));
        Assert.False(session.IsRunning);
    }

    [Fact]
    public void Win32Adapters_EnumerateMonitorsAndCamerasWithoutStreaming()
    {
        var fallbackWorkArea = new Win32ForegroundContext().GetMonitorWorkArea(null);
        Assert.True(fallbackWorkArea.Width > 0 && fallbackWorkArea.Height > 0);

        var cameras = WindowsDeviceAndStartupHelper.EnumerateCamerasWithoutStreaming();
        Assert.NotEmpty(cameras);
    }

    [Fact]
    public void VietnameseUnicodeAndWhitespacePath_StorageLoggerAndSelfCheck_WorkCleanly()
    {
        var unicodeRoot = Path.Combine(
            Path.GetTempPath(),
            "MCS Thử Nghiệm Tiếng Việt Có Dấu " + Guid.NewGuid().ToString("N")[..8],
            "Hồ Sơ & Cấu Hình Người Dùng");

        try
        {
            var store = new JsonSettingsStore(unicodeRoot);
            var s = store.LoadSettings().Document;
            s.UiTextScale = 1.15;
            s.Privacy.HudScale = "large";
            store.SaveSettings(s);

            var p = store.LoadProfiles().Document;
            BuiltInProfileCatalog.UpsertPreset(p, "presentation", enableImmediately: true);
            store.SaveProfiles(p);

            var reloadedSettings = store.LoadSettings().Document;
            Assert.Equal(1.15, reloadedSettings.UiTextScale);
            Assert.Equal("large", reloadedSettings.Privacy.HudScale);

            var packFile = Path.Combine(unicodeRoot, "Gói Trình Chiếu Mẫu.mcsprofile");
            store.ExportSingleProfilePack(packFile, p.Profiles.First(x => x.Id == "presentation"));
            var importedPack = store.ImportSingleProfilePack(packFile, isMasterOff: true);
            Assert.Equal("presentation", importedPack.Id);

            var logger = new BoundedDiagnosticLogger(unicodeRoot);
            logger.LogEvent("INFO", "UNICODE_PATH_OK", "Kiểm chứng đường dẫn tiếng Việt thành công.");
            var diagPath = Path.Combine(unicodeRoot, "Báo cáo ẩn danh.txt");
            var report = SystemSelfCheckService.RunOfflineHealthCheck(unicodeRoot, true, "Ctrl + Alt + M", 1, 1);
            Assert.True(report.AllCriticalPassed, report.ToSummaryTextVi());

            logger.ExportSanitizedDiagnosticReport(diagPath, report.ToSummaryTextVi());
            Assert.True(File.Exists(diagPath));
            var content = File.ReadAllText(diagPath);
            Assert.Contains("UNICODE_PATH_OK", content);

            // Verify UTF-8 Native Messaging manifest writes direct accented EXE path without ASCII '?' corruption!
            var fakeExePath = Path.Combine(unicodeRoot, "MotionControlStudio.exe");
            File.WriteAllText(fakeExePath, "stub");
            var okReg = WindowsDeviceAndStartupHelper.TryRegisterBrowserNativeMessagingHost(
                unicodeRoot,
                fakeExePath,
                "abcdefghijklmnopabcdefghijklmnop",
                out var regMsg);
            try
            {
                Assert.True(okReg, regMsg);
                Assert.False(File.Exists(Path.Combine(unicodeRoot, "mcs-browser-host.cmd")));
                var nmJson = File.ReadAllText(Path.Combine(unicodeRoot, "browser-native-host.json"));
                Assert.DoesNotContain("Th? ", nmJson);
                Assert.Contains("MotionControlStudio.exe", nmJson);
            }
            finally
            {
                WindowsDeviceAndStartupHelper.UnregisterBrowserNativeMessagingHost();
            }
        }
        finally
        {
            var topTemp = Directory.GetParent(unicodeRoot)?.FullName;
            if (!string.IsNullOrEmpty(topTemp) && Directory.Exists(topTemp))
            {
                try { Directory.Delete(topTemp, recursive: true); } catch { /* ignore */ }
            }
        }
    }

    private sealed class StubPowerPointForeground : IForegroundContext
    {
        public ForegroundSnapshot GetCurrentForeground() =>
            new(777, 8888, "powerpnt.exe", @"C:\Program Files\Microsoft Office\root\Office16\POWERPNT.EXE", false, false, false, false);
        public ScreenRect GetMonitorWorkArea(string? monitorId) => new(0, 0, 1920, 1080);
        public ScreenPoint GetPhysicalCursorPosition() => new(400, 400);
        public bool IsWindowUnderCursorMatchingForeground(ForegroundSnapshot expectedForeground, ScreenPoint cursorPoint) => true;
    }

    private sealed class SubprocessActionRecorder : IActionDispatcher
    {
        public ConcurrentBag<ActionType> Actions { get; } = [];
        public bool TryMoveCursor(ScreenPoint target) { Actions.Add(ActionType.MoveCursor); return true; }
        public bool TryLeftClick(ForegroundSnapshot approvedForeground, ScreenPoint expectedCursor) { Actions.Add(ActionType.LeftClick); return true; }
        public bool TryBeginTimedDrag(ForegroundSnapshot approvedForeground, ScreenPoint expectedCursor) { Actions.Add(ActionType.SafeDragStart); return true; }
        public bool TryEndTimedDrag() { Actions.Add(ActionType.SafeDragEnd); return true; }
        public bool TryScroll(int wheelDelta, ForegroundSnapshot approvedForeground) { Actions.Add(wheelDelta > 0 ? ActionType.ScrollUp : ActionType.ScrollDown); return true; }
        public bool TryZoom(int zoomStepsDelta, ForegroundSnapshot approvedForeground) { Actions.Add(zoomStepsDelta > 0 ? ActionType.ZoomIn : ActionType.ZoomOut); return true; }
        public bool TryMediaOrSlideAction(ActionType action, ForegroundSnapshot approvedForeground) { Actions.Add(action); return true; }
        public bool TryAdjustVolume(int deltaPercent) { Actions.Add(deltaPercent > 0 ? ActionType.VolumeUp : ActionType.VolumeDown); return true; }
        public void ReleaseAllInjectedInputs() { }
    }
}
