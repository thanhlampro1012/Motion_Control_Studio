using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using MotionControl.App.Views;
using MotionControl.Core.Services;
using MotionControl.Windows;

namespace MotionControl.App;

/// <summary>Draws the tray and program pictures: the lamp with a rabbit when the camera is on, two eyes in the dark when it is off.</summary>
public static class TrayArt
{
    private static readonly Dictionary<(TrayVisualState, int), uint[]> Made = [];

    public static uint[] Pixels(TrayVisualState state, int size)
    {
        if (Made.TryGetValue((state, size), out var ready))
            return ready;

        var picture = new DrawingVisual();
        using (var dc = picture.RenderOpen())
            Draw(dc, state, size);
        var bitmap = new RenderTargetBitmap(size, size, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(picture);
        var pixels = new uint[size * size];
        new FormatConvertedBitmap(bitmap, PixelFormats.Bgra32, null, 0).CopyPixels(pixels, size * 4, 0);
        return Made[(state, size)] = pixels;
    }

    private static void Draw(DrawingContext dc, TrayVisualState state, double size)
    {
        var middle = new Point(size / 2, size / 2);
        var r = size / 2 - 0.5;
        var rim = new Pen(Look.LampBrush, size * 0.05);
        if (state == TrayVisualState.ActiveCameraOn)
        {
            dc.DrawEllipse(Look.Frozen(Look.Wall), null, middle, r, r);
            HandPicture.Draw(dc, new Rect(size * 0.08, size * 0.08, size * 0.84, size * 0.84), HandPose.Victory, Look.InkBrush, Look.LampBrush, eye: false, fat: 1.25);
            return;
        }
        dc.DrawEllipse(Look.Frozen(state == TrayVisualState.Error ? Look.Wall : Look.WallDark), rim, middle, r - size * 0.025, r - size * 0.025);
        foreach (var side in new[] { -1, 1 })
        {
            var at = middle + new Vector(side * size * 0.19, 0);
            if (state == TrayVisualState.Error)
            {
                var pen = new Pen(Look.LampBrush, size * 0.07) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
                var d = size * 0.075;
                dc.DrawLine(pen, at + new Vector(-d, -d), at + new Vector(d, d));
                dc.DrawLine(pen, at + new Vector(d, -d), at + new Vector(-d, d));
            }
            else
                dc.DrawEllipse(Look.LampBrush, null, at, size * 0.105, size * 0.125);
        }
    }
}
