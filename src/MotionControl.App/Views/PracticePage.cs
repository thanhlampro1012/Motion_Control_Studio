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

/// <summary>
/// Learning by copying a shadow, and the firefly game. Works with the mouse alone (camera off) or with a real hand;
/// either way nothing on the PC is controlled from here.
/// </summary>
public sealed class PracticePage : UserControl, IWallGuest
{
    private readonly IStudio _studio;
    private readonly MainWindow _window;
    private readonly DispatcherTimer _tick;
    private readonly EventHandler _onTick;
    private readonly MouseEventHandler _onWallMouseMove;
    private readonly MouseEventHandler _onWallMouseLeave;
    private readonly MouseButtonEventHandler _onWallMouseLeftButtonDown;
    private readonly MouseButtonEventHandler _onWallMouseLeftButtonUp;
    private readonly MouseEventHandler _onWallLostMouseCapture;
    private readonly KeyEventHandler _onWallKeyDown;
    private readonly KeyEventHandler _onWallKeyUp;
    private readonly WrapPanel _strip = new() { Margin = new Thickness(30, 16, 24, 24), HorizontalAlignment = HorizontalAlignment.Left };
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private double _lastMs;
    private Lesson _lesson;
    private bool _camera, _entered, _pressed, _hovering, _armed, _detached;
    private int _cameraEpoch;
    private double _nextAt = -1, _morph;
    private HandPose _from = HandPose.Open, _to = HandPose.Open;
    private Point _mouse = new(0.5, 0.5);
    private string? _praise, _tip;
    private Grip? _grip;
    private FireflyGame? _game;
    private bool _gameOver, _newBest;
    private int _bestBefore;

    public PracticePage(IStudio studio, MainWindow window)
    {
        _studio = studio;
        _window = window;
        _lesson = Lessons.All.FirstOrDefault(l => !Learned.Contains(l.Id)) ?? Lessons.All[0];
        _tick = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(33) };
        _onTick = (_, _) => Tick();
        _tick.Tick += _onTick;

        var wall = window.TheWall;
        _onWallMouseMove = (_, e) =>
        {
            if (!_entered || _camera) return;
            _hovering = true;
            _mouse = Limit(wall.ToPicture(e.GetPosition(wall)));
        };
        _onWallMouseLeave = (_, _) => _hovering = _entered && wall.IsKeyboardFocused;
        _onWallMouseLeftButtonDown = (_, _) =>
        {
            if (!_entered || _camera) return;
            wall.Focus();
            wall.CaptureMouse();
            _pressed = true;
        };
        _onWallMouseLeftButtonUp = (_, _) => { _pressed = false; wall.ReleaseMouseCapture(); };
        _onWallLostMouseCapture = (_, _) => _pressed = false;
        _onWallKeyDown = (_, e) => Keys(e, down: true);
        _onWallKeyUp = (_, e) => Keys(e, down: false);

        wall.MouseMove += _onWallMouseMove;
        wall.MouseLeave += _onWallMouseLeave;
        wall.MouseLeftButtonDown += _onWallMouseLeftButtonDown;
        wall.MouseLeftButtonUp += _onWallMouseLeftButtonUp;
        wall.LostMouseCapture += _onWallLostMouseCapture;
        wall.KeyDown += _onWallKeyDown;
        wall.KeyUp += _onWallKeyUp;

