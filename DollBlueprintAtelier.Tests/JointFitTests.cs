using DollBlueprintAtelier.Editing;
using DollBlueprintAtelier.Geometry;
using DollBlueprintAtelier.Models;
using DollBlueprintAtelier.Parts;
using DollBlueprintAtelier.Proportions;

namespace DollBlueprintAtelier.Tests;

public class JointFitTests
{
    private static EditorSession NewSession() => new(BlueprintGenerator.Create(420, 6.5));

    private static JointEnd ThighAtHip => new(PartCatalog.Thigh, JointId.Hip, AtTop: true);

    private static Handle JointHandle(EditorSession s, JointId joint) =>
        s.Scene.Handles.First(h => h.Kind == HandleKind.JointCenter && h.Joint == joint && h.View == ViewKind.Front);

    /// <summary>Distance from the joint center to the part's end point of a contour, in that contour's view.</summary>
    private static double EndDistance(Blueprint bp, string contourId, JointId joint, bool atTop)
    {
        var c = bp.Contours[contourId];
        var pos = BlueprintGeometry.PointPosition(bp, c, atTop ? c.Points[^1] : c.Points[0]);
        return Vec2.Distance(pos, BlueprintGeometry.JointCenter(bp, joint, c.View));
    }

    [Fact]
    public void Fitting_the_thigh_to_the_hip_ball_puts_its_top_points_on_the_circle_in_both_views()
    {
        var s = NewSession();
        var bp = s.Blueprint;
        double r = bp.Joints[JointId.Hip].Diameter / 2;
        // The default thigh is wider than the ball at the hip
        Assert.True(EndDistance(bp, PartCatalog.Thigh.FrontOuter, JointId.Hip, true) > r + 1);

        Assert.True(s.FitContoursToJoint(ThighAtHip));

        foreach (var id in PartCatalog.Thigh.ContourIds)
            Assert.Equal(r, EndDistance(s.Blueprint, id, JointId.Hip, true), 6);
        var top = BlueprintGeometry.SectionAt(s.Blueprint, PartCatalog.Thigh, BlueprintGeometry.JointY(s.Blueprint, JointId.Hip))!;
        Assert.Equal(2 * r, top.Width, 3);
        Assert.Equal(2 * r, top.Depth, 3);
        // The knee end is left alone
        Assert.Equal(BlueprintGenerator.Create(420, 6.5).Contours[PartCatalog.Thigh.FrontOuter].Points[0].Offset,
            s.Blueprint.Contours[PartCatalog.Thigh.FrontOuter].Points[0].Offset, 9);
    }

    [Fact]
    public void Fitting_contours_follows_a_joint_moved_off_its_reference_line()
    {
        var s = NewSession();
        var hip = s.Blueprint.Joints[JointId.Hip];
        hip.YOffset = 3;
        hip.Z = 2;
        s.FitContoursToJoint(ThighAtHip);
        foreach (var id in PartCatalog.Thigh.ContourIds)
            Assert.Equal(hip.Diameter / 2, EndDistance(s.Blueprint, id, JointId.Hip, true), 6);
    }

    [Fact]
    public void Fitting_the_hip_ball_to_the_thigh_touches_the_nearest_outline_and_stays_inside()
    {
        var s = NewSession();
        var bp = s.Blueprint;
        var center = bp.Joints[JointId.Hip];
        double x = center.X, z = center.Z;
        double nearest = PartCatalog.Thigh.ContourIds.Min(id => EndDistance(bp, id, JointId.Hip, true));

        Assert.True(s.FitJointToContours(ThighAtHip));

        var hip = s.Blueprint.Joints[JointId.Hip];
        Assert.Equal(2 * nearest, hip.Diameter, 6);
        Assert.Equal(x, hip.X);
        Assert.Equal(z, hip.Z);
        foreach (var id in PartCatalog.Thigh.ContourIds)
            Assert.True(EndDistance(s.Blueprint, id, JointId.Hip, true) >= hip.Diameter / 2 - 1e-9);
    }

    [Fact]
    public void Fitting_both_ways_after_each_other_is_exact()
    {
        var s = NewSession();
        s.FitJointToContours(ThighAtHip);
        double d = s.Blueprint.Joints[JointId.Hip].Diameter;
        s.FitContoursToJoint(ThighAtHip);
        Assert.Equal(d, s.Blueprint.Joints[JointId.Hip].Diameter);
        foreach (var id in PartCatalog.Thigh.ContourIds)
            Assert.Equal(d / 2, EndDistance(s.Blueprint, id, JointId.Hip, true), 6);
    }

