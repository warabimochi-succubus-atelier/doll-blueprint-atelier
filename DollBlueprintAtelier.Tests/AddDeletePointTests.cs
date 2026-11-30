using DollBlueprintAtelier.Editing;
using DollBlueprintAtelier.Geometry;
using DollBlueprintAtelier.Models;
using DollBlueprintAtelier.Parts;
using DollBlueprintAtelier.Proportions;

namespace DollBlueprintAtelier.Tests;

public class AddDeletePointTests
{
    private static EditorSession NewSession() => new(BlueprintGenerator.Create("1/4", 6.5));

    /// <summary>The middle of the curve between handles i and i + 1 of a group, in world space.</summary>
    private static Vec2 MidCurve(EditorSession s, HandleKind kind, string? contourId, int i, bool closed = false)
    {
        var pts = s.Scene.Handles.Where(h => h.Kind == kind && h.ContourId == contourId).OrderBy(h => h.Index).Select(h => h.Position).ToList();
        var curve = closed ? CatmullRom.ToBeziersClosed(pts) : CatmullRom.ToBeziers(pts);
        return curve[i].At(0.5);
    }

    [Fact]
    public void Double_click_on_a_contour_adds_a_point_there_between_its_neighbours()
    {
        var s = NewSession();
        var id = PartCatalog.Thigh.SideFront;
        int before = s.Blueprint.Contours[id].Points.Count;
        var at = MidCurve(s, HandleKind.ControlPoint, id, 1);
        Assert.True(s.InsertPointAt(at, 1));
        var c = s.Blueprint.Contours[id];
        Assert.Equal(before + 1, c.Points.Count);
        Assert.True(c.Points[1].T < c.Points[2].T && c.Points[2].T < c.Points[3].T);
        Assert.NotNull(s.Selected);
        Assert.Equal(2, s.Selected!.Index);
        Assert.True(Vec2.Distance(at, s.Selected.Position) < 0.01);
        s.Undo();
        Assert.Equal(before, s.Blueprint.Contours[id].Points.Count);
    }

    [Fact]
    public void Points_are_added_to_the_hand_and_sole_outlines_and_the_sole_line()
    {
        var s = NewSession();
        int hand = s.Blueprint.Palm.Points.Count;
        Assert.True(s.InsertPointAt(MidCurve(s, HandleKind.PalmPoint, null, 5), 1));
        Assert.Equal(hand + 1, s.Blueprint.Palm.Points.Count);
        Assert.Equal(HandleKind.PalmPoint, s.Selected!.Kind);

        int sole = s.Blueprint.FootSole.Outline.Count;
        Assert.True(s.InsertPointAt(MidCurve(s, HandleKind.SoleOutline, null, 2, closed: true), 1));
        Assert.Equal(sole + 1, s.Blueprint.FootSole.Outline.Count);

        // Side view sole line: between its heel end and its first interior point
        var bp = s.Blueprint;
        var f = FootGeometry.Frame(bp)!;
        var line = FootGeometry.ProfilePoints(bp, f).Select(p => new Vec2(p.X + s.Scene.SideShift, -p.Y)).ToList();
        var at = CatmullRom.ToBeziers(line)[0].At(0.5);
        int prof = bp.FootSole.Profile.Count;
        Assert.True(s.InsertPointAt(at, 1));
        Assert.Equal(prof + 1, bp.FootSole.Profile.Count);
        Assert.True(bp.FootSole.Profile[0].U < bp.FootSole.Profile[1].U);
    }

    [Fact]
    public void Double_click_away_from_curves_adds_nothing()
    {
        var s = NewSession();
        string before = Services.BlueprintJson.Serialize(s.Blueprint);
        Assert.False(s.InsertPointAt(new Vec2(-5000, -5000), 1));
        Assert.Equal(before, Services.BlueprintJson.Serialize(s.Blueprint));
        Assert.False(s.CanUndo);
    }

    [Fact]
    public void Delete_removes_selected_points_but_keeps_the_ends()
    {
        var s = NewSession();
        var id = PartCatalog.Shin.SideBack;
        int count = s.Blueprint.Contours[id].Points.Count;
        var handles = s.Scene.Handles.Where(h => h.Kind == HandleKind.ControlPoint && h.ContourId == id).OrderBy(h => h.Index).ToList();
        s.Select(handles[0]);      // an end: stays
        s.ToggleSelect(handles[2]); // interior: goes
        string? message = s.DeleteSelected();
        Assert.NotNull(message);
        Assert.Contains("消せませんでした", message);
        Assert.Equal(count - 1, s.Blueprint.Contours[id].Points.Count);
        s.Undo();
        Assert.Equal(count, s.Blueprint.Contours[id].Points.Count);
    }

    [Fact]
    public void Box_selected_hand_points_are_deleted_in_one_undo_step()
    {
        var s = NewSession();
        var bp = s.Blueprint;
        int count = bp.Palm.Points.Count;
        var pts = s.Scene.Handles.Where(h => h.Kind == HandleKind.PalmPoint && h.Index is >= 4 and <= 6).ToList();
        s.Select(pts[0]);
        foreach (var h in pts.Skip(1)) s.ToggleSelect(h);
        Assert.Null(s.DeleteSelected());
        Assert.Equal(count - 3, bp.Palm.Points.Count);
        Assert.Empty(s.Selection);
        s.Undo();
        Assert.Equal(count, s.Blueprint.Palm.Points.Count);
    }

    [Fact]
    public void Wrist_corners_of_the_hand_stay()
    {
        var s = NewSession();
        var palm = s.Scene.Handles.Where(h => h.Kind == HandleKind.PalmPoint).OrderBy(h => h.Index).ToList();
        s.Select(palm[0]);
        s.ToggleSelect(palm[^1]);
        Assert.NotNull(s.DeleteSelected());
        Assert.Equal(palm.Count, s.Blueprint.Palm.Points.Count);
    }

    [Fact]
    public void Default_hand_has_fewer_points_than_before_and_still_five_fingertips()
    {
        var bp = BlueprintGenerator.Create("1/4", 6.5);
        Assert.Equal(FingerTests.HandPointCount, bp.Palm.Points.Count);
        Assert.True(bp.Palm.Points.Count < FingerTests.LegacyHandPointCount);
        var f = HandGeometry.Frame(bp)!;
        Assert.InRange(HandGeometry.SideLoop(bp)!.SelectMany(b => Enumerable.Range(0, 17).Select(i => b.At(i / 16.0))).Min(p => p.Y) - f.TipY, -0.05, 0.05);
    }
}
