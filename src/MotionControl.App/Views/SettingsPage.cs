using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using Microsoft.Win32;
using MotionControl.Core.Contracts;
using MotionControl.Core.Services;
using MotionControl.Windows;
using MotionControl.WorkerHost;

namespace MotionControl.App.Views;

/// <summary>Everything about the program itself rather than about the hand.</summary>
public sealed class SettingsPage : UserControl
{
    private readonly IStudio _studio;
    private readonly MainWindow _window;
    private readonly StackPanel _body = new() { Margin = new Thickness(36, 0, 36, 84), HorizontalAlignment = HorizontalAlignment.Left };
    private Button? _keyButton;
    private bool _catching;

    public SettingsPage(IStudio studio, MainWindow window)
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
            _window.Reload();
            if (redraw)
                Fill();
        }
    }

    public void Fill()
    {
        _catching = false;
        _body.Children.Clear();
        void Add(UIElement e) => _body.Children.Add(e);

        Add(Ui.Text(Say.It("Phím tắt", "Shortcut"), "PageTitle"));
        _keyButton = Ui.Button(S.Hotkey.ToDisplayString(), CatchKey);
        _keyButton.Margin = new Thickness(0);
        _keyButton.HorizontalAlignment = HorizontalAlignment.Stretch;
        Add(Ui.Row(Say.It("Bật và tắt camera", "Camera on and off"), _keyButton, _studio.HasHotkey
            ? Say.It("Dùng được ở mọi ứng dụng. Bấm vào để đổi.", "Works in every app. Click to change it.")
            : Say.It("Phím này đang bị ứng dụng khác dùng. Bấm vào để chọn phím khác.", "Another app is using it. Click to pick another."), 380));
        AutomationProperties.SetName(_keyButton, Say.It($"Phím tắt {S.Hotkey.ToDisplayString()}, bấm để đổi", $"Shortcut {S.Hotkey.ToDisplayString()}, click to change"));

        Add(Ui.Text(Say.It("Nhìn và nghe", "Look and sound"), "PageTitle"));
        Add(Ui.Row("Ngôn ngữ, Language", Ui.Choice([new("vi", "Tiếng Việt"), new("en", "English")], S.Language, id => Change(s => s.Language = id)), null, 380));
        Add(Ui.Row(Say.It("Nền", "Background"), Ui.Choice([new("system", Say.It("Theo Windows", "Same as Windows")), new("light", Say.It("Sáng", "Light")), new("dark", Say.It("Tối", "Dark"))], S.Theme, id => Change(s => s.Theme = id)), null, 380));
        var size = (S.UiTextScale ?? 1) switch { < 0.95 => "0.9", < 1.08 => "1", < 1.25 => "1.15", _ => "1.3" };
        Add(Ui.Row(Say.It("Cỡ chữ", "Text size"), Ui.Choice([new("0.9", Say.It("Nhỏ", "Small")), new("1", Say.It("Vừa", "Medium")), new("1.15", Say.It("To", "Large")), new("1.3", Say.It("Rất to", "Extra large"))], size,
            id => Change(s => s.UiTextScale = id == "1" ? null : double.Parse(id, System.Globalization.CultureInfo.InvariantCulture))), null, 380));
        Add(Ui.Switch(Say.It("Tiếng báo khi bật, tắt và làm xong một việc", "Sounds when it turns on, off or does something"), S.SoundFeedbackEnabled == true, on => Change(s => s.SoundFeedbackEnabled = on ? true : null)));
        Add(Ui.Switch(Say.It("Bớt chuyển động", "Less motion"), Look.IsStill(S), on => Change(s => s.ReducedMotion = on)));

        Add(Ui.Text(Say.It("Bóng tay ở góc màn hình", "The hand in the corner"), "PageTitle"));
        Add(Ui.Text(Say.It("Chỉ hiện khi camera bật, để bạn luôn biết camera đang nhìn.", "It shows whenever the camera is on, so you always know."), "Note"));
        Add(Ui.Row(Say.It("Góc", "Corner"), Ui.Choice([new("top-right", Say.It("Trên, bên phải", "Top right")), new("top-left", Say.It("Trên, bên trái", "Top left")), new("bottom-right", Say.It("Dưới, bên phải", "Bottom right")), new("bottom-left", Say.It("Dưới, bên trái", "Bottom left"))], S.Privacy.HudCorner, id => Change(s => s.Privacy.HudCorner = id)), null, 380));
        Add(Ui.Row(Say.It("Cỡ", "Size"), Ui.Choice([new("compact", Say.It("Nhỏ", "Small")), new("normal", Say.It("Vừa", "Medium")), new("large", Say.It("To", "Large"))], S.Privacy.HudScale ?? "normal", id => Change(s => s.Privacy.HudScale = id == "normal" ? null : id)), null, 380));
        Add(Ui.Switch(Say.It("Báo việc vừa làm và khoanh chỗ vừa bấm", "Say what was done and circle each click"), S.Privacy.ShowActionFeedback, on => Change(s => s.Privacy.ShowActionFeedback = on)));

        Add(Ui.Text(Say.It("Riêng tư", "Privacy"), "PageTitle"));
        Add(Ui.Text(Say.It("Hình camera chỉ đi qua bộ nhớ của máy này rồi mất. Không lưu, không gửi đi đâu, không cần tài khoản.", "Camera pictures only pass through this PC's memory and are gone. Nothing is saved or sent, and there is no account."), "Note"));
        Add(Ui.Row(Say.It("Tự tắt camera khi không thấy tay", "Turn the camera off when no hand is seen"), Ui.Choice(
            [new("0", Say.It("Không tự tắt", "Never")), .. new[] { 1, 2, 5, 10, 30 }.Select(m => new Pick(m.ToString(), Say.It($"Sau {m} phút", m == 1 ? "After 1 minute" : $"After {m} minutes")))],
            S.Privacy.IdleOffEnabled ? new[] { 1, 2, 5, 10, 30 }.MinBy(m => Math.Abs(m - S.Privacy.IdleOffMinutes)).ToString() : "0",
            id => Change(s => { s.Privacy.IdleOffEnabled = id != "0"; if (id != "0") s.Privacy.IdleOffMinutes = int.Parse(id); })), null, 380));
        Add(Ui.Switch(Say.It("Không đụng vào ứng dụng toàn màn hình lạ, như trò chơi", "Stay out of unknown full-screen apps, like games"), S.ExcludeFullscreenUnknown, on => Change(s => s.ExcludeFullscreenUnknown = on)));

        Add(Ui.Text("Windows", "PageTitle"));
        Add(Ui.Switch(Say.It("Mở cùng Windows", "Start with Windows"), S.StartWithWindows, on => Change(s => s.StartWithWindows = on), Say.It("Chỉ nằm ở khay hệ thống, camera vẫn tắt.", "It waits in the tray with the camera off.")));
        Add(Ui.Switch(Say.It("Bấm trái vào hình ở khay là bật tắt luôn", "Left-click the tray picture to switch"), S.Privacy.TrayLeftClickToggles == true, on => Change(s => s.Privacy.TrayLeftClickToggles = on ? true : null), Say.It("Tắt mục này thì bấm trái sẽ mở trình đơn.", "Otherwise a left click opens the menu.")));
        var links = new WrapPanel { Margin = new Thickness(0, 10, 0, 0) };
        links.Children.Add(Ui.Button(Say.It("Đặt lối tắt ngoài màn hình", "Add desktop shortcut"), () =>
        {
            WindowsDeviceAndStartupHelper.TryCreatePerUserShortcuts(Environment.ProcessPath ?? "", includeDesktop: true, out var said);
            _window.Tell(said);
        }));
        links.Children.Add(Ui.Button(Say.It("Gỡ lối tắt và tự mở", "Remove shortcuts and startup"), () =>
        {
            _window.Tell(WindowsDeviceAndStartupHelper.RemovePerUserShortcutsAndRegistrations());
            Change(s => s.StartWithWindows = false, redraw: true);
        }));
        Add(links);

        Add(Ui.Text(Say.It("Nối với trình duyệt", "Connect to the browser"), "PageTitle"));
        Add(Ui.Text(Say.It("Có tiện ích thì tay dừng và phát được đúng thẻ đang có nhạc hoặc video, dù bạn đang ở thẻ khác.", "With the extension, your hand can pause the tab that is playing, even while you are in another tab."), "Note"));
        Add(Ui.Switch(Say.It("Dùng tiện ích trình duyệt", "Use the browser extension"), S.EnableBrowserExtensionBridge == true, on => Change(s => s.EnableBrowserExtensionBridge = on ? true : null)));
        var code = new TextBox { MaxLength = 32 };
        AutomationProperties.SetName(code, Say.It("Mã tiện ích", "Extension ID"));
        var link = new DockPanel();
        var connect = Ui.Button(Say.It("Nối", "Connect"), () =>
        {
            var ok = WindowsDeviceAndStartupHelper.TryRegisterBrowserNativeMessagingHost(_studio.Store.BaseDirectory, Environment.ProcessPath ?? "", code.Text, out var said);
            _window.Tell(said);
            if (ok) Change(s => s.EnableBrowserExtensionBridge = true, redraw: true);
        });
        connect.Margin = new Thickness(8, 0, 0, 0);
        DockPanel.SetDock(connect, Dock.Right);
        link.Children.Add(connect);
        link.Children.Add(code);
        Add(Ui.Row(Say.It("Mã tiện ích", "Extension ID"), link, Say.It("32 chữ cái, xem ở trang tiện ích của trình duyệt.", "32 letters, shown on the browser's extensions page."), 380));

        Add(Ui.Text(Say.It("Cài đặt của bạn", "Your settings"), "PageTitle"));
        var tools = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) };
        tools.Children.Add(Ui.Button(Say.It("Lưu ra tệp", "Save to a file"), Export));
        tools.Children.Add(Ui.Button(Say.It("Lấy lại từ tệp", "Load from a file"), Import));
        tools.Children.Add(Ui.Button(Say.It("Trả danh sách ứng dụng về ban đầu", "Reset the app list"), ResetApps));
        Add(tools);

        Add(Ui.Text(Say.It("Khi có trục trặc", "If something is wrong"), "PageTitle"));
        var help = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) };
        help.Children.Add(Ui.Button(Say.It("Kiểm tra máy", "Check this PC"), Check));
        help.Children.Add(Ui.Button(Say.It("Lưu báo cáo lỗi", "Save a problem report"), Report));
        help.Children.Add(Ui.Button(Say.It("Mở thư mục cài đặt", "Open settings folder"), () =>
        {
            try { Process.Start(new ProcessStartInfo(_studio.Store.BaseDirectory) { UseShellExecute = true }); } catch (Exception ex) { _window.Tell(ex.Message); }
        }));
        Add(help);
        _checked = Ui.Text("", "Note");
        _checked.Visibility = Visibility.Collapsed;
        Add(_checked);

        var version = Assembly.GetExecutingAssembly().GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion.Split('+')[0];
        var bottom = Ui.Text(Say.It($"Motion Control Studio {version}. Miễn phí, mã nguồn mở theo giấy phép MIT.", $"Motion Control Studio {version}. Free and open source under the MIT licence."), "Note");
        bottom.Margin = new Thickness(0, 30, 0, 12);
        Add(bottom);
        Add(new WrapPanel { Children = { Ui.Button(Say.It("Thoát hẳn", "Quit"), () => _ = _studio.ExitAsync()) } });
    }

    private TextBlock _checked = null!;

    private void CatchKey()
    {
        _catching = true;
        _keyButton!.Content = Say.It("Nhấn tổ hợp mới, Esc để thôi", "Press the new keys, Esc to cancel");
        _keyButton.Focus();
    }

    /// <summary>The window passes every key here first; only used while a new shortcut is being chosen.</summary>
    internal async void CaptureKey(KeyEventArgs e)
    {
        if (!_catching)
            return;
        e.Handled = true;
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        if (key == Key.Escape)
        {
            Fill();
            return;
        }
        if (key is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin)
            return;

        var name = key switch
        {
            >= Key.A and <= Key.Z => key.ToString(),
            >= Key.D0 and <= Key.D9 => ((char)('0' + (key - Key.D0))).ToString(),
            >= Key.F1 and <= Key.F12 => $"F{1 + (key - Key.F1)}",
            _ => ""
        };
        var held = Keyboard.Modifiers;
        var next = new HotkeyConfig { Modifiers = [], Key = name };
        if (held.HasFlag(ModifierKeys.Control)) next.Modifiers.Add("Ctrl");
        if (held.HasFlag(ModifierKeys.Alt)) next.Modifiers.Add("Alt");
        if (held.HasFlag(ModifierKeys.Shift)) next.Modifiers.Add("Shift");
        if (held.HasFlag(ModifierKeys.Windows)) next.Modifiers.Add("Win");
        var check = SettingsValidator.ValidateHotkey(next);
        if (!check.IsValid)
        {
            _window.Tell(check.Errors[0]);
            return;
        }
        _catching = false;
        if (!_studio.TryHotkey(next, out var problem))
        {
            _window.Tell(problem ?? Say.It("Không dùng được phím này.", "That shortcut cannot be used."));
            Fill();
            return;
        }
        try
        {
            var settings = S.Clone();
            settings.Hotkey = next;
            await _window.SaveAsync(settings, done: Say.It($"Từ giờ nhấn {next.ToDisplayString()}.", $"From now on, press {next.ToDisplayString()}."));
            Fill();
            _window.Tell();
        }
        catch (Exception ex)
        {
            _window.Tell(ex.Message);
        }
    }

    private void Export()
    {
        var dialog = new SaveFileDialog { Filter = "JSON (*.json)|*.json", FileName = "motion-control.json" };
        if (dialog.ShowDialog(_window) != true)
            return;
        try
        {
            _studio.Store.ExportBundle(dialog.FileName, S, _studio.Profiles);
            _window.Tell(Say.It("Đã lưu cài đặt ra tệp.", "Your settings are saved to the file."));
        }
        catch (Exception ex) { _window.Tell(ex.Message); }
    }

    private async void Import()
    {
        var dialog = new OpenFileDialog { Filter = "JSON (*.json)|*.json" };
        if (dialog.ShowDialog(_window) != true)
            return;
        if (!AskDialog.Ask(_window, Say.It("Thay hết cài đặt hiện tại?", "Replace all current settings?"), Say.It("Cài đặt đang dùng được giữ lại thành một bản dự phòng trong thư mục cài đặt.", "Your current settings are kept as a backup in the settings folder."), Say.It("Thay", "Replace"), Say.It("Thôi", "Cancel")))
            return;
        try
        {
            if (_studio.Controller.CurrentState is not MasterState.Off)
                await _studio.Controller.StopAsync();
            var (settings, profiles) = _studio.Store.ImportBundle(dialog.FileName, isMasterOff: true);
            if (!_studio.TryHotkey(settings.Hotkey, out var problem))
                settings.Hotkey = S.Clone().Hotkey;
            await _window.SaveAsync(settings, profiles);
            _window.Reload(force: true);
            _window.Tell(problem ?? Say.It("Đã lấy lại cài đặt từ tệp.", "Settings loaded from the file."));
        }
        catch (Exception ex) { _window.Tell(Say.It($"Tệp này không dùng được. {ex.Message}", "This file cannot be used. Nothing was changed.")); }
    }

    private async void ResetApps()
    {
        if (!AskDialog.Ask(_window, Say.It("Trả danh sách về ban đầu?", "Reset the app list?"), Say.It("Ứng dụng bạn tự thêm và các động tác đã chỉnh sẽ mất.", "Apps you added and moves you changed will be lost."), Say.It("Trả về", "Reset"), Say.It("Giữ lại", "Keep")))
            return;
        try
        {
            await _window.SaveAsync(profiles: new ProfilesDocument(), done: Say.It("Danh sách đã về ban đầu. Bật lại ứng dụng bạn cần.", "The list is reset. Turn on the apps you need."));
            _window.Reload();
        }
        catch (Exception ex)
        {
            _window.Tell(ex.Message);
        }
    }

    private SelfCheckReport Look4Trouble() => SystemSelfCheckService.RunOfflineHealthCheck(
        _studio.Store.BaseDirectory, _studio.HasHotkey, S.Hotkey.ToDisplayString(), _studio.Cameras().Count, _studio.Screens().Count);

    private void Check()
    {
        var report = Look4Trouble();
        _checked.Text = report.ToSummaryTextVi();
        _checked.Visibility = Visibility.Visible;
        _checked.BringIntoView();
        _window.Tell(report.Items.All(i => i.Passed) ? Say.It("Mọi thứ đều ổn.", "Everything is fine.") : Say.It("Có mục cần xem lại ở dưới.", "Something below needs a look."));
    }

    private void Report()
    {
        var dialog = new SaveFileDialog { Filter = "Text (*.txt)|*.txt", FileName = $"motion-control-{DateTime.Now:yyyyMMdd-HHmm}.txt" };
        if (dialog.ShowDialog(_window) != true)
            return;
        try
        {
            var text = Look4Trouble().ToSummaryTextVi();
            if (_studio.Log is { } log) log.ExportSanitizedDiagnosticReport(dialog.FileName, text);
            else File.WriteAllText(dialog.FileName, text);
            _window.Tell(Say.It("Đã lưu. Trong tệp không có hình hay tên của bạn.", "Saved. The file holds no pictures and no names."));
        }
        catch (Exception ex) { _window.Tell(ex.Message); }
    }
}
