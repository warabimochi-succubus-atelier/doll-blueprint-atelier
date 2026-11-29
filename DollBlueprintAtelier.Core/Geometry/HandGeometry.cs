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
            sf.Points.Count < 2 || sb.Points.Count < 2 || !bp.Joints.ContainsKey(hand.TopJoint))
            return null;
        var front = BlueprintGeometry.Sampled(bp, sf);
        var back = BlueprintGeometry.Sampled(bp, sb);
        var wrist = BlueprintGeometry.JointCenter(bp, hand.TopJoint, ViewKind.Side);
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

    public static List<Vec2> OutlinePoints(Blueprint bp, HandFrame f) => bp.Palm.Outline.Select(p => OutlinePoint(f, p)).ToList();

    public static IReadOnlyList<CubicBezier> OutlineCurve(Blueprint bp, HandFrame f) => CatmullRom.ToBeziersClosed(OutlinePoints(bp, f));
}