        Content = new ScrollViewer
        {
            Content = _strip, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false
        };
        Fill();
    }

    private List<string> Learned => _studio.Settings.Practice?.Learned ?? [];
    private int Best => _studio.Settings.Practice?.BestFireflies ?? 0;

    private void Fill()
    {
        _strip.Children.Clear();
        foreach (var lesson in Lessons.All)
        {
            var known = Learned.Contains(lesson.Id);
            var chosen = _game is null && lesson == _lesson;
            var picture = new HandPicture { Pose = lesson.Pose, Width = 58, Height = 58, HasEye = known, LeftHand = _studio.Settings.PreferredHand == "left" };
            if (known)
                (picture.Lamp, picture.Ink) = (Look.LampBrush, Look.InkBrush);
            else
            {
                picture.SetResourceReference(HandPicture.LampProperty, "FieldBrush");
                picture.SetResourceReference(HandPicture.InkProperty, "MutedBrush");
            }
            var face = new StackPanel { Width = 86 };
            var ring = new Border { Child = picture, CornerRadius = new CornerRadius(36), BorderThickness = new Thickness(3), Padding = new Thickness(2), HorizontalAlignment = HorizontalAlignment.Center };
            if (chosen)
                ring.SetResourceReference(Border.BorderBrushProperty, "SwitchOnBrush");
            else
                ring.BorderBrush = Brushes.Transparent;
            face.Children.Add(ring);
            face.Children.Add(new TextBlock { Text = lesson.Name(), FontSize = 15, TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap, FontWeight = chosen ? FontWeights.Bold : FontWeights.Normal, Margin = new Thickness(0, 3, 0, 0) });
            var button = Ui.Button("", () => Choose(lesson), "QuietButton");
            button.Content = face;
            button.Padding = new Thickness(2, 4, 2, 6);
            button.Margin = new Thickness(0, 0, 2, 0);
            button.VerticalAlignment = VerticalAlignment.Top;
            AutomationProperties.SetName(button, known ? Say.It($"{lesson.Name()}, đã thuộc", $"{lesson.Name()}, learned") : lesson.Name());
            _strip.Children.Add(button);
        }

        var play = new StackPanel { Margin = new Thickness(16, 6, 0, 0), VerticalAlignment = VerticalAlignment.Top };
        play.Children.Add(Ui.Button(Say.It("Bắt đom đóm", "Catch fireflies"), StartGame, "SolidButton"));
        play.Children.Add(Ui.Text(Best > 0 ? Say.It($"Nhiều nhất: {Best} con", $"Best: {Best}") : Say.It("Chơi 30 giây cho quen tay", "30 seconds to warm up"), "Note", 15));
        _strip.Children.Add(play);
    }

    public void Enter()
    {
        _entered = true;
        _window.TheWall.LampX = 0.68;
        _window.TheWall.Zoom = 1;
        _window.TheWall.Cursor = _camera ? null : Cursors.None;
        _lastMs = _clock.Elapsed.TotalMilliseconds;
        _tick.Start();
        Restart();
    }

    public void Leave()
    {
        if (!_entered)
            return;
        _entered = false;
        _cameraEpoch++;
        _tick.Stop();
        _game = null;
        _pressed = false;
        var wall = _window.TheWall;
        (wall.LampX, wall.Zoom, wall.Cursor, wall.Game, wall.Ghost, wall.Animal, wall.Hold) = (0.70, 1.15, null, null, null, null, 0);
        wall.ShowHand([], true);
        if (_camera)
        {
            _camera = false;
            if (_studio.Controller.CurrentState is MasterState.Calibrating or MasterState.Starting)
                _ = StopCameraSafelyAsync();
        }
    }

    public void Detach()
    {
        if (_detached)
            return;
        _detached = true;
        Leave();
        _tick.Stop();
        _tick.Tick -= _onTick;
        var wall = _window.TheWall;
        wall.MouseMove -= _onWallMouseMove;
        wall.MouseLeave -= _onWallMouseLeave;
        wall.MouseLeftButtonDown -= _onWallMouseLeftButtonDown;
        wall.MouseLeftButtonUp -= _onWallMouseLeftButtonUp;
        wall.LostMouseCapture -= _onWallLostMouseCapture;
        wall.KeyDown -= _onWallKeyDown;
        wall.KeyUp -= _onWallKeyUp;
    }

    private async Task StopCameraSafelyAsync()
    {
        try
        {
            await _studio.Controller.StopAsync();
        }
        catch (Exception ex)
        {
            _window.Tell(ex.Message);
        }
    }

    private void Choose(Lesson lesson)
    {
        _lesson = lesson;
        _game = null;
        _gameOver = false;
        Restart();
        Fill();
    }

    private void Restart()
    {
        _praise = _tip = null;
        _nextAt = -1;
        _armed = false;
        _studio.Controller.SetCoachPracticeProfile(_lesson.PracticeProfile);
        _studio.Controller.ResetCoachSandbox();
        _window.Tell();
    }

    private async void UseCamera()
    {
        var epoch = ++_cameraEpoch;
        _camera = true;
        _window.TheWall.Cursor = null;
        _window.TheWall.ShowHand([], true);
        Restart();
        try
        {
            await _studio.Controller.StartCalibrationAsync();
            if (!_entered || !_camera || _detached)
            {
                if (_studio.Controller.CurrentState is MasterState.Calibrating or MasterState.Starting)
                    await _studio.Controller.StopAsync();
            }
        }
        catch (Exception ex)
        {
            if (epoch == _cameraEpoch)
            {
                _camera = false;
                _window.Tell(Say.It($"Chưa mở được camera tập: {ex.Message}", $"Could not open practice camera: {ex.Message}"));
            }
        }
    }

    private async void UseMouse()
    {
        _cameraEpoch++;
        _camera = false;
        _window.TheWall.Cursor = Cursors.None;
        _window.TheWall.ShowHand([], true);
        try
        {
            if (_studio.Controller.CurrentState is not MasterState.Off)
                await _studio.Controller.StopAsync();
        }
        catch (Exception ex)
        {
            _window.Tell(ex.Message);
        }
        Restart();
    }

    private void StartGame()
    {
        _bestBefore = Best;
        _game = new FireflyGame();
        _gameOver = _newBest = false;
        _grip = null;
        _window.TheWall.Focus();
        Fill();
        _window.Tell();
    }

    public WallText? Describe(MasterStatusSnapshot now)
    {
        // Real control is running: leave the wall alone and offer the way in.
        if (now.State == MasterState.On)
        {
            _window.TheWall.IsLit = true;
            _window.TheWall.Ghost = null;
            return new(Say.It("Tay đang điều khiển máy", "Your hand is in control"), Say.It("Tạm dừng rồi hãy tập, để khỏi bấm nhầm.", "Pause it first, so practice does not click anything."),
                Say.It("Tạm dừng để tập", "Pause and practise"), UseMouse);
        }
        if (now.State is MasterState.Stopping or MasterState.Error || now.State == MasterState.Starting && !_camera)
            return null;

        var wall = _window.TheWall;
        wall.IsLit = !_camera || now.State == MasterState.Calibrating;
        wall.Game = _game;
        wall.Refresh();
        if (_camera && now.State == MasterState.Starting)
            return null;

        var (other, switchTo) = _camera
            ? (Say.It("Tắt camera, dùng chuột", "Camera off, use the mouse"), (Action)UseMouse)
            : (Say.It("Dùng tay thật", "Use my real hand"), UseCamera);

        if (_game is { } game)
        {
            wall.Ghost = null;
            if (_gameOver)
            {
                var line = _newBest ? Say.It("Chưa lần nào nhiều như thế này.", "That is your best yet.") : Say.It($"Nhiều nhất là {Best} con.", $"Your best is {Best}.");
                return new(game.Caught == 0 ? Say.It("Đom đóm bay hết rồi", "They all got away") : Say.It($"Bắt được {game.Caught} con", $"You caught {game.Caught}"), line,
                    Say.It("Chơi lại", "Play again"), StartGame, Say.It("Về bài tập", "Back to lessons"), () => Choose(_lesson));
            }
            return new(Say.It($"{game.Caught} con", $"{game.Caught} caught"),
                (_camera ? Say.It("Đưa tay tới con đom đóm rồi chụm hoặc nắm lại.", "Reach for a firefly, then pinch or make a fist.") : Say.It("Rê chuột tới con đom đóm rồi bấm.", "Move to a firefly and click."))
                + "\n" + Say.It($"Còn {Math.Ceiling(game.Left)} giây.", $"{Math.Ceiling(game.Left)} seconds left."),
                null, null, Say.It("Thôi chơi", "Stop"), () => Choose(_lesson));
        }

        wall.Ghost = _praise is null ? _lesson.Pose : null;
        wall.GhostAt = _lesson.Id switch { "swipe" => new Point(0.34, 0.56), _ => new Point(0.5, 0.56) };
        if (_praise is not null)
            return new(_praise, Say.It($"{_lesson.Name()} dùng để {_lesson.Does()}.", $"{_lesson.Name()}: {_lesson.Does()}."), other, switchTo);

        if (_camera && now.Substatus == TrackingSubstatus.NoHand)
            return new(_lesson.Name(), Say.It("Chưa thấy tay. Đưa tay vào trước camera.", "No hand yet. Hold one up to the camera."), other, switchTo, Hint: Quiet());
        var how = _lesson.How();
        if (!_camera)
            how = _lesson.Id switch
            {
                "open" => Say.It("Rê chuột lên vùng sáng, để yên một chút. Động tác nào cũng bắt đầu từ bàn tay xòe.", "Move the mouse into the light and keep still. Every move starts with an open palm."),
                "swipe" => Say.It("Để chuột yên một nhịp, rồi quẹt nhanh sang phải hoặc sang trái.", "Keep the mouse still for a beat, then flick it quickly to the right or left."),
                "scroll" => Say.It("Giữ nút chuột để giơ hai ngón, rồi đưa lên hoặc xuống.", "Hold the mouse button to raise two fingers, then move up or down."),
                "point" => Say.It("Giữ nút chuột để chìa ngón trỏ.", "Hold the mouse button to point."),
                "pinch" => Say.It("Để yên cho tay chìa ngón trỏ, rồi bấm chuột để chụm.", "Keep still until the finger points, then click to pinch."),
                _ => Say.It("Để yên một nhịp, rồi giữ nút chuột cho bóng khớp với mẫu.", "Keep still for a beat, then hold the mouse button until the shadow matches.")
            };
        return new(_lesson.Name(), _tip is { Length: > 0 } tip && _camera ? how + "\n" + tip : how, other, switchTo, Hint: Quiet());
    }

    private string Quiet() => _camera
        ? Say.It("Đang tập nên tay chưa điều khiển gì trên máy.", "Practice only: nothing on your PC is controlled.")
        : Say.It("Camera vẫn tắt. Chuột đang thay cho bàn tay.", "The camera is still off. The mouse stands in for your hand.");

    public void OnHand(HandSighting hand)
    {
        if (_camera)
            _grip = Grip.TryRead(hand.Points, hand.Mirror, out var g) ? g : null;
    }

    public void OnDecision(GestureFsmDecision decision)
    {
        if (_camera && _game is null)
            Judge(decision);
    }

    private void Tick()
    {
        var now = _clock.Elapsed.TotalMilliseconds;
        var dt = Math.Clamp((now - _lastMs) / 1000, 0, 0.2);
        _lastMs = now;
        var state = _studio.Controller.CurrentState;
        if (state is MasterState.On)
            return;

        if (!_camera)
            MouseHand(dt);

        if (_game is { } game && !_gameOver && (!_camera || state == MasterState.Calibrating))
        {
            var before = Math.Ceiling(game.Left);
            var caught = game.Step(dt, _grip);
            if (caught is not null)
                _window.TheWall.Cheer(new Point(caught.X, caught.Y));
            if (game.IsOver)
                Finish(game);
            else if (caught is not null || Math.Ceiling(game.Left) != before)
                _window.Tell();
            _window.TheWall.Refresh();
        }

        if (_nextAt > 0 && now >= _nextAt)
        {
            _nextAt = -1;
            var next = Lessons.All.FirstOrDefault(l => !Learned.Contains(l.Id));
            if (next is not null)
                Choose(next);
            else
                Restart();
        }
    }

    private void MouseHand(double dt)
    {
        var wall = _window.TheWall;
        if (!_hovering)
        {
            _grip = null;
            wall.ShowHand([], true);
            return;
        }

        var playing = _game is not null;
        var rest = playing || _lesson.Id == "pinch" && _armed ? HandPose.Point : HandPose.Open;
        var want = !_pressed ? rest : playing ? HandPose.Pinch : _lesson.Id is "swipe" or "open" ? HandPose.Open : _lesson.Pose;
        if (want != _to)
            (_from, _to, _morph) = (_to, want, 0);
        _morph = Math.Min(1, _morph + dt / 0.11);

        // The fingertip sits where the mouse is when pointing; otherwise the palm does.
        const double size = 0.24;
        var left = wall.LeftHand;
        var tip = _to is HandPose.Point or HandPose.Pinch && (_from is HandPose.Point or HandPose.Pinch || playing);
        var (x, y) = (_mouse.X, _mouse.Y);
        if (tip)
        {
            var at = HandPoses.Shape(HandPose.Pinch)[8];
            (x, y) = (x - (left ? -at.X : at.X) * size / HandPoses.CameraAspect * 0.8, y - (at.Y + 0.62) * size);
        }
        var points = HandPoses.PlaceBlend(_from, _to, _morph, x, y, size, _studio.Settings.Mirror, left);
        wall.ShowHand(points, _studio.Settings.Mirror);
        wall.Animal = _morph > 0.6 ? _to : null;
        _grip = new Grip(_mouse.X, _mouse.Y, playing && _pressed);
        if (!playing)
            Judge(_studio.Controller.StepSyntheticCoachDemo(points, _lesson.PracticeProfile));
    }

    private void Judge(GestureFsmDecision d)
    {
        var wall = _window.TheWall;
        _armed = d.IsArmed;
        wall.Hold = _praise is null ? d.HoldProgress : 0;
        if (_camera)
            wall.Animal = d.ActiveCandidate switch { GestureId.VictoryHold => HandPose.Victory, GestureId.Pinch => HandPose.Pinch, _ => null };
        if (_praise is not null)
            return;

        if (!Lessons.IsDone(_lesson.Id, d))
        {
            if (_camera && d.DiagnosticReasonVi != _tip)
            {
                _tip = d.DiagnosticReasonVi;
                _window.Tell();
            }
            return;
        }

        wall.Cheer();
        var fresh = !Learned.Contains(_lesson.Id);
        _praise = _lesson.Pose switch
        {
            HandPose.Victory => Say.It("Ra con thỏ!", "It's a rabbit!"),
            HandPose.Pinch => Say.It("Ra con ngỗng!", "It's a goose!"),
            _ => Say.It("Đúng rồi", "That's it")
        };
        if (fresh)
        {
            Remember(r => r.Learned.Add(_lesson.Id));
            if (Learned.Count >= Lessons.All.Count)
                _praise = Say.It("Thuộc hết chín động tác!", "You know all nine!");
            Fill();
        }
        _nextAt = _clock.Elapsed.TotalMilliseconds + (fresh ? 2100 : 1500);
        _window.Tell();
    }

    private void Finish(FireflyGame game)
    {
        _gameOver = true;
        _newBest = game.Caught > _bestBefore;
        if (_newBest)
            Remember(r => r.BestFireflies = game.Caught);
        Fill();
        _window.Tell();
    }

    private void Remember(Action<PracticeRecord> change)
    {
        var settings = _studio.Settings.Clone();
        settings.Practice ??= new PracticeRecord();
        change(settings.Practice);
        _ = _window.SaveAsync(settings);
    }

    private void Keys(KeyEventArgs e, bool down)
    {
        if (!_entered || _camera)
            return;
        const double step = 0.035;
        switch (e.Key)
        {
            case Key.Space: _pressed = down; break;
            case Key.Left when down: _mouse = Limit(_mouse + new Vector(-step, 0)); break;
            case Key.Right when down: _mouse = Limit(_mouse + new Vector(step, 0)); break;
            case Key.Up when down: _mouse = Limit(_mouse + new Vector(0, -step)); break;
            case Key.Down when down: _mouse = Limit(_mouse + new Vector(0, step)); break;
            default: return;
        }
        _hovering = true;
        e.Handled = true;
    }

    private static Point Limit(Point p) => new(Math.Clamp(p.X, 0.05, 0.95), Math.Clamp(p.Y, 0.05, 0.95));

    /// <summary>For pictures and checks: puts the mouse hand somewhere without a mouse.</summary>
    internal void Pretend(double x, double y, bool pressed) => (_mouse, _pressed, _hovering) = (new Point(x, y), pressed, true);
    internal void PlayNow() => StartGame();
    internal void Pick(string lessonId) => Choose(Lessons.Find(lessonId)!);
}
