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

    /// <summary>Largest turn at a knuckle (and of the finger's direction), degrees.</summary>
    public const double MaxBendDeg = 90;

    /// <summary>
    /// A finger in palm space (D13): its points from the base center through each knuckle to the tip (the end of the
    /// round tip), the unit direction of each phalanx, and the width (mm).
    /// </summary>
    public sealed record FingerShape(Finger Finger, IReadOnlyList<Vec2> Points, IReadOnlyList<Vec2> Dirs, double Width)
    {
        public Vec2 Base => Points[0];
        public Vec2 Tip => Points[^1];
        /// <summary>Direction of the first phalanx.</summary>
        public Vec2 Dir => Dirs[0];
        /// <summary>Unit normal of the first phalanx toward the thumb side.</summary>
        public Vec2 Normal => NormalOf(Dirs[0]);
        /// <summary>Whole length along the phalanges, mm.</summary>
        public double Length => Enumerable.Range(1, Points.Count - 1).Sum(i => Vec2.Distance(Points[i - 1], Points[i]));
    }

    private static Vec2 NormalOf(Vec2 d) => new(-d.Y, d.X);

    private static Vec2 DirOf(double deg)
    {
        double a = deg * Math.PI / 180;
        return new Vec2(Math.Sin(a), -Math.Cos(a));
    }

    public static FingerShape Shape(HandFrame f, Finger finger)
    {
        var pts = new List<Vec2> { OutlinePoint(f, new ShapePoint(finger.U, finger.S)) };
        var dirs = new List<Vec2>();
        double angle = 0;
        foreach (var ph in finger.Phalanges)
        {
            angle += ph.Bend;
            var d = DirOf(angle);
            dirs.Add(d);
            pts.Add(pts[^1] + d * Math.Max(0.3, ph.Length * f.Length));
        }
        if (dirs.Count == 0)
        {
            dirs.Add(DirOf(0));
            pts.Add(pts[0] + dirs[0] * 0.5);
        }
        return new FingerShape(finger, pts, dirs, Math.Max(0.5, finger.Width * (f.FrontWidth + f.BackWidth)));
    }

    /// <summary>
    /// Moves the end of phalanx <paramref name="index"/> (a knuckle, or the tip for the last one) to
    /// <paramref name="target"/> (palm space): that phalanx's length and turn follow, the phalanges beyond keep their
    /// lengths and bends and swing along. The base and the earlier phalanges stay.
    /// </summary>
    public static void MovePhalanxEnd(HandFrame f, Finger finger, int index, Vec2 target)
    {
        if (index < 0 || index >= finger.Phalanges.Count) return;
        var shape = Shape(f, finger);
        var v = target - shape.Points[index];
        if (v.Length < 0.3) return;
        double before = finger.Phalanges.Take(index).Sum(p => p.Bend);
        double abs = Math.Atan2(v.X, -v.Y) * 180 / Math.PI;
        double bend = abs - before;
        while (bend > 180) bend -= 360;
        while (bend < -180) bend += 360;
        var ph = finger.Phalanges[index];
        ph.Length = Math.Clamp(v.Length / Math.Max(f.Length, 1e-6), 0.02, 1.0);
        ph.Bend = Math.Clamp(bend, -MaxBendDeg, MaxBendDeg);
    }

    /// <summary>
    /// The palm and its five fingers as one closed outline (SPEC 6.3, D12, D13), so it can be cut along: wrist
    /// (little-finger side), the heel of the hand and the little-finger edge, each finger from the little finger to the
    /// index finger (side through its knuckles, round tip, other side), the web, the thumb, the ball of the thumb, back
    /// along the wrist. Bent fingers are drawn bent.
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

        // Wrist → heel of the hand → little-finger edge → the little finger's outer base corner, one smooth curve
        loop.AddRange(CatmullRom.ToBeziers(new[] { wristLittle, P(palm.Hypothenar), P(palm.LittleEdge), Corner(fingers[0], -1) }));
        for (int i = 0; i < fingers.Count; i++)
        {
            var fs = fingers[i];
            if (i > 0)
            {
                var prevInner = Corner(fingers[i - 1], 1);
                var outer = Corner(fs, -1);
                if (fs.Finger.Id == "thumb")
                    Curve(loop, prevInner, P(palm.Web), outer); // index → web → thumb
                else
                    loop.Add(Line(prevInner, outer)); // between fingers
            }
            AddFinger(loop, fs);
        }
        // Thumb's outer side → ball of the thumb → wrist, then along the wrist (the cut at the wrist joint)
        Curve(loop, Corner(fingers[^1], 1), P(palm.Thenar), wristThumb);
        loop.Add(Line(wristThumb, wristLittle));
        return loop;
    }

    /// <summary>One finger: up its little-finger side through the knuckles, a half-round tip, back down the thumb side.</summary>
    private static void AddFinger(List<CubicBezier> loop, FingerShape fs)
    {
        double r = fs.Width / 2;
        var lastDir = fs.Dirs[^1];
        double lastLen = Vec2.Distance(fs.Points[^2], fs.Points[^1]);
        var arcCenter = fs.Tip - lastDir * Math.Min(r, lastLen);
        var outerSide = Side(fs, -1, arcCenter);
        var innerSide = Side(fs, 1, arcCenter);
        loop.AddRange(CatmullRom.ToBeziers(outerSide));
        var tipOuter = outerSide[^1];
        var tipInner = innerSide[^1];
        double k = 4.0 / 3.0 * r;
        loop.Add(new CubicBezier(tipOuter, tipOuter + lastDir * k, tipInner + lastDir * k, tipInner));
        innerSide.Reverse();
        loop.AddRange(CatmullRom.ToBeziers(innerSide));
    }

    /// <summary>
    /// A side of a finger from its base corner to where the round tip starts: offset by half the width from the base,
    /// each knuckle (along the bisector, so the width holds through the bend) and the tip arc's center.
    /// </summary>
    private static List<Vec2> Side(FingerShape fs, int side, Vec2 arcCenter)
    {
        double r = fs.Width / 2 * side;
        var pts = new List<Vec2> { fs.Base + NormalOf(fs.Dirs[0]) * r };
        for (int k = 1; k < fs.Dirs.Count; k++)
        {
            var a = NormalOf(fs.Dirs[k - 1]);
            var b = NormalOf(fs.Dirs[k]);
            var m = a + b;
            m = m.Length < 1e-6 ? b : m / m.Length;
            double cos = Math.Max(0.5, m.X * b.X + m.Y * b.Y);
            pts.Add(fs.Points[k] + m * (r / cos));
        }
        pts.Add(arcCenter + NormalOf(fs.Dirs[^1]) * r);
        return pts;
    }

    /// <summary>A base corner of a finger: side −1 toward the little finger, +1 toward the thumb.</summary>
    private static Vec2 Corner(FingerShape fs, int side) => fs.Base + fs.Normal * (side * fs.Width / 2);

    private static CubicBezier Line(Vec2 a, Vec2 b) => new(a, Vec2.Lerp(a, b, 1 / 3.0), Vec2.Lerp(a, b, 2 / 3.0), b);

    /// <summary>A smooth curve from a through m to b (two Catmull-Rom segments).</summary>
    private static void Curve(List<CubicBezier> loop, Vec2 a, Vec2 m, Vec2 b) =>
        loop.AddRange(CatmullRom.ToBeziers(new[] { a, m, b }));
}
