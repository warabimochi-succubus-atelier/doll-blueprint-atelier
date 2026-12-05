using DollBlueprintAtelier.Geometry;
using DollBlueprintAtelier.Models;

namespace DollBlueprintAtelier.Underlays;

/// <summary>How a draft is fitted to the design (SPEC 5.1).</summary>
public enum UnderlayFit
{
    /// <summary>1 point: move the clicked sole point onto the sole / center line, keeping the size.</summary>
    Sole,
    /// <summary>2 points (crown, then sole): scale so their height difference is the total height, then align the sole.</summary>
    CrownAndSole,
    /// <summary>2 points and a length: scale so the two points are that far apart, keeping the first point in place.</summary>
    Distance,
}

/// <summary>Placement math between the straightened draft ("plane", y down) and a view (mm, y up).</summary>
public static class UnderlayMath
{
    public const double MinScale = 1e-4;

    public static int PointsNeeded(UnderlayFit fit) => fit == UnderlayFit.Sole ? 1 : 2;

    /// <summary>Size of the plane: the rectangle in mm, or the (rotated) image in pixels.</summary>
    public static (double Width, double Height) PlaneSize(Underlay u, EmbeddedImage image)
    {
        if (u.IsRectified) return (u.RectWidthMm, u.RectHeightMm);
        return u.Rotation % 2 == 0 ? (image.PixelWidth, image.PixelHeight) : (image.PixelHeight, image.PixelWidth);
    }

    public static Vec2 PlaneToView(Underlay u, double planeWidth, Vec2 p)
    {
        double px = u.FlipX ? planeWidth - p.X : p.X;
        return new Vec2(u.OffsetX + u.Scale * px, u.OffsetY - u.Scale * p.Y);
    }

    public static Vec2 ViewToPlane(Underlay u, double planeWidth, Vec2 v)
    {
        double px = (v.X - u.OffsetX) / u.Scale;
        return new Vec2(u.FlipX ? planeWidth - px : px, (u.OffsetY - v.Y) / u.Scale);
    }

    /// <summary>The plane's rectangle in view space (left, bottom, width, height; y up).</summary>
    public static RectMm ViewRect(Underlay u, double planeWidth, double planeHeight) =>
        new(u.OffsetX, u.OffsetY - planeHeight * u.Scale, planeWidth * u.Scale, planeHeight * u.Scale);

    /// <summary>
    /// Starting placement: a straightened draft at actual size (scale 1), otherwise scaled so its height is a little
    /// more than the total height; centered on the view's center line with the bottom at the sole.
    /// </summary>
    public static void PlaceInitially(Underlay u, EmbeddedImage image, double totalHeight)
    {
        var (w, h) = PlaneSize(u, image);
        u.Scale = u.IsRectified ? 1 : totalHeight * 1.1 / h;
        u.OffsetX = -w * u.Scale / 2;
        u.OffsetY = h * u.Scale;
    }

    /// <summary>
    /// Applies a fit from clicked points given in view space (SPEC 5.1). The target of the sole is (0, 0): the
    /// center line in the front view, the plumb line in the side view.
    /// </summary>
    /// <exception cref="ArgumentException">The points cannot define the fit (e.g. the crown is not above the sole).</exception>
    public static void Fit(Underlay u, double planeWidth, UnderlayFit fit, IReadOnlyList<Vec2> viewPoints,
        double totalHeight, double distanceMm = 0)
    {
        if (viewPoints.Count < PointsNeeded(fit)) throw new ArgumentException("点が足りません。");
        var plane = viewPoints.Select(v => ViewToPlane(u, planeWidth, v)).ToList();
        switch (fit)
        {
            case UnderlayFit.Sole:
                AlignSole(u, planeWidth, plane[0]);
                break;
            case UnderlayFit.CrownAndSole:
            {
                double dy = plane[1].Y - plane[0].Y; // plane y grows downward: the sole is below the crown
                if (dy <= 1e-9) throw new ArgumentException("頭頂、足裏の順に、頭頂が上になるようにクリックしてください。");
                u.Scale = totalHeight / dy;
                AlignSole(u, planeWidth, plane[1]);
                break;
            }
            case UnderlayFit.Distance:
            {
                if (distanceMm <= 0) throw new ArgumentException("長さは 0 より大きい値にしてください。");
                double d = Vec2.Distance(plane[0], plane[1]);
                if (d <= 1e-9) throw new ArgumentException("2 点が同じ位置です。離れた 2 点をクリックしてください。");
                var keep = PlaneToView(u, planeWidth, plane[0]);
                u.Scale = Math.Max(MinScale, distanceMm / d);
                var moved = PlaneToView(u, planeWidth, plane[0]);
                u.OffsetX += keep.X - moved.X;
                u.OffsetY += keep.Y - moved.Y;
                break;
            }
        }
        // Points clicked almost on top of each other give a huge scale: refused (the caller puts the draft back), as
        // the design could not be saved as a file the app opens again
        if (!(u.Scale <= DesignLimits.MaxValue) || !(Math.Abs(u.OffsetX) <= DesignLimits.MaxValue) ||
            !(Math.Abs(u.OffsetY) <= DesignLimits.MaxValue))
            throw new ArgumentException("下書きの倍率が大きくなりすぎます。もっと離れた 2 点をクリックしてください。");
    }

    /// <summary>Moves the plane so <paramref name="sole"/> (plane coordinates) lands on view (0, 0).</summary>
    private static void AlignSole(Underlay u, double planeWidth, Vec2 sole)
    {
        var at = PlaneToView(u, planeWidth, sole);
        u.OffsetX -= at.X;
        u.OffsetY -= at.Y;
    }
}
