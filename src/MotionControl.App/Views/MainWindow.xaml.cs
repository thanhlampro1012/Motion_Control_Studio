using System.Diagnostics;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.Win32;
using MotionControl.App.Themes;
using MotionControl.Core.Contracts;
using MotionControl.Core.Services;
using MotionControl.Windows;
using MotionControl.WorkerHost;

namespace MotionControl.App.Views;

public sealed record GestureGuideRow(string TitleVi, string DescriptionVi, Geometry IconGeometry);

/// <summary>
/// Main native utility window (min 760x520 DIP): one master switch, hotkey rebind, typed allowlist profile editor,
/// vector gesture guide, device/quality settings, and atomic JSON export/import (docs/02_UX.md, M09, M10).
/// </summary>
public partial class MainWindow : Window
{
    private static readonly (string Key, string LabelVi, ActionType[] CompatibleActions, bool IsScrollPair)[] EditableGestures =
    [
        ("point", "Trỏ 1 ngón (Point)", [ActionType.NoAction, ActionType.MoveCursor], false),
        ("pinch", "Chụm ngón trỏ & cái (Pinch)", [ActionType.NoAction, ActionType.LeftClick, ActionType.DoubleClick, ActionType.RightClick], false),
        ("twoFingerScroll", "Cuộn 2 ngón lên/xuống", [ActionType.NoAction, ActionType.ScrollUp], true),
        ("swipeLeft", "Vuốt sang trái", [ActionType.NoAction, ActionType.SlidePrevious, ActionType.MediaPrevious], false),
        ("swipeRight", "Vuốt sang phải", [ActionType.NoAction, ActionType.SlideNext, ActionType.MediaNext], false),
        ("victoryHold", "Giữ chữ V 0.4s (Victory)", [ActionType.NoAction, ActionType.MediaPlayPause, ActionType.RightClick, ActionType.DoubleClick], false),
        ("thumbUp", "Ngón cái hướng lên 0.4s", [ActionType.NoAction, ActionType.VolumeUp, ActionType.MediaNext, ActionType.RightClick], false),
        ("thumbDown", "Ngón cái hướng xuống 0.4s", [ActionType.NoAction, ActionType.VolumeDown, ActionType.MediaPrevious, ActionType.DoubleClick], false),
        ("palmHoldMedia", "Bàn tay 4 ngón gập cái 0.5s (Browser Media)", [ActionType.NoAction, ActionType.MediaPlayPause], false)
    ];

    private static readonly HashSet<string> CoreProtectedProfileIds = new(StringComparer.OrdinalIgnoreCase)
    {
        "safe", "desktop", "browser", "media", "presentation"
    };

    private static readonly (string Title, string Body)[] ArenaSlides =
    [
        ("Slide 1 / 4 · Một Công Tắc Duy Nhất", "Bấm Ctrl + Alt + M để bật hoặc tắt tức thì từ bất kỳ phần mềm nào."),
        ("Slide 2 / 4 · Tia Laser & Đèn Rọi Spotlight", "Trỏ 1 ngón trên PowerPoint để chiếu Laser đỏ hoặc rọi sáng biểu đồ như bút 120 USD."),
        ("Slide 3 / 4 · Chuột 1-Euro & Kéo-Thả 8 Giây", "Đứng im không rung khi ngắm nút nhỏ, lướt nhanh 0 trễ, tự nhả kéo-thả ngay khi mất tay."),
        ("Slide 4 / 4 · 100% Miễn Phí & Riêng Tư Tuyệt Đối", "Xử lý 100% trong RAM trên CPU của bạn — 0 tài khoản, 0 đám mây, 0 lưu hình ảnh.")
    ];

    private readonly App _app;
    private readonly Dictionary<string, ComboBox> _bindingCombos = new(StringComparer.Ordinal);
    private readonly Dictionary<string, ComboBox> _customPoseCombos = new(StringComparer.Ordinal);
    private static readonly ActionType[] SafeDiscreteCustomPoseActions =
    [
        ActionType.NoAction,
        ActionType.MediaPlayPause,
        ActionType.MediaNext,
        ActionType.MediaPrevious,
        ActionType.SlideNext,
        ActionType.SlidePrevious,
        ActionType.VolumeUp,
        ActionType.VolumeDown,
        ActionType.RightClick,
        ActionType.DoubleClick,
        ActionType.ScrollDown,
        ActionType.ScrollUp
    ];
    private ProfilesDocument _workingProfiles = new();
    private IReadOnlyList<CameraDeviceInfo> _cameras = [];
    private IReadOnlyList<(string DeviceId, bool IsPrimary, ScreenRect WorkArea)> _monitors = [];
    private bool _suppressSelectionEvents;
    private bool _isRecordingHotkeyChord;
    private bool _isProfileEditorDirty;
    private int _lastLoadedProfileIndex = -1;
    private Action? _currentBannerQuickAction;
    private bool _arenaStartedDryRun;
    private int _arenaClicks;
    private int _arenaBullseyeHits;
    private double _arenaNormX = 0.5;
    private double _arenaNormY = 0.5;
    private int _arenaSlideIdx;
    private int _arenaScrollLine = 10;
    private int _arenaZoomPct = 100;
    private bool _arenaMediaPlaying;
    private int _arenaVolumePct = 50;

    public MainWindow(App app)
    {
        _app = app;
        InitializeComponent();
        PopulateStaticControls();
        RefreshFromState();
        _app.Controller.DryRunFrameProcessed += OnArenaDryRunFrame;
        MainTabs.SelectionChanged += MainTabs_SelectionChanged;
        IsVisibleChanged += MainWindow_IsVisibleChanged;
    }

    private void PopulateStaticControls()
    {
        var keys = new List<string>();
        for (var c = 'A'; c <= 'Z'; c++) keys.Add(c.ToString());
        for (var d = '0'; d <= '9'; d++) keys.Add(d.ToString());
        for (var f = 1; f <= 12; f++) keys.Add($"F{f}");
        HotkeyKeyCombo.ItemsSource = keys;

        var presets = BuiltInProfileCatalog.GetAllPresets();
        PresetCatalogCombo.ItemsSource = presets.Select(p =>
        {
            var parenIdx = p.NameVi.IndexOf('(');
            var shortName = parenIdx > 0 ? p.NameVi[..parenIdx].Trim() : p.NameVi;
            return new ComboBoxItem
            {
                Tag = p.Id,
                Content = shortName,
                ToolTip = $"{p.NameVi}\n{p.SummaryVi}"
            };
        }).ToList();
        PresetCatalogCombo.SelectedIndex = 0;
        PopulateRunningAppsCombo();

        GestureGuideList.ItemsSource = new List<GestureGuideRow>
        {
            new("Xòe bàn tay (Neutral ≥0.3s)", "Tư thế mở khóa tự nhiên bắt buộc trước mọi cử chỉ rời rạc; không phát lệnh OS.", Geometry.Parse("M4,12 L4,5 M8,12 L8,3 M12,12 L12,2 M16,12 L16,4 M20,13 L22,8 M4,12 C4,18 18,18 20,13")),
            new("Nắm bàn tay (Fist ≥0.2s)", "Khóa cử chỉ ngay lập tức khi muốn nghỉ tay hoặc nói chuyện mà không cần tắt phím tổng.", Geometry.Parse("M5,9 L19,9 L19,17 C19,19 5,19 5,17 Z M7,9 L7,6 L17,6 L17,9")),
            new("Trỏ 1 ngón (Point)", "Di chuyển con trỏ chuột mượt trong vùng đã hiệu chỉnh. Di chuột thật sẽ tự động chiếm quyền ưu tiên.", Geometry.Parse("M12,2 L12,14 M8,14 L16,14 L16,20 L8,20 Z")),
            new("Chụm trỏ & cái (Pinch)", "Click chuột trái nguyên tử sau khi giữ ổn định mũi trỏ ≥0.2s và kiểm tra đúng cửa sổ dưới trỏ.", Geometry.Parse("M7,5 L12,11 L17,5 M12,11 L12,20 M9,11 A3,3 0 1,0 15,11")),
            new("Hai ngón di chuyển dọc", "Cuộn trang Web / PDF lên hoặc xuống (tối đa 5 bước/giây).", Geometry.Parse("M9,4 L9,15 M15,4 L15,15 M6,8 L12,2 L18,8 M6,16 L12,22 L18,16")),
            new("Vuốt ngang Trái / Phải", "Chuyển Slide PowerPoint hoặc chuyển bài nhạc sau khi mở khóa từ tư thế xòe tay.", Geometry.Parse("M3,12 L21,12 M15,6 L21,12 L15,18 M9,6 L3,12 L9,18")),
            new("Giữ chữ V / Bàn tay 4 ngón", "Phát hoặc Tạm dừng nhạc (Chữ V cho profile Nhạc; 4 ngón gập cái cho Trình duyệt khi bật tùy chọn).", Geometry.Parse("M7,3 L11,14 L15,3 M6,18 L18,18")),
            new("Ngón cái Lên / Xuống (0.4s)", "Tăng / Giảm âm lượng hệ thống ±3% qua Core Audio (cần về xòe tay giữa mỗi bước).", Geometry.Parse("M12,3 L12,13 M8,13 L17,13 L17,20 L8,20 Z M9,6 L12,3 L15,6"))
        };
    }

