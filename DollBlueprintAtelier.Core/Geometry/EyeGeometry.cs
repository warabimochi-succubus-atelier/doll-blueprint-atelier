using DollBlueprintAtelier.Models;
using DollBlueprintAtelier.Parts;

namespace DollBlueprintAtelier.Geometry;

/// <summary>What a piece of the eye picture is, so each output can give it its own look.</summary>
public enum EyePart
{
    /// <summary>The white of the eye (filled, no line).</summary>
    White,
    Iris,
    Pupil,
    /// <summary>Light spots on the iris.</summary>
    Highlight,
    /// <summary>The upper lash line: a filled band with a small wing at the outer corner.</summary>
    Lash,
    /// <summary>A plain line: the eyebrow, the double-eyelid crease, the lower lid.</summary>
    Line,
}

/// <summary>A piece of the eye picture in view space (y up). Closed pieces are filled; lines are not.</summary>
public sealed record EyeShape(EyePart Part, IReadOnlyList<CubicBezier> Path, bool Closed);

/// <summary>
/// The placeholder eye (SPEC 6.3, D16): an anime-style picture for placing the eyes, not a shape to build. A bold
/// upper lash line with a wing, a tall iris with two highlights, a double-eyelid crease, a short lower lid and an
/// eyebrow. All sizes are fractions of the eye's width (corner to corner).
/// </summary>
public static class EyeGeometry
{
    public static double CenterY(Blueprint bp, EyeGuide e) =>
        bp.Y(LandmarkId.Chin) + (bp.Y(LandmarkId.Crown) - bp.Y(LandmarkId.Chin)) * e.T;

    /// <summary>z of the head's axis in the side view (the neck joint center), from which <see cref="EyeGuide.Z"/> is measured.</summary>
    public static double AxisZ(Blueprint bp) =>
        bp.Joints.ContainsKey(JointId.Neck) ? BlueprintGeometry.JointCenter(bp, JointId.Neck, ViewKind.Side).X : 0;

    /// <summary>The eye's center: front view (the doll's left eye, x ≥ 0) or side view (z, y).</summary>
    public static Vec2 Center(Blueprint bp, EyeGuide e, ViewKind view) =>
        view == ViewKind.Front ? new Vec2(e.X, CenterY(bp, e)) : new Vec2(AxisZ(bp) + e.Z, CenterY(bp, e));

    /// <summary>
    /// The eye seen from the front, centered at <paramref name="c"/>, in drawing order. <paramref name="outward"/> is
    /// +1 when the outer corner is toward +x (the eye right of the center line), −1 for the mirrored eye.
    /// </summary>
    public static List<EyeShape> Front(Vec2 c, double width, int outward = 1)
    {
        // Local units: u across (toward the outer corner), v up, both in eye widths
        Vec2 P(double u, double v) => new(c.X + outward * u * width, c.Y + v * width);
        CubicBezier B(double u0, double v0, double u1, double v1, double u2, double v2, double u3, double v3) =>
            new(P(u0, v0), P(u1, v1), P(u2, v2), P(u3, v3));

        var shapes = new List<EyeShape>
        {
            new(EyePart.White, new[]
            {
                B(-0.50, 0.02, -0.26, 0.50, 0.32, 0.52, 0.52, 0.14),
                B(0.52, 0.14, 0.42, -0.50, -0.26, -0.54, -0.50, 0.02),
            }, true),
            new(EyePart.Iris, Ellipse(P(0.01, -0.02), 0.30 * width, 0.39 * width), true),
            new(EyePart.Pupil, Ellipse(P(0.01, -0.06), 0.14 * width, 0.19 * width), true),
            new(EyePart.Highlight, Ellipse(P(-0.10, 0.13), 0.09 * width, 0.09 * width), true),
            new(EyePart.Highlight, Ellipse(P(0.13, -0.20), 0.045 * width, 0.045 * width), true),
            new(EyePart.Lash, new[]
            {
                B(-0.54, 0.03, -0.27, 0.64, 0.38, 0.66, 0.68, 0.26),
                B(0.68, 0.26, 0.62, 0.22, 0.56, 0.18, 0.52, 0.14),
                B(0.52, 0.14, 0.32, 0.52, -0.26, 0.50, -0.50, 0.02),
                B(-0.50, 0.02, -0.51, 0.02, -0.53, 0.03, -0.54, 0.03),
            }, true),
            // Double-eyelid crease, the lower lid toward the outer corner, the eyebrow
            new(EyePart.Line, new[] { B(-0.20, 0.58, 0.02, 0.68, 0.32, 0.66, 0.48, 0.52) }, false),
            new(EyePart.Line, new[] { B(0.02, -0.41, 0.22, -0.40, 0.38, -0.30, 0.46, -0.16) }, false),
            new(EyePart.Line, new[] { B(-0.42, 0.80, -0.12, 0.94, 0.30, 0.96, 0.58, 0.84) }, false),
        };
        return shapes;
    }

