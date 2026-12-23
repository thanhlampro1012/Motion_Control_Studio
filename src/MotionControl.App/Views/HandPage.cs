using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using MotionControl.Core.Contracts;
using MotionControl.Core.Services;
using MotionControl.WorkerHost;

namespace MotionControl.App.Views;

/// <summary>Which camera, which hand, how far it moves and how sensitive it is. Borrows the wall to measure and to learn poses.</summary>
public sealed class HandPage : UserControl, IWallGuest
{
    private enum Job { None, Measure, Learn }

    private readonly IStudio _studio;
    private readonly MainWindow _window;
    private readonly StackPanel _body = new() { Margin = new Thickness(36, 0, 36, 84), MaxWidth = 860, HorizontalAlignment = HorizontalAlignment.Left };
    private readonly CalibrationSession _samples = new();
    private readonly List<IReadOnlyList<LandmarkPoint3D>> _poses = [];
    private readonly Stopwatch _since = new();
    private Job _job;
    private string _poseName = "";
    private string? _said;
    private double _lastPoseMs;

    public HandPage(IStudio studio, MainWindow window)
    {
        _studio = studio;
        _window = window;
        Content = new ScrollViewer { Content = _body, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false };
        SizeChanged += (_, _) => _body.Width = Math.Min(860, Math.Max(400, ActualWidth - 100));
        Fill();
    }

    private AppSettings S => _studio.Settings;

    private void Change(Action<AppSettings> change, bool redraw = false)
    {
        var next = S.Clone();
        change(next);
        _ = Then();
        async Task Then()
        {
            await _window.SaveAsync(next);
            if (redraw)
                Fill();
        }
    }

