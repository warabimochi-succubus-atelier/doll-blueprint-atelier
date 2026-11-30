using DollBlueprintAtelier.Models;
using DollBlueprintAtelier.Parts;

namespace DollBlueprintAtelier.Geometry;

/// <summary>
/// Where the hand sits in the side view (SPEC 6.3, D15): from the wrist joint center down to the fingertip line,
/// across from the wrist joint center. With the palm toward the body, the side view shows the palm: the hand outline
/// is the side view's hand.
/// </summary>
/// <param name="WristY">Height of the wrist joint center (top of the hand outline).</param>
/// <param name="TipY">Height of the fingertip line.</param>
/// <param name="AxisZ">Side view: z of the wrist joint center.</param>
public sealed record HandFrame(double WristY, double TipY, double AxisZ)
{
    public double Length => WristY - TipY;
}

public static class HandGeometry
{
    public static HandFrame? Frame(Blueprint bp)
    {
        var hand = PartCatalog.Hand;
        if (!bp.Joints.ContainsKey(hand.AxisJoint) || !bp.Landmarks.ContainsKey(hand.Bottom)) return null;
        var wrist = BlueprintGeometry.JointCenter(bp, hand.AxisJoint, ViewKind.Side);
        double tip = bp.Y(hand.Bottom);
        if (wrist.Y - tip < 0.1) return null;
        return new HandFrame(wrist.Y, tip, wrist.X);
    }

    /// <summary>A hand point in the side view (z, y).</summary>
    public static Vec2 SidePoint(HandFrame f, HandPoint p) => new(f.AxisZ + p.X, f.WristY - f.Length * p.U);

    /// <summary>Inverse of <see cref="SidePoint"/>; the height is kept between the wrist and the fingertip line.</summary>
    public static HandPoint FromSide(HandFrame f, Vec2 side) =>
        new(Math.Clamp((f.WristY - side.Y) / Math.Max(f.Length, 1e-6), 0, 1), side.X - f.AxisZ);

    public static List<Vec2> SidePoints(Blueprint bp, HandFrame f) => bp.Palm.Points.Select(p => SidePoint(f, p)).ToList();

    /// <summary>
    /// The hand outline in the side view (SPEC 6.3, D14, D15) as one closed loop, so it can be cut along: a smooth
    /// curve through the points from the wrist's little-finger side, around the palm and the fingers, to the wrist's
    /// thumb side, then straight along the wrist (the cut at the wrist joint).
    /// </summary>
    public static List<CubicBezier>? SideLoop(Blueprint bp)
    {
        if (Frame(bp) is not { } f) return null;
        var pts = SidePoints(bp, f);
        if (pts.Count < 3) return null;
        var loop = new List<CubicBezier>(CatmullRom.ToBeziers(pts));
        loop.Add(new CubicBezier(pts[^1], Vec2.Lerp(pts[^1], pts[0], 1 / 3.0), Vec2.Lerp(pts[^1], pts[0], 2 / 3.0), pts[0]));
        return loop;
    }

    /// <summary>
    /// Builds hand outline points from palm points and fingers given as fractions (D14): the default hand, and the
    /// conversion of files saved when fingers were a base, knuckles and a width (D12, D13).
    /// </summary>
    /// <param name="frontWidth">mm that S = 1 stands for on the thumb side.</param>
    /// <param name="backWidth">mm that S = −1 stands for on the little-finger side.</param>
    /// <param name="palm">wrist (little-finger side), heel of the hand, little-finger edge, web, ball of the thumb, wrist (thumb side).</param>
    /// <param name="fingers">From the little finger to the thumb (<see cref="PalmShape.FingerOrder"/>).</param>
    /// <param name="knuckles">
    /// Put points on both sides at each knuckle (keeps bent fingers bent, for older files). Without them each finger
    /// has its two base corners, the two ends of the round tip and three points around it (D18): fewer points, and
    /// points can be added where a finger should bend.
    /// </param>
    public static List<HandPoint> FromFingers(HandFrame f, double frontWidth, double backWidth,
        IReadOnlyList<ShapePoint> palm, IReadOnlyList<Finger> fingers, bool knuckles = false)
    {
        // Palm space: x across (thumb side positive), y = height
        Vec2 P(ShapePoint p) => new(p.S >= 0 ? p.S * frontWidth : p.S * backWidth, f.WristY - f.Length * p.U);
        var pts = new List<Vec2> { P(palm[0]), P(palm[1]), P(palm[2]) };
        for (int i = 0; i < fingers.Count; i++)
        {
            var finger = fingers[i];
            bool thumb = finger.Id == "thumb";
            if (thumb) pts.Add(P(palm[3])); // the web, between the index finger and the thumb
            var spine = Spine(f, P(new ShapePoint(finger.U, finger.S)), finger);
            if (!knuckles && spine.Count > 2) spine = new List<Vec2> { spine[0], spine[^1] };
            var digit = DigitOutline.Points(spine, Math.Max(0.5, finger.Width * (frontWidth + backWidth)));
            DigitOutline.Append(pts, digit, afterDigit: i > 0 && !thumb);
        }
        pts.Add(P(palm[4]));
        pts.Add(P(palm[5]));
        return pts.Select(p => new HandPoint(Math.Clamp((f.WristY - p.Y) / Math.Max(f.Length, 1e-6), 0, 1), p.X)).ToList();
    }

    /// <summary>A finger's center line in palm space: base, each knuckle, tip.</summary>
    private static List<Vec2> Spine(HandFrame f, Vec2 basePoint, Finger finger)
    {
        var pts = new List<Vec2> { basePoint };
        double angle = 0;
        foreach (var ph in finger.Phalanges)
        {
            angle += ph.Bend;
            double a = angle * Math.PI / 180;
            pts.Add(pts[^1] + new Vec2(Math.Sin(a), -Math.Cos(a)) * Math.Max(0.3, ph.Length * f.Length));
        }
        if (pts.Count == 1) pts.Add(pts[0] + new Vec2(0, -0.5));
        return pts;
    }
}