    public void RefreshFromState(string? bannerMessage = null, int? selectTabIndex = null)
    {
        _suppressSelectionEvents = true;
        try
        {
            var s = _app.CurrentSettings;
            _workingProfiles = _app.CurrentProfiles.Clone();

            var uiScale = ThemeManager.ResolveUiTextScale(s);
            MainScaleTransform.ScaleX = uiScale;
            MainScaleTransform.ScaleY = uiScale;

            HotkeyDisplayLabel.Text = s.Hotkey.ToDisplayString();
            ModCtrlCheck.IsChecked = s.Hotkey.Modifiers.Contains("Ctrl");
            ModAltCheck.IsChecked = s.Hotkey.Modifiers.Contains("Alt");
            ModShiftCheck.IsChecked = s.Hotkey.Modifiers.Contains("Shift");
            ModWinCheck.IsChecked = s.Hotkey.Modifiers.Contains("Win");
            HotkeyKeyCombo.SelectedItem = s.Hotkey.Key.ToUpperInvariant();

            RefreshCameraList(s.Camera.Index, s.Camera.StableId);
            RefreshMonitorList(s.Calibration.MonitorId);

            SelectComboByTag(QualityModeCombo, s.Quality);
            SelectComboByTag(WorkerEngineCombo, s.WorkerEngine ?? "auto");
            var nativeAvailable = WorkerExecutableLocator.IsNativeWorkerAvailable();
            var isEn = UiLocalizer.IsEnglish(s);
            WorkerEngineStatusHint.Text = nativeAvailable
                ? UiLocalizer.Pick(isEn,
                    "✓ Đã phát hiện bộ máy Native C++20 ONNX trên máy (sẵn sàng khởi động siêu nhẹ).",
                    "✓ Native C++20 ONNX engine detected on disk (ready for ultra-light startup).")
                : UiLocalizer.Pick(isEn,
                    "ℹ Gói này dùng Python MediaPipe CPU chuẩn (chế độ Tự động sẽ chạy Python mượt mà).",
                    "ℹ This bundle uses standard Python MediaPipe CPU (Auto mode runs Python seamlessly).");

            DevLeftHandRadio.IsChecked = string.Equals(s.PreferredHand, "left", StringComparison.OrdinalIgnoreCase);
            DevRightHandRadio.IsChecked = DevLeftHandRadio.IsChecked != true;
            DevMirrorCheck.IsChecked = s.Mirror;
            SensitivitySlider.Value = s.Calibration.Sensitivity;
            SensitivityLabel.Text = UiLocalizer.Pick(isEn,
                $"Độ nhạy di chuyển chuột ({s.Calibration.Sensitivity:F2}×):",
                $"Cursor movement sensitivity ({s.Calibration.Sensitivity:F2}×):");
            OneEuroFilterCheck.IsChecked = s.UseOneEuroFilter ?? true;
            PinchAssistCheck.IsChecked = s.PrecisionPinchAssist ?? true;
            LowLightBoostCheck.IsChecked = s.EnableLowLightBoost ?? true;
            TwoHandGlobalCheck.IsChecked = s.EnableTwoHandGestures == true;
            KeyboardAutoPauseCheck.IsChecked = s.KeyboardAutoPauseEnabled ?? true;
            AutoBatterySaverCheck.IsChecked = s.AutoBatterySaverEnabled ?? true;
            PinchThresholdSlider.Value = Math.Clamp(s.PinchThreshold ?? 0.20, 0.14, 0.28);
            SwipeThresholdSlider.Value = Math.Clamp(s.SwipeDistanceThreshold ?? 0.22, 0.16, 0.34);
            ScrollSpeedSlider.Value = Math.Clamp(s.ScrollSpeedMultiplier ?? 1.00, 0.50, 2.00);
            SpotlightRadiusSlider.Value = Math.Clamp(s.SpotlightRadiusDip ?? 118.0, 80.0, 200.0);
            UpdateTuningSliderLabels();
            BrowserBridgeEnableCheck.IsChecked = s.EnableBrowserExtensionBridge == true;

            SelectComboByTag(ThemeCombo, s.Theme);
            SelectComboByTag(LanguageCombo, s.Language ?? "vi");
            SelectComboByTag(HudCornerCombo, s.Privacy.HudCorner);
            SelectComboByTag(HudScaleCombo, s.Privacy.HudScale ?? "normal");
            SelectComboByTag(UiTextScaleCombo, (s.UiTextScale ?? 1.0).ToString("F2", CultureInfo.InvariantCulture));
            SoundFeedbackCheck.IsChecked = s.SoundFeedbackEnabled == true;
            ReducedMotionCheck.IsChecked = ThemeManager.IsReducedMotionEnabled(s);
            ShowActionFeedbackCheck.IsChecked = s.Privacy.ShowActionFeedback;
            ApplyLanguageSurface(s);
            TrayLeftClickToggleCheck.IsChecked = s.Privacy.TrayLeftClickToggles == true;
            IdleOffCheck.IsChecked = s.Privacy.IdleOffEnabled;
            IdleOffMinutesBox.Text = s.Privacy.IdleOffMinutes.ToString();
            ExcludeFullscreenCheck.IsChecked = s.ExcludeFullscreenUnknown;
            StartWithWindowsCheck.IsChecked = s.StartWithWindows;

            var prevSelectedIdx = Math.Max(0, ProfilesListBox.SelectedIndex);
            ProfilesListBox.ItemsSource = _workingProfiles.Profiles
                .Select(p => $"{(p.Enabled ? "[Bật]" : "[Tắt]")} {p.Name} ({p.Id})")
                .ToList();
            ProfilesListBox.SelectedIndex = Math.Min(prevSelectedIdx, _workingProfiles.Profiles.Count - 1);

            if (!string.IsNullOrWhiteSpace(bannerMessage))
            {
                var isHotkeyWarn = bannerMessage.Contains("phím tắt", StringComparison.OrdinalIgnoreCase);
                ShowBanner(
                    bannerMessage,
                    isHotkeyWarn ? "Đổi phím tắt ngay" : null,
                    isHotkeyWarn ? OpenHotkeyRebindRecorder : null);
            }
            else if (!s.Calibration.Completed)
            {
                ShowBanner(
                    "Gợi ý lần đầu: Chạy 'Hiệu chỉnh & Tập cử chỉ (Dry-run)' để duyệt ứng dụng một lần và căn vùng tay thoải mái.",
                    "Mở Hiệu chỉnh 30s",
                    () => _app.ShowCalibrationCoachWindow());
            }
            else
            {
                BannerBorder.Visibility = Visibility.Collapsed;
            }

            if (selectTabIndex.HasValue && selectTabIndex.Value >= 0 && selectTabIndex.Value < MainTabs.Items.Count)
            {
                MainTabs.SelectedIndex = selectTabIndex.Value;
            }
        }
        finally
        {
            _suppressSelectionEvents = false;
        }

        LoadSelectedProfileIntoEditor();
        UpdateLiveStatus(_app.Controller.GetSnapshot());
    }

    public void UpdateLiveStatus(MasterStatusSnapshot snap)
    {
        var en = UiLocalizer.IsEnglish(_app.CurrentSettings);
        LiveStatusText.Text = en ? $"Status: {snap.State} · Profile: {snap.ActiveProfileName}" : $"Trạng thái: {snap.StatusTextVi}";
        ActiveProfileRuleHint.Text = en
            ? $"Active Profile: {snap.ActiveProfileName} ({snap.ActiveProfileId})"
            : $"Profile đang áp dụng: {snap.ActiveProfileName} ({snap.ActiveProfileId})";

        var isActive = snap.State is MasterState.On or MasterState.Starting or MasterState.Calibrating;
        MasterToggleBtn.Content = isActive
            ? UiLocalizer.Pick(en, $"Tắt ngay ({_app.CurrentSettings.Hotkey.ToDisplayString()})", $"Turn OFF ({_app.CurrentSettings.Hotkey.ToDisplayString()})")
            : UiLocalizer.Pick(en, $"Bật nhận diện ({_app.CurrentSettings.Hotkey.ToDisplayString()})", $"Turn ON ({_app.CurrentSettings.Hotkey.ToDisplayString()})");

        if (LiveTelemetryText is not null)
        {
            if (snap.State is MasterState.On or MasterState.Calibrating)
            {
                var rtt = snap.LastIpcRttMs.HasValue ? $"{snap.LastIpcRttMs.Value:F1} ms" : "--";
                var age = snap.LastCaptureAgeMs.HasValue ? $"{snap.LastCaptureAgeMs.Value:F0} ms" : "--";
                var luma = snap.MeanLuma.HasValue ? $"{snap.MeanLuma.Value:F0}/255 ({snap.Lighting})" : "--";
                var batTag = snap.IsBatterySaverActive
                    ? UiLocalizer.Pick(en, " · Tiết kiệm Pin 12 FPS", " · Battery Saver 12 FPS")
                    : string.Empty;
                LiveTelemetryText.Text = UiLocalizer.Pick(en,
                    $"Tín hiệu trực tiếp (RAM): {snap.LiveFps:F1} FPS · Trễ khung hình: {age} · Khứ hồi IPC: {rtt} · Độ sáng Luma: {luma}{batTag}",
                    $"Live Signal (RAM): {snap.LiveFps:F1} FPS · Capture Age: {age} · IPC RTT: {rtt} · Brightness Luma: {luma}{batTag}");
            }
            else
            {
                LiveTelemetryText.Text = UiLocalizer.Pick(en,
                    "Tín hiệu trực tiếp (100% RAM): Camera đang TẮT · 0 FPS · 0 tiến trình worker nền",
                    "Live Signal (100% RAM): Camera OFF · 0 FPS · 0 background workers");
            }
        }

        switch (snap.State)
        {
            case MasterState.On:
                MasterStatusPill.Background = (Brush)FindResource("StatusOnBgBrush");
                MasterStatusPillText.Foreground = (Brush)FindResource("StatusOnFgBrush");
                MasterStatusPillText.Text = "ON · CAMERA BẬT";
                break;

            case MasterState.Calibrating:
                MasterStatusPill.Background = (Brush)FindResource("StatusWarnBgBrush");
                MasterStatusPillText.Foreground = (Brush)FindResource("StatusWarnFgBrush");
                MasterStatusPillText.Text = "DRY-RUN";
                break;

            case MasterState.Starting or MasterState.Stopping:
                MasterStatusPill.Background = (Brush)FindResource("StatusWarnBgBrush");
                MasterStatusPillText.Foreground = (Brush)FindResource("StatusWarnFgBrush");
                MasterStatusPillText.Text = snap.State == MasterState.Starting ? "ĐANG BẬT..." : "ĐANG TẮT...";
                break;

            case MasterState.Error:
                MasterStatusPill.Background = (Brush)FindResource("StatusErrorBgBrush");
                MasterStatusPillText.Foreground = (Brush)FindResource("StatusErrorFgBrush");
                MasterStatusPillText.Text = $"LỖI: {snap.LastError}";
                ShowErrorBannerWithQuickFix(snap.LastError, snap.StatusTextVi);
                break;

            default:
                MasterStatusPill.Background = (Brush)FindResource("BgSubtleBrush");
                MasterStatusPillText.Foreground = (Brush)FindResource("TextPrimaryBrush");
                MasterStatusPillText.Text = "OFF · ĐÃ TẮT";
                break;
        }
    }

