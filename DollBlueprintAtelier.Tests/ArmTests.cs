using System.Text.Json.Nodes;
using DollBlueprintAtelier.Drawing;
using DollBlueprintAtelier.Editing;
using DollBlueprintAtelier.Geometry;
using DollBlueprintAtelier.Models;
using DollBlueprintAtelier.Parts;
using DollBlueprintAtelier.Proportions;
using DollBlueprintAtelier.Services;
using DollBlueprintAtelier.Sheets;

namespace DollBlueprintAtelier.Tests;

public class ArmTests
{
    private static Blueprint New() => BlueprintGenerator.Create("1/4", 6.5);

    [Fact]
    public void Arm_lines_run_shoulder_elbow_wrist_fingertip_and_joints_sit_on_them()
    {
        var bp = New();
        var ys = Names.ArmChain.Select(bp.Y).ToList();
        for (int i = 1; i < ys.Count; i++) Assert.True(ys[i] < ys[i - 1], Names.ArmChain[i].ToString());
        Assert.Equal(bp.Y(LandmarkId.Elbow), BlueprintGeometry.JointY(bp, JointId.Elbow), 9);
        Assert.Equal(bp.Y(LandmarkId.Wrist), BlueprintGeometry.JointY(bp, JointId.Wrist), 9);
        Assert.Equal(bp.Y(LandmarkId.Shoulder), BlueprintGeometry.JointY(bp, JointId.Shoulder), 9);
    }

    [Fact]
    public void Elbow_line_is_not_held_by_the_waist_line_but_by_the_arm_lines()
    {
        var s = new EditorSession(New());
        double waist = s.Blueprint.Y(LandmarkId.Waist);
        s.SetLandmark(LandmarkId.Elbow, waist + 10); // above the waist: allowed
        Assert.Equal(waist + 10, s.Blueprint.Y(LandmarkId.Elbow), 9);
        s.SetLandmark(LandmarkId.Elbow, 1000); // cannot pass the shoulder
        Assert.Equal(s.Blueprint.Y(LandmarkId.Shoulder) - EditorSession.MinGapMm, s.Blueprint.Y(LandmarkId.Elbow), 9);
        s.SetLandmark(LandmarkId.Fingertip, -50);
        Assert.True(s.Blueprint.Y(LandmarkId.Fingertip) > 0);
    }

    [Fact]
    public void Upper_arm_and_forearm_meet_at_the_elbow_and_have_gauges()
    {
        var bp = New();
        double elbow = bp.Y(LandmarkId.Elbow);
        var up = BlueprintGeometry.SectionAt(bp, PartCatalog.UpperArm, elbow)!;
        var fore = BlueprintGeometry.SectionAt(bp, PartCatalog.Forearm, elbow)!;
        Assert.Equal(up.Width, fore.Width, 1);
        Assert.Equal(up.Depth, fore.Depth, 1);
        Assert.Equal(new[] { "M", "N", "O" }, GaugeSheetBuilder.Gauges(bp, PartCatalog.UpperArm).Select(g => g.Section.Label));
        Assert.Equal(new[] { "P", "Q", "R" }, GaugeSheetBuilder.Gauges(bp, PartCatalog.Forearm).Select(g => g.Section.Label));
        Assert.Empty(GaugeSheetBuilder.Gauges(bp, PartCatalog.Hand));
    }

    [Fact]
    public void Palm_shape_spans_wrist_to_fingertip_and_the_side_view_width()
    {
        var bp = New();
        var f = HandGeometry.Frame(bp)!;
        var pts = HandGeometry.OutlinePoints(bp, f);
        Assert.Equal(f.WristY, pts.Max(p => p.Y), 6);
        Assert.Equal(f.TipY, pts.Min(p => p.Y), 6);
        Assert.Equal(f.FrontWidth, pts.Max(p => p.X), 6);
        Assert.Equal(-f.BackWidth, pts.Min(p => p.X), 6);
        // Palm toward the body: the side view (width) is wider than the front view (thickness)
        var e = BlueprintGeometry.SectionAt(bp, PartCatalog.Hand, (f.WristY + f.TipY) / 2)!;
        Assert.True(e.Depth > 1.5 * e.Width);
    }