    [Fact]
    public void Each_fit_is_one_undo_step()
    {
        var s = NewSession();
        string Offsets() => string.Join(",", PartCatalog.Thigh.ContourIds.Select(id => s.Blueprint.Contours[id].Points[^1].Offset));
        string before = Offsets();
        double diameter = s.Blueprint.Joints[JointId.Hip].Diameter;

        s.FitContoursToJoint(ThighAtHip);
        Assert.NotEqual(before, Offsets());
        s.Undo();
        Assert.Equal(before, Offsets());

        s.FitJointToContours(ThighAtHip);
        Assert.NotEqual(diameter, s.Blueprint.Joints[JointId.Hip].Diameter);
        s.Undo();
        Assert.Equal(diameter, s.Blueprint.Joints[JointId.Hip].Diameter);
    }

    [Fact]
    public void A_locked_part_is_not_fitted_and_offers_no_action_to_fit_it()
    {
        var s = NewSession();
        s.SetPartEditable(PartCatalog.Thigh.Id, false);
        string before = string.Join(",", PartCatalog.Thigh.ContourIds.Select(id => s.Blueprint.Contours[id].Points[^1].Offset));

        Assert.False(s.FitContoursToJoint(ThighAtHip));
        Assert.Equal(before, string.Join(",", PartCatalog.Thigh.ContourIds.Select(id => s.Blueprint.Contours[id].Points[^1].Offset)));
        Assert.False(s.CanUndo);

        s.Select(JointHandle(s, JointId.Hip));
        var labels = s.SelectedActions().Select(a => a.Label).ToList();
        Assert.DoesNotContain("太ももの輪郭を股関節の球に合わせる", labels);
        // The ball can still be fitted to it: that changes the joint, not the part
        Assert.Contains("股関節の球を太ももの輪郭に合わせる", labels);
    }

    [Fact]
    public void A_joint_offers_both_fits_for_each_part_ending_at_it()
    {
        var s = NewSession();
        s.Select(JointHandle(s, JointId.Knee));
        var labels = s.SelectedActions().Select(a => a.Label).ToList();
        Assert.Equal(new[]
        {
            "太ももの輪郭を膝関節の球に合わせる", "膝関節の球を太ももの輪郭に合わせる",
            "すねの輪郭を膝関節の球に合わせる", "膝関節の球をすねの輪郭に合わせる",
        }, labels);

        // Joints drawn on a part besides its ends are not fitted to it (the hips on the hips part)
        s.Select(JointHandle(s, JointId.Hip));
        Assert.Equal(2, s.SelectedActions().Count);
    }

    [Fact]
    public void A_contour_end_point_offers_the_fits_for_its_own_part_and_an_interior_point_none()
    {
        var s = NewSession();
        var c = s.Blueprint.Contours[PartCatalog.Shin.SideBack];
        var top = s.Scene.Handles.First(h => h.Kind == HandleKind.ControlPoint && h.ContourId == PartCatalog.Shin.SideBack && h.Index == c.Points.Count - 1);
        s.Select(top);
        var actions = s.SelectedActions();
        Assert.Equal(new[] { "すねの輪郭を膝関節の球に合わせる", "膝関節の球をすねの輪郭に合わせる" }, actions.Select(a => a.Label));

        actions[0].Run();
        Assert.Equal(s.Blueprint.Joints[JointId.Knee].Diameter / 2, EndDistance(s.Blueprint, PartCatalog.Shin.SideBack, JointId.Knee, true), 6);
        // The selection stays on the point
        Assert.Equal(top.ContourId, s.Selected?.ContourId);

        s.Select(s.Scene.Handles.First(h => h.Kind == HandleKind.ControlPoint && h.ContourId == PartCatalog.Shin.SideBack && h.Index == 1));
        Assert.Empty(s.SelectedActions());
    }

    [Fact]
    public void A_symmetric_part_fits_its_one_front_contour_about_the_center_line()
    {
        var s = NewSession();
        var end = new JointEnd(PartCatalog.Chest, JointId.Neck, AtTop: true);
        s.FitJointToContours(end);
        s.FitContoursToJoint(end);
        var bp = s.Blueprint;
        double r = bp.Joints[JointId.Neck].Diameter / 2;
        var top = BlueprintGeometry.SectionAt(bp, PartCatalog.Chest, BlueprintGeometry.JointY(bp, JointId.Neck))!;
        Assert.Equal(2 * r, top.Width, 3);
        Assert.Equal(2 * r, top.Depth, 3);
    }

    [Fact]
    public void The_ends_at_each_joint_follow_the_part_catalog()
    {
        string Ends(JointId j) => string.Join(" ", JointFit.EndsAt(j).Select(e => $"{e.Part.Id}:{(e.AtTop ? "top" : "bottom")}"));
        Assert.Equal("thigh:top", Ends(JointId.Hip));
        Assert.Equal("thigh:bottom shin:top", Ends(JointId.Knee));
        Assert.Equal("head:bottom chest:top", Ends(JointId.Neck));
        Assert.Equal("chest:bottom pelvis:top", Ends(JointId.Waist));
        Assert.Equal("forearm:bottom hand:top", Ends(JointId.Wrist));
    }
}
