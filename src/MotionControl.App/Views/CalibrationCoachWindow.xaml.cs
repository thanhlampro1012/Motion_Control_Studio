using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using MotionControl.App.Themes;
using MotionControl.Core.Contracts;
using MotionControl.Core.Services;
using MotionControl.Windows;

namespace MotionControl.App.Views;

/// <summary>
/// 3-step Onboarding + Dry-run Calibration + Gesture Coach sandbox (F-M08, F-M11, M-05, M-13, M-17).
/// Throttles skeleton rendering to <=10 Hz, never renders or stores raw frames, and releases webcam on exit.
/// </summary>
public partial class CalibrationCoachWindow : Window
{
    private static readonly (int A, int B)[] HandBonePairs =
    [
        (0, 1), (1, 2), (2, 3), (3, 4),
        (0, 5), (5, 6), (6, 7), (7, 8),
        (5, 9), (9, 10), (10, 11), (11, 12),
        (9, 13), (13, 14), (14, 15), (15, 16),
        (13, 17), (0, 17), (17, 18), (18, 19), (19, 20)
    ];

    private readonly App _app;
    private readonly CalibrationSession _calibration = new();
    private readonly List<IReadOnlyList<LandmarkPoint3D>> _customPoseSamples = [];
    private readonly Stopwatch _renderThrottle = Stopwatch.StartNew();
    private RoiBounds? _explicitComfortRoi;
    private PersonalPoseDefinition? _trainedCustomPose;
    private IReadOnlyList<CameraDeviceInfo> _cameras = [];
    private IReadOnlyList<LandmarkPoint3D> _latestPoints = [];
    private int _practiceSuccessCount;

    public CalibrationCoachWindow(App app)
    {
        _app = app;
        InitializeComponent();
        LoadInitialSelections();
        _app.Controller.DryRunFrameProcessed += OnDryRunFrameProcessed;
        Closed += OnWindowClosed;
    }

    private void LoadInitialSelections()
    {
        var scale = ThemeManager.ResolveUiTextScale(_app.CurrentSettings);
        CoachScaleTransform.ScaleX = scale;
        CoachScaleTransform.ScaleY = scale;

        _cameras = WindowsDeviceAndStartupHelper.EnumerateCamerasWithoutStreaming();
        CameraCombo.ItemsSource = _cameras.Select(c => $"[{c.Index}] {c.DisplayName}").ToList();
        var savedCam = _app.CurrentSettings.Camera;
        var selectedIdx = !string.IsNullOrWhiteSpace(savedCam.StableId)
            ? _cameras.ToList().FindIndex(c => string.Equals(c.StableId, savedCam.StableId, StringComparison.OrdinalIgnoreCase))
            : -1;
        if (selectedIdx < 0)
            selectedIdx = _cameras.ToList().FindIndex(c => c.Index == savedCam.Index);
        CameraCombo.SelectedIndex = selectedIdx >= 0 ? selectedIdx : 0;

        var isLeft = string.Equals(_app.CurrentSettings.PreferredHand, "left", StringComparison.OrdinalIgnoreCase);
        LeftHandRadio.IsChecked = isLeft;
        RightHandRadio.IsChecked = !isLeft;
        MirrorCheck.IsChecked = _app.CurrentSettings.Mirror;
        RightHandRadio.Checked += HandOrMirrorOption_Changed;
        LeftHandRadio.Checked += HandOrMirrorOption_Changed;
        MirrorCheck.Checked += HandOrMirrorOption_Changed;
        MirrorCheck.Unchecked += HandOrMirrorOption_Changed;

        var coachItems = new List<ComboBoxItem>
        {
            new() { Tag = "coach-all", Content = "Phòng tập tổng hợp (Thử mọi cử chỉ cùng lúc — Khuyên dùng)" }
        };
        foreach (var p in _app.CurrentProfiles.Profiles.Where(x => x.Id != "safe"))
        {
            coachItems.Add(new ComboBoxItem { Tag = p.Id, Content = $"Theo Profile: {p.Name} ({p.Id})" });
        }
        CoachProfileCombo.ItemsSource = coachItems;
        CoachProfileCombo.SelectedIndex = 0;
        _app.Controller.SetCoachPracticeProfile("coach-all");

        var profiles = _app.CurrentProfiles.Profiles;
        var anyAlreadyApproved = profiles.Any(p => p.Id != "safe" && p.Enabled);
        if (anyAlreadyApproved)
        {
            ApproveDesktopCheck.IsChecked = profiles.FirstOrDefault(p => p.Id == "desktop")?.Enabled ?? false;
            var browser = profiles.FirstOrDefault(p => p.Id == "browser");
            ApproveBrowserCheck.IsChecked = browser?.Enabled ?? false;
            ApproveBrowserMediaCheck.IsChecked = browser?.BrowserMediaEnabled == true;
            ApproveMediaCheck.IsChecked = profiles.FirstOrDefault(p => p.Id == "media")?.Enabled ?? false;
            ApprovePresentationCheck.IsChecked = profiles.FirstOrDefault(p => p.Id == "presentation")?.Enabled ?? false;
        }

        DrawRoiAndSkeleton([], _app.CurrentSettings.Calibration.Roi, _app.CurrentSettings.Mirror);
        ErgonomicHintText.Text = ErgonomicsAndSignalAdvisor.EvaluateRoiComfort(_app.CurrentSettings.Calibration.Roi).AdviceVi;
    }

