using System.Globalization;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using Microsoft.Win32;
using MotionControl.Core.Contracts;
using MotionControl.Core.Services;

namespace MotionControl.App.Views;

/// <summary>Which apps the hand may touch, and what each move does there. One row per group, opened in place to edit.</summary>
public sealed class AppsPage : UserControl
{
    private static readonly string[] Order = ["presentation", "sofa-video", "media", "browser", "ebook-reader", "creator-photo", "desktop", "obs-safe"];
    private static readonly ActionType[] OwnPoseJobs =
    [
        ActionType.NoAction, ActionType.MediaPlayPause, ActionType.MediaNext, ActionType.MediaPrevious, ActionType.SlideNext, ActionType.SlidePrevious,
        ActionType.VolumeUp, ActionType.VolumeDown, ActionType.RightClick, ActionType.DoubleClick, ActionType.ScrollDown, ActionType.ScrollUp
    ];

    private readonly IStudio _studio;
    private readonly MainWindow _window;
    private readonly StackPanel _rows = new();
    private string? _open;

    public AppsPage(IStudio studio, MainWindow window)
    {
        _studio = studio;
        _window = window;
        var body = new StackPanel { Margin = new Thickness(36, 14, 36, 84) };
        body.Children.Add(Shortcuts());
        body.Children.Add(_rows);
        Content = new ScrollViewer { Content = body, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false };
        Fill();
    }

    private WrapPanel Shortcuts()
    {
        var bar = new WrapPanel { Margin = new Thickness(0, 6, 0, 8) };
        var lead = Ui.Text(Say.It("Bật nhanh cho lúc", "Set me up for"), "Note", 17);
        lead.Margin = new Thickness(0, 0, 12, 8);
        bar.Children.Add(lead);
        foreach (var (key, name) in new[]
        {
            ("presenter", Say.It("thuyết trình", "a talk")), ("sofa", Say.It("nằm xem phim, nghe nhạc", "movies and music")), ("reader", Say.It("đọc web, đọc sách", "reading"))
        })
            bar.Children.Add(Ui.Button(name, async () =>
            {
                try
                {
                    var doc = _studio.Profiles.Clone();
                    var said = BuiltInProfileCatalog.ApplyQuickScenario(doc, key);
                    await _window.SaveAsync(profiles: doc, done: said);
                    Fill();
                }
                catch (Exception ex) { _window.Tell(ex.Message); }
            }));
        return bar;
    }

    public void Fill()
    {
        _rows.Children.Clear();
        var saved = _studio.Profiles.Profiles;
        var ready = BuiltInProfileCatalog.GetAllPresets();
        foreach (var id in Order.Concat(saved.Select(p => p.Id).Where(id => id != "safe" && !Order.Contains(id))))
        {
            var profile = saved.FirstOrDefault(p => p.Id == id) ?? ready.First(p => p.Id == id).Factory();
            if (saved.All(p => p.Id != id))
                profile.Enabled = false;
            _rows.Children.Add(Ui.Line());
            _rows.Children.Add(Row(profile));
        }
        _rows.Children.Add(Ui.Line());

        var add = Ui.Button(Say.It("Thêm ứng dụng khác", "Add another app"), () => { });
        add.Click += (_, _) => AddMenu(add);
        add.Margin = new Thickness(0, 20, 8, 0);
        var load = Ui.Button(Say.It("Nạp tệp được gửi", "Open a shared file"), LoadShared, "QuietButton");
        load.Margin = new Thickness(0, 20, 0, 0);
        _rows.Children.Add(new WrapPanel { Children = { add, load } });
    }

