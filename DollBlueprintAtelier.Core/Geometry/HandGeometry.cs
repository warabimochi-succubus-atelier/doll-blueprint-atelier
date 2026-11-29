using DollBlueprintAtelier.Models;
using DollBlueprintAtelier.Parts;

namespace DollBlueprintAtelier.Geometry;

/// <summary>
/// The hand's size as the side view gives it (SPEC 6.3, D11): with the palm toward the body, the side view shows the
/// palm's width. The palm shape is scaled into this frame, like the sole (D9).
/// </summary>
/// <param name="WristY">Height of the wrist joint center (top of the palm shape).</param>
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
    /// Palm shape in "palm space": x across the hand from its center line (positive toward the thumb, the side view's
    /// front), y = height (up), so it lines up with the side view's hand.
    /// </summary>
    public static Vec2 OutlinePoint(HandFrame f, ShapePoint p) =>
        new(p.S >= 0 ? p.S * f.FrontWidth : p.S * f.BackWidth, f.WristY - f.Length * p.U);

    /// <summary>Inverse of <see cref="OutlinePoint"/>, clamped to the frame.</summary>
    public static ShapePoint OutlineFraction(HandFrame f, Vec2 palm) => new(
        Math.Clamp((f.WristY - palm.Y) / Math.Max(f.Length, 1e-6), 0, 1),
        Math.Clamp(palm.X >= 0 ? palm.X / f.FrontWidth : palm.X / f.BackWidth, -1, 1));

    /// <summary>
    /// A finger in palm space: base center, unit direction toward its tip, length (base to the end of the round tip)
    /// and width (mm).
    /// </summary>
    public sealed record FingerShape(Finger Finger, Vec2 Base, Vec2 Dir, double Length, double Width)
    {
        public Vec2 Tip => Base + Dir * Length;
        /// <summary>Unit normal toward the thumb side.</summary>
        public Vec2 Normal => new(-Dir.Y, Dir.X);
    }

    public static FingerShape Shape(HandFrame f, Finger finger)
    {
        double a = finger.Angle * Math.PI / 180;
        var dir = new Vec2(Math.Sin(a), -Math.Cos(a));
        return new FingerShape(finger, OutlinePoint(f, new ShapePoint(finger.U, finger.S)), dir,
            Math.Max(0.5, finger.Length * f.Length), Math.Max(0.5, finger.Width * (f.FrontWidth + f.BackWidth)));
    }

    /// <summary>
    /// The palm and its five fingers as one closed outline (SPEC 6.3, D12), so it can be cut along: wrist (little-finger
    /// side), the little-finger edge, each finger from the little finger to the index finger (side, round tip, side),
    /// the web, the thumb, the wrist (thumb side), back along the wrist.
    /// </summary>
    public static List<CubicBezier> Outline(Blueprint bp, HandFrame f)
    {
        var palm = bp.Palm;
        var loop = new List<CubicBezier>();
        if (palm.IsEmpty) return loop;
        var fingers = palm.Fingers.Select(x => Shape(f, x)).ToList();

        Vec2 P(ShapePoint p) => OutlinePoint(f, p);
        var wristLittle = P(palm.WristLittle);
        var wristThumb = P(palm.WristThumb);

        // Little-finger edge: a smooth curve from the wrist to the little finger's outer base corner
        Curve(loop, wristLittle, P(palm.LittleEdge), Corner(fingers[0], -1));
        for (int i = 0; i < fingers.Count; i++)
        {
            var fs = fingers[i];
            var outer = Corner(fs, -1);
            var inner = Corner(fs, 1);
            if (i > 0)
            {
                var prevInner = Corner(fingers[i - 1], 1);
                if (fs.Finger.Id == "thumb")
                    Curve(loop, prevInner, P(palm.Web), outer); // index → web → thumb
                else
                    loop.Add(Line(prevInner, outer)); // between fingers
            }
            // Finger: side to the tip, a half-round tip ending at the finger's length, back up the other side
            var arcCenter = fs.Tip - fs.Dir * Math.Min(fs.Width / 2, fs.Length);
            var tipOuter = arcCenter - fs.Normal * (fs.Width / 2);
            var tipInner = arcCenter + fs.Normal * (fs.Width / 2);
            loop.Add(Line(outer, tipOuter));
            double k = 4.0 / 3.0 * fs.Width / 2;
            loop.Add(new CubicBezier(tipOuter, tipOuter + fs.Dir * k, tipInner + fs.Dir * k, tipInner));
            loop.Add(Line(tipInner, inner));
        }
        // Thumb's outer side back to the wrist, then along the wrist (the cut at the wrist joint)
        loop.Add(Line(Corner(fingers[^1], 1), wristThumb));
        loop.Add(Line(wristThumb, wristLittle));
        return loop;
    }

    /// <summary>A base corner of a finger: side −1 toward the little finger, +1 toward the thumb.</summary>
    private static Vec2 Corner(FingerShape fs, int side) => fs.Base + fs.Normal * (side * fs.Width / 2);

    private static CubicBezier Line(Vec2 a, Vec2 b) => new(a, Vec2.Lerp(a, b, 1 / 3.0), Vec2.Lerp(a, b, 2 / 3.0), b);

    /// <summary>A smooth curve from a through m to b (two Catmull-Rom segments).</summary>
    private static void Curve(List<CubicBezier> loop, Vec2 a, Vec2 m, Vec2 b) =>
        loop.AddRange(CatmullRom.ToBeziers(new[] { a, m, b }));
}