    public void UpdateLiveStatus(MasterStatusSnapshot snap)
    {
        CameraStateText.Text = snap.State switch
        {
            MasterState.Calibrating or MasterState.On => "CAMERA: ĐANG BẬT (DRY-RUN)",
            MasterState.Starting => "CAMERA: ĐANG MỞ...",
            MasterState.Stopping => "CAMERA: ĐANG NHẢ...",
            MasterState.Error => $"LỖI: {snap.LastError}",
            _ => "CAMERA: ĐÃ TẮT"
        };
    }

    private void OnDryRunFrameProcessed(DryRunPreviewEvent ev)
    {
        // Throttle UI rendering to <=10 Hz (100 ms) per docs/05_PERFORMANCE.md
        if (!ev.IsSyntheticDemo && ev.Decision.Action == ActionType.NoAction && _renderThrottle.ElapsedMilliseconds < 100)
        {
            return;
        }
        _renderThrottle.Restart();

        _ = Dispatcher.InvokeAsync(() =>
        {
            if (!IsLoaded)
                return;

            _latestPoints = ev.Points;
            CanvasModeLabel.Text = ev.IsSyntheticDemo
                ? "[DEMO TỔNG HỢP — KHÔNG DÙNG CAMERA]"
                : "Khung xương trực tiếp trong RAM · Không lưu hình ảnh";

            DrawRoiAndSkeleton(ev.Points, _explicitComfortRoi ?? _app.CurrentSettings.Calibration.Roi, MirrorCheck.IsChecked == true);
            RenderCoachFeedback(ev.Decision, ev.IsSyntheticDemo);
            var (_, lightMsg) = ErgonomicsAndSignalAdvisor.EvaluateLighting(_app.Controller.LatestMeanLuma);
            LightingStatusText.Text = $"Chẩn đoán ánh sáng: {lightMsg}";
        });
    }

    private void RenderCoachFeedback(GestureFsmDecision decision, bool isSynthetic)
    {
        switch (decision.CoachState)
        {
            case CoachFeedbackState.Armed:
                CoachStatePill.Background = (Brush)FindResource("StatusOnBgBrush");
                CoachStateLabel.Foreground = (Brush)FindResource("StatusOnFgBrush");
                CoachStateLabel.Text = "ARMED · Sẵn sàng nhận cử chỉ";
                break;

            case CoachFeedbackState.Blocked:
                CoachStatePill.Background = (Brush)FindResource("StatusErrorBgBrush");
                CoachStateLabel.Foreground = (Brush)FindResource("StatusErrorFgBrush");
                CoachStateLabel.Text = "BLOCKED · Tạm khóa";
                break;

            default:
                CoachStatePill.Background = (Brush)FindResource("StatusWarnBgBrush");
                CoachStateLabel.Foreground = (Brush)FindResource("StatusWarnFgBrush");
                CoachStateLabel.Text = "READY · Đợi xòe tay (Neutral)";
                break;
        }

        CandidateLabel.Text = decision.ActiveCandidate == GestureId.None
            ? "Ứng viên hiện tại: Chưa có"
            : $"Ứng viên hiện tại: {decision.ActiveCandidate}";

        var pct = Math.Clamp(decision.HoldProgress * 100.0, 0.0, 100.0);
        CoachHoldProgressBar.Value = pct;
        CoachHoldPctText.Text = $"{pct:F0}%";

        if (!string.IsNullOrWhiteSpace(decision.DiagnosticReasonVi))
        {
            CoachReasonText.Text = decision.DiagnosticReasonVi;
        }

        if (decision.Action != ActionType.NoAction)
        {
            _practiceSuccessCount++;
            var tag = isSynthetic ? "[DEMO]" : "[TẬP THỬ]";
            SandboxLogText.Text =
                $"{tag} Lần #{_practiceSuccessCount}: Cử chỉ '{decision.FiredGesture}' → '{MasterController.FormatActionNameVi(decision.Action)}' (Không gửi ra OS).";
        }
    }