    [Fact]
    public void Palm_shape_stretches_with_the_hand()
    {
        var bp = New();
        double before = HandGeometry.Frame(bp)!.Length;
        bp.Landmarks[LandmarkId.Fingertip] -= 8; // longer fingers
        var f = HandGeometry.Frame(bp)!;
        Assert.Equal(before + 8, f.Length, 1);
        Assert.Equal(f.TipY, HandGeometry.OutlinePoints(bp, f).Min(p => p.Y), 6);
    }

    [Fact]
    public void Palm_points_are_dragged_as_fractions_beside_the_side_view()
    {
        var s = new EditorSession(New());
        var palm = s.Scene.Handles.Where(h => h.Kind == HandleKind.PalmOutline).ToList();
        Assert.Equal(ProportionTable.PalmOutline.Count, palm.Count);
        Assert.All(palm, h => Assert.True(h.Position.X > s.Scene.SideShift));
        var h = palm[2];
        s.Select(h);
        Assert.StartsWith("手のひらの形 3 番目", s.SelectedTitle());
        s.BeginDrag(h);
        s.DragTo(h.Position + new Vec2(500, 0)); // far toward the thumb side: clamped
        Assert.Equal(1, s.Blueprint.Palm.Outline[2].S);
    }

    [Fact]
    public void Hand_template_prints_the_palm_shape_and_is_one_side_only()
    {
        var sheet = PartSheetBuilder.Build(New(), PartCatalog.Hand);
        Assert.Contains(sheet.Content.OfType<TextItem>(), t => t.Text == "手のひら");
        Assert.Contains(sheet.Notes, n => n.Contains("裏返して"));
        Assert.Equal(3, sheet.Content.OfType<PathItem>().Count(p => p.Stroke == StrokeStyle.Cut));
    }

    [Fact]
    public void Older_file_gets_arm_lines_where_its_joints_are_and_a_palm()
    {
        var bp = New();
        var json = JsonNode.Parse(BlueprintJson.Serialize(bp))!.AsObject();
        var lms = json["landmarks"]!.AsObject();
        foreach (var k in new[] { "elbow", "wrist", "fingertip" }) lms.Remove(k);
        // As saved by the earlier version: the elbow tied to the waist, the wrist to the crotch
        var joints = json["joints"]!.AsObject();
        joints["elbow"]!["landmark"] = "waist";
        joints["elbow"]!["yOffset"] = -4.0;
        joints["wrist"]!["landmark"] = "crotch";
        joints["wrist"]!["yOffset"] = 0.0;
        json.Remove("palm");
        var contours = json["contours"]!.AsObject();
        foreach (var id in PartCatalog.UpperArm.ContourIds.Concat(PartCatalog.Forearm.ContourIds).Concat(PartCatalog.Hand.ContourIds))
            contours.Remove(id);
        var sections = json["sections"]!.AsArray();
        for (int i = sections.Count - 1; i >= 0; i--)
            if ((string)sections[i]!["part"]! is "upperarm" or "forearm") sections.RemoveAt(i);

        var back = BlueprintJson.Deserialize(json.ToJsonString());
        Assert.Equal(back.Y(LandmarkId.Waist) - 4, back.Y(LandmarkId.Elbow), 1);
        Assert.Equal(LandmarkId.Elbow, back.Joints[JointId.Elbow].Landmark);
        Assert.Equal(0, back.Joints[JointId.Elbow].YOffset);
        Assert.Equal(back.Y(LandmarkId.Crotch), back.Y(LandmarkId.Wrist), 1);
        Assert.True(back.Y(LandmarkId.Fingertip) < back.Y(LandmarkId.Wrist));
        Assert.False(back.Palm.IsEmpty);
        Assert.Equal(18, back.Sections.Count);
    }
}

public class PartVisibilityTests
{
    [Fact]
    public void Hidden_parts_have_no_handles_and_come_back()
    {
        var s = new Editing.EditorSession(Proportions.BlueprintGenerator.Create("1/4", 6.5));
        s.SetPartVisible("upperarm", false);
        s.SetPartVisible("hand", false);
        Assert.DoesNotContain(s.Scene.Handles, h => h.ContourId?.StartsWith("upperarm.") == true);
        Assert.DoesNotContain(s.Scene.Handles, h => h.Kind == Editing.HandleKind.PalmOutline);
        Assert.Contains(s.Scene.Handles, h => h.ContourId?.StartsWith("chest.") == true);
        s.SetPartVisible("upperarm", true);
        Assert.Contains(s.Scene.Handles, h => h.ContourId?.StartsWith("upperarm.") == true);
    }
}
