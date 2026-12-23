using System.Windows;
using System.Windows.Media;
using MotionControl.Core.Services;

namespace MotionControl.App.Views;

/// <summary>A small still picture of one hand pose: plain, or standing in a pool of light.</summary>
public sealed class HandPicture : FrameworkElement
{
    public static readonly DependencyProperty PoseProperty = Prop(nameof(Pose), HandPose.Open);
    public static readonly DependencyProperty InkProperty = Prop<Brush?>(nameof(Ink), null);
    public static readonly DependencyProperty LampProperty = Prop<Brush?>(nameof(Lamp), null);
    public static readonly DependencyProperty HasEyeProperty = Prop(nameof(HasEye), false);
    public static readonly DependencyProperty LeftHandProperty = Prop(nameof(LeftHand), false);

    private static DependencyProperty Prop<T>(string name, T value) => DependencyProperty.Register(
        name, typeof(T), typeof(HandPicture), new FrameworkPropertyMetadata(value, FrameworkPropertyMetadataOptions.AffectsRender));

    public HandPose Pose { get => (HandPose)GetValue(PoseProperty); set => SetValue(PoseProperty, value); }
    public Brush? Ink { get => (Brush?)GetValue(InkProperty); set => SetValue(InkProperty, value); }
    public Brush? Lamp { get => (Brush?)GetValue(LampProperty); set => SetValue(LampProperty, value); }
    public bool HasEye { get => (bool)GetValue(HasEyeProperty); set => SetValue(HasEyeProperty, value); }
    public bool LeftHand { get => (bool)GetValue(LeftHandProperty); set => SetValue(LeftHandProperty, value); }

    protected override void OnRender(DrawingContext dc)
    {
        var box = new Rect(RenderSize);
        if (Ink is null || box.Width < 4 || box.Height < 4)
            return;
        Draw(dc, box, Pose, Ink, Lamp, HasEye, LeftHand);
    }

    public static void Draw(DrawingContext dc, Rect box, HandPose pose, Brush ink, Brush? lamp, bool eye, bool leftHand = false, double fat = 1)
    {
        var size = Math.Min(box.Width, box.Height);
        var middle = new Point(box.X + box.Width / 2, box.Y + box.Height / 2);
        var light = new EllipseGeometry(middle, size / 2, size / 2);
        if (lamp is not null)
            dc.DrawGeometry(lamp, null, light);

        // Centre the visible part of the hand, not the palm.
        var shape = HandPoses.Shape(pose);
        double left = shape.Min(q => q.X), right = shape.Max(q => q.X), top = shape.Min(q => q.Y), bottom = shape.Max(q => q.Y);
        var sideways = pose is HandPose.ThumbUp or HandPose.ThumbDown;
        var scale = size * (lamp is null ? 0.98 : 0.80) / (sideways ? 1.78 : Math.Max(1.72, Math.Max(bottom - top + 0.35, right - left + 0.3)));
        var shiftX = -(left + right) / 2 - (sideways ? 0.10 : 0);
        var shiftY = -(top + bottom) / 2 - (sideways ? 0 : 0.02);
        var p = shape.Select(q => new Point(
            middle.X + (leftHand ? -1 : 1) * (q.X + shiftX) * scale,
            middle.Y + (q.Y + shiftY) * scale)).ToArray();

        dc.PushClip(lamp is null ? new RectangleGeometry(box) : light);
        HandShadow.Draw(dc, p, ink, arm: true, fat);
        if (eye && lamp is not null && HandShadow.Eye(pose, p) is { } e)
            dc.DrawEllipse(lamp, null, e.Middle, e.Size, e.Size);
        dc.Pop();
    }
}