    private void DrawRoiAndSkeleton(IReadOnlyList<LandmarkPoint3D> points, RoiBounds roi, bool mirror)
    {
        SkeletonCanvas.Children.Clear();
        var w = SkeletonCanvas.Width;
        var h = SkeletonCanvas.Height;

        var roiRect = new Rectangle
        {
            Width = Math.Max(20, (roi.XMax - roi.XMin) * w),
            Height = Math.Max(20, (roi.YMax - roi.YMin) * h),
            Stroke = new SolidColorBrush(Color.FromRgb(46, 155, 153)),
            StrokeThickness = 1.5,
            StrokeDashArray = [4, 3]
        };
        Canvas.SetLeft(roiRect, roi.XMin * w);
        Canvas.SetTop(roiRect, roi.YMin * h);
        SkeletonCanvas.Children.Add(roiRect);

        if (points.Count != 21)
            return;

        var boneBrush = new SolidColorBrush(Color.FromRgb(110, 231, 183));
        var jointBrush = new SolidColorBrush(Color.FromRgb(248, 250, 252));

        foreach (var (a, b) in HandBonePairs)
        {
            var ax = (mirror ? (1.0 - points[a].X) : points[a].X) * w;
            var ay = points[a].Y * h;
            var bx = (mirror ? (1.0 - points[b].X) : points[b].X) * w;
            var by = points[b].Y * h;

            SkeletonCanvas.Children.Add(new Line
            {
                X1 = ax, Y1 = ay, X2 = bx, Y2 = by,
                Stroke = boneBrush,
                StrokeThickness = 2.0
            });
        }

        for (var i = 0; i < 21; i++)
        {
            var px = (mirror ? (1.0 - points[i].X) : points[i].X) * w;
            var py = points[i].Y * h;
            var dot = new Ellipse
            {
                Width = i is 4 or 8 ? 7 : 5,
                Height = i is 4 or 8 ? 7 : 5,
                Fill = i is 4 or 8 ? Brushes.Gold : jointBrush
            };
            Canvas.SetLeft(dot, px - dot.Width * 0.5);
            Canvas.SetTop(dot, py - dot.Height * 0.5);
            SkeletonCanvas.Children.Add(dot);
        }
    }

    private async void StartCameraDryRunBtn_Click(object sender, RoutedEventArgs e)
    {
        // Keep draft settings & profiles strictly in RAM during dry-run; save to disk ONLY on Finish (docs/02_UX.md)
        var tempSettings = BuildDraftSettings(markCompleted: _app.CurrentSettings.Calibration.Completed);
        var tempProfiles = BuildDraftProfiles(skipToSafeOnly: false);
        await _app.Controller.StartCalibrationAsync(tempSettings, tempProfiles);
    }

    private async void StopCameraDryRunBtn_Click(object sender, RoutedEventArgs e)
    {
        await _app.Controller.StopAsync("Người dùng dừng camera trong Gesture Coach");
        _latestPoints = [];
        DrawRoiAndSkeleton([], _app.CurrentSettings.Calibration.Roi, MirrorCheck.IsChecked == true);
        CanvasModeLabel.Text = "Đã tắt camera và giải phóng tiến trình worker.";
    }

    private void SampleRoiBtn_Click(object sender, RoutedEventArgs e)
    {
        var hand = LeftHandRadio.IsChecked == true ? "left" : "right";
        if (_calibration.TryAddSample(_latestPoints, MirrorCheck.IsChecked == true, hand, out var msg))
        {
            _explicitComfortRoi = null;
            var previewRoi = _calibration.ComputeCalibratedRoi();
            SampleRoiBtn.Content = $"Ghi mẫu vùng tay ({_calibration.SampleCount})";
            _app.Controller.UpdateLiveCalibrationDraftInDryRun(previewRoi, hand, MirrorCheck.IsChecked == true);
            DrawRoiAndSkeleton(_latestPoints, previewRoi, MirrorCheck.IsChecked == true);
            ErgonomicHintText.Text = ErgonomicsAndSignalAdvisor.EvaluateRoiComfort(previewRoi).AdviceVi;
        }
        CoachReasonText.Text = msg ?? string.Empty;
    }

