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

    private static List<Vec2> PalmSamples(Blueprint bp) =>
        HandGeometry.SideLoop(bp)!.SelectMany(b => Enumerable.Range(0, 17).Select(i => b.At(i / 16.0))).ToList();

    [Fact]
    public void Hand_side_view_is_the_palm_from_wrist_to_fingertip()
    {
        var bp = New();
        var f = HandGeometry.Frame(bp)!;
        var pts = PalmSamples(bp);
        Assert.Equal(f.WristY, pts.Max(p => p.Y), 6);
        // The middle finger reaches the fingertip line
        Assert.InRange(pts.Min(p => p.Y) - f.TipY, -0.05, 0.05);
        // Around the wrist joint center: thumb side in front (z larger), little finger behind
        Assert.True(pts.Max(p => p.X) > f.AxisZ + 5);
        Assert.True(pts.Min(p => p.X) < f.AxisZ - 5);
        // Palm toward the body: the side view (the palm's width) is wider than the front view (thickness)
        var loop = BlueprintGeometry.OutlineLoop(bp, PartCatalog.Hand, ViewKind.Front)!;
        var front = loop.SelectMany(b => new[] { b.P0, b.P1 }).ToList();
        Assert.True(pts.Max(p => p.X) - pts.Min(p => p.X) > 1.5 * (front.Max(p => p.X) - front.Min(p => p.X)));
        // No side contours any more
        Assert.False(bp.Contours.ContainsKey(PartCatalog.Hand.SideFront));
    }

    [Fact]
    public void Palm_shape_stretches_with_the_hand()
    {
        var bp = New();
        double before = HandGeometry.Frame(bp)!.Length;
        bp.Landmarks[LandmarkId.Fingertip] -= 8; // longer hand
        var f = HandGeometry.Frame(bp)!;
        Assert.Equal(before + 8, f.Length, 1);
        Assert.InRange(PalmSamples(bp).Min(p => p.Y) - f.TipY, -0.05, 0.05);
    }

    [Fact]
    public void Hand_points_are_dragged_in_the_side_view_in_mm()
    {
        var s = new EditorSession(New());
        var f = HandGeometry.Frame(s.Blueprint)!;
        var palm = s.Scene.Handles.Where(h => h.Kind == HandleKind.PalmPoint).ToList();
        Assert.Equal(s.Blueprint.Palm.Points.Count, palm.Count);
        Assert.All(palm, h => Assert.Equal(ViewKind.Side, h.View));
        var h = palm[2]; // little-finger edge
        s.Select(h);
        Assert.StartsWith("手（側面・手のひらの形） 3 番目", s.SelectedTitle());
        s.BeginDrag(h);
        s.DragTo(new Vec2(s.Scene.SideShift + f.AxisZ - 7, -(f.WristY - 0.5 * f.Length)));
        Assert.Equal(-7, s.Blueprint.Palm.Points[2].X, 9);
        Assert.Equal(0.5, s.Blueprint.Palm.Points[2].U, 9);
        s.DragTo(new Vec2(s.Scene.SideShift + f.AxisZ, 1000)); // below the fingertip line: kept on it
        Assert.Equal(1, s.Blueprint.Palm.Points[2].U);
    }

    [Fact]
    public void Hand_template_prints_the_palm_shape_and_is_one_side_only()
    {
        var sheet = PartSheetBuilder.Build(New(), PartCatalog.Hand);
        Assert.Contains(sheet.Content.OfType<TextItem>(), t => t.Text == "前（親指側）");
        Assert.Contains(sheet.Notes, n => n.Contains("裏返して"));
        Assert.Contains(sheet.Notes, n => n.Contains("側面図は手のひらの形"));
        // Front and side (the palm) only
        Assert.Equal(2, sheet.Content.OfType<PathItem>().Count(p => p.Stroke == StrokeStyle.Cut));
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
        Assert.Equal(21, back.Sections.Count);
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
        Assert.DoesNotContain(s.Scene.Handles, h => h.Kind == Editing.HandleKind.PalmPoint);
        Assert.Contains(s.Scene.Handles, h => h.ContourId?.StartsWith("chest.") == true);
        s.SetPartVisible("upperarm", true);
        Assert.Contains(s.Scene.Handles, h => h.ContourId?.StartsWith("upperarm.") == true);
    }
}
