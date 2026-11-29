using DollBlueprintAtelier.Models;
using DollBlueprintAtelier.Parts;

namespace DollBlueprintAtelier.Geometry;

/// <summary>
/// The foot's size as the front and side views give it (SPEC 6.3, D9). The sole outline is scaled into this frame,
/// so it always matches those views.
/// </summary>
/// <param name="HeelEndZ">Side view: z where the back contour meets the sole.</param>
/// <param name="ToeEndZ">Side view: z where the front contour meets the sole.</param>
/// <param name="HeelZ">Side view: back-most z of the heel.</param>
/// <param name="ToeZ">Side view: front-most z of the toe.</param>
/// <param name="AxisX">Front view: x of the foot's center line (the ankle joint center).</param>
/// <param name="OuterWidth">Front view: widest distance of the outer side from the center line.</param>
/// <param name="InnerWidth">Front view: widest distance of the inner side from the center line.</param>
public sealed record FootFrame(double HeelEndZ, double ToeEndZ, double HeelZ, double ToeZ, double AxisX,
    double OuterWidth, double InnerWidth)
{
    public double Length => ToeZ - HeelZ;
}

public static class FootGeometry
{
    public static FootFrame? Frame(Blueprint bp)
    {
        var foot = PartCatalog.Foot;
        if (!bp.Contours.TryGetValue(foot.SideFront, out var sf) || !bp.Contours.TryGetValue(foot.SideBack, out var sb) ||
            !bp.Contours.TryGetValue(foot.FrontOuter, out var fo) || !bp.Contours.TryGetValue(foot.FrontInner, out var fi) ||
            sf.Points.Count < 2 || sb.Points.Count < 2)
            return null;
        var front = BlueprintGeometry.Sampled(bp, sf);
        var back = BlueprintGeometry.Sampled(bp, sb);
        double axisX = BlueprintGeometry.JointCenter(bp, foot.TopJoint, ViewKind.Front).X;
        var outer = BlueprintGeometry.Sampled(bp, fo);
        var inner = BlueprintGeometry.Sampled(bp, fi);
        return new FootFrame(
            HeelEndZ: back[0].X,
            ToeEndZ: front[0].X,
            HeelZ: back.Min(p => p.X),
            ToeZ: front.Max(p => p.X),
            AxisX: axisX,
            OuterWidth: Math.Max(0.1, outer.Max(p => p.X - axisX)),
            InnerWidth: Math.Max(0.1, inner.Max(p => axisX - p.X)));
    }

    /// <summary>
    /// Side view (z, y): the sole line's points from the heel end to the toe end, ends included. The stored points are
    /// kept in heel-to-toe order (handle indices follow it).
    /// </summary>
    public static List<Vec2> ProfilePoints(Blueprint bp, FootFrame f)
    {
        var pts = new List<Vec2> { new(f.HeelEndZ, bp.Y(PartCatalog.Foot.Bottom)) };
        double y0 = bp.Y(PartCatalog.Foot.Bottom);
        foreach (var p in bp.FootSole.Profile)
            pts.Add(new Vec2(f.HeelEndZ + (f.ToeEndZ - f.HeelEndZ) * p.U, y0 + Math.Max(0, p.Lift)));
        pts.Add(new Vec2(f.ToeEndZ, y0));
        return pts;
    }

    /// <summary>
    /// The side-view sole line as Béziers from the heel end to the toe end. Control points are kept at or above the
    /// floor, so the curve never dips below the sole line (a Bézier stays inside its control points' hull).
    /// </summary>
    public static IReadOnlyList<CubicBezier> ProfileCurve(Blueprint bp, FootFrame f)
    {
        double floor = bp.Y(PartCatalog.Foot.Bottom);
        Vec2 Up(Vec2 p) => p.Y < floor ? new Vec2(p.X, floor) : p;
        return CatmullRom.ToBeziers(ProfilePoints(bp, f)).Select(b => new CubicBezier(b.P0, Up(b.C1), Up(b.C2), b.P1)).ToList();
    }

    /// <summary>
    /// Sole outline in "sole space": x = z of the side view (heel left, toe right), y = distance across the foot from
    /// the center line, positive toward the outer side.
    /// </summary>
    public static Vec2 OutlinePoint(FootFrame f, SoleOutlinePoint p) =>
        new(f.HeelZ + f.Length * p.U, p.S >= 0 ? p.S * f.OuterWidth : p.S * f.InnerWidth);

    /// <summary>Inverse of <see cref="OutlinePoint"/>, clamped to the frame.</summary>
    public static SoleOutlinePoint OutlineFraction(FootFrame f, Vec2 sole) => new(
        Math.Clamp((sole.X - f.HeelZ) / Math.Max(f.Length, 1e-6), 0, 1),
        Math.Clamp(sole.Y >= 0 ? sole.Y / f.OuterWidth : sole.Y / f.InnerWidth, -1, 1));

    public static List<Vec2> OutlinePoints(Blueprint bp, FootFrame f) => bp.FootSole.Outline.Select(p => OutlinePoint(f, p)).ToList();

    public static IReadOnlyList<CubicBezier> OutlineCurve(Blueprint bp, FootFrame f) => CatmullRom.ToBeziersClosed(OutlinePoints(bp, f));
}