    public void Fill()
    {
        _body.Children.Clear();
        void Add(UIElement e) => _body.Children.Add(e);

        Add(Ui.Text(Say.It("Camera và tay", "Camera and hand"), "PageTitle"));
        var cameras = _studio.Cameras();
        var now = cameras.FirstOrDefault(c => S.Camera.StableId is { } id && c.StableId == id) ?? cameras.FirstOrDefault(c => c.Index == S.Camera.Index) ?? cameras.FirstOrDefault();
        var choose = new DockPanel();
        var again = Ui.Button(Say.It("Tìm lại", "Look again"), Fill, "QuietButton");
        again.Margin = new Thickness(6, 0, 0, 0);
        DockPanel.SetDock(again, Dock.Right);
        choose.Children.Add(again);
        choose.Children.Add(Ui.Choice([.. cameras.Select(c => new Pick(c.Index.ToString(), c.DisplayName))], now?.Index.ToString() ?? "0", id =>
        {
            var c = cameras.First(x => x.Index.ToString() == id);
            Change(s => (s.Camera.Index, s.Camera.StableId) = (c.Index, c.StableId));
        }));
        Add(Ui.Row(Say.It("Camera", "Camera"), choose, null, 380));
        Add(Ui.Row(Say.It("Tay hay dùng", "Your hand"), Ui.Choice([new("right", Say.It("Tay phải", "Right")), new("left", Say.It("Tay trái", "Left"))], S.PreferredHand, id => Change(s => s.PreferredHand = id)), null, 380));
        Add(Ui.Switch(Say.It("Nhìn như soi gương", "Like a mirror"), S.Mirror, on => Change(s => s.Mirror = on), Say.It("Tắt đi nếu tay qua phải mà bóng chạy qua trái.", "Turn off if your hand goes right and the shadow goes left.")));

        Add(Ui.Text(Say.It("Khoảng tay di chuyển", "Where your hand moves"), "PageTitle"));
        Add(Ui.Text(Say.It("Tay chỉ cần đi hết khoảng này là con trỏ đi hết màn hình.", "Moving across this area takes the pointer across the whole screen."), "Note"));
        Add(Ui.Text(ErgonomicsAndSignalAdvisor.EvaluateRoiComfort(S.Calibration.Roi).AdviceVi, "Note"));
        var areas = new WrapPanel { Margin = new Thickness(0, 12, 0, 4) };
        areas.Children.Add(Ui.Button(Say.It("Đo theo tay mình", "Measure my hand"), () => _ = StartMeasure(), "SolidButton"));
        areas.Children.Add(Ui.Button(Say.It("Để thấp cho đỡ mỏi vai", "Low, easy on the shoulder"), () => SaveArea(ErgonomicsAndSignalAdvisor.CreateComfortLowDeskRoi())));
        areas.Children.Add(Ui.Button(Say.It("Về như ban đầu", "Reset"), () => SaveArea(new RoiBounds())));
        Add(areas);
        var screens = _studio.Screens();
        if (screens.Count > 1)
            Add(Ui.Row(Say.It("Điều khiển màn hình nào", "Which screen"), Ui.Choice(
                [new("", Say.It("Màn hình chính", "Main screen")), .. screens.Select((m, i) => new Pick(m.DeviceId, Say.It($"Màn hình {i + 1}, {m.WorkArea.Width} x {m.WorkArea.Height}", $"Screen {i + 1}, {m.WorkArea.Width} x {m.WorkArea.Height}")))],
                S.Calibration.MonitorId ?? "", id => Change(s => s.Calibration.MonitorId = id.Length == 0 ? null : id)), null, 380));

        Add(Ui.Text(Say.It("Độ nhạy", "Sensitivity"), "PageTitle"));
        Add(Ui.SlideRow(Say.It("Con trỏ chạy", "Pointer speed"), Say.It("chậm", "slow"), Say.It("nhanh", "fast"), Ui.Slide(0.5, 1.5, 0.05, S.Calibration.Sensitivity, v => Change(s => s.Calibration.Sensitivity = Math.Round(v, 2)))));
        Add(Ui.SlideRow(Say.It("Chụm để bấm", "Pinch to click"), Say.It("chặt", "tight"), Say.It("hờ", "loose"), Ui.Slide(0.14, 0.28, 0.01, S.PinchThreshold ?? 0.20, v => Change(s => s.PinchThreshold = Same(v, 0.20))), Say.It("Hay bấm nhầm thì kéo về phía chặt.", "If it clicks by accident, go tighter.")));
        Add(Ui.SlideRow(Say.It("Vẫy ngang", "Wave across"), Say.It("ngắn", "short"), Say.It("dài", "long"), Ui.Slide(0.16, 0.34, 0.01, S.SwipeDistanceThreshold ?? 0.22, v => Change(s => s.SwipeDistanceThreshold = Same(v, 0.22)))));
        Add(Ui.SlideRow(Say.It("Mỗi lần cuộn", "Each scroll"), Say.It("ít", "small"), Say.It("nhiều", "big"), Ui.Slide(0.5, 2, 0.1, S.ScrollSpeedMultiplier ?? 1, v => Change(s => s.ScrollSpeedMultiplier = Same(v, 1)))));
        Add(Ui.SlideRow(Say.It("Đèn rọi khi trình chiếu", "Spotlight in slides"), Say.It("nhỏ", "small"), Say.It("to", "big"), Ui.Slide(80, 200, 10, S.SpotlightRadiusDip ?? 120, v => Change(s => s.SpotlightRadiusDip = (int)Math.Round(v)))));
        Add(Ui.Switch(Say.It("Giữ con trỏ khỏi rung", "Steady the pointer"), S.UseOneEuroFilter ?? true, on => Change(s => s.UseOneEuroFilter = on)));
        Add(Ui.Switch(Say.It("Con trỏ chậm lại khi sắp chụm", "Slow down just before a pinch"), S.PrecisionPinchAssist ?? true, on => Change(s => s.PrecisionPinchAssist = on), Say.It("Bấm trúng nút nhỏ dễ hơn.", "Small buttons are easier to hit.")));

        Add(Ui.Text(Say.It("Lúc camera đang bật", "While the camera is on"), "PageTitle"));
        Add(Ui.Switch(Say.It("Tay nghỉ khi bạn gõ phím hoặc động chuột", "Rest while I type or use the mouse"), S.KeyboardAutoPauseEnabled ?? true, on => Change(s => s.KeyboardAutoPauseEnabled = on)));
        Add(Ui.Switch(Say.It("Nhìn rõ hơn khi phòng tối", "See better in the dark"), S.EnableLowLightBoost ?? true, on => Change(s => s.EnableLowLightBoost = on)));
        Add(Ui.Switch(Say.It("Nhìn cả hai tay", "Watch both hands"), S.EnableTwoHandGestures == true, on => Change(s => s.EnableTwoHandGestures = on ? true : null), Say.It("Cần cho động tác phóng to. Máy chạy nặng hơn một chút.", "Needed for zooming. Uses a little more power.")));
        Add(Ui.Switch(Say.It("Chạy nhẹ hơn khi dùng pin", "Run lighter on battery"), S.AutoBatterySaverEnabled ?? true, on => Change(s => s.AutoBatterySaverEnabled = on)));
        Add(Ui.Switch(Say.It("Lúc nào cũng chạy nhẹ", "Always run light"), S.Quality == "safe", on => Change(s => s.Quality = on ? "safe" : "balanced"), Say.It("Cho máy yếu. Hình camera nhỏ và chậm hơn.", "For slower PCs. The camera picture is smaller and slower.")));
        if (WorkerExecutableLocator.IsNativeWorkerAvailable())
            Add(Ui.Row(Say.It("Bộ nhìn tay", "Hand reader"), Ui.Choice([new("auto", Say.It("Tự chọn", "Automatic")), new("native", "C++"), new("python", "Python")], S.WorkerEngine ?? "auto", id => Change(s => s.WorkerEngine = id == "auto" ? null : id)), null, 380));

        Add(Ui.Text(Say.It("Kiểu tay của riêng bạn", "Your own poses"), "PageTitle"));
        Add(Ui.Text(Say.It("Dạy thêm một kiểu tay, rồi chọn việc cho nó ở trang Dùng ở đâu. Máy chỉ nhớ dáng tay, không giữ hình.", "Teach a new pose, then give it a job under Where it works. Only the shape is remembered, never a picture."), "Note"));
        foreach (var pose in S.CustomPoses ?? [])
        {
            var row = new DockPanel { Margin = new Thickness(0, 6, 0, 0) };
            var gone = Ui.Button(Say.It("Quên", "Forget"), () => Forget(pose), "QuietButton");
            gone.Margin = new Thickness(0);
            System.Windows.Automation.AutomationProperties.SetName(gone, Say.It($"Quên {pose.Name}", $"Forget {pose.Name}"));
            DockPanel.SetDock(gone, Dock.Right);
            row.Children.Add(gone);
            row.Children.Add(Ui.Text(pose.Name, bold: true));
            Add(row);
        }
        if ((S.CustomPoses?.Count ?? 0) < 10)
        {
            var name = new TextBox { MaxLength = 30, Text = "" };
            var teach = new DockPanel();
            var go = Ui.Button(Say.It("Bắt đầu dạy", "Teach it"), () => StartLearn(name.Text));
            go.Margin = new Thickness(8, 0, 0, 0);
            DockPanel.SetDock(go, Dock.Right);
            teach.Children.Add(go);
            teach.Children.Add(name);
            System.Windows.Automation.AutomationProperties.SetName(name, Say.It("Tên kiểu tay", "Pose name"));
            var line = Ui.Row(Say.It("Tên kiểu tay mới", "Name of the new pose"), teach, null, 380);
            line.Margin = new Thickness(0, 12, 0, 0);
            Add(line);
        }
    }

