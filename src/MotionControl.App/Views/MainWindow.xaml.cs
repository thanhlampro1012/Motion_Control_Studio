using System.Diagnostics;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using MotionControl.Core.Contracts;
using MotionControl.Core.Services;

namespace MotionControl.App.Views;

/// <summary>A page that may borrow the wall: to practise, to play, to measure an area or to learn a new pose.</summary>
internal interface IWallGuest
{
    /// <summary>What the wall should say now, or null to leave it to the window.</summary>
    WallText? Describe(MasterStatusSnapshot now);
    void OnHand(HandSighting hand);
    void OnDecision(GestureFsmDecision decision);
    void Enter();
    void Leave();
}

public sealed record WallText(string Heading, string Below, string? First = null, Action? OnFirst = null, string? Second = null, Action? OnSecond = null, string? Hint = null);

/// <summary>
/// The only window: the wall on top shows the camera state and the user's hand, four pages below hold everything else.
/// </summary>
public partial class MainWindow : Window
{
    private readonly IStudio _studio;
    private readonly DispatcherTimer _noticeTimer = new() { Interval = TimeSpan.FromSeconds(9) };
    private AppsPage _apps = null!;
    private PracticePage _practice = null!;
    private HandPage _hand = null!;
    private SettingsPage _settings = null!;
    private Action? _first, _second, _noticeAction;
    private MasterStatusSnapshot _now;
    private bool _english;
    private bool _building;

    public MainWindow(IStudio studio)
    {
        _studio = studio;
        _now = studio.Controller.GetSnapshot();
        InitializeComponent();
        _noticeTimer.Tick += (_, _) => HideNotice();
        Build();

        studio.Controller.StatusChanged += OnStatus;
        studio.Controller.HandSeen += OnHand;
        studio.Controller.DryRunFrameProcessed += OnPractice;
        Wall.MouseMove += (_, e) => Wall.LookAt(e.GetPosition(Wall));
        IsVisibleChanged += (_, _) =>
        {
            if (IsVisible) Guest?.Enter(); else Guest?.Leave();
        };
        SizeChanged += (_, _) => FitWall();
        PreviewKeyDown += (_, e) => _settings.CaptureKey(e);
        KeyDown += (_, e) => { if (e.Key == Key.F1) { GoTo(1); e.Handled = true; } };
        Closed += (_, _) =>
        {
            _practice?.Detach();
            _noticeTimer.Stop();
            studio.Controller.StatusChanged -= OnStatus;
            studio.Controller.HandSeen -= OnHand;
            studio.Controller.DryRunFrameProcessed -= OnPractice;
        };
    }

    private IWallGuest? Guest => PageHost.Content as IWallGuest;
    internal ShadowWall TheWall => Wall;
    public int PageIndex => Names.SelectedIndex;

    public void GoTo(int page) => Names.SelectedIndex = page;

    /// <summary>Call after settings changed elsewhere (import, tray, another page).</summary>
    public void Reload(bool force = false)
    {
        if (force || _english != Say.English)
        {
            Build();
            return;
        }
        Dress();
        _apps.Fill();
        _hand.Fill();
        _settings.Fill();
        Tell();
    }

    public void DisplaysChanged() => _hand.Fill();

    private void Build()
    {
        var page = Math.Max(0, Names.SelectedIndex);
        Guest?.Leave();
        _practice?.Detach();
        _building = true;
        _english = Say.English;
        _apps = new AppsPage(_studio, this);
        _practice = new PracticePage(_studio, this);
        _hand = new HandPage(_studio, this);
        _settings = new SettingsPage(_studio, this);
        Names.ItemsSource = new[]
        {
            Say.It("Dùng ở đâu", "Where it works"), Say.It("Tập", "Practise"),
            Say.It("Tay và camera", "Hand and camera"), Say.It("Cài đặt", "Settings")
        };
        AutomationProperties.SetName(Names, Say.It("Trang", "Pages"));
        AutomationProperties.SetName(NoticeClose, Say.It("Đóng lời nhắn", "Dismiss"));
        AutomationProperties.SetName(Wall, Say.It("Bức tường có bóng bàn tay", "The wall with your hand's shadow"));
        Names.SelectedIndex = page;
        _building = false;
        Dress();
        ShowPage();
    }

