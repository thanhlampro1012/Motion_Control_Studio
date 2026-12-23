using MotionControl.Core.Contracts;

namespace MotionControl.Core.Services;

public enum HandPose
{
    Open,
    Fist,
    Point,
    Pinch,
    TwoFingers,
    Victory,
    FourFingers,
    ThumbUp,
    ThumbDown
}

/// <summary>
/// Natural looking hands made of the same 21 points the camera reports. They draw every hand in the app and also
/// stand in for a real hand when someone practises with the mouse, so each pose must be readable by the gesture engine.
/// Unit: wrist to middle knuckle = 1, wrist at (0, 0), y grows downwards, right hand as seen in a mirror.
/// </summary>
public static class HandPoses
{
    public const double CameraAspect = 4.0 / 3.0;
    private const double PalmMiddleY = -0.62;

    private static readonly (double X, double Y)[] Knuckles = [(-0.34, -0.94), (-0.08, -1.0), (0.17, -0.94), (0.39, -0.80)];
    private static readonly double[][] Bones = [[0.45, 0.28, 0.23], [0.50, 0.32, 0.24], [0.46, 0.30, 0.23], [0.35, 0.21, 0.20]];

    private static readonly Dictionary<HandPose, (double X, double Y)[]> Shapes = new()
    {
        [HandPose.Open] = Build([-15, -3, 9, 24], [true, true, true, true], [(-0.30, -0.22), (-0.60, -0.50), (-0.86, -0.76), (-1.08, -0.98)]),
        [HandPose.Fist] = Build([-3, 0, 3, 7], [false, false, false, false], [(-0.27, -0.24), (-0.45, -0.56), (-0.36, -0.76), (-0.10, -0.76)]),
        [HandPose.Point] = Build([-5, 0, 3, 7], [true, false, false, false], [(-0.27, -0.24), (-0.45, -0.54), (-0.34, -0.78), (-0.12, -0.84)]),
        [HandPose.TwoFingers] = Build([-3, 1, 4, 8], [true, true, false, false], [(-0.27, -0.24), (-0.45, -0.52), (-0.28, -0.72), (-0.03, -0.78)]),
        [HandPose.Victory] = Build([-17, 11, 4, 8], [true, true, false, false], [(-0.27, -0.24), (-0.45, -0.52), (-0.26, -0.70), (0.0, -0.76)]),
        [HandPose.FourFingers] = Build([-9, -2, 6, 17], [true, true, true, true], [(-0.27, -0.24), (-0.44, -0.52), (-0.28, -0.74), (-0.05, -0.80)]),
        [HandPose.Pinch] = Pinching(),
        [HandPose.ThumbUp] = Thumb(up: true),
        [HandPose.ThumbDown] = Thumb(up: false)
    };

    /// <summary>The pose itself, before it is placed anywhere.</summary>
    public static IReadOnlyList<(double X, double Y)> Shape(HandPose pose) => Shapes[pose];

    /// <summary>
    /// Puts a pose into the camera picture. <paramref name="centerX"/> and <paramref name="centerY"/> are where the user
    /// sees the palm (after mirroring), <paramref name="size"/> is the palm length as a share of the picture height.
    /// </summary>
    public static IReadOnlyList<LandmarkPoint3D> Place(
        HandPose pose, double centerX, double centerY, double size,
        bool mirror = true, bool leftHand = false, double turnDegrees = 0) =>
        Place(Shapes[pose], centerX, centerY, size, mirror, leftHand, turnDegrees);

    public static IReadOnlyList<LandmarkPoint3D> PlaceBlend(
        HandPose from, HandPose to, double amount, double centerX, double centerY, double size,
        bool mirror = true, bool leftHand = false, double turnDegrees = 0)
    {
        var t = Math.Clamp(amount, 0, 1);
        var a = Shapes[from];
        var b = Shapes[to];
        var mixed = new (double X, double Y)[21];
        for (var i = 0; i < 21; i++)
            mixed[i] = (a[i].X + (b[i].X - a[i].X) * t, a[i].Y + (b[i].Y - a[i].Y) * t);
        return Place(mixed, centerX, centerY, size, mirror, leftHand, turnDegrees);
    }

    private static IReadOnlyList<LandmarkPoint3D> Place(
        (double X, double Y)[] shape, double centerX, double centerY, double size, bool mirror, bool leftHand, double turn)
    {
        var (sin, cos) = Math.SinCos(turn * Math.PI / 180);
        var points = new LandmarkPoint3D[21];
        for (var i = 0; i < 21; i++)
        {
            var x = shape[i].X;
            var y = shape[i].Y - PalmMiddleY;
            (x, y) = (x * cos - y * sin, x * sin + y * cos);
            if (leftHand)
                x = -x;
            var seenX = centerX + x * size / CameraAspect;
            points[i] = new LandmarkPoint3D(mirror ? 1 - seenX : seenX, centerY + y * size, -0.01);
        }
        return points;
    }

    private static (double X, double Y)[] Build(double[] angles, bool[] straight, (double X, double Y)[] thumb)
    {
        var p = new (double X, double Y)[21];
        thumb.CopyTo(p, 1);
        for (var f = 0; f < 4; f++)
        {
            var at = 5 + f * 4;
            var (sin, cos) = Math.SinCos(angles[f] * Math.PI / 180);
            p[at] = Knuckles[f];
            double[] reach = straight[f]
                ? [Bones[f][0], Bones[f][0] + Bones[f][1], Bones[f][0] + Bones[f][1] + Bones[f][2]]
                : [0.27, 0.20, -0.04];
            for (var j = 0; j < 3; j++)
                p[at + 1 + j] = (Knuckles[f].X + sin * reach[j], Knuckles[f].Y - cos * reach[j]);
        }
        return p;
    }

    private static (double X, double Y)[] Pinching()
    {
        var p = Build([-5, 0, 3, 7], [true, false, false, false], [(-0.30, -0.24), (-0.60, -0.54), (-0.86, -0.92), (-0.97, -1.28)]);
        p[6] = (-0.46, -1.37);
        p[7] = (-0.72, -1.53);
        p[8] = (-0.95, -1.39);
        return p;
    }

    /// <summary>A fist seen from the side with the arm coming in from the right, thumb straight up or straight down.</summary>
    private static (double X, double Y)[] Thumb(bool up)
    {
        var fist = Build([-3, 0, 3, 7], [false, false, false, false], [(-0.26, -0.34), (-0.50, -0.62), (-0.90, -0.74), (-1.28, -0.80)]);
        var (sin, cos) = Math.SinCos(-80 * Math.PI / 180);
        return [.. fist.Select(q =>
        {
            var (x, y) = (-q.X, q.Y - PalmMiddleY);
            (x, y) = (x * cos - y * sin, x * sin + y * cos);
            return (x, (up ? y : -y) + PalmMiddleY);
        })];
    }
}
