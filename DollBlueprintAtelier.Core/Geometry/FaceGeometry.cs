using DollBlueprintAtelier.Models;
using DollBlueprintAtelier.Parts;

namespace DollBlueprintAtelier.Geometry;

/// <summary>The jaw line and mouth guides (SPEC 6.3, D20) in view space (y up).</summary>
public static class FaceGeometry
{
    public const double MinT = -0.3;

    public static double Y(Blueprint bp, double t) =>
        bp.Y(LandmarkId.Chin) + (bp.Y(LandmarkId.Crown) - bp.Y(LandmarkId.Chin)) * t;

    public static double T(Blueprint bp, double y)
    {
        double span = bp.Y(LandmarkId.Crown) - bp.Y(LandmarkId.Chin);
        return Math.Abs(span) < 1e-9 ? 0 : Math.Clamp((y - bp.Y(LandmarkId.Chin)) / span, MinT, 1);
    }

    /// <summary>A jaw point in its view: front (x from the center line) or side (z).</summary>
    public static Vec2 Point(Blueprint bp, GuidePoint p, ViewKind view) =>
        new(view == ViewKind.Front ? p.X : EyeGeometry.AxisZ(bp) + p.X, Y(bp, p.T));

    /// <summary>The outline point a jaw grows out of (view space), or null when that contour is missing.</summary>
    public static Vec2? Anchor(Blueprint bp, FaceGuide face, ViewKind view)
    {
        string id = view == ViewKind.Front ? PartCatalog.Head.FrontOuter : PartCatalog.Head.SideFront;
        if (!bp.Contours.TryGetValue(id, out var c) || c.Points.Count == 0) return null;
        int i = Math.Clamp(view == ViewKind.Front ? face.JawFrontFrom : face.JawSideFrom, 0, c.Points.Count - 1);
        return BlueprintGeometry.PointPosition(bp, c, c.Points[i]);
    }

    /// <summary>The contour a jaw grows out of in a view.</summary>
    public static string AnchorContour(ViewKind view) => view == ViewKind.Front ? PartCatalog.Head.FrontOuter : PartCatalog.Head.SideFront;

    /// <summary>
    /// The front jaw line, one smooth curve from one cheek through the chin to the other cheek (the right half mirrored).
    /// It starts at the outline point it grows out of.
    /// </summary>
    public static IReadOnlyList<CubicBezier> JawFront(Blueprint bp, FaceGuide face)
    {
        var half = face.JawFront.Select(p => Point(bp, p, ViewKind.Front)).ToList();
        if (Anchor(bp, face, ViewKind.Front) is { } a) half.Insert(0, a);
        if (half.Count < 2) return Array.Empty<CubicBezier>();
        var pts = new List<Vec2>(half);
        for (int i = half.Count - 2; i >= 0; i--) pts.Add(new Vec2(-half[i].X, half[i].Y));
        return CatmullRom.ToBeziers(pts);
    }

    public static IReadOnlyList<CubicBezier> JawSide(Blueprint bp, FaceGuide face)
    {
        var pts = face.JawSide.Select(p => Point(bp, p, ViewKind.Side)).ToList();
        if (Anchor(bp, face, ViewKind.Side) is { } a) pts.Insert(0, a);
        return pts.Count < 2 ? Array.Empty<CubicBezier>() : CatmullRom.ToBeziers(pts);
    }

    /// <summary>The mouth's center: front view (on the center line) or side view (on the face's front).</summary>
    public static Vec2 MouthCenter(Blueprint bp, FaceGuide face, ViewKind view) =>
        new(view == ViewKind.Front ? 0 : EyeGeometry.AxisZ(bp) + face.MouthZ, Y(bp, face.MouthT));

    /// <summary>The mouth in the front view: a short line, its corners a little up (a gentle smile).</summary>
    public static CubicBezier MouthFront(Blueprint bp, FaceGuide face)
    {
        var c = MouthCenter(bp, face, ViewKind.Front);
        double w = face.MouthWidth / 2;
        return new CubicBezier(new Vec2(c.X - w, c.Y + 0.12 * w), new Vec2(c.X - 0.4 * w, c.Y - 0.22 * w),
            new Vec2(c.X + 0.4 * w, c.Y - 0.22 * w), new Vec2(c.X + w, c.Y + 0.12 * w));
    }

    /// <summary>The mouth in the side view: a short mark from the face's front going back, a little down.</summary>
    public static CubicBezier MouthSide(Blueprint bp, FaceGuide face)
    {
        var c = MouthCenter(bp, face, ViewKind.Side);
        double d = Math.Max(0.6, face.MouthWidth * 0.3);
        return new CubicBezier(c, c + new Vec2(-d / 3, -d * 0.05), c + new Vec2(-2 * d / 3, -d * 0.12), c + new Vec2(-d, -d * 0.1));
    }

    /// <summary>
    /// Default guides (D20): the jaw from the cheek (on the head's front outline) to the chin line, back to under the
    /// ear in the side view; the mouth a little above the chin, on the face's front.
    /// </summary>
    public static FaceGuide Default(Blueprint bp)
    {
        double h = bp.Params.TotalHeight;
        double axisZ = EyeGeometry.AxisZ(bp);
        double? XAt(string id, double y) => bp.Contours.TryGetValue(id, out var c) ? Polyline.XAtY(BlueprintGeometry.Sampled(bp, c), y) : null;

        // Grow out of the outline points nearest the cheek (front) and the chin (side)
        int frontFrom = Nearest(PartCatalog.Head.FrontOuter, Y(bp, 0.40));
        int sideFrom = Nearest(PartCatalog.Head.SideFront, Y(bp, 0.0));
        var cheek = Anchor(bp, new FaceGuide { JawFrontFrom = frontFrom }, ViewKind.Front) ?? new Vec2(0.055 * h, Y(bp, 0.4));
        double cheekX = cheek.X;
        double chinZ = (Anchor(bp, new FaceGuide { JawSideFrom = sideFrom }, ViewKind.Side)?.X ?? axisZ + 0.04 * h) - axisZ;
        double mouthT = 0.22;
        double mouthZ = (XAt(PartCatalog.Head.SideFront, Y(bp, mouthT)) ?? axisZ + 0.05 * h) - axisZ - 0.3;
        static double R(double v) => Math.Round(v, 1);
        return new FaceGuide
        {
            JawFrontFrom = frontFrom,
            JawFront = new List<GuidePoint>
            {
                new(0.13, R(0.62 * cheekX)),
                new(0.00, 0),
            },
            JawSideFrom = sideFrom,
            JawSide = new List<GuidePoint>
            {
                new(0.03, R(0.30 * chinZ)),
                new(0.10, R(-0.004 * h)),
                new(0.36, R(-0.010 * h)),
            },
            MouthT = mouthT,
            MouthWidth = R(0.016 * h),
            MouthZ = R(mouthZ),
        };

        int Nearest(string id, double y)
        {
            if (!bp.Contours.TryGetValue(id, out var c) || c.Points.Count == 0) return 0;
            var ys = c.Points.Select(p => BlueprintGeometry.PointY(bp, p)).ToList();
            return ys.IndexOf(ys.MinBy(v => Math.Abs(v - y)));
        }
    }
}
