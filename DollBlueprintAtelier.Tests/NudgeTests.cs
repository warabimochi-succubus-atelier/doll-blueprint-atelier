using DollBlueprintAtelier.Editing;
using DollBlueprintAtelier.Geometry;
using DollBlueprintAtelier.Models;
using DollBlueprintAtelier.Parts;
using DollBlueprintAtelier.Proportions;

namespace DollBlueprintAtelier.Tests;

/// <summary>Moving the selection with the arrow keys (the same path as a drag).</summary>
public class NudgeTests
{
    private static EditorSession NewSession() => new(BlueprintGenerator.Create(420, 6.5));

    private static Handle Find(EditorSession s, Func<Handle, bool> pick) => s.Scene.Handles.First(pick);

    [Fact]
    public void Nothing_selected_does_nothing()
    {
        var s = NewSession();
        Assert.False(s.NudgeSelected(new Vec2(1, 0)));
        Assert.False(s.CanUndo);
    }

    [Fact]
    public void Right_moves_a_front_control_point_outward_by_the_step()
    {
        var s = NewSession();
        var h = Find(s, x => x.Kind == HandleKind.ControlPoint && x.ContourId == PartCatalog.Thigh.FrontOuter && x.Index == 2);
        double before = s.Blueprint.Contours[PartCatalog.Thigh.FrontOuter].Points[2].Offset;
        s.Select(h);
        Assert.True(s.NudgeSelected(new Vec2(EditorSession.NudgeMm, 0)));
        Assert.Equal(before + EditorSession.NudgeMm, s.Blueprint.Contours[PartCatalog.Thigh.FrontOuter].Points[2].Offset, 6);
        Assert.Equal(h.Position.X + EditorSession.NudgeMm, s.Selected!.Position.X, 6);
    }

    [Fact]
    public void Side_view_point_moves_by_the_step_despite_the_side_shift()
    {
        var s = NewSession();
        var h = Find(s, x => x.ContourId == PartCatalog.Thigh.SideFront && x.Index == 1);
        double before = s.Blueprint.Contours[PartCatalog.Thigh.SideFront].Points[1].Offset;
        s.Select(h);
        // The side view faces left: a step to the left moves the front outline forward
        s.NudgeSelected(new Vec2(-EditorSession.NudgeMm, 0));
        Assert.Equal(before + EditorSession.NudgeMm, s.Blueprint.Contours[PartCatalog.Thigh.SideFront].Points[1].Offset, 6);
    }

    [Fact]
    public void Up_on_screen_raises_a_reference_line()
    {
        var s = NewSession();
        double knee = s.Blueprint.Y(LandmarkId.Knee);
        s.Select(Find(s, x => x.Kind == HandleKind.Landmark && x.Landmark == LandmarkId.Knee));
        // Screen up is world −y; world y = −height
        s.NudgeSelected(new Vec2(0, -EditorSession.NudgeMm));
        Assert.Equal(knee + EditorSession.NudgeMm, s.Blueprint.Y(LandmarkId.Knee), 9);
        s.NudgeSelected(new Vec2(0, EditorSession.NudgeSmallMm));
        Assert.Equal(knee + EditorSession.NudgeMm - EditorSession.NudgeSmallMm, s.Blueprint.Y(LandmarkId.Knee), 9);
        // The selection follows the line to its new position
        Assert.Equal(-s.Blueprint.Y(LandmarkId.Knee), s.Selected!.Position.Y, 9);
    }

    [Fact]
    public void Reference_line_stops_at_the_minimum_gap()
    {
        var s = NewSession();
        s.Select(Find(s, x => x.Kind == HandleKind.Landmark && x.Landmark == LandmarkId.Knee));
        for (int i = 0; i < 1000; i++) s.NudgeSelected(new Vec2(0, -EditorSession.NudgeMm));
        Assert.Equal(s.Blueprint.Y(LandmarkId.Crotch) - EditorSession.MinGapMm, s.Blueprint.Y(LandmarkId.Knee), 9);
    }

    [Fact]
    public void Each_press_is_one_undo_step_and_held_repeats_join_it()
    {
        var s = NewSession();
        double knee = s.Blueprint.Y(LandmarkId.Knee);
        s.Select(Find(s, x => x.Kind == HandleKind.Landmark && x.Landmark == LandmarkId.Knee));
        s.NudgeSelected(new Vec2(0, -1));
        s.NudgeSelected(new Vec2(0, -1), continuing: true);
        s.NudgeSelected(new Vec2(0, -1), continuing: true);
        s.NudgeSelected(new Vec2(0, -1)); // a new press
        Assert.Equal(knee + 4, s.Blueprint.Y(LandmarkId.Knee), 9);
        s.Undo();
        Assert.Equal(knee + 3, s.Blueprint.Y(LandmarkId.Knee), 9);
        s.Undo();
        Assert.Equal(knee, s.Blueprint.Y(LandmarkId.Knee), 9);
        Assert.False(s.CanUndo);
    }

    [Fact]
    public void Several_selected_points_move_together()
    {
        var s = NewSession();
        var a = Find(s, x => x.Kind == HandleKind.ControlPoint && x.ContourId == PartCatalog.Thigh.FrontOuter && x.Index == 1);
        var b = Find(s, x => x.Kind == HandleKind.ControlPoint && x.ContourId == PartCatalog.Thigh.FrontOuter && x.Index == 2);
        var pts = s.Blueprint.Contours[PartCatalog.Thigh.FrontOuter].Points;
        double oa = pts[1].Offset, ob = pts[2].Offset;
        s.Select(a);
        s.ToggleSelect(b);
        s.NudgeSelected(new Vec2(2, 0));
        pts = s.Blueprint.Contours[PartCatalog.Thigh.FrontOuter].Points;
        Assert.Equal(oa + 2, pts[1].Offset, 6);
        Assert.Equal(ob + 2, pts[2].Offset, 6);
        Assert.Equal(2, s.Selection.Count);
    }

    [Fact]
    public void Does_nothing_during_a_drag()
    {
        var s = NewSession();
        var h = Find(s, x => x.Kind == HandleKind.Landmark && x.Landmark == LandmarkId.Knee);
        s.BeginDrag(h);
        Assert.False(s.NudgeSelected(new Vec2(0, -1)));
        s.EndDrag();
    }
}
