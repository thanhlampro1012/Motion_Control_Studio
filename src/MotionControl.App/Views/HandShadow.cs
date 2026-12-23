using System.Windows;
using System.Windows.Media;
using MotionControl.Core.Contracts;
using MotionControl.Core.Services;

namespace MotionControl.App.Views;

/// <summary>
/// Draws one hand as a solid paper-cut shadow from the 21 points of the hand model. Every hand in the app goes through here:
/// the wall, the lesson pictures, the corner display, the tray icon and the program icon.
/// </summary>
public static class HandShadow
{
    private static readonly double[] ThumbWidth = [0.20, 0.175, 0.145, 0.115];
    private static readonly double[][] FingerWidth =
    [
        [0.150, 0.130, 0.115, 0.100],
        [0.155, 0.135, 0.120, 0.104],
        [0.150, 0.128, 0.112, 0.098],
        [0.130, 0.110, 0.096, 0.084]
    ];

    /// <summary>Palm length in the same unit as the points; 0 when the points cannot be drawn.</summary>
    public static double PalmLength(IReadOnlyList<Point> p) =>
        p.Count == 21 ? Math.Max((p[9] - p[0]).Length, (p[17] - p[5]).Length * 1.15) : 0;

    /// <summary>Turns camera points into places inside <paramref name="picture"/>, the way the user sees their own hand.</summary>
    public static Point[] ToPicture(IReadOnlyList<LandmarkPoint3D> points, bool mirror, Rect picture)
    {
        var p = new Point[points.Count];
        for (var i = 0; i < p.Length; i++)
        {
            var x = mirror ? 1 - points[i].X : points[i].X;
            p[i] = new Point(picture.X + x * picture.Width, picture.Y + points[i].Y * picture.Height);
        }
        return p;
    }

    public static void Draw(DrawingContext dc, IReadOnlyList<Point> p, Brush ink, bool arm = true, double fat = 1)
    {
        var palm = PalmLength(p);
        if (palm < 0.5 || p.Any(q => !double.IsFinite(q.X + q.Y)))
            return;

        var knuckles = Mid(p[5], p[17]);
        var down = p[0] - knuckles;
        if (down.Length < 0.01)
            down = new Vector(0, 1);
        down.Normalize();
        var side = new Vector(-down.Y, down.X);
        if ((p[17] - p[5]) * side < 0)
            side = -side;

        var wristA = p[0] - side * palm * 0.17;
        var wristB = p[0] + side * palm * 0.17;
        if (arm)
        {
            var far = p[0] + down * palm * 4;
            Fill(dc, ink, [wristA - side * palm * 0.10, wristB + side * palm * 0.10, far + side * palm * 0.42, far - side * palm * 0.42]);
        }

        // Palm: the outline of the hand skeleton, thickened so the edge runs outside the joints.
        var outline = new StreamGeometry();
        using (var g = outline.Open())
        {
            g.BeginFigure(wristA, true, true);
            g.PolyLineTo([p[1], Mid(p[2], p[5]), p[5], p[9], p[13], p[17], Mid(p[17], wristB) + side * palm * 0.05, wristB], true, true);
        }
        outline.Freeze();
        dc.DrawGeometry(ink, new Pen(ink, palm * 0.21 * fat) { LineJoin = PenLineJoin.Round }, outline);

        Finger(dc, ink, [p[1], p[2], p[3], p[4]], ThumbWidth, palm * fat);
        for (var f = 0; f < 4; f++)
        {
            var at = 5 + f * 4;
            Finger(dc, ink, [p[at], p[at + 1], p[at + 2], p[at + 3]], FingerWidth[f], palm * fat);
        }
    }

    /// <summary>Where the light should shine through to make a hand look like an animal; null for hands that are just hands.</summary>
    public static (Point Middle, double Size)? Eye(HandPose pose, IReadOnlyList<Point> p)
    {
        var palm = PalmLength(p);
        return pose switch
        {
            HandPose.Victory => (Mix(Mid(p[9], p[13]), p[0], 0.16), palm * 0.075),
            HandPose.Pinch => (Mix(p[5], p[6], 0.62), palm * 0.055),
            _ => null
        };
    }

    private static void Finger(DrawingContext dc, Brush ink, Point[] joint, double[] width, double palm)
    {
        for (var i = 0; i < joint.Length; i++)
        {
            var r = width[i] * palm;
            dc.DrawEllipse(ink, null, joint[i], r, r);
            if (i == 0)
                continue;
            var along = joint[i] - joint[i - 1];
            if (along.Length < 0.01)
                continue;
            along.Normalize();
            var across = new Vector(-along.Y, along.X);
            var before = width[i - 1] * palm;
            Fill(dc, ink, [joint[i - 1] + across * before, joint[i] + across * r, joint[i] - across * r, joint[i - 1] - across * before]);
        }
    }

    private static void Fill(DrawingContext dc, Brush ink, Point[] q)
    {
        var shape = new StreamGeometry();
        using (var g = shape.Open())
        {
            g.BeginFigure(q[0], true, true);
            g.PolyLineTo(q[1..], true, true);
        }
        shape.Freeze();
        dc.DrawGeometry(ink, null, shape);
    }

    private static Point Mid(Point a, Point b) => Mix(a, b, 0.5);
    private static Point Mix(Point a, Point b, double t) => a + (b - a) * t;
}
