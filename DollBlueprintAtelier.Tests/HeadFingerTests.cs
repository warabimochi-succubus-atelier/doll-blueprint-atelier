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
    public void Fingers_have_knuckles_thumb_two_phalanges_others_three()
    {
        var s = new EditorSession(New());
        Assert.All(s.Blueprint.Palm.Fingers, x => Assert.Equal(x.Id == "thumb" ? 2 : 3, x.Phalanges.Count));
        Assert.Equal(4 * 2 + 1, s.Scene.Handles.Count(h => h.Kind == HandleKind.FingerKnuckle));
        Assert.Equal(5, s.Scene.Handles.Count(h => h.Kind == HandleKind.FingerTip));
        var dip = s.Scene.Handles.First(h => h.Kind == HandleKind.FingerKnuckle && h.Index == 2 && h.Sub == 1);
        s.Select(dip);
        Assert.Equal("中指の第一関節", s.SelectedTitle());
        var pip = s.Scene.Handles.First(h => h.Kind == HandleKind.FingerKnuckle && h.Index == 2 && h.Sub == 0);
        s.Select(pip);
        Assert.Equal("中指の第二関節", s.SelectedTitle());
    }

    [Fact]
    public void Dragging_a_knuckle_bends_there_and_the_rest_of_the_finger_swings_along()
    {
        var s = new EditorSession(New());
        var f = HandGeometry.Frame(s.Blueprint)!;
        var finger = s.Blueprint.Palm.Fingers[2]; // middle
        double u = finger.U, sx = finger.S;
        double tipLen = finger.Phalanges[2].Length, tipBend = finger.Phalanges[2].Bend;
        var pip = s.Scene.Handles.First(h => h.Kind == HandleKind.FingerKnuckle && h.Index == 2 && h.Sub == 1);
        var start = s.Scene.Handles.First(h => h.Kind == HandleKind.FingerKnuckle && h.Index == 2 && h.Sub == 0).Position;
        s.BeginDrag(pip);
        // 8 mm straight toward the thumb side from the knuckle before it: a 90° bend, that phalanx 8 mm long
        s.DragTo(start + new Vec2(8, 0));
        Assert.Equal(90, finger.Phalanges[1].Bend, 6);
        Assert.Equal(8 / f.Length, finger.Phalanges[1].Length, 6);
        // The base and the last phalanx are unchanged: it keeps its length and bend and swings along
        Assert.Equal((u, sx), (finger.U, finger.S));
        Assert.Equal((tipLen, tipBend), (finger.Phalanges[2].Length, finger.Phalanges[2].Bend));
        var shape = HandGeometry.Shape(f, finger);
        Assert.True(shape.Tip.X > shape.Points[2].X + 1, "the tip now points to the thumb side");
        s.Select(s.Scene.Handles.First(h => h.Kind == HandleKind.FingerTip && h.Index == 2));
        Assert.Equal("中指の先（長さと曲げ）", s.SelectedTitle());
        Assert.Contains(s.SelectedValues(), v => v.Label.StartsWith("曲げ"));
        Assert.Contains(s.SelectedValues(), v => v.Label.StartsWith("太さ"));
    }

    [Fact]
    public void Bends_are_limited_to_a_right_angle()
    {
        var s = new EditorSession(New());
        var finger = s.Blueprint.Palm.Fingers[1];
        var tip = s.Scene.Handles.First(h => h.Kind == HandleKind.FingerTip && h.Index == 1);
        var knuckle = s.Scene.Handles.First(h => h.Kind == HandleKind.FingerKnuckle && h.Index == 1 && h.Sub == 1).Position;
        s.BeginDrag(tip);
        s.DragTo(knuckle + new Vec2(0, -10)); // straight back toward the wrist (world y down = palm y up)
        Assert.Equal(HandGeometry.MaxBendDeg, Math.Abs(finger.Phalanges[2].Bend), 6);
    }

    [Fact]
    public void Whole_finger_length_scales_every_phalanx()
    {
        var s = new EditorSession(New());
        var finger = s.Blueprint.Palm.Fingers[3];
        double first = finger.Phalanges[0].Length, total = finger.TotalLength;
        s.Select(s.Scene.Handles.First(h => h.Kind == HandleKind.FingerBase && h.Index == 3));
        s.SelectedValues().First(v => v.Label.StartsWith("指全体の長さ")).Set(total * 200);
        Assert.Equal(2 * total, finger.TotalLength, 9);
        Assert.Equal(2 * first, finger.Phalanges[0].Length, 9);
    }

    [Fact]
    public void Bent_finger_outline_stays_closed_and_reaches_the_tip()
    {
        var bp = New();
        foreach (var x in bp.Palm.Fingers.Take(4)) { x.Phalanges[1].Bend = 35; x.Phalanges[2].Bend = 40; }
        var f = HandGeometry.Frame(bp)!;
        var loop = HandGeometry.Outline(bp, f);
        for (int i = 1; i < loop.Count; i++) Assert.Equal(loop[i - 1].P1, loop[i].P0);
        Assert.Equal(loop[^1].P1, loop[0].P0);
        var pts = loop.SelectMany(b => Enumerable.Range(0, 33).Select(i => b.At(i / 32.0))).ToList();
        foreach (var finger in bp.Palm.Fingers)
            Assert.True(pts.Min(p => Vec2.Distance(p, HandGeometry.Shape(f, finger).Tip)) < 0.05, finger.Id);
    }

    [Fact]
    public void Older_straight_finger_becomes_phalanges_and_palm_gets_new_points()
    {
        var bp = New();
        var json = JsonNode.Parse(BlueprintJson.Serialize(bp))!.AsObject();
        var palm = json["palm"]!.AsObject();
        palm.Remove("thenar");
        palm.Remove("hypothenar");
        foreach (var fx in palm["fingers"]!.AsArray())
        {
            var o = fx!.AsObject();
            o.Remove("phalanges");
            o["length"] = 0.40;
            o["angle"] = 12.0;
        }
        var back = BlueprintJson.Deserialize(json.ToJsonString());
        var middle = back.Palm.Fingers[2];
        Assert.Equal(3, middle.Phalanges.Count);
        Assert.Equal(0.40, middle.TotalLength, 9);
        Assert.Equal(12.0, middle.Phalanges[0].Bend, 9);
        Assert.Equal(0, middle.Phalanges[1].Bend);
        Assert.Equal(2, back.Palm.Fingers[4].Phalanges.Count);
        Assert.NotEqual(0, back.Palm.Thenar.U);
        Assert.NotEqual(0, back.Palm.Hypothenar.U);
        // The old keys are not written again
        Assert.DoesNotContain("\"angle\"", BlueprintJson.Serialize(back));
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
        // Only the editing guides go: the dashed finger lines of the palm view (14) and a few more
        Assert.True(s.Scene.Items.OfType<PathItem>().Count() >= outlinesBefore - 20);
    }
}
