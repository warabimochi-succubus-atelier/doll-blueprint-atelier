using DollBlueprintAtelier.Models;

namespace DollBlueprintAtelier.Geometry;

/// <summary>The eyebrow guide (SPEC 6.3, D23) in view space (y up).</summary>
public static class BrowGeometry
{
    public static Vec2 Center(Blueprint bp, BrowGuide brow) => new(brow.X, FaceGeometry.Y(bp, brow.T));

    /// <summary>The tail (the outer end, the size handle) in the front view.</summary>
    public static Vec2 Tail(Blueprint bp, BrowGuide brow) => Center(bp, brow) + new Vec2(brow.Width / 2, brow.Tilt / 2);

    /// <summary>
    /// The eyebrows in the front view, the doll's left first, then its mirror: a gentle arch from the inner end to the
    /// tail.
    /// </summary>
    public static List<CubicBezier> Front(Blueprint bp, BrowGuide brow)
    {
        var c = Center(bp, brow);
        double w = brow.Width / 2, t = brow.Tilt / 2, arch = 0.22 * brow.Width;
        CubicBezier One(int side)
        {
            Vec2 P(double x, double y) => new(side * (c.X + x), c.Y + y);
            return new CubicBezier(P(-w, -t), P(-0.4 * w, -t * 0.4 + arch), P(0.4 * w, t * 0.4 + arch), P(w, t));
        }
        return new List<CubicBezier> { One(1), One(-1) };
    }

    /// <summary>
    /// The eyebrow in the side view: a short arch above the eye at the eyebrow's height, over the eye's front (it
    /// follows the eye's place in that view).
    /// </summary>
    public static CubicBezier? Side(Blueprint bp, BrowGuide brow)
    {
        if (bp.Eye is not { } eye) return null;
        double z = EyeGeometry.Center(bp, eye, ViewKind.Side).X + 0.05 * eye.Width;
        double y = FaceGeometry.Y(bp, brow.T), d = 0.18 * brow.Width;
        return new CubicBezier(new Vec2(z - d, y - 0.1 * d), new Vec2(z - 0.4 * d, y + 0.35 * d), new Vec2(z + 0.4 * d, y + 0.35 * d), new Vec2(z + d, y));
    }

    /// <summary>Default eyebrow (D23): over the eye, a little longer than it, the tail a little lower than level.</summary>
    public static BrowGuide Default(Blueprint bp)
    {
        var eye = bp.Eye ?? EyeGeometry.Default(bp);
        double span = bp.Y(LandmarkId.Crown) - bp.Y(LandmarkId.Chin);
        return new BrowGuide
        {
            T = Math.Round(eye.T + 0.78 * eye.Width / Math.Max(span, 1e-6), 3),
            X = Math.Round(eye.X + 0.06 * eye.Width, 1),
            Width = Math.Round(1.0 * eye.Width, 1),
            Tilt = Math.Round(-0.06 * eye.Width, 1),
        };
    }
}
