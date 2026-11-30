using DollBlueprintAtelier.Models;
using DollBlueprintAtelier.Parts;

namespace DollBlueprintAtelier.Geometry;

/// <summary>The ear guide (SPEC 6.3, D22) in view space (y up). Sizes are fractions of the ear's height.</summary>
public static class EarGeometry
{
    public static Vec2 Center(Blueprint bp, EarGuide ear) => new(EyeGeometry.AxisZ(bp) + ear.Z, FaceGeometry.Y(bp, ear.T));

    /// <summary>The lobe (the size handle): the ear's bottom.</summary>
    public static Vec2 Lobe(Blueprint bp, EarGuide ear) => Center(bp, ear) + new Vec2(0.02 * ear.Height, -0.5 * ear.Height);

    /// <summary>
    /// The ear seen from the side, facing forward (+z): the outer rim from the top round the back to the lobe and in
    /// toward the face, and an inner fold.
    /// </summary>
    public static List<IReadOnlyList<CubicBezier>> Side(Blueprint bp, EarGuide ear)
    {
        var c = Center(bp, ear);
        double h = ear.Height;
        Vec2 P(double u, double v) => new(c.X + u * h, c.Y + v * h);
        CubicBezier B(double u0, double v0, double u1, double v1, double u2, double v2, double u3, double v3) =>
            new(P(u0, v0), P(u1, v1), P(u2, v2), P(u3, v3));
        var rim = new List<CubicBezier>
        {
            B(0.12, 0.40, 0.02, 0.56, -0.30, 0.56, -0.32, 0.25),
            B(-0.32, 0.25, -0.34, 0.00, -0.18, -0.20, -0.12, -0.32),
            B(-0.12, -0.32, -0.08, -0.42, -0.06, -0.52, 0.02, -0.50),
            B(0.02, -0.50, 0.10, -0.48, 0.12, -0.40, 0.10, -0.30),
        };
        var fold = new List<CubicBezier>
        {
            B(0.04, 0.30, -0.06, 0.36, -0.20, 0.30, -0.20, 0.12),
            B(-0.20, 0.12, -0.20, -0.04, -0.10, -0.16, -0.02, -0.18),
        };
        return new List<IReadOnlyList<CubicBezier>> { rim, fold };
    }

    /// <summary>
    /// The ears in the front view: a small bump on each side of the head's front outline over the ear's height,
    /// standing out by a fifth of its height. Empty when the head's outline does not reach those heights.
    /// </summary>
    public static List<IReadOnlyList<CubicBezier>> Front(Blueprint bp, EarGuide ear)
    {
        var result = new List<IReadOnlyList<CubicBezier>>();
        if (!bp.Contours.TryGetValue(PartCatalog.Head.FrontOuter, out var c)) return result;
        var outline = BlueprintGeometry.Sampled(bp, c);
        double cy = FaceGeometry.Y(bp, ear.T), h = ear.Height;
        double yTop = cy + 0.42 * h, yBottom = cy - 0.45 * h;
        if (Polyline.XAtY(outline, yTop) is not { } xTop || Polyline.XAtY(outline, yBottom) is not { } xBottom) return result;
        double xMid = Math.Max(xTop, xBottom);
        foreach (int side in new[] { 1, -1 })
        {
            Vec2 P(double x, double y) => new(side * x, y);
            result.Add(new[]
            {
                new CubicBezier(P(xTop, yTop), P(xMid + 0.12 * h, yTop + 0.06 * h), P(xMid + 0.22 * h, cy + 0.12 * h), P(xMid + 0.18 * h, cy - 0.05 * h)),
                new CubicBezier(P(xMid + 0.18 * h, cy - 0.05 * h), P(xMid + 0.14 * h, cy - 0.30 * h), P(xBottom + 0.10 * h, yBottom), P(xBottom, yBottom)),
            });
        }
        return result;
    }

    /// <summary>Default ear (D22): from about the eyes' line down past the nose, a little behind the head's center.</summary>
    public static EarGuide Default(Blueprint bp)
    {
        double span = bp.Y(LandmarkId.Crown) - bp.Y(LandmarkId.Chin);
        return new EarGuide
        {
            T = 0.40,
            Z = Math.Round(-0.012 * bp.Params.TotalHeight, 1),
            Height = Math.Round(0.26 * span, 1),
        };
    }
}