    private FrameworkElement Row(AppProfile profile)
    {
        var name = BuiltInProfileCatalog.DisplayName(profile);
        var open = _open == profile.Id;
        var grid = new Grid { MinHeight = 74, Margin = new Thickness(0, 8, 0, 8) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star), MinWidth = 180 });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.35, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 18, 0) };
        words.Children.Add(Ui.Text(name, size: 20, bold: true));
        words.Children.Add(Ui.Text(AppNames(profile), "Note", 15));
        grid.Children.Add(words);

        var does = new WrapPanel { VerticalAlignment = VerticalAlignment.Center, Opacity = profile.Enabled ? 1 : 0.62 };
        foreach (var (pose, text) in Summary(profile))
            does.Children.Add(new StackPanel
            {
                Orientation = Orientation.Horizontal, Margin = new Thickness(0, 2, 16, 2),
                Children = { Ui.Hand(pose, 32), new TextBlock { Text = text, FontSize = 16, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(5, 0, 0, 0) } }
            });
        Grid.SetColumn(does, 1);
        grid.Children.Add(does);

        var edit = Ui.Button(open ? Say.It("Xong", "Done") : Say.It("Chỉnh", "Edit"), () => { _open = open ? null : profile.Id; Fill(); }, "QuietButton");
        edit.Margin = new Thickness(8, 0, 4, 0);
        AutomationProperties.SetName(edit, $"{(open ? Say.It("Xong", "Done") : Say.It("Chỉnh", "Edit"))} {name}");
        Grid.SetColumn(edit, 2);
        grid.Children.Add(edit);

        var on = Ui.Switch("", profile.Enabled, async value =>
        {
            try
            {
                var doc = _studio.Profiles.Clone();
                BuiltInProfileCatalog.SetEnabled(doc, profile.Id, value);
                await _window.SaveAsync(profiles: doc);
                Fill();
            }
            catch (Exception ex) { _window.Tell(ex.Message); }
        });
        AutomationProperties.SetName(on, name);
        Grid.SetColumn(on, 3);
        grid.Children.Add(on);

        if (!open)
            return grid;
        return new StackPanel { Children = { grid, Editor(profile) } };
    }

    private static string AppNames(AppProfile profile)
    {
        var preset = BuiltInProfileCatalog.GetAllPresets().FirstOrDefault(p => p.Id == profile.Id);
        var standard = ProfilesDocument.CreateDefaultProfiles().FirstOrDefault(p => p.Id == profile.Id);
        if (preset is not null && (profile.ProcessNames.SequenceEqual(preset.Factory().ProcessNames) || standard is not null && profile.ProcessNames.SequenceEqual(standard.ProcessNames)))
            return preset.Id == "desktop" ? Say.It(preset.SummaryVi, "Desktop, File Explorer") : preset.SummaryVi;
        return string.Join(", ", profile.ProcessNames.Select(n => Path.GetFileNameWithoutExtension(n)));
    }

    private static IEnumerable<(HandPose, string)> Summary(AppProfile p)
    {
        ActionType? Job(string move) => p.Actions.TryGetValue(move, out var b) && b.Primary != ActionType.NoAction ? b.Primary : null;
        if (Job("swipeRight") is { } right)
            yield return (HandPose.Open, right == ActionType.MediaNext ? Say.It("vẫy đổi bài", "wave to change song") : Say.It("vẫy đổi trang", "wave to change page"));
        if (Job("point") is not null)
            yield return (HandPose.Point, Say.It("di chuột", "move the pointer"));
        else if (p.PresentationPointerMode == "spotlight")
            yield return (HandPose.Point, Say.It("rọi đèn", "spotlight"));
        else if (p.PresentationPointerMode == "laser" || p.EnablePresentationLaser == true)
            yield return (HandPose.Point, Say.It("chỉ chấm đỏ", "red dot"));
        if (Job("pinch") is { } pinch)
            yield return (HandPose.Pinch, MasterController.FormatActionNameVi(pinch).ToLower(CultureInfo.CurrentCulture));
        if (Job("twoFingerScroll") is not null)
            yield return (HandPose.TwoFingers, Say.It("cuộn", "scroll"));
        if (Job("victoryHold") is { } v)
            yield return (HandPose.Victory, MasterController.FormatActionNameVi(v).ToLower(CultureInfo.CurrentCulture));
        if (Job("palmHoldMedia") is { } palm)
            yield return (HandPose.FourFingers, MasterController.FormatActionNameVi(palm).ToLower(CultureInfo.CurrentCulture));
        if (Job("thumbUp") is { } up)
            yield return (HandPose.ThumbUp, up == ActionType.VolumeUp ? Say.It("to nhỏ tiếng", "volume") : MasterController.FormatActionNameVi(up).ToLower(CultureInfo.CurrentCulture));
    }

    private FrameworkElement Editor(AppProfile shown)
    {
        var panel = new StackPanel { Margin = new Thickness(0, 4, 0, 22) };

        async void Change(Action<AppProfile> change, bool redraw = false)
        {
            try
            {
                var doc = _studio.Profiles.Clone();
                var target = doc.Profiles.FirstOrDefault(p => p.Id == shown.Id);
                if (target is null)
                {
                    BuiltInProfileCatalog.UpsertPreset(doc, shown.Id, enableImmediately: false);
                    target = doc.Profiles.First(p => p.Id == shown.Id);
                }
                change(target);
                var check = SettingsValidator.ValidateProfiles(doc);
                if (!check.IsValid)
                {
                    _window.Tell(string.Join(" ", check.Errors));
                    Fill();
                    return;
                }
                await _window.SaveAsync(profiles: doc);
                if (redraw)
                    Fill();
            }
            catch (Exception ex)
            {
                _window.Tell(ex.Message);
            }
        }

        foreach (var (move, pose, jobs) in Ui.Moves)
        {
            if (move == "palmHoldMedia" && shown.BrowserMediaEnabled != true)
                continue;
            var now = shown.Actions.TryGetValue(move, out var bind) ? bind.Primary : ActionType.NoAction;
            var choice = Ui.Choice([.. jobs.Select(j => new Pick(j.ToString(), Ui.JobName(move, j)))], now.ToString(), id => Change(p =>
            {
                var job = Enum.Parse<ActionType>(id);
                if (job == ActionType.NoAction)
                    p.Actions.Remove(move);
                else
                    p.Actions[move] = move == "twoFingerScroll" ? ProfileActionBinding.Pair(ActionType.ScrollUp, ActionType.ScrollDown) : ProfileActionBinding.Single(job);
                // Two fingers and the V sign look the same to the camera, so the newest choice wins.
                if (job != ActionType.NoAction && move is "twoFingerScroll" or "victoryHold")
                    p.Actions.Remove(move == "victoryHold" ? "twoFingerScroll" : "victoryHold");
                if (move == "point" && job != ActionType.NoAction)
                    (p.PresentationPointerMode, p.EnablePresentationLaser) = (null, null);
            }, redraw: true));
            panel.Children.Add(HandRow(pose, Ui.MoveName(move), choice));
        }

        foreach (var own in _studio.Settings.CustomPoses ?? [])
        {
            var now = shown.CustomPoseActions is { } map && map.TryGetValue(own.Id, out var job) ? job : ActionType.NoAction;
            panel.Children.Add(HandRow(null, own.Name, Ui.Choice([.. OwnPoseJobs.Select(j => new Pick(j.ToString(), MasterController.FormatActionNameVi(j)))], now.ToString(), id => Change(p =>
            {
                var next = p.CustomPoseActions ?? [];
                next.Remove(own.Id);
                if (id != nameof(ActionType.NoAction))
                    next[own.Id] = Enum.Parse<ActionType>(id);
                p.CustomPoseActions = next.Count > 0 ? next : null;
            }))));
        }

        if (!shown.Actions.ContainsKey("point"))
        {
            var mode = shown.PresentationPointerMode ?? (shown.EnablePresentationLaser == true ? "laser" : "none");
            panel.Children.Add(Ui.Row(Say.It("Khi trỏ thì hiện", "When I point, show"), Ui.Choice(
            [
                new("none", Say.It("Không hiện gì", "Nothing")), new("laser", Say.It("Chấm đỏ", "A red dot")), new("spotlight", Say.It("Đèn rọi, xung quanh tối lại", "A spotlight, the rest goes dim"))
            ], mode, id => Change(p =>
            {
                p.PresentationPointerMode = id == "none" ? null : id;
                p.EnablePresentationLaser = id == "laser" ? true : null;
            }, redraw: true))));
        }
        if (shown.Id == "browser")
            panel.Children.Add(Ui.Switch(Say.It("Điều khiển cả nhạc và video trong trình duyệt", "Also control music and video in the browser"), shown.BrowserMediaEnabled == true,
                on => Change(p => p.SetBrowserMediaOptIn(on), redraw: true)));
        if (shown.Actions.ContainsKey("pinch"))
            panel.Children.Add(Ui.Switch(Say.It("Chụm lâu để kéo", "Hold the pinch to drag"), shown.AllowSafeTimedDrag == true,
                on => Change(p => p.AllowSafeTimedDrag = on ? true : null), Say.It("Tự thả sau 8 giây hoặc khi không thấy tay nữa.", "It lets go after 8 seconds or when your hand is gone.")));
        panel.Children.Add(Ui.Switch(Say.It("Hai tay chụm rồi kéo ra để phóng to", "Pinch with both hands and pull apart to zoom"), shown.AllowTwoHandZoom == true, async on =>
        {
            try
            {
                var doc = _studio.Profiles.Clone();
                if (doc.Profiles.FirstOrDefault(p => p.Id == shown.Id) is not { } target)
                    return;
                target.AllowTwoHandZoom = on ? true : null;
                var settings = _studio.Settings.Clone();
                if (on)
                    settings.EnableTwoHandGestures = true;
                await _window.SaveAsync(settings, doc);
            }
            catch (Exception ex) { _window.Tell(ex.Message); }
        }));

        var title = new TextBox { Text = BuiltInProfileCatalog.DisplayName(shown), MaxLength = 40 };
        title.LostKeyboardFocus += (_, _) =>
        {
            if (title.Text.Trim() is { Length: > 0 } text && text != BuiltInProfileCatalog.DisplayName(shown))
                Change(p => p.Name = text, redraw: true);
        };
        panel.Children.Add(Ui.Row(Say.It("Tên", "Name"), title));

        var files = new TextBox { Text = string.Join(", ", shown.ProcessNames) };
        void SaveFiles(string text)
        {
            var names = text.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select(n => n.Contains('.') ? n : n + ".exe").Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            if (!names.SequenceEqual(shown.ProcessNames))
                Change(p => p.ProcessNames = names, redraw: true);
        }
        files.LostKeyboardFocus += (_, _) => SaveFiles(files.Text);
        panel.Children.Add(Ui.Row(Say.It("Dùng với", "Works with"), files, Say.It("Tên tệp của ứng dụng, cách nhau bằng dấu phẩy.", "The apps' file names, separated by commas."), 420));

        var tools = new WrapPanel { Margin = new Thickness(0, 14, 0, 0) };
        var pick = Ui.Button(Say.It("Thêm ứng dụng đang mở", "Add an app that is open"), () => { });
        pick.Click += (_, _) => RunningMenu(pick, exe => SaveFiles(string.Join(", ", shown.ProcessNames.Append(exe))));
        tools.Children.Add(pick);
        if (BuiltInProfileCatalog.GetAllPresets().Any(p => p.Id == shown.Id))
            tools.Children.Add(Ui.Button(Say.It("Về như ban đầu", "Reset"), async () =>
            {
                try
                {
                    var doc = _studio.Profiles.Clone();
                    BuiltInProfileCatalog.UpsertPreset(doc, shown.Id, shown.Enabled);
                    await _window.SaveAsync(profiles: doc);
                    Fill();
                }
                catch (Exception ex) { _window.Tell(ex.Message); }
            }));
        tools.Children.Add(Ui.Button(Say.It("Làm thêm một bản", "Duplicate"), () => Copy(shown)));
        tools.Children.Add(Ui.Button(Say.It("Lưu ra tệp để gửi", "Save a file to share"), () => Share(shown)));
        if (!Order.Contains(shown.Id))
            tools.Children.Add(Ui.Button(Say.It("Bỏ khỏi danh sách", "Remove"), async () =>
            {
                if (!AskDialog.Ask(_window, Say.It($"Bỏ \"{shown.Name}\"?", $"Remove \"{shown.Name}\"?"), Say.It("Các động tác bạn chọn cho ứng dụng này cũng mất.", "The moves you chose for it go too."), Say.It("Bỏ", "Remove"), Say.It("Giữ lại", "Keep")))
                    return;
                try
                {
                    var doc = _studio.Profiles.Clone();
                    doc.Profiles.RemoveAll(p => p.Id == shown.Id);
                    _open = null;
                    await _window.SaveAsync(profiles: doc);
                    Fill();
                }
                catch (Exception ex) { _window.Tell(ex.Message); }
            }));
        panel.Children.Add(tools);
        return panel;
    }

    private static Grid HandRow(HandPose? pose, string name, ComboBox choice)
    {
        var row = Ui.Row(name, choice);
        AutomationProperties.SetName(choice, name);
        if (pose is not { } p)
            return row;
        var words = (StackPanel)row.Children[0];
        var text = (UIElement)words.Children[0];
        words.Children.Clear();
        words.Orientation = Orientation.Horizontal;
        words.Children.Add(Ui.Hand(p, 34));
        words.Children.Add(text);
        ((FrameworkElement)text).Margin = new Thickness(12, 0, 0, 0);
        return row;
    }

    private void AddMenu(Button at) => RunningMenu(at, async exe =>
    {
        try
        {
            var doc = _studio.Profiles.Clone();
            var name = Path.GetFileNameWithoutExtension(exe);
            doc.Profiles.Add(new AppProfile
            {
                Id = FreeId(doc, name), Name = char.ToUpper(name[0], CultureInfo.CurrentCulture) + name[1..], Enabled = true, ProcessNames = [exe],
                Actions = new Dictionary<string, ProfileActionBinding>(StringComparer.Ordinal) { ["twoFingerScroll"] = ProfileActionBinding.Pair(ActionType.ScrollUp, ActionType.ScrollDown) }
            });
            await SaveNew(doc);
        }
        catch (Exception ex) { _window.Tell(ex.Message); }
    });

    private void RunningMenu(Button at, Action<string> chosen)
    {
        var menu = new ContextMenu { PlacementTarget = at, Placement = PlacementMode.Bottom };
        var apps = _studio.RunningApps();
        foreach (var exe in apps)
        {
            var item = new MenuItem { Header = Path.GetFileNameWithoutExtension(exe) };
            item.Click += (_, _) => chosen(exe);
            menu.Items.Add(item);
        }
        if (apps.Count == 0)
            menu.Items.Add(new MenuItem { Header = Say.It("Mở ứng dụng đó lên trước rồi quay lại đây.", "Open that app first, then come back here.") });
        menu.IsOpen = true;
    }

    private static string FreeId(ProfilesDocument doc, string name)
    {
        var plain = new string([.. name.Normalize(NormalizationForm.FormD).ToLowerInvariant().Where(c => c is >= 'a' and <= 'z' or >= '0' and <= '9')]);
        var root = "my-" + (plain.Length == 0 ? "app" : plain[..Math.Min(16, plain.Length)]);
        var id = root;
        for (var n = 2; doc.Profiles.Any(p => p.Id == id); n++)
            id = $"{root}-{n}";
        return id;
    }

    private async Task SaveNew(ProfilesDocument doc)
    {
        var check = SettingsValidator.ValidateProfiles(doc);
        if (!check.IsValid)
        {
            _window.Tell(string.Join(" ", check.Errors));
            return;
        }
        _open = doc.Profiles[^1].Id;
        await _window.SaveAsync(profiles: doc);
        Fill();
        if (_rows.Children.Count > 2)
            _ = Dispatcher.InvokeAsync(() => ((FrameworkElement)_rows.Children[^3]).BringIntoView());
    }

    private async void Copy(AppProfile source)
    {
        try
        {
            var doc = _studio.Profiles.Clone();
            var copy = JsonSerializer.Deserialize<AppProfile>(JsonSerializer.Serialize(source, SettingsJsonContext.DefaultOptions), SettingsJsonContext.DefaultOptions)!;
            copy.Id = FreeId(doc, source.Id);
            copy.Name = Say.It($"{BuiltInProfileCatalog.DisplayName(source)}, bản hai", $"{BuiltInProfileCatalog.DisplayName(source)}, copy");
            copy.Enabled = false;
            if (copy.BrowserMediaEnabled is not null)
                copy.SetBrowserMediaOptIn(false);
            copy.BrowserMediaEnabled = null;
            doc.Profiles.Add(copy);
            await SaveNew(doc);
        }
        catch (Exception ex)
        {
            _window.Tell(ex.Message);
        }
    }

    private void Share(AppProfile profile)
    {
        var dialog = new SaveFileDialog { Filter = "Motion Control (*.mcsprofile)|*.mcsprofile", FileName = profile.Id + ".mcsprofile" };
        if (dialog.ShowDialog(_window) != true)
            return;
        try
        {
            _studio.Store.ExportSingleProfilePack(dialog.FileName, profile);
            _window.Tell(Say.It("Đã lưu. Người nhận bấm \"Nạp tệp được gửi\" để dùng.", "Saved. The other person opens it with \"Open a shared file\"."));
        }
        catch (Exception ex)
        {
            _window.Tell(ex.Message);
        }
    }

    private async void LoadShared()
    {
        var dialog = new OpenFileDialog { Filter = "Motion Control (*.mcsprofile)|*.mcsprofile" };
        if (dialog.ShowDialog(_window) != true)
            return;
        try
        {
            if (_studio.Controller.CurrentState is not MasterState.Off)
                await _studio.Controller.StopAsync();
            var arrived = _studio.Store.ImportSingleProfilePack(dialog.FileName, isMasterOff: true);
            var doc = _studio.Profiles.Clone();
            var at = doc.Profiles.FindIndex(p => p.Id == arrived.Id);
            if (at >= 0)
            {
                if (!AskDialog.Ask(_window, Say.It($"Thay \"{BuiltInProfileCatalog.DisplayName(doc.Profiles[at])}\"?", $"Replace \"{BuiltInProfileCatalog.DisplayName(doc.Profiles[at])}\"?"),
                    Say.It("Bạn đang có sẵn mục này. Tệp vừa mở sẽ thay các động tác bạn đã chọn.", "You already have this one. The file will replace the moves you chose."), Say.It("Thay", "Replace"), Say.It("Giữ của tôi", "Keep mine")))
                    return;
                doc.Profiles[at] = arrived;
            }
            else
                doc.Profiles.Add(arrived);
            _open = arrived.Id;
            await _window.SaveAsync(profiles: doc);
            Fill();
        }
        catch (Exception ex)
        {
            _window.Tell(ex.Message);
        }
    }
}