    private void ProfilesListBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressSelectionEvents)
            return;

        if (_isProfileEditorDirty && _lastLoadedProfileIndex >= 0 && _lastLoadedProfileIndex != ProfilesListBox.SelectedIndex)
        {
            var choice = MessageBox.Show(
                this,
                "Profile đang sửa có thay đổi chưa lưu.\n\nBạn có muốn hủy các thay đổi chưa lưu này để chuyển sang profile khác không?",
                "Thay đổi chưa lưu",
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning);

            if (choice != MessageBoxResult.Yes)
            {
                _suppressSelectionEvents = true;
                ProfilesListBox.SelectedIndex = _lastLoadedProfileIndex;
                _suppressSelectionEvents = false;
                return;
            }
        }

        LoadSelectedProfileIntoEditor();
    }

    private void LoadSelectedProfileIntoEditor()
    {
        var idx = ProfilesListBox.SelectedIndex;
        if (idx < 0 || idx >= _workingProfiles.Profiles.Count)
            return;

        _lastLoadedProfileIndex = idx;
        var prof = _workingProfiles.Profiles[idx];
        var isSafe = string.Equals(prof.Id, "safe", StringComparison.OrdinalIgnoreCase);
        var isBrowser = string.Equals(prof.Id, "browser", StringComparison.OrdinalIgnoreCase);
        var isDeletable = !CoreProtectedProfileIds.Contains(prof.Id);
        var hasFactoryTemplate = BuiltInProfileCatalog.CreateFactoryProfileById(prof.Id) is not null;

        _suppressSelectionEvents = true;
        ProfileNameBox.Text = prof.Name;
        ProfileNameBox.IsEnabled = !isSafe;
        SelectedProfileHeading.Text = $"Mã định danh nội bộ: {prof.Id}{(isDeletable ? " (Profile mở rộng — có thể đổi tên hoặc xóa)" : " (Profile nền tảng)")}";
        ProfileEnabledCheck.IsChecked = prof.Enabled;
        ProfileEnabledCheck.IsEnabled = !isSafe;
        DuplicateProfileBtn.IsEnabled = !isSafe;
        DeleteProfileBtn.IsEnabled = isDeletable;
        ResetSingleProfileBtn.IsEnabled = !isSafe && hasFactoryTemplate;

        ProcessNamesBox.Text = string.Join(", ", prof.ProcessNames);
        ProcessNamesBox.IsEnabled = !isSafe;
        RunningAppPickerRow.IsEnabled = !isSafe;

        BrowserMediaOptInCheck.Visibility = isBrowser ? Visibility.Visible : Visibility.Collapsed;
        BrowserMediaOptInCheck.IsChecked = prof.BrowserMediaEnabled == true;

        var supportsPointer = prof.Actions.ContainsKey("point");
        PresentationPointerRow.Visibility = !isSafe && !supportsPointer ? Visibility.Visible : Visibility.Collapsed;
        var ptrMode = prof.PresentationPointerMode ?? (prof.EnablePresentationLaser == true ? "laser" : "none");
        SelectComboByTag(PresentationPointerModeCombo, ptrMode);

        SafeTimedDragCheck.Visibility = !isSafe && prof.Actions.ContainsKey("pinch") ? Visibility.Visible : Visibility.Collapsed;
        SafeTimedDragCheck.IsChecked = prof.AllowSafeTimedDrag == true;

        TwoHandZoomProfileCheck.Visibility = !isSafe ? Visibility.Visible : Visibility.Collapsed;
        TwoHandZoomProfileCheck.IsChecked = prof.AllowTwoHandZoom == true;

        BuildActionMappingRows(prof, isSafe);
        _suppressSelectionEvents = false;

        SetProfileEditorDirty(false);
        ProfileValidationText.Text = isSafe
            ? "Profile 'An toàn' luôn bật cho mọi ứng dụng chưa cấp phép và không bao giờ gửi lệnh OS."
            : string.Empty;
        SaveProfileBtn.IsEnabled = !isSafe;
    }

    private void BuildActionMappingRows(AppProfile prof, bool isSafe)
    {
        BindingsEditorPanel.Children.Clear();
        _bindingCombos.Clear();
        _customPoseCombos.Clear();

        foreach (var (gestureKey, labelVi, compatibleActions, isScrollPair) in EditableGestures)
        {
            if (gestureKey == "palmHoldMedia" &&
                !(string.Equals(prof.Id, "browser", StringComparison.OrdinalIgnoreCase) && prof.BrowserMediaEnabled == true))
            {
                continue;
            }

            var rowGrid = new Grid { Margin = new Thickness(0, 0, 0, 5) };
            rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(250) });
            rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            var lbl = new TextBlock
            {
                Text = labelVi,
                VerticalAlignment = VerticalAlignment.Center,
                FontSize = 12.5
            };
            Grid.SetColumn(lbl, 0);

            var combo = new ComboBox { MinHeight = 28, IsEnabled = !isSafe };
            foreach (var act in compatibleActions)
            {
                var itemText = isScrollPair && act == ActionType.ScrollUp
                    ? "Cuộn lên / Cuộn xuống (Theo chiều dọc)"
                    : MasterController.FormatActionNameVi(act);
                combo.Items.Add(new ComboBoxItem { Tag = act, Content = itemText });
            }

            ActionType currentSelected = ActionType.NoAction;
            if (prof.Actions.TryGetValue(gestureKey, out var existing))
            {
                currentSelected = isScrollPair && existing.IsDirectionalPair ? ActionType.ScrollUp : existing.Primary;
            }

            combo.SelectedIndex = 0;
            for (var i = 0; i < combo.Items.Count; i++)
            {
                if (combo.Items[i] is ComboBoxItem ci && ci.Tag is ActionType at && at == currentSelected)
                {
                    combo.SelectedIndex = i;
                    break;
                }
            }

            combo.SelectionChanged += OnProfileEditorFieldChanged;
            Grid.SetColumn(combo, 1);
            rowGrid.Children.Add(lbl);
            rowGrid.Children.Add(combo);
            BindingsEditorPanel.Children.Add(rowGrid);
            _bindingCombos[gestureKey] = combo;
        }

        var customPoses = _app.CurrentSettings.CustomPoses;
        if (!isSafe && customPoses is { Count: > 0 })
        {
            foreach (var cp in customPoses)
            {
                var rowGrid = new Grid { Margin = new Thickness(0, 2, 0, 5) };
                rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(250) });
                rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

                var lbl = new TextBlock
                {
                    Text = $"[Tư thế riêng] {cp.Name}",
                    VerticalAlignment = VerticalAlignment.Center,
                    FontWeight = FontWeights.SemiBold,
                    FontSize = 12.5
                };
                Grid.SetColumn(lbl, 0);

                var combo = new ComboBox { MinHeight = 28 };
                foreach (var act in SafeDiscreteCustomPoseActions)
                {
                    combo.Items.Add(new ComboBoxItem { Tag = act, Content = MasterController.FormatActionNameVi(act) });
                }

                var selectedAct = prof.CustomPoseActions is not null &&
                                  prof.CustomPoseActions.TryGetValue(cp.Id, out var mapped)
                    ? mapped
                    : ActionType.NoAction;

                combo.SelectedIndex = 0;
                for (var i = 0; i < combo.Items.Count; i++)
                {
                    if (combo.Items[i] is ComboBoxItem ci && ci.Tag is ActionType at && at == selectedAct)
                    {
                        combo.SelectedIndex = i;
                        break;
                    }
                }

                combo.SelectionChanged += OnProfileEditorFieldChanged;
                Grid.SetColumn(combo, 1);
                rowGrid.Children.Add(lbl);
                rowGrid.Children.Add(combo);
                BindingsEditorPanel.Children.Add(rowGrid);
                _customPoseCombos[cp.Id] = combo;
            }
        }
    }

    private void BrowserMediaOptInCheck_Changed(object sender, RoutedEventArgs e)
    {
        if (_suppressSelectionEvents)
            return;

        var idx = ProfilesListBox.SelectedIndex;
        if (idx < 0 || idx >= _workingProfiles.Profiles.Count)
            return;

        var prof = _workingProfiles.Profiles[idx];
        if (string.Equals(prof.Id, "browser", StringComparison.OrdinalIgnoreCase))
        {
            prof.SetBrowserMediaOptIn(BrowserMediaOptInCheck.IsChecked == true);
            _suppressSelectionEvents = true;
            BuildActionMappingRows(prof, isSafe: false);
            _suppressSelectionEvents = false;
            SetProfileEditorDirty(true);
        }
    }

    private async void SaveProfileBtn_Click(object sender, RoutedEventArgs e)
    {
        var idx = ProfilesListBox.SelectedIndex;
        if (idx < 0 || idx >= _workingProfiles.Profiles.Count)
            return;

        var candidateDoc = _workingProfiles.Clone();
        var prof = candidateDoc.Profiles[idx];
        if (!string.IsNullOrWhiteSpace(ProfileNameBox.Text))
        {
            prof.Name = ProfileNameBox.Text.Trim();
        }
        prof.Enabled = ProfileEnabledCheck.IsChecked == true;
        prof.ProcessNames = ProcessNamesBox.Text
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (string.Equals(prof.Id, "browser", StringComparison.OrdinalIgnoreCase))
        {
            prof.BrowserMediaEnabled = BrowserMediaOptInCheck.IsChecked == true;
        }

        if (PresentationPointerRow.Visibility == Visibility.Visible &&
            PresentationPointerModeCombo.SelectedItem is ComboBoxItem pmi &&
            pmi.Tag is string pmTag && pmTag != "none")
        {
            prof.PresentationPointerMode = pmTag;
            prof.EnablePresentationLaser = pmTag == "laser" ? true : null;
        }
        else
        {
            prof.PresentationPointerMode = null;
            prof.EnablePresentationLaser = null;
        }

        prof.AllowSafeTimedDrag = SafeTimedDragCheck.Visibility == Visibility.Visible && SafeTimedDragCheck.IsChecked == true
            ? true
            : null;

        prof.AllowTwoHandZoom = TwoHandZoomProfileCheck.Visibility == Visibility.Visible && TwoHandZoomProfileCheck.IsChecked == true
            ? true
            : null;

        prof.Actions.Clear();
        foreach (var (gestureKey, combo) in _bindingCombos)
        {
            if (combo.SelectedItem is not ComboBoxItem ci || ci.Tag is not ActionType act || act == ActionType.NoAction)
                continue;

            prof.Actions[gestureKey] = gestureKey == "twoFingerScroll"
                ? ProfileActionBinding.Pair(ActionType.ScrollUp, ActionType.ScrollDown)
                : ProfileActionBinding.Single(act);
        }

        if (_customPoseCombos.Count > 0)
        {
            var customMap = new Dictionary<string, ActionType>(StringComparer.Ordinal);
            foreach (var (poseId, combo) in _customPoseCombos)
            {
                if (combo.SelectedItem is ComboBoxItem ci && ci.Tag is ActionType act && act != ActionType.NoAction)
                {
                    customMap[poseId] = act;
                }
            }
            prof.CustomPoseActions = customMap.Count > 0 ? customMap : null;
        }

        var check = SettingsValidator.ValidateProfiles(candidateDoc);
        if (!check.IsValid)
        {
            ProfileValidationText.Text = string.Join(" ", check.Errors);
            return;
        }

        ProfileValidationText.Text = string.Empty;
        SetProfileEditorDirty(false);
        await _app.ApplyUpdatedConfigurationAsync(_app.CurrentSettings, candidateDoc);
        ShowBanner($"Đã lưu profile '{prof.Name}'. (Nếu camera đang bật trước đó, ứng dụng đã tạm tắt an toàn để cập nhật cấu hình).");
    }

    private async void ResetSingleProfileBtn_Click(object sender, RoutedEventArgs e)
    {
        var idx = ProfilesListBox.SelectedIndex;
        if (idx < 0 || idx >= _workingProfiles.Profiles.Count)
            return;

        var current = _workingProfiles.Profiles[idx];
        var template = BuiltInProfileCatalog.CreateFactoryProfileById(current.Id, preserveEnabled: true, currentEnabled: current.Enabled);
        if (template is null)
        {
            ShowBanner("Profile tùy chỉnh này không có mẫu gốc; bạn có thể chỉnh trực tiếp hoặc xóa.");
            return;
        }

        var confirm = MessageBox.Show(
            this,
            $"Khôi phục riêng profile '{current.Name}' về bảng cử chỉ mặc định ban đầu (các profile khác được giữ nguyên)?",
            "Khôi phục riêng Profile này",
            MessageBoxButton.YesNo,
            MessageBoxImage.Question);

        if (confirm != MessageBoxResult.Yes)
            return;

        var candidateDoc = _workingProfiles.Clone();
        candidateDoc.Profiles[idx] = template;
        SetProfileEditorDirty(false);
        await _app.ApplyUpdatedConfigurationAsync(_app.CurrentSettings, candidateDoc);
        ShowBanner($"Đã khôi phục riêng profile '{template.Name}' về chuẩn ban đầu.");
    }

    private async void AddCustomProfileBtn_Click(object sender, RoutedEventArgs e)
    {
        var candidateDoc = _workingProfiles.Clone();
        var nextNum = candidateDoc.Profiles.Count + 1;
        var newId = $"custom-{nextNum}";
        while (candidateDoc.Profiles.Any(p => string.Equals(p.Id, newId, StringComparison.OrdinalIgnoreCase)))
        {
            nextNum++;
            newId = $"custom-{nextNum}";
        }

        candidateDoc.Profiles.Add(new AppProfile
        {
            Id = newId,
            Name = $"Ứng dụng riêng #{nextNum}",
            Enabled = false,
            ProcessNames = ["notepad.exe"],
            Actions = new Dictionary<string, ProfileActionBinding>(StringComparer.Ordinal)
            {
                ["twoFingerScroll"] = ProfileActionBinding.Pair(ActionType.ScrollUp, ActionType.ScrollDown)
            }
        });

        var check = SettingsValidator.ValidateProfiles(candidateDoc);
        if (!check.IsValid)
        {
            ShowBanner(string.Join(" ", check.Errors));
            return;
        }

        await _app.ApplyUpdatedConfigurationAsync(_app.CurrentSettings, candidateDoc);
        ProfilesListBox.SelectedIndex = _workingProfiles.Profiles.Count - 1;
    }

    private async void DuplicateProfileBtn_Click(object sender, RoutedEventArgs e)
    {
        var idx = ProfilesListBox.SelectedIndex;
        if (idx < 0 || idx >= _workingProfiles.Profiles.Count)
            return;

        var src = _workingProfiles.Profiles[idx];
        if (string.Equals(src.Id, "safe", StringComparison.OrdinalIgnoreCase))
            return;

        var candidateDoc = _workingProfiles.Clone();
        var suffix = 2;
        var newId = $"{src.Id}-copy-{suffix}";
        while (candidateDoc.Profiles.Any(p => string.Equals(p.Id, newId, StringComparison.OrdinalIgnoreCase)))
        {
            suffix++;
            newId = $"{src.Id}-copy-{suffix}";
        }

        var copyJson = System.Text.Json.JsonSerializer.Serialize(src, SettingsJsonContext.DefaultOptions);
        var cloned = System.Text.Json.JsonSerializer.Deserialize<AppProfile>(copyJson, SettingsJsonContext.DefaultOptions)!;
        cloned.Id = newId;
        cloned.Name = $"{src.Name} (Bản sao)";
        cloned.Enabled = false;
        candidateDoc.Profiles.Add(cloned);

        var check = SettingsValidator.ValidateProfiles(candidateDoc);
        if (!check.IsValid)
        {
            ShowBanner(string.Join(" ", check.Errors));
            return;
        }

        await _app.ApplyUpdatedConfigurationAsync(_app.CurrentSettings, candidateDoc);
        ProfilesListBox.SelectedIndex = _workingProfiles.Profiles.Count - 1;
        ShowBanner($"Đã nhân bản thành '{cloned.Name}'.");
    }

    private async void DeleteProfileBtn_Click(object sender, RoutedEventArgs e)
    {
        var idx = ProfilesListBox.SelectedIndex;
        if (idx < 0 || idx >= _workingProfiles.Profiles.Count)
            return;

        var target = _workingProfiles.Profiles[idx];
        if (CoreProtectedProfileIds.Contains(target.Id))
        {
            ShowBanner("Không thể xóa 5 profile nền tảng; bạn có thể bỏ tích 'Cho phép điều khiển' nếu không muốn dùng.");
            return;
        }

        var confirm = MessageBox.Show(
            this,
            $"Xóa profile '{target.Name}' ({target.Id})?",
            "Xác nhận xóa Profile",
            MessageBoxButton.YesNo,
            MessageBoxImage.Question);

        if (confirm != MessageBoxResult.Yes)
            return;

        var candidateDoc = _workingProfiles.Clone();
        candidateDoc.Profiles.RemoveAt(idx);
        await _app.ApplyUpdatedConfigurationAsync(_app.CurrentSettings, candidateDoc);
        ShowBanner($"Đã xóa profile '{target.Name}'.");
    }

    private async void ResetDefaultProfilesBtn_Click(object sender, RoutedEventArgs e)
    {
        var confirm = MessageBox.Show(
            this,
            "Khôi phục danh sách Profile về mặc định an toàn ban đầu? (Bạn sẽ cần tích chọn bật lại các ứng dụng muốn điều khiển).",
            "Khôi phục mặc định",
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning);

        if (confirm != MessageBoxResult.Yes)
            return;

        var fresh = new ProfilesDocument();
        await _app.ApplyUpdatedConfigurationAsync(_app.CurrentSettings, fresh);
        ShowBanner("Đã khôi phục danh sách Profile về trạng thái chuẩn ban đầu.");
    }

    private void RunSystemSelfCheckBtn_Click(object sender, RoutedEventArgs e)
    {
        var cams = WindowsDeviceAndStartupHelper.EnumerateCamerasWithoutStreaming();
        var mons = Win32ForegroundContext.GetAllMonitors();
        var hkOk = _app.SystemBridge.CurrentHotkey is not null;
        var report = SystemSelfCheckService.RunOfflineHealthCheck(
            _app.SettingsStore.BaseDirectory,
            hkOk,
            _app.CurrentSettings.Hotkey.ToDisplayString(),
            cams.Count,
            mons.Count);

        SelfCheckResultText.Text = report.ToSummaryTextVi();
        SelfCheckPanel.Visibility = Visibility.Visible;
        ShowBanner(report.AllCriticalPassed
            ? "Kiểm tra sức khỏe hệ thống: TẤT CẢ HẠNG MỤC CỐT LÕI ĐỀU ĐẠT."
            : "Kiểm tra sức khỏe hệ thống phát hiện mục cần lưu ý — xem chi tiết bên dưới.");
    }

    private async void MasterToggleBtn_Click(object sender, RoutedEventArgs e)
    {
        await _app.Controller.ToggleAsync();
    }

    private void ShowRebindToggleBtn_Click(object sender, RoutedEventArgs e)
    {
        HotkeyRebindPanel.Visibility = HotkeyRebindPanel.Visibility == Visibility.Visible
            ? Visibility.Collapsed
            : Visibility.Visible;
    }

    private void CancelHotkeyRebind_Click(object sender, RoutedEventArgs e)
    {
        StopHotkeyChordCapture();
        HotkeyRebindPanel.Visibility = Visibility.Collapsed;
    }

    private void RecordHotkeyChordBtn_Click(object sender, RoutedEventArgs e)
    {
        _isRecordingHotkeyChord = true;
        RecordHotkeyChordBtn.Content = "Đang chờ nhấn phím... (Esc để hủy)";
        HotkeyCaptureHintText.Text = "Hãy nhấn tổ hợp có Ctrl / Alt / Shift / Win kèm A–Z, 0–9 hoặc F1–F12...";
        RecordHotkeyChordBtn.Focus();
    }

    private void StopHotkeyChordCapture(string? hint = null)
    {
        _isRecordingHotkeyChord = false;
        RecordHotkeyChordBtn.Content = "Nhấn trực tiếp tổ hợp phím mới...";
        HotkeyCaptureHintText.Text = hint ?? "(Ví dụ: nhấn Ctrl + Shift + G, hoặc chọn thủ công bên dưới)";
    }

    private async void ApplyHotkeyRebind_Click(object sender, RoutedEventArgs e)
    {
        StopHotkeyChordCapture();
        var mods = new List<string>();
        if (ModCtrlCheck.IsChecked == true) mods.Add("Ctrl");
        if (ModAltCheck.IsChecked == true) mods.Add("Alt");
        if (ModShiftCheck.IsChecked == true) mods.Add("Shift");
        if (ModWinCheck.IsChecked == true) mods.Add("Win");

        var key = HotkeyKeyCombo.SelectedItem as string ?? "M";
        var newHotkey = new HotkeyConfig { Modifiers = mods, Key = key };

        var vCheck = SettingsValidator.ValidateHotkey(newHotkey);
        if (!vCheck.IsValid)
        {
            ShowBanner(string.Join(" ", vCheck.Errors));
            return;
        }

        if (!_app.SystemBridge.TryRegister(newHotkey, out var errVi))
        {
            ShowBanner(errVi ?? "Không thể đăng ký phím tắt mới; đã giữ nguyên phím tắt cũ.");
            return;
        }

        var updated = _app.CurrentSettings.Clone();
        updated.Hotkey = newHotkey;
        await _app.ApplyUpdatedConfigurationAsync(updated, _app.CurrentProfiles);
        HotkeyRebindPanel.Visibility = Visibility.Collapsed;
        ShowBanner($"Đã đổi phím tắt tổng thành '{newHotkey.ToDisplayString()}'.");
    }

    private void OpenCoachWizardBtn_Click(object sender, RoutedEventArgs e)
    {
        _app.ShowCalibrationCoachWindow();
    }

    private void RefreshCamerasBtn_Click(object sender, RoutedEventArgs e)
    {
        RefreshCameraList(_app.CurrentSettings.Camera.Index, _app.CurrentSettings.Camera.StableId);
    }

    private void SensitivitySlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (SensitivityLabel is not null)
        {
            SensitivityLabel.Text = $"Độ nhạy di chuyển chuột ({e.NewValue:F2}×):";
        }
    }

    private void TuningSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        UpdateTuningSliderLabels();
    }

    private void UpdateTuningSliderLabels()
    {
        var en = UiLocalizer.IsEnglish(_app.CurrentSettings);
        if (PinchThresholdLabel is not null)
            PinchThresholdLabel.Text = UiLocalizer.Pick(en,
                $"Ngưỡng chụm ngón Click ({PinchThresholdSlider.Value:F2} — nhỏ hơn = khó click nhầm hơn):",
                $"Pinch-to-Click threshold ({PinchThresholdSlider.Value:F2} — lower = fewer accidental clicks):");
        if (SwipeThresholdLabel is not null)
            SwipeThresholdLabel.Text = UiLocalizer.Pick(en,
                $"Quãng đường Vuốt chuyển Slide/Nhạc ({SwipeThresholdSlider.Value:F2} — lớn hơn = chống vuốt nhầm):",
                $"Horizontal Swipe distance ({SwipeThresholdSlider.Value:F2} — higher = stricter swipe):");
        if (ScrollSpeedLabel is not null)
            ScrollSpeedLabel.Text = UiLocalizer.Pick(en,
                $"Tốc độ cuộn trang 2 ngón ({ScrollSpeedSlider.Value:F2}×):",
                $"Two-finger scroll speed ({ScrollSpeedSlider.Value:F2}×):");
        if (SpotlightRadiusLabel is not null)
            SpotlightRadiusLabel.Text = UiLocalizer.Pick(en,
                $"Bán kính đèn rọi Spotlight thuyết trình ({Math.Round(SpotlightRadiusSlider.Value):F0} px):",
                $"Presentation Spotlight cutout radius ({Math.Round(SpotlightRadiusSlider.Value):F0} px):");
    }

    private void ResetTuningDefaultsBtn_Click(object sender, RoutedEventArgs e)
    {
        PinchThresholdSlider.Value = 0.20;
        SwipeThresholdSlider.Value = 0.22;
        ScrollSpeedSlider.Value = 1.00;
        SpotlightRadiusSlider.Value = 118.0;
        UpdateTuningSliderLabels();
        ShowBanner("Đã khôi phục 4 ngưỡng cử chỉ về mặc định. Nhấn 'Lưu cấu hình thiết bị' để áp dụng.");
    }

    private async void SaveDeviceSettingsBtn_Click(object sender, RoutedEventArgs e)
    {
        var updated = _app.CurrentSettings.Clone();
        if (DeviceCameraCombo.SelectedIndex >= 0 && DeviceCameraCombo.SelectedIndex < _cameras.Count)
        {
            var cam = _cameras[DeviceCameraCombo.SelectedIndex];
            updated.Camera.Index = cam.Index;
            updated.Camera.StableId = cam.StableId;
        }

        if (QualityModeCombo.SelectedItem is ComboBoxItem qi && qi.Tag is string qTag)
        {
            updated.Quality = qTag;
            updated.Camera.Fps = qTag == "safe" ? 12 : 15;
        }
        if (WorkerEngineCombo.SelectedItem is ComboBoxItem wei && wei.Tag is string weTag)
        {
            updated.WorkerEngine = weTag == "auto" ? null : weTag;
        }

        updated.PreferredHand = DevLeftHandRadio.IsChecked == true ? "left" : "right";
        updated.Mirror = DevMirrorCheck.IsChecked == true;
        updated.Calibration.Sensitivity = Math.Round(SensitivitySlider.Value, 2);
        updated.UseOneEuroFilter = OneEuroFilterCheck.IsChecked == true;
        updated.PrecisionPinchAssist = PinchAssistCheck.IsChecked == true;
        updated.EnableLowLightBoost = LowLightBoostCheck.IsChecked == true;
        updated.EnableTwoHandGestures = TwoHandGlobalCheck.IsChecked == true ? true : null;
        updated.KeyboardAutoPauseEnabled = KeyboardAutoPauseCheck.IsChecked == true;
        updated.AutoBatterySaverEnabled = AutoBatterySaverCheck.IsChecked == true;

        var pinch = Math.Round(PinchThresholdSlider.Value, 2);
        var swipe = Math.Round(SwipeThresholdSlider.Value, 2);
        var scroll = Math.Round(ScrollSpeedSlider.Value, 2);
        var spotlight = (int)Math.Round(SpotlightRadiusSlider.Value);
        updated.PinchThreshold = Math.Abs(pinch - 0.20) < 0.001 ? null : pinch;
        updated.SwipeDistanceThreshold = Math.Abs(swipe - 0.22) < 0.001 ? null : swipe;
        updated.ScrollSpeedMultiplier = Math.Abs(scroll - 1.00) < 0.001 ? null : scroll;
        updated.SpotlightRadiusDip = spotlight == 118 ? null : spotlight;

        if (MonitorCombo.SelectedIndex <= 0)
        {
            updated.Calibration.MonitorId = null;
        }
        else if (MonitorCombo.SelectedIndex - 1 < _monitors.Count)
        {
            updated.Calibration.MonitorId = _monitors[MonitorCombo.SelectedIndex - 1].DeviceId;
        }

        await _app.ApplyUpdatedConfigurationAsync(updated, _app.CurrentProfiles);
        ShowBanner("Đã lưu cấu hình thiết bị và chất lượng nhận diện.");
    }

    private async void SaveGeneralSettingsBtn_Click(object sender, RoutedEventArgs e)
    {
        var updated = _app.CurrentSettings.Clone();
        if (ThemeCombo.SelectedItem is ComboBoxItem ti && ti.Tag is string tTag)
            updated.Theme = tTag;
        if (LanguageCombo.SelectedItem is ComboBoxItem li && li.Tag is string lTag)
            updated.Language = lTag;
        if (HudCornerCombo.SelectedItem is ComboBoxItem hi && hi.Tag is string hTag)
            updated.Privacy.HudCorner = hTag;
        if (HudScaleCombo.SelectedItem is ComboBoxItem hsi && hsi.Tag is string hsTag)
            updated.Privacy.HudScale = hsTag == "normal" ? null : hsTag;
        if (UiTextScaleCombo.SelectedItem is ComboBoxItem tsi && tsi.Tag is string tsRaw &&
            double.TryParse(tsRaw, NumberStyles.Float, CultureInfo.InvariantCulture, out var parsedScale))
        {
            updated.UiTextScale = Math.Abs(parsedScale - 1.0) < 0.01 ? null : Math.Round(parsedScale, 2);
        }

        updated.SoundFeedbackEnabled = SoundFeedbackCheck.IsChecked == true ? true : null;
        updated.ReducedMotion = ReducedMotionCheck.IsChecked == true;
        updated.Privacy.ShowActionFeedback = ShowActionFeedbackCheck.IsChecked == true;
        updated.Privacy.TrayLeftClickToggles = TrayLeftClickToggleCheck.IsChecked == true ? true : null;
        updated.Privacy.IdleOffEnabled = IdleOffCheck.IsChecked == true;
        if (int.TryParse(IdleOffMinutesBox.Text, out var mins))
        {
            updated.Privacy.IdleOffMinutes = Math.Clamp(mins, 1, 120);
        }
        updated.ExcludeFullscreenUnknown = ExcludeFullscreenCheck.IsChecked == true;
        updated.StartWithWindows = StartWithWindowsCheck.IsChecked == true;
        updated.EnableBrowserExtensionBridge = BrowserBridgeEnableCheck.IsChecked == true ? true : null;

        var check = SettingsValidator.ValidateSettings(updated);
        if (!check.IsValid)
        {
            ShowBanner(string.Join(" ", check.Errors));
            return;
        }

        await _app.ApplyUpdatedConfigurationAsync(updated, _app.CurrentProfiles);
        ShowBanner("Đã lưu cài đặt giao diện, HUD và quyền riêng tư.");
    }

    private void ExportConfigBtn_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new SaveFileDialog
        {
            Title = "Xuất cấu hình Motion Control Studio",
            Filter = "JSON Config (*.json)|*.json",
            FileName = "motion-control-config.json"
        };

        if (dlg.ShowDialog(this) == true)
        {
            try
            {
                _app.SettingsStore.ExportBundle(dlg.FileName, _app.CurrentSettings, _app.CurrentProfiles);
                ShowBanner($"Đã xuất cấu hình thành công ra '{System.IO.Path.GetFileName(dlg.FileName)}'.");
            }
            catch (Exception ex)
            {
                ShowBanner($"Lỗi xuất cấu hình: {ex.Message}");
            }
        }
    }

    private async void ImportConfigBtn_Click(object sender, RoutedEventArgs e)
    {
        if (_app.Controller.CurrentState != MasterState.Off)
        {
            ShowBanner("Vui lòng TẮT nhận diện (OFF) trước khi nhập tệp cấu hình mới.");
            return;
        }

        var dlg = new OpenFileDialog
        {
            Title = "Nhập cấu hình Motion Control Studio (≤256 KiB)",
            Filter = "JSON Config (*.json)|*.json"
        };

        if (dlg.ShowDialog(this) != true)
            return;

        var confirm = MessageBox.Show(
            this,
            "Ghi đè cấu hình hiện tại bằng tệp đã chọn? (Ứng dụng sẽ tự tạo bản sao lưu .preimport.bak trước khi áp dụng).",
            "Xác nhận nhập cấu hình",
            MessageBoxButton.YesNo,
            MessageBoxImage.Question);

        if (confirm != MessageBoxResult.Yes)
            return;

        try
        {
            var (importedSettings, importedProfiles) = _app.SettingsStore.ImportBundle(dlg.FileName, isMasterOff: true);
            if (!_app.SystemBridge.TryRegister(importedSettings.Hotkey, out var hkWarn))
            {
                importedSettings.Hotkey = _app.CurrentSettings.Hotkey.CloneHotkey();
            }
            await _app.ApplyUpdatedConfigurationAsync(importedSettings, importedProfiles);
            ShowBanner(hkWarn ?? "Đã nhập và xác thực toàn bộ cấu hình mới thành công.");
        }
        catch (Exception ex)
        {
            ShowBanner($"Từ chối tệp cấu hình: {ex.Message}");
        }
    }

    private async void ExitAppBtn_Click(object sender, RoutedEventArgs e)
    {
        await _app.ExitApplicationCleanlyAsync();
    }

    private void RefreshCameraList(int selectedIndex, string? preferredStableId = null)
    {
        _cameras = WindowsDeviceAndStartupHelper.EnumerateCamerasWithoutStreaming();
        DeviceCameraCombo.ItemsSource = _cameras.Select(c => $"[{c.Index}] {c.DisplayName}").ToList();
        var match = !string.IsNullOrWhiteSpace(preferredStableId)
            ? _cameras.ToList().FindIndex(c => string.Equals(c.StableId, preferredStableId, StringComparison.OrdinalIgnoreCase))
            : -1;
        if (match < 0)
            match = _cameras.ToList().FindIndex(c => c.Index == selectedIndex);
        DeviceCameraCombo.SelectedIndex = match >= 0 ? match : 0;
    }

    private void ApplyLanguageSurface(AppSettings s)
    {
        // Primary labels/tabs/buttons update automatically via Strings.vi.xaml / Strings.en.xaml DynamicResource!
        UpdateTuningSliderLabels();
    }

    private void RefreshMonitorList(string? selectedMonitorId)
    {
        _monitors = Win32ForegroundContext.GetAllMonitors();
        var labels = new List<string> { "Màn hình chính mặc định (Primary)" };
        var selectedIdx = 0;
        for (var i = 0; i < _monitors.Count; i++)
        {
            var m = _monitors[i];
            labels.Add($"{m.DeviceId} ({m.WorkArea.Width}×{m.WorkArea.Height}){(m.IsPrimary ? " [Chính]" : "")}");
            if (!string.IsNullOrEmpty(selectedMonitorId) &&
                string.Equals(m.DeviceId, selectedMonitorId, StringComparison.OrdinalIgnoreCase))
            {
                selectedIdx = i + 1;
            }
        }
        MonitorCombo.ItemsSource = labels;
        MonitorCombo.SelectedIndex = selectedIdx;
    }

    private static void SelectComboByTag(ComboBox combo, string? tag)
    {
        for (var i = 0; i < combo.Items.Count; i++)
        {
            if (combo.Items[i] is ComboBoxItem ci &&
                string.Equals(ci.Tag as string, tag, StringComparison.OrdinalIgnoreCase))
            {
                combo.SelectedIndex = i;
                return;
            }
        }
        if (combo.Items.Count > 0)
            combo.SelectedIndex = 0;
    }

    private void ShowBanner(string message, string? actionButtonLabel = null, Action? quickAction = null)
    {
        BannerText.Text = message;
        _currentBannerQuickAction = quickAction;
        if (!string.IsNullOrWhiteSpace(actionButtonLabel) && quickAction is not null)
        {
            BannerActionBtn.Content = actionButtonLabel;
            BannerActionBtn.Visibility = Visibility.Visible;
        }
        else
        {
            BannerActionBtn.Visibility = Visibility.Collapsed;
        }
        BannerBorder.Visibility = Visibility.Visible;
    }

    private void BannerActionBtn_Click(object sender, RoutedEventArgs e) => _currentBannerQuickAction?.Invoke();

    private void DismissBannerBtn_Click(object sender, RoutedEventArgs e) => BannerBorder.Visibility = Visibility.Collapsed;

    private void OpenHotkeyRebindRecorder()
    {
        HotkeyRebindPanel.Visibility = Visibility.Visible;
        RecordHotkeyChordBtn_Click(this, new RoutedEventArgs());
    }

    private void ShowErrorBannerWithQuickFix(ErrorCode code, string messageVi)
    {
        switch (code)
        {
            case ErrorCode.CAMERA_DENIED:
                ShowBanner(messageVi, "Mở quyền Camera Windows", () =>
                {
                    try { Process.Start(new ProcessStartInfo("ms-settings:privacy-webcam") { UseShellExecute = true }); }
                    catch { /* ignore */ }
                });
                break;

            case ErrorCode.CAMERA_BUSY:
            case ErrorCode.CAMERA_MISSING:
                ShowBanner(messageVi, "Chọn / Quét lại Camera", () =>
                {
                    MainTabs.SelectedIndex = 3;
                    RefreshCameraList(_app.CurrentSettings.Camera.Index, _app.CurrentSettings.Camera.StableId);
                    DeviceCameraCombo.Focus();
                });
                break;

            case ErrorCode.HOTKEY_CONFLICT:
                ShowBanner(messageVi, "Đổi phím tắt ngay", OpenHotkeyRebindRecorder);
                break;

            case ErrorCode.WORKER_TIMEOUT:
            case ErrorCode.WORKER_EXITED:
                ShowBanner(messageVi, "Thử bật lại", async () => await _app.Controller.ToggleAsync());
                break;

            default:
                ShowBanner(messageVi);
                break;
        }
    }

    public void RefreshDisplayTopology() => RefreshMonitorList(_app.CurrentSettings.Calibration.MonitorId);

    private void OnProfileEditorFieldChanged(object sender, EventArgs e)
    {
        if (_suppressSelectionEvents)
            return;
        var idx = ProfilesListBox.SelectedIndex;
        if (idx >= 0 && idx < _workingProfiles.Profiles.Count &&
            !string.Equals(_workingProfiles.Profiles[idx].Id, "safe", StringComparison.OrdinalIgnoreCase))
        {
            SetProfileEditorDirty(true);
        }
    }

    private void SetProfileEditorDirty(bool isDirty)
    {
        _isProfileEditorDirty = isDirty;
        if (UnsavedProfileHintText is not null)
        {
            UnsavedProfileHintText.Visibility = isDirty ? Visibility.Visible : Visibility.Collapsed;
        }
    }

    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (_isRecordingHotkeyChord)
        {
            e.Handled = true;
            var key = e.Key == Key.System ? e.SystemKey : e.Key;
            if (key == Key.Escape)
            {
                StopHotkeyChordCapture("Đã hủy ghi phím tắt.");
                return;
            }

            if (key is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt
                or Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin)
            {
                return;
            }

            var mappedKey = TryMapWpfKeyToHotkeyToken(key);
            var mods = Keyboard.Modifiers;
            if (mappedKey is null || mods == ModifierKeys.None)
            {
                HotkeyCaptureHintText.Text = "Cần giữ ít nhất 1 phím bổ trợ (Ctrl / Alt / Shift / Win) cùng A–Z, 0–9 hoặc F1–F12.";
                return;
            }

            ModCtrlCheck.IsChecked = mods.HasFlag(ModifierKeys.Control);
            ModAltCheck.IsChecked = mods.HasFlag(ModifierKeys.Alt);
            ModShiftCheck.IsChecked = mods.HasFlag(ModifierKeys.Shift);
            ModWinCheck.IsChecked = mods.HasFlag(ModifierKeys.Windows);
            HotkeyKeyCombo.SelectedItem = mappedKey;

            var previewMods = new List<string>();
            if (ModCtrlCheck.IsChecked == true) previewMods.Add("Ctrl");
            if (ModAltCheck.IsChecked == true) previewMods.Add("Alt");
            if (ModShiftCheck.IsChecked == true) previewMods.Add("Shift");
            if (ModWinCheck.IsChecked == true) previewMods.Add("Win");
            var chordText = string.Join(" + ", previewMods.Concat([mappedKey]));
            StopHotkeyChordCapture($"Đã bắt tổ hợp '{chordText}' — bấm 'Áp dụng phím tắt' để kích hoạt.");
            return;
        }

        // Window-local productivity shortcuts (never global hotkeys!)
        if (e.Key == Key.S && Keyboard.Modifiers == ModifierKeys.Control)
        {
            e.Handled = true;
            if (MainTabs.SelectedIndex == 0 && SaveProfileBtn.IsEnabled)
                SaveProfileBtn_Click(this, new RoutedEventArgs());
            else if (MainTabs.SelectedIndex == 3)
                SaveDeviceSettingsBtn_Click(this, new RoutedEventArgs());
            else if (MainTabs.SelectedIndex == 4)
                SaveGeneralSettingsBtn_Click(this, new RoutedEventArgs());
        }
        else if (e.Key == Key.F1)
        {
            e.Handled = true;
            MainTabs.SelectedIndex = 2;
        }
        else if (e.Key == Key.Escape && HotkeyRebindPanel.Visibility == Visibility.Visible)
        {
            e.Handled = true;
            CancelHotkeyRebind_Click(this, new RoutedEventArgs());
        }
    }

    private static string? TryMapWpfKeyToHotkeyToken(Key key)
    {
        if (key is >= Key.A and <= Key.Z)
            return key.ToString();
        if (key is >= Key.D0 and <= Key.D9)
            return ((char)('0' + (key - Key.D0))).ToString();
        if (key is >= Key.F1 and <= Key.F12)
            return $"F{1 + (key - Key.F1)}";
        return null;
    }

    private void ExportDiagnosticsBtn_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new SaveFileDialog
        {
            Title = "Xuất Báo cáo Chẩn đoán Ẩn danh (Offline — Không gửi mạng)",
            Filter = "Text Diagnostic Report (*.txt)|*.txt",
            FileName = $"mcs-diagnostics-{DateTime.Now:yyyyMMdd-HHmm}.txt"
        };

        if (dlg.ShowDialog(this) != true)
            return;

        try
        {
            var cams = WindowsDeviceAndStartupHelper.EnumerateCamerasWithoutStreaming();
            var mons = Win32ForegroundContext.GetAllMonitors();
            var report = SystemSelfCheckService.RunOfflineHealthCheck(
                _app.SettingsStore.BaseDirectory,
                _app.SystemBridge.CurrentHotkey is not null,
                _app.CurrentSettings.Hotkey.ToDisplayString(),
                cams.Count,
                mons.Count);

            if (_app.Logger is not null)
            {
                _app.Logger.ExportSanitizedDiagnosticReport(dlg.FileName, report.ToSummaryTextVi());
            }
            else
            {
                System.IO.File.WriteAllText(dlg.FileName, report.ToSummaryTextVi());
            }

            ShowBanner($"Đã xuất báo cáo chẩn đoán ẩn danh ra '{System.IO.Path.GetFileName(dlg.FileName)}' (0 dữ liệu cá nhân, 0 gửi mạng).");
        }
        catch (Exception ex)
        {
            ShowBanner($"Không thể xuất báo cáo chẩn đoán: {ex.Message}");
        }
    }

    private void PopulateRunningAppsCombo()
    {
        var apps = WindowsDeviceAndStartupHelper.EnumerateRunningVisibleAppProcessNames();
        RunningAppsCombo.ItemsSource = apps;
        if (apps.Count > 0)
            RunningAppsCombo.SelectedIndex = 0;
    }

    private void RefreshRunningApps_Click(object sender, RoutedEventArgs e) => PopulateRunningAppsCombo();

    private void AppendRunningApp_Click(object sender, RoutedEventArgs e)
    {
        if (RunningAppsCombo.SelectedItem is not string exeName || string.IsNullOrWhiteSpace(exeName))
            return;

        var current = ProcessNamesBox.Text
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .ToList();

        if (!current.Contains(exeName, StringComparer.OrdinalIgnoreCase))
        {
            current.Add(exeName);
            ProcessNamesBox.Text = string.Join(", ", current);
            SetProfileEditorDirty(true);
        }
    }

    private async void ApplyPresetFromCatalog_Click(object sender, RoutedEventArgs e)
    {
        if (PresetCatalogCombo.SelectedItem is not ComboBoxItem ci || ci.Tag is not string presetId)
            return;

        var candidate = _workingProfiles.Clone();
        BuiltInProfileCatalog.UpsertPreset(candidate, presetId, enableImmediately: true);
        await _app.ApplyUpdatedConfigurationAsync(_app.CurrentSettings, candidate);
        var idx = _workingProfiles.Profiles.FindIndex(p => string.Equals(p.Id, presetId, StringComparison.OrdinalIgnoreCase));
        if (idx >= 0)
            ProfilesListBox.SelectedIndex = idx;
        ShowBanner($"Đã nạp và bật mẫu '{ci.Content}'.");
    }

    private async void QuickScenarioPresenter_Click(object sender, RoutedEventArgs e) =>
        await ApplyScenarioBundleAsync("presenter");

    private async void QuickScenarioSofa_Click(object sender, RoutedEventArgs e) =>
        await ApplyScenarioBundleAsync("sofa");

    private async void QuickScenarioReader_Click(object sender, RoutedEventArgs e) =>
        await ApplyScenarioBundleAsync("reader");

    private async Task ApplyScenarioBundleAsync(string scenarioKey)
    {
        var candidate = _workingProfiles.Clone();
        var msg = BuiltInProfileCatalog.ApplyQuickScenario(candidate, scenarioKey);
        await _app.ApplyUpdatedConfigurationAsync(_app.CurrentSettings, candidate);
        ShowBanner(msg);
    }

    private void ExportSingleProfilePack_Click(object sender, RoutedEventArgs e)
    {
        var idx = ProfilesListBox.SelectedIndex;
        if (idx < 0 || idx >= _workingProfiles.Profiles.Count)
            return;

        var prof = _workingProfiles.Profiles[idx];
        if (string.Equals(prof.Id, "safe", StringComparison.OrdinalIgnoreCase))
        {
            ShowBanner("Không cần xuất profile hệ thống 'An toàn'. Hãy chọn một profile ứng dụng.");
            return;
        }

        var dlg = new SaveFileDialog
        {
            Title = "Chia sẻ gói Profile (.mcsprofile)",
            Filter = "Motion Control Profile (*.mcsprofile)|*.mcsprofile",
            FileName = $"{prof.Id}.mcsprofile"
        };

        if (dlg.ShowDialog(this) == true)
        {
            try
            {
                _app.SettingsStore.ExportSingleProfilePack(dlg.FileName, prof);
                ShowBanner($"Đã xuất gói '{System.IO.Path.GetFileName(dlg.FileName)}' (chỉ chứa ánh xạ allowlist an toàn, 0 đường dẫn máy cá nhân).");
            }
            catch (Exception ex)
            {
                ShowBanner($"Không thể xuất .mcsprofile: {ex.Message}");
            }
        }
    }

    private async void ImportSingleProfilePack_Click(object sender, RoutedEventArgs e)
    {
        if (_app.Controller.CurrentState != MasterState.Off)
        {
            ShowBanner("Vui lòng TẮT nhận diện (OFF) trước khi nhập gói .mcsprofile.");
            return;
        }

        var dlg = new OpenFileDialog
        {
            Title = "Nhập gói Profile cộng đồng (.mcsprofile ≤64 KiB)",
            Filter = "Motion Control Profile (*.mcsprofile)|*.mcsprofile"
        };

        if (dlg.ShowDialog(this) != true)
            return;

        try
        {
            var imported = _app.SettingsStore.ImportSingleProfilePack(dlg.FileName, isMasterOff: true);
            var candidate = _workingProfiles.Clone();
            var existingIdx = candidate.Profiles.FindIndex(p => string.Equals(p.Id, imported.Id, StringComparison.OrdinalIgnoreCase));
            if (existingIdx >= 0)
                candidate.Profiles[existingIdx] = imported;
            else
                candidate.Profiles.Add(imported);

            await _app.ApplyUpdatedConfigurationAsync(_app.CurrentSettings, candidate);
            ShowBanner($"Đã nhập và kiểm định an toàn profile '{imported.Name}'.");
        }
        catch (Exception ex)
        {
            ShowBanner($"Từ chối gói .mcsprofile: {ex.Message}");
        }
    }

    private async void ArenaStartCamera_Click(object sender, RoutedEventArgs e)
    {
        _arenaStartedDryRun = true;
        _app.Controller.SetCoachPracticeProfile("coach-all");
        await _app.Controller.StartCalibrationAsync();
        ArenaLiveHint.Text = "Camera ĐANG BẬT (Hộp cát Sân Thử — Không gửi lệnh OS). Hãy xòe tay 0.3s rồi thử!";
    }

    private async void ArenaStopCamera_Click(object sender, RoutedEventArgs e)
    {
        _arenaStartedDryRun = false;
        await _app.Controller.StopAsync("Dừng camera tại Sân Thử Nhanh");
        ArenaLiveHint.Text = "Đã tắt camera và giải phóng tiến trình.";
    }

    private async void ArenaRunSyntheticTour_Click(object sender, RoutedEventArgs e)
    {
        _app.Controller.SetCoachPracticeProfile("coach-all");
        _app.Controller.ResetCoachSandbox();
        var mirror = _app.CurrentSettings.Mirror;

        ArenaLiveHint.Text = "[DEMO TỰ ĐỘNG] 1/4: Xòe tay mở khóa → Trỏ & Chụm Click...";
        var neutral = SyntheticGestureLibrary.CreateNeutralOpenPalm(mirror: mirror);
        _app.Controller.StepSyntheticCoachDemo(neutral, "coach-all");
        await Task.Delay(330);
        _app.Controller.StepSyntheticCoachDemo(neutral, "coach-all");

        var pt = SyntheticGestureLibrary.CreatePoint(0.54, 0.44, mirror: mirror);
        _app.Controller.StepSyntheticCoachDemo(pt, "coach-all");
        await Task.Delay(230);
        _app.Controller.StepSyntheticCoachDemo(pt, "coach-all");
        await Task.Delay(60);
        _app.Controller.StepSyntheticCoachDemo(SyntheticGestureLibrary.CreatePinch(0.54, 0.44, mirror: mirror), "coach-all");

        await Task.Delay(380);
        ArenaLiveHint.Text = "[DEMO TỰ ĐỘNG] 2/4: Vuốt sang phải lật Slide...";
        var swipeStart = SyntheticGestureLibrary.CreateNeutralOpenPalm(0.36, 0.52, mirror: mirror);
        _app.Controller.StepSyntheticCoachDemo(swipeStart, "coach-all");
        await Task.Delay(260);
        _app.Controller.StepSyntheticCoachDemo(swipeStart, "coach-all");
        await Task.Delay(230);
        _app.Controller.StepSyntheticCoachDemo(SyntheticGestureLibrary.CreateNeutralOpenPalm(0.70, 0.52, mirror: mirror), "coach-all");

        await Task.Delay(380);
        ArenaLiveHint.Text = "[DEMO TỰ ĐỘNG] 3/4: Cuộn trang đọc 2 ngón...";
        _app.Controller.StepSyntheticCoachDemo(neutral, "coach-all");
        await Task.Delay(240);
        _app.Controller.StepSyntheticCoachDemo(neutral, "coach-all");
        _app.Controller.StepSyntheticCoachDemo(SyntheticGestureLibrary.CreateTwoFingers(0.50, 0.58, mirror: mirror), "coach-all");
        await Task.Delay(230);
        _app.Controller.StepSyntheticCoachDemo(SyntheticGestureLibrary.CreateTwoFingers(0.50, 0.44, mirror: mirror), "coach-all");

        await Task.Delay(380);
        ArenaLiveHint.Text = "[DEMO TỰ ĐỘNG] 4/4: Bàn tay 4 ngón Phát nhạc & Ngón cái tăng âm lượng!";
        _app.Controller.StepSyntheticCoachDemo(neutral, "coach-all");
        await Task.Delay(240);
        _app.Controller.StepSyntheticCoachDemo(neutral, "coach-all");
        var palmMedia = SyntheticGestureLibrary.CreatePalmHoldMedia(mirror: mirror);
        _app.Controller.StepSyntheticCoachDemo(palmMedia, "coach-all");
        await Task.Delay(530);
        _app.Controller.StepSyntheticCoachDemo(palmMedia, "coach-all");
    }

    private void OnArenaDryRunFrame(DryRunPreviewEvent ev)
    {
        _ = Dispatcher.InvokeAsync(() =>
        {
            if (!IsLoaded || MainTabs.SelectedIndex != 1)
                return;

            var d = ev.Decision;
            ArenaHoldProgressBar.Value = Math.Clamp(d.HoldProgress * 100.0, 0.0, 100.0);

            if (d.NormalizedCursorX.HasValue && d.NormalizedCursorY.HasValue)
            {
                _arenaNormX = Math.Clamp(d.NormalizedCursorX.Value, 0.0, 1.0);
                _arenaNormY = Math.Clamp(d.NormalizedCursorY.Value, 0.0, 1.0);
                ArenaPointerPosText.Text = $"Vị trí mũi trỏ ảo: X={_arenaNormX * 100:F0}% · Y={_arenaNormY * 100:F0}%";

                var cw = Math.Max(40, ArenaTargetCanvas.Width - ArenaVirtualCursorDot.Width);
                var ch = Math.Max(20, ArenaTargetCanvas.Height - ArenaVirtualCursorDot.Height);
                Canvas.SetLeft(ArenaVirtualCursorDot, _arenaNormX * cw);
                Canvas.SetTop(ArenaVirtualCursorDot, _arenaNormY * ch);
            }

            if (!string.IsNullOrWhiteSpace(d.DiagnosticReasonVi))
            {
                ArenaLiveHint.Text = $"[{d.CoachState}] {d.DiagnosticReasonVi}";
            }

            switch (d.Action)
            {
                case ActionType.LeftClick:
                case ActionType.RightClick:
                case ActionType.DoubleClick:
                    _arenaClicks += d.Action == ActionType.DoubleClick ? 2 : 1;
                    var hitCenter = Math.Abs(_arenaNormX - 0.5) <= 0.16 && Math.Abs(_arenaNormY - 0.5) <= 0.24;
                    if (hitCenter)
                    {
                        _arenaBullseyeHits++;
                        ArenaBullseyeCore.Fill = new SolidColorBrush(Color.FromArgb(140, 74, 222, 128));
                    }
                    else
                    {
                        ArenaBullseyeCore.Fill = new SolidColorBrush(Color.FromArgb(51, 46, 155, 153));
                    }
                    ArenaClickCounterText.Text = $"Số lần Click: {_arenaClicks} (Trúng hồng tâm: {_arenaBullseyeHits})";
                    break;

                case ActionType.SlideNext or ActionType.MediaNext:
                    _arenaSlideIdx = (_arenaSlideIdx + 1) % ArenaSlides.Length;
                    UpdateArenaSlideCard();
                    break;

                case ActionType.SlidePrevious or ActionType.MediaPrevious:
                    _arenaSlideIdx = (_arenaSlideIdx - 1 + ArenaSlides.Length) % ArenaSlides.Length;
                    UpdateArenaSlideCard();
                    break;

                case ActionType.ScrollUp:
                    _arenaScrollLine = Math.Max(1, _arenaScrollLine - 3);
                    ArenaScrollZoomText.Text = $"Vị trí trang đọc: Dòng {_arenaScrollLine} · Tỷ lệ Zoom: {_arenaZoomPct}%";
                    break;

                case ActionType.ScrollDown:
                    _arenaScrollLine += 3;
                    ArenaScrollZoomText.Text = $"Vị trí trang đọc: Dòng {_arenaScrollLine} · Tỷ lệ Zoom: {_arenaZoomPct}%";
                    break;

                case ActionType.ZoomIn:
                    _arenaZoomPct = Math.Min(250, _arenaZoomPct + 15);
                    ArenaScrollZoomText.Text = $"Vị trí trang đọc: Dòng {_arenaScrollLine} · Tỷ lệ Zoom: {_arenaZoomPct}%";
                    break;

                case ActionType.ZoomOut:
                    _arenaZoomPct = Math.Max(50, _arenaZoomPct - 15);
                    ArenaScrollZoomText.Text = $"Vị trí trang đọc: Dòng {_arenaScrollLine} · Tỷ lệ Zoom: {_arenaZoomPct}%";
                    break;

                case ActionType.MediaPlayPause:
                    _arenaMediaPlaying = !_arenaMediaPlaying;
                    UpdateArenaMediaCard();
                    break;

                case ActionType.VolumeUp:
                    _arenaVolumePct = Math.Min(100, _arenaVolumePct + 3);
                    UpdateArenaMediaCard();
                    break;

                case ActionType.VolumeDown:
                    _arenaVolumePct = Math.Max(0, _arenaVolumePct - 3);
                    UpdateArenaMediaCard();
                    break;
            }
        });
    }

    private void UpdateArenaSlideCard()
    {
        var (title, body) = ArenaSlides[_arenaSlideIdx];
        ArenaSlideTitleText.Text = title;
        ArenaSlideBodyText.Text = body;
    }

    private void UpdateArenaMediaCard()
    {
        ArenaMediaStateText.Text = $"Nhạc mẫu: {(_arenaMediaPlaying ? "ĐANG PHÁT" : "Đang tạm dừng")} · Âm lượng: {_arenaVolumePct}%";
    }

    private async void MainTabs_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!ReferenceEquals(e.Source, MainTabs))
            return;

        if (_arenaStartedDryRun && MainTabs.SelectedIndex != 1 && _app.Controller.CurrentState == MasterState.Calibrating)
        {
            _arenaStartedDryRun = false;
            await _app.Controller.StopAsync("Rời tab Sân Thử Nhanh — tự động nhả camera");
        }
    }

    private async void MainWindow_IsVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (!IsVisible && _arenaStartedDryRun && _app.Controller.CurrentState == MasterState.Calibrating)
        {
            _arenaStartedDryRun = false;
            await _app.Controller.StopAsync("Đóng cửa sổ khi đang mở Sân Thử — tự động nhả camera");
        }
    }

    private void CreateShortcutsBtn_Click(object sender, RoutedEventArgs e)
    {
        var exe = Environment.ProcessPath ?? string.Empty;
        _ = WindowsDeviceAndStartupHelper.TryCreatePerUserShortcuts(exe, includeDesktop: true, out var msg);
        ShowBanner(msg);
    }

    private void RemoveShortcutsBtn_Click(object sender, RoutedEventArgs e)
    {
        var msg = WindowsDeviceAndStartupHelper.RemovePerUserShortcutsAndRegistrations();
        ShowBanner(msg);
    }

    private async void RegisterBrowserExtensionBtn_Click(object sender, RoutedEventArgs e)
    {
        var exe = Environment.ProcessPath ?? string.Empty;
        if (!WindowsDeviceAndStartupHelper.TryRegisterBrowserNativeMessagingHost(
                _app.SettingsStore.BaseDirectory,
                exe,
                BrowserExtIdBox.Text,
                out var msg))
        {
            ShowBanner(msg);
            return;
        }

        BrowserBridgeEnableCheck.IsChecked = true;
        var updated = _app.CurrentSettings.Clone();
        updated.EnableBrowserExtensionBridge = true;
        await _app.ApplyUpdatedConfigurationAsync(updated, _app.CurrentProfiles);
        ShowBanner(msg);
    }
}

internal static class HotkeyCloneExtensions
{
    public static HotkeyConfig CloneHotkey(this HotkeyConfig src) =>
        new() { Modifiers = [.. src.Modifiers], Key = src.Key };
}
