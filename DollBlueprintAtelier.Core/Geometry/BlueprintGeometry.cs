using DollBlueprintAtelier.Models;
using DollBlueprintAtelier.Parts;

namespace DollBlueprintAtelier.Geometry;

/// <summary>Width and depth of a part at one height, approximated by an ellipse (SPEC 6.4).</summary>
/// <param name="Width">Front-view width (outer − inner), mm.</param>
/// <param name="Depth">Side-view depth (front − back), mm.</param>
/// <param name="CenterX">Midpoint of the width in the front view (x), mm.</param>
/// <param name="CenterZ">Midpoint of the depth in the side view (z), mm.</param>
public sealed record SectionEllipse(double Y, double Width, double Depth, double CenterX, double CenterZ);

/// <summary>
/// Turns the design data into positions in "view space": front view (x, y) or side view (z, y), y up from the sole,
/// mm. The edited half of the front view is x ≥ 0.
/// </summary>
public static class BlueprintGeometry
{
    public static double JointY(Blueprint bp, JointId id) =>
        bp.Joints.TryGetValue(id, out var j) ? bp.Y(j.Landmark) + j.YOffset : 0;

    /// <summary>Joint center in a view: (x or z, y).</summary>
    public static Vec2 JointCenter(Blueprint bp, JointId id, ViewKind view)
    {
        if (!bp.Joints.TryGetValue(id, out var j)) return default;
        return new Vec2(view == ViewKind.Front ? j.X : j.Z, bp.Y(j.Landmark) + j.YOffset);
    }

    /// <summary>Horizontal position of the axis from <paramref name="from"/> to <paramref name="to"/> at height y.</summary>
    public static double AxisAt(Blueprint bp, JointId from, JointId to, ViewKind view, double y)
    {
        Vec2 a = JointCenter(bp, from, view), b = JointCenter(bp, to, view);
        if (Math.Abs(b.Y - a.Y) < 1e-9) return (a.X + b.X) / 2;
        double t = (y - a.Y) / (b.Y - a.Y);
        return a.X + (b.X - a.X) * t;
    }

    public static double PointY(Blueprint bp, ControlPoint p) => bp.Y(p.From) + (bp.Y(p.To) - bp.Y(p.From)) * p.T;

    public static Vec2 PointPosition(Blueprint bp, Contour c, ControlPoint p)
    {
        double y = PointY(bp, p);
        double axis = AxisAt(bp, c.AxisFrom, c.AxisTo, c.View, y);
        double sign = c.Side == ContourSide.Positive ? 1 : -1;
        return new Vec2(axis + sign * p.Offset, y);
    }

    public static List<Vec2> ControlPositions(Blueprint bp, Contour c) =>
        c.Points.Select(p => PointPosition(bp, c, p)).ToList();

    public static IReadOnlyList<CubicBezier> Curve(Blueprint bp, Contour c) => CatmullRom.ToBeziers(ControlPositions(bp, c));

    public static List<Vec2> Sampled(Blueprint bp, Contour c, int steps = 48) => CatmullRom.Sample(ControlPositions(bp, c), steps);

    public static double SectionY(Blueprint bp, Section s) => bp.Y(s.From) + (bp.Y(s.To) - bp.Y(s.From)) * s.T;

    /// <summary>The ellipse of a part at height y, or null when a contour does not reach that height.</summary>
    public static SectionEllipse? SectionAt(Blueprint bp, PartDefinition part, double y)
    {
        double? outer = XAt(part.FrontOuter), inner = XAt(part.FrontInner);
        double? front = XAt(part.SideFront), back = XAt(part.SideBack);
        if (outer is null || inner is null || front is null || back is null) return null;
        return new SectionEllipse(
            y,
            Width: outer.Value - inner.Value,
            Depth: front.Value - back.Value,
            CenterX: (outer.Value + inner.Value) / 2,
            CenterZ: (front.Value + back.Value) / 2);

        double? XAt(string id) => bp.Contours.TryGetValue(id, out var c) ? Polyline.XAtY(Sampled(bp, c), y) : null;
    }
}