    /// <summary>
    /// The eye seen from the side, centered at <paramref name="c"/>, looking forward (+z): a narrow white with the iris
    /// edge-on at its front, the lash line flicking forward, the eyebrow above.
    /// </summary>
    public static List<EyeShape> Side(Vec2 c, double width)
    {
        Vec2 P(double u, double v) => new(c.X + u * width, c.Y + v * width);
        CubicBezier B(double u0, double v0, double u1, double v1, double u2, double v2, double u3, double v3) =>
            new(P(u0, v0), P(u1, v1), P(u2, v2), P(u3, v3));

        return new List<EyeShape>
        {
            new(EyePart.White, new[]
            {
                B(-0.20, 0.02, -0.10, 0.22, 0.00, 0.30, 0.08, 0.30),
                B(0.08, 0.30, 0.14, 0.10, 0.12, -0.15, 0.06, -0.30),
                B(0.06, -0.30, -0.02, -0.25, -0.12, -0.10, -0.20, 0.02),
            }, true),
            new(EyePart.Iris, Ellipse(P(0.04, -0.01), 0.065 * width, 0.30 * width), true),
            new(EyePart.Pupil, Ellipse(P(0.05, -0.04), 0.03 * width, 0.14 * width), true),
            new(EyePart.Highlight, Ellipse(P(0.03, 0.10), 0.035 * width, 0.05 * width), true),
            new(EyePart.Lash, new[]
            {
                B(-0.22, 0.05, -0.10, 0.30, 0.05, 0.40, 0.18, 0.36),
                B(0.18, 0.36, 0.15, 0.33, 0.11, 0.31, 0.08, 0.30),
                B(0.08, 0.30, 0.00, 0.30, -0.10, 0.22, -0.20, 0.02),
                B(-0.20, 0.02, -0.21, 0.03, -0.22, 0.04, -0.22, 0.05),
            }, true),
            new(EyePart.Line, new[] { B(-0.16, 0.62, -0.06, 0.70, 0.06, 0.72, 0.16, 0.68) }, false),
        };
    }

    /// <summary>An ellipse as four cubic arcs.</summary>
    private static List<CubicBezier> Ellipse(Vec2 c, double rx, double ry)
    {
        const double k = 0.5522847498;
        Vec2 P(double x, double y) => new(c.X + x, c.Y + y);
        return new List<CubicBezier>
        {
            new(P(rx, 0), P(rx, ry * k), P(rx * k, ry), P(0, ry)),
            new(P(0, ry), P(-rx * k, ry), P(-rx, ry * k), P(-rx, 0)),
            new(P(-rx, 0), P(-rx, -ry * k), P(-rx * k, -ry), P(0, -ry)),
            new(P(0, -ry), P(rx * k, -ry), P(rx, -ry * k), P(rx, 0)),
        };
    }

    /// <summary>Default eyes (D16): a little below halfway between the chin and the crown, about a fifth of the head's width wide.</summary>
    public static EyeGuide Default(Blueprint bp)
    {
        double h = bp.Params.TotalHeight;
        var e = new EyeGuide { T = 0.45, X = 0.029 * h, Width = 0.030 * h };
        // Side view: a little inside the face's front at the eye's height
        double y = CenterY(bp, e);
        double front = bp.Contours.TryGetValue(PartCatalog.Head.SideFront, out var sf) &&
            Polyline.XAtY(BlueprintGeometry.Sampled(bp, sf), y) is { } z
            ? z - AxisZ(bp)
            : 0.058 * h;
        e.Z = Math.Round(front - 0.3 * e.Width, 1);
        e.X = Math.Round(e.X, 1);
        e.Width = Math.Round(e.Width, 1);
        return e;
    }
}