    private void LowFatigueRoiBtn_Click(object sender, RoutedEventArgs e)
    {
        _explicitComfortRoi = ErgonomicsAndSignalAdvisor.CreateComfortLowDeskRoi();
        var hand = LeftHandRadio.IsChecked == true ? "left" : "right";
        _app.Controller.UpdateLiveCalibrationDraftInDryRun(_explicitComfortRoi, hand, MirrorCheck.IsChecked == true);
        DrawRoiAndSkeleton(_latestPoints, _explicitComfortRoi, MirrorCheck.IsChecked == true);
        ErgonomicHintText.Text = ErgonomicsAndSignalAdvisor.EvaluateRoiComfort(_explicitComfortRoi).AdviceVi;
        CoachReasonText.Text = "Đã áp dụng vùng tay thấp chống mỏi vai (ngang tầm ngực / bàn phím). Bấm 'Hoàn tất & Lưu' để giữ.";
    }

    private void ResetStandardRoiBtn_Click(object sender, RoutedEventArgs e)
    {
        _calibration.Reset();
        SampleRoiBtn.Content = "Ghi mẫu vùng tay";
        _explicitComfortRoi = new RoiBounds { XMin = 0.15, YMin = 0.15, XMax = 0.85, YMax = 0.85 };
        var hand = LeftHandRadio.IsChecked == true ? "left" : "right";
        _app.Controller.UpdateLiveCalibrationDraftInDryRun(_explicitComfortRoi, hand, MirrorCheck.IsChecked == true);
        DrawRoiAndSkeleton(_latestPoints, _explicitComfortRoi, MirrorCheck.IsChecked == true);
        ErgonomicHintText.Text = ErgonomicsAndSignalAdvisor.EvaluateRoiComfort(_explicitComfortRoi).AdviceVi;
        CoachReasonText.Text = "Đã đặt lại khung vùng tay tiêu chuẩn (0.15 .. 0.85).";
    }

