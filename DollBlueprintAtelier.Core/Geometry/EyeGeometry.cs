using DollBlueprintAtelier.Models;
using DollBlueprintAtelier.Parts;

namespace DollBlueprintAtelier.Geometry;

/// <summary>
/// The placeholder eye's picture (SPEC 6.3, D16) in view space (y up): an almond outline, the iris and the pupil.
/// Only for placing the eyes; the proportions are fixed and simple.
/// </summary>
public sealed record EyePicture(IReadOnlyList<CubicBezier> Outline, Vec2 IrisCenter, double IrisRx, double IrisRy, double PupilRx, double PupilRy);

public static class EyeGeometry
{
    /// <summary>Eye height (corner to corner is the width).</summary>
    public const double HeightRatio = 0.5;
    /// <summary>Iris diameter as a fraction of the eye's width.</summary>
    public const double IrisRatio = 0.40;
    public const double PupilRatio = 0.42;

    public static double CenterY(Blueprint bp, EyeGuide e) =>
        bp.Y(LandmarkId.Chin) + (bp.Y(LandmarkId.Crown) - bp.Y(LandmarkId.Chin)) * e.T;

    /// <summary>z of the head's axis in the side view (the neck joint center), from which <see cref="EyeGuide.Z"/> is measured.</summary>
    public static double AxisZ(Blueprint bp) =>
        bp.Joints.ContainsKey(JointId.Neck) ? BlueprintGeometry.JointCenter(bp, JointId.Neck, ViewKind.Side).X : 0;

    /// <summary>The eye's center: front view (the doll's left eye, x ≥ 0) or side view (z, y).</summary>
    public static Vec2 Center(Blueprint bp, EyeGuide e, ViewKind view) =>
        view == ViewKind.Front ? new Vec2(e.X, CenterY(bp, e)) : new Vec2(AxisZ(bp) + e.Z, CenterY(bp, e));

    /// <summary>The eye seen from the front, centered at <paramref name="c"/>.</summary>
    public static EyePicture Front(Vec2 c, double width)
    {
        double w = width / 2, h = width * HeightRatio / 2;
        var l = new Vec2(c.X - w, c.Y);
        var r = new Vec2(c.X + w, c.Y);
        // A cubic's middle reaches 3/4 of its control points' height: the upper lid a little rounder than the lower
        double up = h / 0.75, down = 0.8 * h / 0.75;
        var outline = new List<CubicBezier>
        {
            new(l, new Vec2(c.X - 0.45 * w, c.Y + up), new Vec2(c.X + 0.45 * w, c.Y + up), r),
            new(r, new Vec2(c.X + 0.45 * w, c.Y - down), new Vec2(c.X - 0.45 * w, c.Y - down), l),
        };
        double iris = width * IrisRatio / 2;
        return new EyePicture(outline, c, iris, iris, iris * PupilRatio, iris * PupilRatio);
    }

    /// <summary>
    /// The eye seen from the side, centered at <paramref name="c"/>, looking forward (+z): a narrow almond pointed at
    /// the back, the iris seen edge-on at its front.
    /// </summary>
    public static EyePicture Side(Vec2 c, double width)
    {
        double d = width * 0.22, h = width * HeightRatio / 2;
        var back = new Vec2(c.X - d, c.Y);
        var front = new Vec2(c.X + d, c.Y);
        var outline = new List<CubicBezier>
        {
            new(back, new Vec2(c.X, c.Y + h * 0.9), new Vec2(front.X, c.Y + h * 1.2), front),
            new(front, new Vec2(front.X, c.Y - h), new Vec2(c.X, c.Y - h * 0.75), back),
        };
        double iris = width * IrisRatio / 2;
        var irisCenter = new Vec2(c.X + d * 0.7, c.Y);
        return new EyePicture(outline, irisCenter, iris * 0.22, iris, iris * 0.1, iris * PupilRatio);
    }

    /// <summary>Default eyes (D16): halfway between the chin and the crown, about a fifth of the head's width wide.</summary>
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
