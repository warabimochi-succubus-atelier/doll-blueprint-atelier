namespace DollBlueprintAtelier.Geometry;

/// <summary>
/// Centripetal Catmull-Rom spline (SPEC 4.4): passes through every control point, without cusps or loops inside a
/// segment. Converted to cubic Béziers for drawing (SVG / PDF / WPF) and sampled into polylines for measuring.
/// </summary>
public static class CatmullRom
{
    /// <summary>Centripetal parameterization.</summary>
    public const double Alpha = 0.5;

    public static IReadOnlyList<CubicBezier> ToBeziers(IReadOnlyList<Vec2> points)
    {
        var result = new List<CubicBezier>();
        int n = points.Count;
        if (n < 2) return result;

        for (int i = 0; i < n - 1; i++)
        {
            Vec2 p1 = points[i], p2 = points[i + 1];
            // The curve ends get a mirrored phantom point, so the end tangent follows the neighboring segment
            Vec2 p0 = i > 0 ? points[i - 1] : p1 * 2 - p2;
            Vec2 p3 = i + 2 < n ? points[i + 2] : p2 * 2 - p1;

            double d0 = Knot(p0, p1), d1 = Knot(p1, p2), d2 = Knot(p2, p3);

            // Tangents with respect to the knot parameter (non-uniform Catmull-Rom), then Hermite → Bézier
            Vec2 m1 = (p1 - p0) / d0 - (p2 - p0) / (d0 + d1) + (p2 - p1) / d1;
            Vec2 m2 = (p2 - p1) / d1 - (p3 - p1) / (d1 + d2) + (p3 - p2) / d2;
            Vec2 c1 = p1 + m1 * (d1 / 3.0);
            Vec2 c2 = p2 - m2 * (d1 / 3.0);
            result.Add(new CubicBezier(p1, c1, c2, p2));
        }
        return result;
    }

    /// <summary>A closed loop through the points (the last segment returns to the first point).</summary>
    public static IReadOnlyList<CubicBezier> ToBeziersClosed(IReadOnlyList<Vec2> points)
    {
        var result = new List<CubicBezier>();
        int n = points.Count;
        if (n < 3) return result;
        for (int i = 0; i < n; i++)
        {
            Vec2 p0 = points[(i - 1 + n) % n], p1 = points[i], p2 = points[(i + 1) % n], p3 = points[(i + 2) % n];
            result.Add(Segment(p0, p1, p2, p3));
        }
        return result;
    }

    private static CubicBezier Segment(Vec2 p0, Vec2 p1, Vec2 p2, Vec2 p3)
    {
        double d0 = Knot(p0, p1), d1 = Knot(p1, p2), d2 = Knot(p2, p3);
        Vec2 m1 = (p1 - p0) / d0 - (p2 - p0) / (d0 + d1) + (p2 - p1) / d1;
        Vec2 m2 = (p2 - p1) / d1 - (p3 - p1) / (d1 + d2) + (p3 - p2) / d2;
        return new CubicBezier(p1, p1 + m1 * (d1 / 3.0), p2 - m2 * (d1 / 3.0), p2);
    }

    /// <summary>Polyline through the spline, <paramref name="stepsPerSegment"/> pieces per segment.</summary>
    public static List<Vec2> Sample(IReadOnlyList<Vec2> points, int stepsPerSegment = 32)
    {
        var beziers = ToBeziers(points);
        var result = new List<Vec2>();
        if (beziers.Count == 0)
        {
            result.AddRange(points);
            return result;
        }
        result.Add(beziers[0].P0);
        foreach (var b in beziers)
            for (int s = 1; s <= stepsPerSegment; s++)
                result.Add(b.At(s / (double)stepsPerSegment));
        return result;
    }

    private static double Knot(Vec2 a, Vec2 b) => Math.Max(Math.Pow(Vec2.Distance(a, b), Alpha), 1e-6);
}

public static class Polyline
{
    /// <summary>
    /// The x where the polyline crosses height <paramref name="y"/> (first crossing from the start), or null when it
    /// never reaches that height. Exact at the ends, so a curve that ends at a joint center gives its end point.
    /// </summary>
    public static double? XAtY(IReadOnlyList<Vec2> line, double y)
    {
        for (int i = 0; i < line.Count - 1; i++)
        {
            Vec2 a = line[i], b = line[i + 1];
            double lo = Math.Min(a.Y, b.Y), hi = Math.Max(a.Y, b.Y);
            if (y < lo - 1e-9 || y > hi + 1e-9) continue;
            if (Math.Abs(b.Y - a.Y) < 1e-12) return Math.Max(a.X, b.X);
            double t = (y - a.Y) / (b.Y - a.Y);
            return a.X + (b.X - a.X) * t;
        }
        return null;
    }

    public static double Length(IReadOnlyList<Vec2> line)
    {
        double sum = 0;
        for (int i = 0; i < line.Count - 1; i++) sum += Vec2.Distance(line[i], line[i + 1]);
        return sum;
    }
}
