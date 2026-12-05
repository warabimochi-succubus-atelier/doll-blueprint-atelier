using System.Text.Json.Nodes;
using DollBlueprintAtelier.Editing;
using DollBlueprintAtelier.Geometry;
using DollBlueprintAtelier.Models;
using DollBlueprintAtelier.Parts;
using DollBlueprintAtelier.Proportions;
using DollBlueprintAtelier.Services;
using DollBlueprintAtelier.Underlays;

namespace DollBlueprintAtelier.Tests;

/// <summary>Whatever is done in the editor still saves as a file the app opens again; broken files never get in.</summary>
public class FileSafetyTests
{
    private static EditorSession SessionWithDraft()
    {
        var s = new EditorSession(BlueprintGenerator.Create(420, 6.5));
        s.ImportUnderlay(new EmbeddedImage { PixelWidth = 1000, PixelHeight = 2000, Data = new string('A', 4000) },
            new Underlay(), new[] { ViewKind.Front });
        return s;
    }

    private static void AssertReopens(EditorSession s) =>
        BlueprintJson.Deserialize(BlueprintJson.Serialize(s.Blueprint)); // throws when the app would refuse the file

    [Fact]
    public void A_huge_number_typed_for_a_draft_is_held_where_the_file_still_opens()
    {
        var s = SessionWithDraft();
        s.UnderlayValues(ViewKind.Front)[1].Set(2_000_000);
        Assert.Equal(DesignLimits.MaxValue, s.Blueprint.Underlays[ViewKind.Front].OffsetX);
        AssertReopens(s);
    }

    [Fact]
    public void A_huge_number_typed_for_a_joint_is_held_and_undo_redo_still_work()
    {
        var s = new EditorSession(BlueprintGenerator.Create(420, 6.5));
        s.Select(s.Scene.Handles.First(x => x.Kind == HandleKind.JointCenter));
        s.SelectedValues().Last().Set(-5_000_000);
        AssertReopens(s);
        s.Undo();
        s.Redo();
        AssertReopens(s);
    }

    [Fact]
    public void A_drag_far_off_the_drawing_is_held_where_the_file_still_opens()
    {
        var s = new EditorSession(BlueprintGenerator.Create(420, 6.5));
        var h = s.Scene.Handles.First(x => x.Kind == HandleKind.JointCenter && x.View == ViewKind.Side);
        s.BeginDrag(h);
        s.DragTo(new Vec2(9e8, -9e8));
        s.EndDrag();
        AssertReopens(s);
    }

    [Fact]
    public void Crown_and_sole_clicked_at_almost_the_same_height_are_refused_and_the_draft_stays()
    {
        var s = SessionWithDraft();
        var before = s.Blueprint.Underlays[ViewKind.Front].Clone();
        s.StartFit(ViewKind.Front, UnderlayFit.CrownAndSole);
        s.AddFitPoint(new Vec2(0, -100));
        string? error = s.AddFitPoint(new Vec2(0, -100 + 1e-7));
        Assert.NotNull(error);
        Assert.Equal(before.Scale, s.Blueprint.Underlays[ViewKind.Front].Scale);
        Assert.Equal(before.OffsetY, s.Blueprint.Underlays[ViewKind.Front].OffsetY);
        AssertReopens(s);
    }

    /// <summary>
    /// The knee and ankle centers almost at one height with the ankle far out to the side make the shin's axis nearly
    /// flat (found by random editing): fitting the outline to the ankle or dragging a shin point put the point
    /// millions of mm from that axis.
    /// </summary>
    [Fact]
    public void Editing_a_part_whose_axis_is_nearly_flat_still_saves_a_file_that_opens()
    {
        var bp = BlueprintGenerator.Create(420, 6.5);
        var ankle = bp.Joints[JointId.Ankle];
        ankle.X = DesignLimits.MaxValue;
        ankle.YOffset = BlueprintGeometry.JointY(bp, JointId.Knee) - 0.3 - bp.Y(ankle.Landmark);
        var s = new EditorSession(bp);
        foreach (var end in JointFit.EndsAt(JointId.Ankle))
        {
            s.FitContoursToJoint(end);
            s.FitJointToContours(end);
        }
        AssertReopens(s);
        // Each of the shin's points nudged out and in, on either side of the axis
        foreach (var h in s.Scene.Handles.Where(h => h.Kind == HandleKind.ControlPoint && PartCatalog.OfContour(h.ContourId!) == PartCatalog.Shin).ToList())
            foreach (double dx in new[] { 5.0, -5.0 })
            {
                var now = s.Scene.Handles.First(x => EditorSession.SameItem(x, h));
                s.BeginDrag(now);
                s.DragTo(now.Position + new Vec2(dx, 0));
                s.EndDrag();
                AssertReopens(s);
            }
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void A_contour_with_too_few_points_gets_its_part_back_to_the_defaults(int points)
    {
        var bp = BlueprintGenerator.Create(420, 6.5);
        var o = JsonNode.Parse(BlueprintJson.Serialize(bp))!.AsObject();
        string id = o["contours"]!.AsObject().First().Key;
        var list = o["contours"]![id]!["points"]!.AsArray();
        while (list.Count > points) list.RemoveAt(list.Count - 1);

        var back = BlueprintJson.Deserialize(o.ToJsonString());
        Assert.True(back.Contours[id].Points.Count >= 2);
        _ = new EditorSession(back); // draws
    }
}
