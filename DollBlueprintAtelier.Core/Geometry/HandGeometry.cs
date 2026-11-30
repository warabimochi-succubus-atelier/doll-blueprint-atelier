using DollBlueprintAtelier.Models;
using DollBlueprintAtelier.Parts;

namespace DollBlueprintAtelier.Geometry;

/// <summary>
/// The hand's size as the side view gives it (SPEC 6.3, D11): with the palm toward the body, the side view shows the
/// palm's width. The hand outline is scaled into this frame, like the sole (D9).
/// </summary>
/// <param name="WristY">Height of the wrist joint center (top of the hand outline).</param>
/// <param name="TipY">Lowest point of the hand in the side view (the fingertips).</param>
/// <param name="AxisZ">Side view: z of the wrist joint center.</param>
/// <param name="FrontWidth">Side view: widest distance of the front (thumb) side from the axis.</param>
/// <param name="BackWidth">Side view: widest distance of the back (little finger) side from the axis.</param>
public sealed record HandFrame(double WristY, double TipY, double AxisZ, double FrontWidth, double BackWidth)
{
    public double Length => WristY - TipY;
}

public static class HandGeometry
{
    /// <summary>
    /// How far across the hand a point may go, as a fraction of the side view's width on that side. More than 1, as the
    /// thumb and a spread little finger stick out past the side view's hand.
    /// </summary>
    public const double MaxAcross = 2;

    public static HandFrame? Frame(Blueprint bp)
    {
        var hand = PartCatalog.Hand;
        if (!bp.Contours.TryGetValue(hand.SideFront, out var sf) || !bp.Contours.TryGetValue(hand.SideBack, out var sb) ||
            sf.Points.Count < 2 || sb.Points.Count < 2 || !bp.Joints.ContainsKey(hand.AxisJoint))
            return null;
        var front = BlueprintGeometry.Sampled(bp, sf);
        var back = BlueprintGeometry.Sampled(bp, sb);
        var wrist = BlueprintGeometry.JointCenter(bp, hand.AxisJoint, ViewKind.Side);
        double tip = Math.Min(front.Min(p => p.Y), back.Min(p => p.Y));
        if (wrist.Y - tip < 0.1) return null;
        return new HandFrame(
            WristY: wrist.Y,
            TipY: tip,
            AxisZ: wrist.X,
            FrontWidth: Math.Max(0.1, front.Max(p => p.X - wrist.X)),
            BackWidth: Math.Max(0.1, back.Max(p => wrist.X - p.X)));
    }

    /// <summary>
    /// Hand outline in "palm space": x across the hand from its center line (positive toward the thumb, the side
    /// view's front), y = height (up), so it lines up with the side view's hand.
    /// </summary>
    public static Vec2 OutlinePoint(HandFrame f, ShapePoint p) =>
        new(p.S >= 0 ? p.S * f.FrontWidth : p.S * f.BackWidth, f.WristY - f.Length * p.U);

    /// <summary>Inverse of <see cref="OutlinePoint"/>, clamped to the frame (across: ±<see cref="MaxAcross"/>).</summary>
    public static ShapePoint OutlineFraction(HandFrame f, Vec2 palm) => new(
        Math.Clamp((f.WristY - palm.Y) / Math.Max(f.Length, 1e-6), 0, 1),
        Math.Clamp(palm.X >= 0 ? palm.X / f.FrontWidth : palm.X / f.BackWidth, -MaxAcross, MaxAcross));

    public static List<Vec2> OutlinePoints(Blueprint bp, HandFrame f) => bp.Palm.Points.Select(p => OutlinePoint(f, p)).ToList();

    /// <summary>
    /// The hand outline (SPEC 6.3, D14) as one closed loop, so it can be cut along: a smooth curve through the points
    /// from the wrist's little-finger side, around the palm and the fingers, to the wrist's thumb side, then straight
    /// along the wrist (the cut at the wrist joint).
    /// </summary>
    public static List<CubicBezier> Outline(Blueprint bp, HandFrame f)
    {
        var pts = OutlinePoints(bp, f);
        var loop = new List<CubicBezier>();
        if (pts.Count < 3) return loop;
        loop.AddRange(CatmullRom.ToBeziers(pts));
        loop.Add(new CubicBezier(pts[^1], Vec2.Lerp(pts[^1], pts[0], 1 / 3.0), Vec2.Lerp(pts[^1], pts[0], 2 / 3.0), pts[0]));
        return loop;
    }

    /// <summary>
    /// Builds hand outline points from palm points and fingers (D14): the default hand, and the conversion of files
    /// saved when fingers were stored as a base, knuckles and a width (D12, D13).
    /// </summary>
    /// <param name="palm">wrist (little-finger side), heel of the hand, little-finger edge, web, ball of the thumb, wrist (thumb side).</param>
    /// <param name="fingers">From the little finger to the thumb (<see cref="PalmShape.FingerOrder"/>).</param>
    public static List<ShapePoint> FromFingers(HandFrame f, IReadOnlyList<ShapePoint> palm, IReadOnlyList<Finger> fingers)
    {
        var pts = new List<Vec2> { OutlinePoint(f, palm[0]), OutlinePoint(f, palm[1]), OutlinePoint(f, palm[2]) };
        for (int i = 0; i < fingers.Count; i++)
        {
            var finger = fingers[i];
            bool thumb = finger.Id == "thumb";
            if (thumb) pts.Add(OutlinePoint(f, palm[3])); // the web, between the index finger and the thumb
            var digit = DigitOutline.Points(Spine(f, finger), Math.Max(0.5, finger.Width * (f.FrontWidth + f.BackWidth)));
            DigitOutline.Append(pts, digit, afterDigit: i > 0 && !thumb);
        }
        pts.Add(OutlinePoint(f, palm[4]));
        pts.Add(OutlinePoint(f, palm[5]));
        return pts.Select(p => OutlineFraction(f, p)).ToList();
    }

    /// <summary>A finger's center line in palm space: base, each knuckle, tip.</summary>
    private static List<Vec2> Spine(HandFrame f, Finger finger)
    {
        var pts = new List<Vec2> { OutlinePoint(f, new ShapePoint(finger.U, finger.S)) };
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
