using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using MotionControl.Core.Contracts;
using MotionControl.Core.Services;

namespace MotionControl.App.Views;

public sealed record Pick(string Id, string Label)
{
    public override string ToString() => Label;
}

/// <summary>Small builders shared by the pages, so a form row looks and behaves the same everywhere.</summary>
internal static class Ui
{
    public static readonly (string Key, HandPose Pose, ActionType[] Jobs)[] Moves =
    [
        ("point", HandPose.Point, [ActionType.NoAction, ActionType.MoveCursor]),
        ("pinch", HandPose.Pinch, [ActionType.NoAction, ActionType.LeftClick, ActionType.DoubleClick, ActionType.RightClick]),
        ("twoFingerScroll", HandPose.TwoFingers, [ActionType.NoAction, ActionType.ScrollUp]),
        ("swipeRight", HandPose.Open, [ActionType.NoAction, ActionType.SlideNext, ActionType.MediaNext]),
        ("swipeLeft", HandPose.Open, [ActionType.NoAction, ActionType.SlidePrevious, ActionType.MediaPrevious]),
        ("victoryHold", HandPose.Victory, [ActionType.NoAction, ActionType.MediaPlayPause, ActionType.RightClick, ActionType.DoubleClick]),
        ("palmHoldMedia", HandPose.FourFingers, [ActionType.NoAction, ActionType.MediaPlayPause]),
        ("thumbUp", HandPose.ThumbUp, [ActionType.NoAction, ActionType.VolumeUp, ActionType.MediaNext, ActionType.RightClick]),
        ("thumbDown", HandPose.ThumbDown, [ActionType.NoAction, ActionType.VolumeDown, ActionType.MediaPrevious, ActionType.DoubleClick])
    ];

    public static string MoveName(string key) => key switch
    {
        "point" => Say.It("Trỏ", "Point"),
        "pinch" => Say.It("Chụm", "Pinch"),
        "twoFingerScroll" => Say.It("Hai ngón", "Two fingers"),
        "swipeRight" => Say.It("Vẫy sang phải", "Wave right"),
        "swipeLeft" => Say.It("Vẫy sang trái", "Wave left"),
        "victoryHold" => Say.It("Chữ V", "V sign"),
        "palmHoldMedia" => Say.It("Bốn ngón", "Four fingers"),
        "thumbUp" => Say.It("Ngón cái lên", "Thumb up"),
        "thumbDown" => Say.It("Ngón cái xuống", "Thumb down"),
        _ => key
    };

    public static string JobName(string move, ActionType job) =>
        move == "twoFingerScroll" && job == ActionType.ScrollUp ? Say.It("Cuộn lên, cuộn xuống", "Scroll up and down") : MasterController.FormatActionNameVi(job);

    public static Style Style(string key) => (Style)Application.Current.FindResource(key);

    public static TextBlock Text(string text, string? style = null, double size = 0, bool bold = false)
    {
        var block = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
        if (style is not null) block.Style = Style(style);
        if (size > 0) block.FontSize = size;
        if (bold) block.FontWeight = FontWeights.Bold;
        return block;
    }

    public static Button Button(string text, Action click, string? style = null)
    {
        var button = new Button { Content = text, Margin = new Thickness(0, 0, 8, 8) };
        if (style is not null) button.Style = Style(style);
        button.Click += (_, _) => click();
        return button;
    }

    public static HandPicture Hand(HandPose pose, double size, string brush = "TextBrush")
    {
        var hand = new HandPicture { Pose = pose, Width = size, Height = size, VerticalAlignment = VerticalAlignment.Center };
        hand.SetResourceReference(HandPicture.InkProperty, brush);
        return hand;
    }

    /// <summary>Label on the left, control on the right, an optional explanation under the label.</summary>
    public static Grid Row(string label, FrameworkElement control, string? help = null, double controlWidth = 300)
    {
        var row = new Grid { Margin = new Thickness(0, 5, 0, 5), MinHeight = 40 };
        row.ColumnDefinitions.Add(new ColumnDefinition());
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(controlWidth) });
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 24, 0) };
        words.Children.Add(Text(label));
        if (help is not null) words.Children.Add(Text(help, "Note", 15));
        AutomationProperties.SetName(control, label);
        control.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(control, 1);
        row.Children.Add(words);
        row.Children.Add(control);
        return row;
    }

    public static CheckBox Switch(string label, bool on, Action<bool> changed, string? help = null)
    {
        var box = new CheckBox { Content = label, IsChecked = on, Tag = help, Margin = new Thickness(0, 2, 0, 2) };
        box.Click += (_, _) => changed(box.IsChecked == true);
        return box;
    }

    public static ComboBox Choice(IReadOnlyList<Pick> items, string selected, Action<string> changed)
    {
        var combo = new ComboBox { ItemsSource = items };
        combo.SelectedItem = items.FirstOrDefault(i => string.Equals(i.Id, selected, StringComparison.OrdinalIgnoreCase)) ?? items.FirstOrDefault();
        combo.SelectionChanged += (_, _) => { if (combo.SelectedItem is Pick p) changed(p.Id); };
        return combo;
    }

    /// <summary>A slider that saves once, when the user lets go or stops pressing keys.</summary>
    public static Slider Slide(double min, double max, double step, double value, Action<double> changed)
    {
        var slider = new Slider { Minimum = min, Maximum = max, SmallChange = step, LargeChange = step * 2, TickFrequency = step, IsSnapToTickEnabled = true, Value = value };
        var last = slider.Value;
        void Done()
        {
            if (Math.Abs(slider.Value - last) < 1e-6) return;
            last = slider.Value;
            changed(slider.Value);
        }
        slider.AddHandler(Thumb.DragCompletedEvent, new DragCompletedEventHandler((_, _) => Done()));
        slider.PreviewMouseLeftButtonUp += (_, _) => slider.Dispatcher.InvokeAsync(Done);
        slider.KeyUp += (_, _) => Done();
        slider.LostKeyboardFocus += (_, _) => Done();
        return slider;
    }

    /// <summary>Left word, slider, right word: says which way means what instead of showing a bare number.</summary>
    public static Grid SlideRow(string label, string low, string high, Slider slider, string? help = null)
    {
        var inner = new Grid();
        inner.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto, MinWidth = 62 });
        inner.ColumnDefinitions.Add(new ColumnDefinition());
        inner.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto, MinWidth = 62 });
        var a = Text(low, "Note", 15);
        var b = Text(high, "Note", 15);
        a.HorizontalAlignment = HorizontalAlignment.Right;
        a.Margin = new Thickness(0, 0, 10, 0);
        b.Margin = new Thickness(10, 0, 0, 0);
        Grid.SetColumn(slider, 1);
        Grid.SetColumn(b, 2);
        inner.Children.Add(a);
        inner.Children.Add(slider);
        inner.Children.Add(b);
        AutomationProperties.SetName(slider, label);
        return Row(label, inner, help, 380);
    }

    public static FrameworkElement Line() 
    {
        var line = new Border { Height = 1 };
        line.SetResourceReference(Border.BackgroundProperty, "LineBrush");
        return line;
    }
}