    private void CoachProfileCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (CoachProfileCombo.SelectedItem is ComboBoxItem ci && ci.Tag is string profileId)
        {
            _app.Controller.SetCoachPracticeProfile(profileId);
        }
    }

    private void HandOrMirrorOption_Changed(object sender, RoutedEventArgs e)
    {
        if (!IsLoaded)
            return;
        var hand = LeftHandRadio.IsChecked == true ? "left" : "right";
        var activeRoi = _explicitComfortRoi ?? (_calibration.SampleCount >= 3 ? _calibration.ComputeCalibratedRoi() : _app.CurrentSettings.Calibration.Roi);
        _app.Controller.UpdateLiveCalibrationDraftInDryRun(activeRoi, hand, MirrorCheck.IsChecked == true);
    }

    private void RecordCustomPoseSample_Click(object sender, RoutedEventArgs e)
    {
        if (_latestPoints.Count != 21)
        {
            CoachReasonText.Text = "Cần mở Camera tập thử và giữ rõ bàn tay trong khung trước khi ghi mẫu tư thế riêng.";
            return;
        }

        _customPoseSamples.Add(_latestPoints.ToArray());
        RecordCustomPoseSampleBtn.Content = $"Ghi mẫu tư thế riêng ({_customPoseSamples.Count}/4)";

        if (_customPoseSamples.Count >= 4)
        {
            if (PersonalPoseMatcher.TryTrainPose(
                    "user-pose-1",
                    "Cử chỉ riêng #1",
                    _customPoseSamples,
                    MirrorCheck.IsChecked == true,
                    out var trained,
                    out var feedback))
            {
                _trainedCustomPose = trained;
                CoachReasonText.Text = feedback + " (Tự động gán Phát/Tạm dừng Media khi bạn bấm Hoàn tất & Lưu).";
            }
            else
            {
                _customPoseSamples.Clear();
                RecordCustomPoseSampleBtn.Content = "Ghi mẫu tư thế riêng (0/4)";
                CoachReasonText.Text = feedback;
            }
        }
        else
        {
            CoachReasonText.Text = $"Đã lấy mẫu {_customPoseSamples.Count}/4. Giữ nguyên tư thế tay riêng và bấm tiếp...";
        }
    }

    private void ClearCustomPoseSamples_Click(object sender, RoutedEventArgs e)
    {
        _customPoseSamples.Clear();
        _trainedCustomPose = null;
        RecordCustomPoseSampleBtn.Content = "Ghi mẫu tư thế riêng (0/4)";
        CoachReasonText.Text = "Đã xóa mẫu tư thế cá nhân tạm thời.";
    }

    private async void DemoNeutral_Click(object sender, RoutedEventArgs e)
    {
        _app.Controller.ResetCoachSandbox();
        var mirror = MirrorCheck.IsChecked == true;
        var pts = SyntheticGestureLibrary.CreateNeutralOpenPalm(mirror: mirror);
        _app.Controller.StepSyntheticCoachDemo(pts, "desktop");
        await Task.Delay(340);
        _app.Controller.StepSyntheticCoachDemo(pts, "desktop");
    }

    private async void DemoPointClick_Click(object sender, RoutedEventArgs e)
    {
        _app.Controller.ResetCoachSandbox();
        var mirror = MirrorCheck.IsChecked == true;
        var neutral = SyntheticGestureLibrary.CreateNeutralOpenPalm(mirror: mirror);
        _app.Controller.StepSyntheticCoachDemo(neutral, "desktop");
        await Task.Delay(330);
        _app.Controller.StepSyntheticCoachDemo(neutral, "desktop");

        var pt = SyntheticGestureLibrary.CreatePoint(0.52, 0.46, mirror: mirror);
        _app.Controller.StepSyntheticCoachDemo(pt, "desktop");
        await Task.Delay(240);
        _app.Controller.StepSyntheticCoachDemo(pt, "desktop");
        await Task.Delay(60);
        var pinch = SyntheticGestureLibrary.CreatePinch(0.52, 0.46, mirror: mirror);
        _app.Controller.StepSyntheticCoachDemo(pinch, "desktop");
    }

    private async void DemoSwipe_Click(object sender, RoutedEventArgs e)
    {
        _app.Controller.ResetCoachSandbox();
        var mirror = MirrorCheck.IsChecked == true;
        var start = SyntheticGestureLibrary.CreateNeutralOpenPalm(0.38, 0.52, mirror: mirror);
        _app.Controller.StepSyntheticCoachDemo(start, "presentation");
        await Task.Delay(330);
        _app.Controller.StepSyntheticCoachDemo(start, "presentation");
        await Task.Delay(240);
        var end = SyntheticGestureLibrary.CreateNeutralOpenPalm(0.68, 0.52, mirror: mirror);
        _app.Controller.StepSyntheticCoachDemo(end, "presentation");
    }

    private async void DemoBrowserMedia_Click(object sender, RoutedEventArgs e)
    {
        var tempProfiles = BuildDraftProfiles(skipToSafeOnly: false);
        var browser = tempProfiles.Profiles.First(p => p.Id == "browser");
        browser.Enabled = true;
        browser.SetBrowserMediaOptIn(true);
        if (_app.Controller.CurrentState == MasterState.Off)
        {
            _app.Controller.UpdateConfigurationWhenOff(_app.CurrentSettings, tempProfiles);
        }

        _app.Controller.ResetCoachSandbox();
        var mirror = MirrorCheck.IsChecked == true;
        var neutral = SyntheticGestureLibrary.CreateNeutralOpenPalm(mirror: mirror);
        _app.Controller.StepSyntheticCoachDemo(neutral, "browser");
        await Task.Delay(330);
        _app.Controller.StepSyntheticCoachDemo(neutral, "browser");

        var palmHold = SyntheticGestureLibrary.CreatePalmHoldMedia(mirror: mirror);
        _app.Controller.StepSyntheticCoachDemo(palmHold, "browser");
        await Task.Delay(530);
        _app.Controller.StepSyntheticCoachDemo(palmHold, "browser");
    }

    private void OpenPrivacySettingsBtn_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            Process.Start(new ProcessStartInfo("ms-settings:privacy-webcam") { UseShellExecute = true });
        }
        catch
        {
            CoachReasonText.Text = "Hãy mở Windows Settings > Privacy & security > Camera để kiểm tra quyền truy cập.";
        }
    }

    private async void SkipSafeOnlyBtn_Click(object sender, RoutedEventArgs e)
    {
        await _app.Controller.StopAsync("Đóng thiết lập (Bỏ qua)");
        var settings = BuildDraftSettings(markCompleted: false);
        var safeOnlyProfiles = BuildDraftProfiles(skipToSafeOnly: true);
        await _app.ApplyUpdatedConfigurationAsync(settings, safeOnlyProfiles);
        MessageBox.Show(
            this,
            "Đã lưu ở chế độ 'An toàn' (mọi profile điều khiển ứng dụng đang TẮT). Bạn có thể duyệt bật ứng dụng bất kỳ lúc nào trong tab Profiles trước khi gửi thao tác OS.",
            "Chế độ An toàn mặc định",
            MessageBoxButton.OK,
            MessageBoxImage.Information);
        Close();
    }

    private async void CancelBtn_Click(object sender, RoutedEventArgs e)
    {
        await _app.Controller.StopAsync("Hủy hiệu chỉnh — tắt camera");
        Close();
    }

    private async void FinishSaveBtn_Click(object sender, RoutedEventArgs e)
    {
        await _app.Controller.StopAsync("Hoàn tất hiệu chỉnh — tắt camera về trạng thái OFF");
        var settings = BuildDraftSettings(markCompleted: true);
        var profiles = BuildDraftProfiles(skipToSafeOnly: false);
        await _app.ApplyUpdatedConfigurationAsync(settings, profiles);
        Close();
    }

    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            e.Handled = true;
            CancelBtn_Click(sender, new RoutedEventArgs());
        }
    }

    private async void OnWindowClosed(object? sender, EventArgs e)
    {
        _app.Controller.DryRunFrameProcessed -= OnDryRunFrameProcessed;
        if (_app.Controller.CurrentState == MasterState.Calibrating)
        {
            await _app.Controller.StopAsync("Đóng cửa sổ Gesture Coach — nhả camera");
        }
    }

    private AppSettings BuildDraftSettings(bool markCompleted)
    {
        var s = _app.CurrentSettings.Clone();
        if (CameraCombo.SelectedIndex >= 0 && CameraCombo.SelectedIndex < _cameras.Count)
        {
            var cam = _cameras[CameraCombo.SelectedIndex];
            s.Camera.Index = cam.Index;
            s.Camera.StableId = cam.StableId;
        }

        s.PreferredHand = LeftHandRadio.IsChecked == true ? "left" : "right";
        s.Mirror = MirrorCheck.IsChecked == true;
        if (_explicitComfortRoi is not null)
        {
            s.Calibration.Roi = _explicitComfortRoi;
        }
        else if (_calibration.SampleCount >= 3)
        {
            s.Calibration.Roi = _calibration.ComputeCalibratedRoi();
        }

        if (_trainedCustomPose is not null)
        {
            s.CustomPoses ??= [];
            s.CustomPoses.RemoveAll(cp => cp.Id == _trainedCustomPose.Id);
            s.CustomPoses.Add(_trainedCustomPose);
        }

        s.Calibration.Completed = markCompleted;
        return s;
    }

    private ProfilesDocument BuildDraftProfiles(bool skipToSafeOnly)
    {
        var p = _app.CurrentProfiles.Clone();
        foreach (var prof in p.Profiles)
        {
            if (prof.Id == "safe")
            {
                prof.Enabled = true;
                continue;
            }

            if (skipToSafeOnly)
            {
                prof.Enabled = false;
                if (prof.Id == "browser")
                    prof.SetBrowserMediaOptIn(false);
                continue;
            }

            switch (prof.Id)
            {
                case "desktop":
                    prof.Enabled = ApproveDesktopCheck.IsChecked == true;
                    break;
                case "browser":
                    prof.Enabled = ApproveBrowserCheck.IsChecked == true;
                    prof.SetBrowserMediaOptIn(ApproveBrowserMediaCheck.IsChecked == true);
                    break;
                case "media":
                    prof.Enabled = ApproveMediaCheck.IsChecked == true;
                    if (_trainedCustomPose is not null)
                    {
                        prof.CustomPoseActions ??= new Dictionary<string, ActionType>(StringComparer.Ordinal);
                        prof.CustomPoseActions[_trainedCustomPose.Id] = ActionType.MediaPlayPause;
                    }
                    break;
                case "presentation":
                    prof.Enabled = ApprovePresentationCheck.IsChecked == true;
                    break;
            }
        }
        return p;
    }
}