    private static double? Same(double v, double normal) => Math.Abs(v - normal) < 0.001 ? null : Math.Round(v, 2);

    private void SaveArea(RoiBounds area) => Change(s => (s.Calibration.Roi, s.Calibration.Completed) = (area, true), redraw: true);

    private void Forget(PersonalPoseDefinition pose)
    {
        var settings = S.Clone();
        settings.CustomPoses?.RemoveAll(p => p.Id == pose.Id);
        if (settings.CustomPoses?.Count == 0)
            settings.CustomPoses = null;
        var apps = _studio.Profiles.Clone();
        foreach (var app in apps.Profiles.Where(a => a.CustomPoseActions is not null))
        {
            app.CustomPoseActions!.Remove(pose.Id);
            if (app.CustomPoseActions.Count == 0)
                app.CustomPoseActions = null;
        }
        _ = Then();
        async Task Then() { await _window.SaveAsync(settings, apps); Fill(); }
    }

    private Task StartMeasure() => Start(Job.Measure);
    private void StartLearn(string name)
    {
        _poseName = name.Trim() is { Length: > 0 } n ? n : Say.It($"Kiểu tay {(S.CustomPoses?.Count ?? 0) + 1}", $"Pose {(S.CustomPoses?.Count ?? 0) + 1}");
        _ = Start(Job.Learn);
    }

