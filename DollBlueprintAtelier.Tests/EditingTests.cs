using DollBlueprintAtelier.Editing;
using DollBlueprintAtelier.Geometry;
using DollBlueprintAtelier.Models;
using DollBlueprintAtelier.Parts;
using DollBlueprintAtelier.Proportions;

namespace DollBlueprintAtelier.Tests;

public class EditingTests
{
    private static EditorSession NewSession() => new(BlueprintGenerator.Create(420, 6.5));

    [Fact]
    public void Dragging_a_control_point_sets_offset_from_the_axis()
    {
        var s = NewSession();
        var h = s.Scene.Handles.First(x => x.Kind == HandleKind.ControlPoint && x.ContourId == PartCatalog.Thigh.FrontOuter && x.Index == 2);
        s.BeginDrag(h);
        s.DragTo(h.Position + new Vec2(3, 0));
        s.EndDrag();
        var c = s.Blueprint.Contours[PartCatalog.Thigh.FrontOuter];
        var p = c.Points[2];
        var pos = BlueprintGeometry.PointPosition(s.Blueprint, c, p);
        Assert.Equal(h.Position.X + 3, pos.X, 6);
        Assert.True(s.CanUndo);
        s.Undo();
        Assert.Equal(h.Position.X, BlueprintGeometry.PointPosition(s.Blueprint, s.Blueprint.Contours[PartCatalog.Thigh.FrontOuter],
            s.Blueprint.Contours[PartCatalog.Thigh.FrontOuter].Points[2]).X, 6);
    }

    [Fact]
    public void Inner_side_point_moves_outward_when_dragged_toward_the_body_center()
    {
        var s = NewSession();
        var h = s.Scene.Handles.First(x => x.ContourId == PartCatalog.Thigh.FrontInner && x.Index == 2);
        double before = s.Blueprint.Contours[PartCatalog.Thigh.FrontInner].Points[2].Offset;
        s.BeginDrag(h);
        s.DragTo(h.Position + new Vec2(-2, 0));
        Assert.Equal(before + 2, s.Blueprint.Contours[PartCatalog.Thigh.FrontInner].Points[2].Offset, 6);
    }

    [Fact]
    public void Side_view_faces_left_toward_the_front_view()
    {
        var s = NewSession();
        // The front outline of the side view is left of the plumb line, the back outline right of it
        var front = s.Scene.Handles.Where(x => x.ContourId == PartCatalog.Thigh.SideFront).ToList();
        var back = s.Scene.Handles.Where(x => x.ContourId == PartCatalog.Thigh.SideBack).ToList();
        Assert.NotEmpty(front);
        Assert.NotEmpty(back);
        Assert.All(front, h => Assert.True(h.Position.X < s.Scene.SideShift));
        Assert.All(back, h => Assert.True(h.Position.X > s.Scene.SideShift));
        Assert.Contains(s.Scene.Items.OfType<Drawing.TextItem>(), t => t.Text == "側面（左が前）");
    }

    [Fact]
    public void Side_view_point_uses_the_side_shift()
    {
        var s = NewSession();
        var h = s.Scene.Handles.First(x => x.ContourId == PartCatalog.Thigh.SideFront && x.Index == 1);
        double before = s.Blueprint.Contours[PartCatalog.Thigh.SideFront].Points[1].Offset;
        s.BeginDrag(h);
        s.DragTo(h.Position + new Vec2(-1.5, 0)); // the side view faces left: forward is to the left
        Assert.Equal(before + 1.5, s.Blueprint.Contours[PartCatalog.Thigh.SideFront].Points[1].Offset, 6);
    }

    [Fact]
    public void Reference_line_cannot_pass_its_neighbor()
    {
        var s = NewSession();
        s.SetLandmark(LandmarkId.Knee, 1000);
        Assert.Equal(s.Blueprint.Y(LandmarkId.Crotch) - EditorSession.MinGapMm, s.Blueprint.Y(LandmarkId.Knee), 9);
        s.SetLandmark(LandmarkId.Sole, 50);
        Assert.Equal(0, s.Blueprint.Y(LandmarkId.Sole));
    }

    [Fact]
    public void End_points_keep_their_height_when_dragged()
    {
        var s = NewSession();
        var h = s.Scene.Handles.First(x => x.ContourId == PartCatalog.Thigh.FrontOuter && x.Index == 0);
        s.BeginDrag(h);
        s.DragTo(h.Position + new Vec2(0, -20));
        Assert.Equal(0, s.Blueprint.Contours[PartCatalog.Thigh.FrontOuter].Points[0].T);
    }

    [Fact]
    public void Numeric_value_changes_the_design_and_can_be_undone()
    {
        var s = NewSession();
        s.Select(s.Scene.Handles.First(x => x.Kind == HandleKind.JointDiameter && x.Joint == JointId.Knee));
        var diameter = s.SelectedValues().First(v => v.Label == "直径");
        diameter.Set(25);
        Assert.Equal(25, s.Blueprint.Joints[JointId.Knee].Diameter);
        s.Undo();
        Assert.NotEqual(25, s.Blueprint.Joints[JointId.Knee].Diameter);
    }
}
