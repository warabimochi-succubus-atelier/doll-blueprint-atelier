using DollBlueprintAtelier.Geometry;
using DollBlueprintAtelier.Models;
using DollBlueprintAtelier.Parts;
using DollBlueprintAtelier.Proportions;

namespace DollBlueprintAtelier.Tests;

public class GeometryTests
{
    [Fact]
    public void Spline_passes_through_every_control_point()
    {
        var pts = new List<Vec2> { new(10, 0), new(14, 20), new(18, 45), new(16, 80), new(20, 100) };
        var beziers = CatmullRom.ToBeziers(pts);
        Assert.Equal(pts.Count - 1, beziers.Count);
        for (int i = 0; i < beziers.Count; i++)
        {
            Assert.Equal(pts[i], beziers[i].P0);
            Assert.Equal(pts[i + 1], beziers[i].P1);
        }
    }

    [Fact]
    public void Spline_through_collinear_points_is_the_straight_line()
    {
        var pts = new List<Vec2> { new(0, 0), new(5, 10), new(10, 20), new(15, 30) };
        foreach (var p in CatmullRom.Sample(pts, 16))
            Assert.Equal(p.Y / 2, p.X, 6);
    }

    [Fact]
    public void XAtY_interpolates_and_returns_null_out_of_range()
    {
        var line = new List<Vec2> { new(0, 0), new(10, 10), new(10, 20) };
        Assert.Equal(5, Polyline.XAtY(line, 5)!.Value, 9);
        Assert.Equal(10, Polyline.XAtY(line, 15)!.Value, 9);
        Assert.Null(Polyline.XAtY(line, 25));
    }

    [Fact]
    public void Preset_quarter_scale_gives_expected_landmarks()
    {
        var bp = BlueprintGenerator.Create("1/4", 6.5);
        Assert.Equal(420, bp.Y(LandmarkId.Crown));
        Assert.Equal(0, bp.Y(LandmarkId.Sole));
        Assert.Equal(420 - 420 / 6.5, bp.Y(LandmarkId.Chin), 6);
        // Reference lines stay in order from top to bottom
        var ys = Names.LandmarksTopDown.Select(bp.Y).ToList();
        for (int i = 1; i < ys.Count; i++) Assert.True(ys[i] < ys[i - 1], $"{Names.LandmarksTopDown[i]} は上の線より下");
    }

    [Fact]
    public void Contour_follows_moved_reference_line_in_both_views()
    {
        var bp = BlueprintGenerator.Create("1/4", 6.5);
        var c = bp.Contours[PartCatalog.Thigh.FrontOuter];
        var s = bp.Contours[PartCatalog.Thigh.SideFront];
        double before = BlueprintGeometry.PointPosition(bp, c, c.Points[2]).Y;
        double beforeSide = BlueprintGeometry.PointPosition(bp, s, s.Points[2]).Y;
        bp.Landmarks[LandmarkId.Hip] += 10;
        // t = 0.5 between knee and hip, so the middle point moves by half
        Assert.Equal(before + 5, BlueprintGeometry.PointPosition(bp, c, c.Points[2]).Y, 9);
        Assert.Equal(beforeSide + 5, BlueprintGeometry.PointPosition(bp, s, s.Points[2]).Y, 9);
    }

    [Fact]
    public void Section_at_a_control_point_matches_its_offsets()
    {
        var bp = BlueprintGenerator.Create("1/4", 6.5);
        var part = PartCatalog.Thigh;
        var p = bp.Contours[part.FrontOuter].Points[2];
        double y = BlueprintGeometry.PointY(bp, p);
        var e = BlueprintGeometry.SectionAt(bp, part, y)!;
        double width = p.Offset + bp.Contours[part.FrontInner].Points[2].Offset;
        double depth = bp.Contours[part.SideFront].Points[2].Offset + bp.Contours[part.SideBack].Points[2].Offset;
        Assert.Equal(width, e.Width, 3);
        Assert.Equal(depth, e.Depth, 3);
    }
}
