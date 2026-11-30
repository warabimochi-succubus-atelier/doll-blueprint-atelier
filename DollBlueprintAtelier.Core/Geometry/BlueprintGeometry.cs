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

    /// <summary>
    /// The two sides of a part in a view, as Béziers from bottom to top in view space: (positive side, negative side).
    /// For a symmetric part's front view the negative side is the positive one mirrored about the body's center line.
    /// Null when the part's contours are missing.
    /// </summary>
    public static (IReadOnlyList<CubicBezier> Pos, IReadOnlyList<CubicBezier> Neg)? Sides(Blueprint bp, PartDefinition part, ViewKind view)
    {
        string posId = view == ViewKind.Front ? part.FrontOuter : part.SideFront;
        if (!bp.Contours.TryGetValue(posId, out var pos)) return null;
        var posCurve = Curve(bp, pos);
        if (view == ViewKind.Front && part.Symmetric)
        {
            double axis = JointCenter(bp, part.AxisJoint, ViewKind.Front).X;
            Vec2 M(Vec2 p) => new(2 * axis - p.X, p.Y);
            return (posCurve, posCurve.Select(b => new CubicBezier(M(b.P0), M(b.C1), M(b.C2), M(b.P1))).ToList());
        }
        string negId = view == ViewKind.Front ? part.FrontInner : part.SideBack;
        if (!bp.Contours.TryGetValue(negId, out var neg)) return null;
        return (posCurve, Curve(bp, neg));
    }

    /// <summary>
    /// The closed outline of a part in a view (view space): positive side upward, across the top, negative side
    /// downward, then back along <paramref name="bottom"/> (the foot's curved sole) or a straight line.
    /// </summary>
    public static List<CubicBezier>? OutlineLoop(Blueprint bp, PartDefinition part, ViewKind view, IReadOnlyList<CubicBezier>? bottom = null)
    {
        // The hand's side view is its outline (D15)
        if (part.PalmSide && view == ViewKind.Side) return HandGeometry.SideLoop(bp);
        if (Sides(bp, part, view) is not { } s) return null;
        var loop = new List<CubicBezier>(s.Pos);
        var top = s.Pos[^1].P1;
        var negTop = s.Neg[^1].P1;
        loop.Add(Line(top, negTop));
        loop.AddRange(s.Neg.Reverse().Select(b => new CubicBezier(b.P1, b.C2, b.C1, b.P0)));
        var negBottom = s.Neg[0].P0;
        if (bottom is { Count: > 0 }) loop.AddRange(bottom);
        else loop.Add(Line(negBottom, s.Pos[0].P0));
        return loop;
    }

    private static CubicBezier Line(Vec2 a, Vec2 b) => new(a, Vec2.Lerp(a, b, 1 / 3.0), Vec2.Lerp(a, b, 2 / 3.0), b);

    public static double SectionY(Blueprint bp, Section s) => bp.Y(s.From) + (bp.Y(s.To) - bp.Y(s.From)) * s.T;

    /// <summary>The ellipse of a part at height y, or null when a contour does not reach that height.</summary>
    public static SectionEllipse? SectionAt(Blueprint bp, PartDefinition part, double y)
    {
        double? outer = XAt(part.FrontOuter);
        double? inner = part.Symmetric
            ? outer is { } o ? 2 * AxisAt(bp, part.AxisFrom, part.AxisTo, ViewKind.Front, y) - o : null
            : XAt(part.FrontInner);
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
