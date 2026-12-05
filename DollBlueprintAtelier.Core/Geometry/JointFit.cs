using DollBlueprintAtelier.Models;
using DollBlueprintAtelier.Parts;

namespace DollBlueprintAtelier.Geometry;

/// <summary>A part that ends at a joint: the joint sits at its top end (last contour points) or its bottom end (first).</summary>
public sealed record JointEnd(PartDefinition Part, JointId Joint, bool AtTop);

/// <summary>
/// Fits a ball joint and the outline of a part ending at it to each other (SPEC 5, D26). The part's end points (one
/// per contour: front outer / inner, side front / back) sit on the reference line of the joint center; there the
/// circle's edge on the contour's side is where the outline should run.
/// </summary>
public static class JointFit
{
    /// <summary>
    /// The parts that end at <paramref name="joint"/> (e.g. the knee: the thigh's bottom and the shin's top). Joints
    /// drawn on a part besides its ends (the hips on the hips part, the shoulders on the chest) are not ends.
    /// </summary>
    public static IEnumerable<JointEnd> EndsAt(JointId joint)
    {
        foreach (var part in PartCatalog.All)
        {
            if (part.TopJoint == joint) yield return new JointEnd(part, joint, AtTop: true);
            if (part.BottomJoint == joint) yield return new JointEnd(part, joint, AtTop: false);
        }
    }

    /// <summary>The joint end a contour's end point belongs to, or null for an interior point or an end without a joint.</summary>
    public static JointEnd? EndOfPoint(string contourId, int index, int count)
    {
        if (PartCatalog.OfContour(contourId) is not { } part) return null;
        if (index == count - 1 && part.TopJoint is { } top) return new JointEnd(part, top, AtTop: true);
        if (index == 0 && part.BottomJoint is { } bottom) return new JointEnd(part, bottom, AtTop: false);
        return null;
    }

    /// <summary>The contours of the part that reach the joint, with the end point at the joint.</summary>
    private static IEnumerable<(Contour Contour, ControlPoint Point)> EndPoints(Blueprint bp, JointEnd end)
    {
        foreach (var id in end.Part.ContourIds)
        {
            if (!bp.Contours.TryGetValue(id, out var c) || c.Points.Count == 0) continue;
            yield return (c, end.AtTop ? c.Points[^1] : c.Points[0]);
        }
    }

    /// <summary>
    /// Half the circle's width at height <paramref name="y"/>, or null when the circle does not reach it (a joint moved
    /// off its reference line by more than its radius).
    /// </summary>
    private static double? HalfChord(Blueprint bp, JointId joint, double y)
    {
        if (!bp.Joints.TryGetValue(joint, out var j)) return null;
        double r = j.Diameter / 2, dy = y - BlueprintGeometry.JointY(bp, joint);
        return Math.Abs(dy) >= r ? null : Math.Sqrt(r * r - dy * dy);
    }

    /// <summary>
    /// Moves the part's end points at the joint onto the circle's edge in both views: the front view's width and the
    /// side view's depth there become the joint's diameter (when the joint center is on the reference line). Returns
    /// the number of points moved.
    /// </summary>
    public static int FitContoursToJoint(Blueprint bp, JointEnd end, double minOffset)
    {
        int moved = 0;
        foreach (var (c, p) in EndPoints(bp, end))
        {
            double y = BlueprintGeometry.PointY(bp, p);
            if (HalfChord(bp, end.Joint, y) is not { } half) continue;
            double center = BlueprintGeometry.JointCenter(bp, end.Joint, c.View).X;
            double sign = c.Side == ContourSide.Positive ? 1 : -1;
            double axis = BlueprintGeometry.AxisAt(bp, c.AxisFrom, c.AxisTo, c.View, y);
            // Held within the design's limits: a nearly flat axis can put the distance from it far out
            p.Offset = Math.Max(minOffset, DesignLimits.Clamp(sign * (center + sign * half - axis)));
            moved++;
        }
        return moved;
    }

    /// <summary>
    /// The joint diameter whose circle touches the nearest of the part's end points at the joint (the center stays),
    /// so the ball is inside the outline in both views. Null when the part has no end points there.
    /// </summary>
    public static double? DiameterFromContours(Blueprint bp, JointEnd end)
    {
        if (!bp.Joints.ContainsKey(end.Joint)) return null;
        double jy = BlueprintGeometry.JointY(bp, end.Joint);
        double? best = null;
        foreach (var (c, p) in EndPoints(bp, end))
        {
            var pos = BlueprintGeometry.PointPosition(bp, c, p);
            double sign = c.Side == ContourSide.Positive ? 1 : -1;
            // Distance across from the center to the outline, on the contour's own side
            double across = Math.Max(0, sign * (pos.X - BlueprintGeometry.JointCenter(bp, end.Joint, c.View).X));
            double dy = pos.Y - jy;
            double r = Math.Sqrt(across * across + dy * dy);
            if (best is null || r < best) best = r;
        }
        return best is { } radius ? 2 * radius : null;
    }
}