    private void Dress()
    {
        var s = _studio.Settings;
        Wall.Still = Look.IsStill(s);
        Wall.LeftHand = s.PreferredHand == "left";
        Wall.Refresh();
        var scale = Math.Clamp(s.UiTextScale ?? 1, 0.9, 1.35);
        PageHost.LayoutTransform = Math.Abs(scale - 1) < 0.01 ? Transform.Identity : new ScaleTransform(scale, scale);
    }

    private void Names_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_building || Names.SelectedIndex < 0)
            return;
        Guest?.Leave();
        ShowPage();
    }

    private void ShowPage()
    {
        PageHost.Content = Names.SelectedIndex switch { 1 => _practice, 2 => _hand, 3 => _settings, _ => (object)_apps };
        FitWall();
        if (IsVisible)
            Guest?.Enter();
        Tell();
    }

    private void FitWall()
    {
        var tall = Names.SelectedIndex == 1;
        var h = ActualHeight > 0 ? ActualHeight : Height;
        WallRow.Height = new GridLength(tall ? Math.Max(300, h - 330) : Math.Clamp(h * 0.38, 214, 330));
        WallWords.MaxWidth = Math.Clamp((ActualWidth > 0 ? ActualWidth : Width) * (tall ? 0.36 : 0.40), 280, 460);
        Heading.FontSize = h < 640 && !tall ? 42 : 52;
        Heading.LineHeight = Heading.FontSize + 2;
    }

    private void OnStatus(MasterStatusSnapshot now) => Dispatcher.InvokeAsync(() =>
    {
        _now = now;
        Tell();
    });

    private void OnHand(HandSighting hand) => Dispatcher.InvokeAsync(() =>
    {
        if (!IsVisible)
            return;
        Wall.ShowHand(hand.Points, hand.Mirror, hand.SecondPoints);
        Guest?.OnHand(hand);
    });

    private void OnPractice(DryRunPreviewEvent e)
    {
        if (e.IsSyntheticDemo)
            return;
        _ = Dispatcher.InvokeAsync(() => Guest?.OnDecision(e.Decision));
    }

    /// <summary>Puts the current state into words on the wall.</summary>
    internal void Tell()
    {
        var on = _now.State is MasterState.On or MasterState.Calibrating;
        var borrowed = Guest?.Describe(_now);
        if (borrowed is null)
        {
            Wall.IsLit = on;
            Wall.Ghost = _now.State == MasterState.On && _now.Substatus == TrackingSubstatus.NoHand ? HandPose.Open : null;
            Wall.GhostAt = new Point(0.5, 0.56);
            Wall.Hold = on && _now.CoachState != CoachFeedbackState.Blocked ? _now.HoldProgress : 0;
            Wall.Animal = _now.ActiveCandidate switch
            {
                GestureId.VictoryHold => HandPose.Victory,
                GestureId.Pinch => HandPose.Pinch,
                _ => null
            };
        }

        var text = borrowed ?? Words();
        Heading.Text = text.Heading;
        Below.Text = text.Below;
        Below.Visibility = text.Below.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        Heading.Margin = new Thickness(0, 0, 0, text.Below.Length == 0 ? 16 : 0);
        KeyHint.Text = text.Hint ?? "";
        KeyHint.Visibility = text.Hint is null ? Visibility.Collapsed : Visibility.Visible;
        (_first, _second) = (text.OnFirst, text.OnSecond);
        Put(FirstButton, text.First);
        Put(SecondButton, text.Second);
        Resources["WallBrush"] = ReferenceEquals(Wall.Ink, Look.InkBrush) ? Look.LampBrush : Look.Frozen(Look.WallDark);

        static void Put(Button b, string? label)
        {
            b.Content = label;
            b.Visibility = label is null ? Visibility.Collapsed : Visibility.Visible;
        }
    }

    private WallText Words()
    {
        var key = _studio.Settings.Hotkey.ToDisplayString();
        var off = Say.It("Tắt camera", "Turn camera off");
        void Toggle() => _ = _studio.Controller.ToggleAsync();
        var keyHint = _studio.HasHotkey ? Say.It($"Ở đâu cũng nhấn {key} được.", $"{key} works anywhere.") : null;

        switch (_now.State)
        {
            case MasterState.Starting:
                return new(Say.It("Đang mở camera", "Opening the camera"), Say.It("Thường mất vài giây.", "This takes a few seconds."), Say.It("Thôi", "Cancel"), Toggle);
            case MasterState.Stopping:
                return new(Say.It("Đang tắt camera", "Turning it off"), "");
            case MasterState.Error:
            {
                var (label, act) = Fix(_now.LastError);
                return new(Say.It("Camera chưa mở được", "The camera did not open"), _now.StatusTextVi, Say.It("Thử lại", "Try again"), Toggle, label, act);
            }
            case MasterState.Calibrating:
                return new(Say.It("Đang thử", "Trying it out"), _now.StatusTextVi, off, Toggle);
            case MasterState.On when _now.Substatus == TrackingSubstatus.NoHand:
                return new(Say.It("Đưa tay vào đi", "Hold up your hand"), Say.It("Xòe tay trước camera, cách chừng một sải tay.", "Open your palm about an arm's length from the camera."), off, Toggle, Hint: keyHint);
            case MasterState.On when _now.Substatus == TrackingSubstatus.Blocked:
                return new(Say.It("Thấy tay bạn rồi", "I see your hand"), _now.BlockedReasonVi ?? "", off, Toggle, Hint: keyHint);
            case MasterState.On:
                return new(AppName(), _now.LastActionAgeMs < 1600 && _now.LastActionTextVi is { } did ? did + "." : _now.BlockedReasonVi ?? "", off, Toggle, Hint: keyHint);
            default:
                return new(Say.It("Camera đang tắt", "The camera is off"),
                    Say.It("Không ai nhìn tay bạn cả. Bật lên khi cần.", "Nobody is watching your hand. Turn it on when you need it."),
                    Say.It("Bật camera", "Turn it on"), Toggle, Hint: keyHint);
        }
    }

    private string AppName()
    {
        var profile = _studio.Profiles.Profiles.FirstOrDefault(p => p.Id == _now.ActiveProfileId);
        return profile is null || profile.Id == "safe" ? Say.It("Thấy tay bạn rồi", "I see your hand") : BuiltInProfileCatalog.DisplayName(profile);
    }

    private (string?, Action?) Fix(ErrorCode code) => code switch
    {
        ErrorCode.CAMERA_DENIED => (Say.It("Mở quyền camera", "Camera permission"), () =>
        {
            try { Process.Start(new ProcessStartInfo("ms-settings:privacy-webcam") { UseShellExecute = true }); } catch { /* Settings not available */ }
        }),
        ErrorCode.CAMERA_BUSY or ErrorCode.CAMERA_MISSING => (Say.It("Chọn camera khác", "Choose another camera"), () => GoTo(2)),
        ErrorCode.HOTKEY_CONFLICT => (Say.It("Đổi phím tắt", "Change shortcut"), () => GoTo(3)),
        _ => (null, null)
    };

    public void Tell(string message, string? button = null, Action? act = null)
    {
        NoticeText.Text = message;
        _noticeAction = act;
        NoticeButton.Content = button;
        NoticeButton.Visibility = button is null ? Visibility.Collapsed : Visibility.Visible;
        Notice.Visibility = Visibility.Visible;
        _noticeTimer.Stop();
        if (button is null)
            _noticeTimer.Start();
    }

    /// <summary>Saves, then says so only when the user would otherwise be surprised: the camera went off.</summary>
    internal async Task SaveAsync(AppSettings? settings = null, ProfilesDocument? profiles = null, string? done = null)
    {
        try
        {
            var stopped = await _studio.SaveAsync(settings, profiles);
            if (stopped)
                Tell(Say.It("Camera đã tắt để nhận thay đổi.", "The camera was turned off to apply this."), Say.It("Bật lại", "Turn it back on"),
                    () => { HideNotice(); _ = _studio.Controller.ToggleAsync(); });
            else if (done is not null)
                Tell(done);
        }
        catch (Exception ex)
        {
            Tell(ex.Message);
            Reload(force: true);
        }
    }

    private void HideNotice()
    {
        _noticeTimer.Stop();
        Notice.Visibility = Visibility.Collapsed;
    }

    private void FirstButton_Click(object sender, RoutedEventArgs e) => _first?.Invoke();
    private void SecondButton_Click(object sender, RoutedEventArgs e) => _second?.Invoke();
    private void NoticeClose_Click(object sender, RoutedEventArgs e) => HideNotice();
    private void NoticeButton_Click(object sender, RoutedEventArgs e)
    {
        HideNotice();
        _noticeAction?.Invoke();
    }
}
