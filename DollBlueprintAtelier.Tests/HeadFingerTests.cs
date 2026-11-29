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

public class HeadTests
{
    private static Blueprint New() => BlueprintGenerator.Create("1/4", 6.5);

    [Fact]
    public void Head_runs_from_the_neck_joint_to_the_crown_and_is_symmetric()
    {
        var bp = New();
        var head = PartCatalog.Head;
        Assert.Null(head.TopJoint);
        Assert.Equal(JointId.Neck, head.AxisJoint);
        Assert.True(head.Symmetric);
        var c = bp.Contours[head.FrontOuter];
        Assert.Equal(bp.Y(LandmarkId.Neck), BlueprintGeometry.PointY(bp, c.Points[0]), 9);
        Assert.Equal(bp.Y(LandmarkId.Crown), BlueprintGeometry.PointY(bp, c.Points[^1]), 9);
    }

    [Fact]
    public void Head_meets_the_chest_at_the_neck_and_is_wider_than_the_neck()
    {
        var bp = New();
        double neck = BlueprintGeometry.JointY(bp, JointId.Neck);
        var head = BlueprintGeometry.SectionAt(bp, PartCatalog.Head, neck)!;
        var chest = BlueprintGeometry.SectionAt(bp, PartCatalog.Chest, neck)!;
        Assert.Equal(chest.Width, head.Width, 1);
        var temples = BlueprintGeometry.SectionAt(bp, PartCatalog.Head, BlueprintGeometry.SectionY(bp, bp.Sections.First(s => s.Label == "T")))!;
        Assert.True(temples.Width > 3 * head.Width);
    }

    [Fact]
    public void Head_has_gauges_S_T_U_and_a_template_with_the_neck_joint()
    {
        var bp = New();
        Assert.Equal(new[] { "S", "T", "U" }, GaugeSheetBuilder.Gauges(bp, PartCatalog.Head).Select(g => g.Section.Label));
        var sheet = PartSheetBuilder.Build(bp, PartCatalog.Head);
        Assert.Contains(sheet.Content.OfType<TextItem>(), t => t.Text.StartsWith("首関節 φ"));
        Assert.Contains(sheet.Notes, n => n.Contains("頭頂"));
        // Title above the crown
        double crown = -bp.Y(LandmarkId.Crown);
        Assert.All(sheet.Content.OfType<TextItem>().Where(t => t.Text is "正面" or "側面"), t => Assert.True(t.Position.Y < crown));
    }

    [Fact]
    public void Older_file_gets_the_head()
    {
        var json = JsonNode.Parse(BlueprintJson.Serialize(New()))!.AsObject();
        var contours = json["contours"]!.AsObject();
        foreach (var id in PartCatalog.Head.ContourIds) contours.Remove(id);
        var sections = json["sections"]!.AsArray();
        for (int i = sections.Count - 1; i >= 0; i--)
            if ((string)sections[i]!["part"]! == "head") sections.RemoveAt(i);
        var back = BlueprintJson.Deserialize(json.ToJsonString());
        Assert.True(back.Contours.ContainsKey(PartCatalog.Head.SideFront));
        Assert.Equal(21, back.Sections.Count);
    }
}

public class FingerTests
{
    private static Blueprint New() => BlueprintGenerator.Create("1/4", 6.5);

    [Fact]
    public void Palm_has_five_fingers_little_to_thumb()
    {
        var bp = New();
        Assert.Equal(PalmShape.FingerOrder, bp.Palm.Fingers.Select(f => f.Id));
        var frame = HandGeometry.Frame(bp)!;
        var thumb = HandGeometry.Shape(frame, bp.Palm.Fingers[4]);
        Assert.True(thumb.Dir.X > 0, "親指は親指側に開く");
    }

    [Fact]
    public void Outline_is_one_closed_loop_through_every_fingertip()
    {
        var bp = New();
        var f = HandGeometry.Frame(bp)!;
        var loop = HandGeometry.Outline(bp, f);
        for (int i = 1; i < loop.Count; i++) Assert.Equal(loop[i - 1].P1, loop[i].P0);
        Assert.Equal(loop[^1].P1, loop[0].P0);
        // Each round tip reaches the finger's tip point
        var pts = loop.SelectMany(b => Enumerable.Range(0, 33).Select(i => b.At(i / 32.0))).ToList();
        foreach (var finger in bp.Palm.Fingers)
        {
            var fs = HandGeometry.Shape(f, finger);
            Assert.True(pts.Min(p => Vec2.Distance(p, fs.Tip)) < 0.05, finger.Id);
        }
    }

    [Fact]
    public void Dragging_a_fingertip_sets_length_and_angle_but_not_the_base()
    {
        var s = new EditorSession(New());
        var f = HandGeometry.Frame(s.Blueprint)!;
        var tip = s.Scene.Handles.First(h => h.Kind == HandleKind.FingerTip && h.Index == 2); // middle finger
        var finger = s.Blueprint.Palm.Fingers[2];
        double u = finger.U, sx = finger.S;
        var baseWorld = s.Scene.Handles.First(h => h.Kind == HandleKind.FingerBase && h.Index == 2).Position;
        s.BeginDrag(tip);
        // 10 mm straight toward the thumb side from the base: angle 90°, length 10 mm
        s.DragTo(baseWorld + new Vec2(10, 0));
        Assert.Equal(90, finger.Angle, 6);
        Assert.Equal(10 / f.Length, finger.Length, 6);
        Assert.Equal((u, sx), (finger.U, finger.S));
        s.Select(tip);
        Assert.Equal("中指の先（長さと向き）", s.SelectedTitle());
        Assert.Contains(s.SelectedValues(), v => v.Label.StartsWith("太さ"));
    }

    [Fact]
    public void Older_mitten_palm_is_replaced_by_the_five_finger_default()
    {
        var json = JsonNode.Parse(BlueprintJson.Serialize(New()))!.AsObject();
        json["palm"] = JsonNode.Parse("""{ "outline": [ { "u": 0, "s": 0.5 }, { "u": 1, "s": 0 }, { "u": 0, "s": -0.5 } ] }""");
        var back = BlueprintJson.Deserialize(json.ToJsonString());
        Assert.Equal(5, back.Palm.Fingers.Count);
    }
}

public class PartLockTests
{
    [Fact]
    public void Locked_part_is_drawn_without_handles_and_unlocks_again()
    {
        var s = new EditorSession(BlueprintGenerator.Create("1/4", 6.5));
        int outlinesBefore = s.Scene.Items.OfType<PathItem>().Count();
        s.SetPartEditable("upperarm", false);
        s.SetPartEditable("hand", false);
        Assert.DoesNotContain(s.Scene.Handles, h => h.ContourId?.StartsWith("upperarm.") == true);
        Assert.DoesNotContain(s.Scene.Handles, h => h.Kind is HandleKind.FingerTip or HandleKind.PalmPoint);
        // Still shown (faint), so the drawing has the same outlines
        Assert.Contains(s.Scene.Items.OfType<PathItem>(), p => p.Stroke?.Color == EditorScene.LockedColor);
        Assert.Contains(s.Scene.Handles, h => h.ContourId?.StartsWith("chest.") == true);
        s.SetPartEditable("upperarm", true);
        Assert.Contains(s.Scene.Handles, h => h.ContourId?.StartsWith("upperarm.") == true);
        Assert.True(s.Scene.Items.OfType<PathItem>().Count() >= outlinesBefore - 5);
    }
}