    private async Task Start(Job job)
    {
        _job = job;
        _samples.Reset();
        _poses.Clear();
        _since.Reset();
        _said = null;
        _studio.Controller.SetCoachPracticeProfile(Lessons.TogetherProfile);
        _window.Tell();
        await _studio.Controller.StartCalibrationAsync();
    }

    private void Stop()
    {
        if (_job == Job.None)
            return;
        _job = Job.None;
        _window.TheWall.Area = null;
        _window.TheWall.Zoom = 1.15;
        _ = _studio.Controller.StopAsync();
        _window.Tell();
    }

    public void Enter() { }
    public void Leave() => Stop();
    public void OnDecision(GestureFsmDecision decision) { }

    public WallText? Describe(MasterStatusSnapshot now)
    {
        if (_job == Job.None)
            return null;
        if (now.State is MasterState.Error or MasterState.On)
        {
            _job = Job.None;
            _window.TheWall.Area = null;
            return null;
        }
        var wall = _window.TheWall;
        wall.IsLit = now.State == MasterState.Calibrating;
        (wall.Ghost, wall.Animal, wall.Zoom) = (null, null, 1);
        if (now.State != MasterState.Calibrating)
            return null;

        var noHand = now.Substatus == TrackingSubstatus.NoHand;
        return _job == Job.Measure
            ? new(Say.It("Đưa tay một vòng", "Move your hand around"), noHand ? Say.It("Đưa tay vào trước camera.", "Hold your hand up to the camera.")
                : Say.It("Đi hết khoảng bạn thấy thoải mái, khuỷu tay vẫn tựa được.", "Cover the area that feels easy, with your elbow resting."), Say.It("Thôi", "Cancel"), Stop)
            : new(Say.It("Giữ kiểu tay đó", "Hold that pose"), _said ?? (noHand ? Say.It("Đưa tay vào trước camera.", "Hold your hand up to the camera.") : Say.It("Đứng yên khoảng ba giây.", "Keep still for about three seconds.")), Say.It("Thôi", "Cancel"), Stop);
    }

    public void OnHand(HandSighting hand)
    {
        if (_job == Job.None || hand.Points.Count != 21)
            return;
        if (!_since.IsRunning)
            _since.Start();
        if (_job == Job.Measure) Measure(hand); else Learn(hand);
    }

    private void Measure(HandSighting hand)
    {
        var wall = _window.TheWall;
        if (_samples.TryAddSample(hand.Points, hand.Mirror, S.PreferredHand, out _) && _samples.SampleCount >= 3)
            wall.Area = _samples.ComputeCalibratedRoi();
        wall.Hold = _since.Elapsed.TotalSeconds / 8;
        if (_since.Elapsed.TotalSeconds < 8 || _samples.SampleCount < 20)
            return;
        var area = _samples.ComputeCalibratedRoi();
        Stop();
        SaveArea(area);
        _window.Tell(Say.It("Đã nhớ khoảng tay của bạn. Camera đã tắt.", "Your area is saved. The camera is off."));
    }

    private void Learn(HandSighting hand)
    {
        const int needed = 8;
        var ms = _since.Elapsed.TotalMilliseconds;
        if (ms < 900 || ms - _lastPoseMs < 220 && _lastPoseMs < ms)
            return;
        _lastPoseMs = ms;
        _poses.Add([.. hand.Points]);
        _window.TheWall.Hold = (double)_poses.Count / needed;
        if (_poses.Count < needed)
            return;

        var id = "pose-" + Guid.NewGuid().ToString("N")[..8];
        if (!PersonalPoseMatcher.TryTrainPose(id, _poseName, _poses, hand.Mirror, out var pose, out var why))
        {
            _said = why;
            _poses.Clear();
            _since.Restart();
            _window.TheWall.Hold = 0;
            _window.Tell();
            return;
        }
        _window.TheWall.Cheer();
        Stop();
        Change(s => (s.CustomPoses ??= []).Add(pose!), redraw: true);
        _window.Tell(why, Say.It("Chọn việc cho nó", "Give it a job"), () => _window.GoTo(0));
    }
}
