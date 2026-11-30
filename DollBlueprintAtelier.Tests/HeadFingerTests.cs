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

    /// <summary>
    /// The default hand (D18): palm points (6) and 7 points per finger (base corners, the ends of the round tip, three
    /// points around it), less one for each of the three clefts between the four fingers.
    /// </summary>
    public const int HandPointCount = 6 + 5 * 7 - 3;

    /// <summary>
    /// A hand converted from an older file keeps its knuckles: 11 points for each of the four fingers, 9 for the thumb,
    /// less the three clefts.
    /// </summary>
    public const int LegacyHandPointCount = 6 + 4 * 11 + 9 - 3;

    [Fact]
    public void Hand_is_one_outline_of_points_with_five_fingers()
    {
        var bp = New();
        var f = HandGeometry.Frame(bp)!;
        Assert.Equal(HandPointCount, bp.Palm.Points.Count);
        var loop = HandGeometry.SideLoop(bp)!;
        for (int i = 1; i < loop.Count; i++) Assert.Equal(loop[i - 1].P1, loop[i].P0);
        Assert.Equal(loop[^1].P1, loop[0].P0);
        // Five fingertips: the outline goes down to a tip and back up five times below the palm
        var pts = HandGeometry.SidePoints(bp, f);
        double palmLine = f.WristY - 0.62 * f.Length;
        int tips = 0;
        for (int i = 1; i < pts.Count - 1; i++)
            if (pts[i].Y < palmLine && pts[i].Y < pts[i - 1].Y && pts[i].Y < pts[i + 1].Y) tips++;
        Assert.Equal(4, tips); // the thumb's tip is beside the palm, above that line
        // The thumb sticks out on the thumb side (front)
        Assert.True(bp.Palm.Points.Max(p => p.X) > 8);
    }

    [Fact]
    public void Dragging_a_hand_point_moves_only_that_point()
    {
        var s = new EditorSession(New());
        var before = s.Blueprint.Palm.Points.Select(p => (p.U, p.X)).ToList();
        var h = s.Scene.Handles.First(x => x.Kind == HandleKind.PalmPoint && x.Index == 20);
        s.BeginDrag(h);
        s.DragTo(h.Position + new Vec2(2, 0));
        var after = s.Blueprint.Palm.Points.Select(p => (p.U, p.X)).ToList();
        Assert.Equal(before.Count - 1, before.Zip(after).Count(x => x.First == x.Second));
        Assert.Equal(before[20].X + 2, after[20].X, 6);
        s.Select(h);
        Assert.Contains(s.SelectedValues(), v => v.Label.StartsWith("手首関節の中心から"));
    }

    [Fact]
    public void Older_finger_file_is_turned_into_outline_points_keeping_its_shape()
    {
        // As saved in D13: palm points and fingers with phalanges, no outline points
        var bp = New();
        var json = JsonNode.Parse(BlueprintJson.Serialize(bp))!.AsObject();
        var fingers = new JsonArray();
        foreach (var x in BlueprintGenerator.DefaultFingers())
        {
            var phal = new JsonArray();
            for (int k = 0; k < x.Phalanges.Count; k++)
                phal.Add(new JsonObject { ["length"] = x.Phalanges[k].Length, ["bend"] = k == 1 && x.Id == "middle" ? 30.0 : x.Phalanges[k].Bend });
            fingers.Add(new JsonObject { ["id"] = x.Id, ["u"] = x.U, ["s"] = x.S, ["width"] = x.Width, ["phalanges"] = phal });
        }
        JsonObject Pt(double u, double s) => new() { ["u"] = u, ["s"] = s };
        json["palm"] = new JsonObject
        {
            ["wristThumb"] = Pt(0, 0.6), ["wristLittle"] = Pt(0, -0.62), ["littleEdge"] = Pt(0.35, -0.98), ["web"] = Pt(0.44, 0.66),
            ["fingers"] = fingers,
        };
        var back = BlueprintJson.Deserialize(json.ToJsonString());
        Assert.Equal(LegacyHandPointCount, back.Palm.Points.Count);
        Assert.False(back.Palm.HasLegacy);
        Assert.DoesNotContain("\"fingers\"", BlueprintJson.Serialize(back));
        // The bent middle finger is kept: its points differ from the straight default
        Assert.NotEqual(New().Palm.Points.Select(p => (p.U, p.X)), back.Palm.Points.Select(p => (p.U, p.X)));
    }

    [Fact]
    public void Older_knuckle_less_finger_file_still_converts()
    {
        var json = JsonNode.Parse(BlueprintJson.Serialize(New()))!.AsObject();
        json["palm"] = JsonNode.Parse("""
            { "wristThumb": {"u":0,"s":0.6}, "wristLittle": {"u":0,"s":-0.62}, "littleEdge": {"u":0.35,"s":-0.98}, "web": {"u":0.44,"s":0.66},
              "fingers": [ {"id":"little","u":0.62,"s":-0.74,"length":0.3,"width":0.17,"angle":-5},
                           {"id":"ring","u":0.57,"s":-0.32,"length":0.39,"width":0.19,"angle":-2},
                           {"id":"middle","u":0.55,"s":0.1,"length":0.45,"width":0.2,"angle":0},
                           {"id":"index","u":0.57,"s":0.5,"length":0.4,"width":0.2,"angle":3},
                           {"id":"thumb","u":0.3,"s":0.78,"length":0.34,"width":0.24,"angle":30} ] }
            """);
        var back = BlueprintJson.Deserialize(json.ToJsonString());
        Assert.Equal(LegacyHandPointCount, back.Palm.Points.Count);
    }

    [Fact]
    public void Older_mitten_palm_is_replaced_by_the_five_finger_default()
    {
        var json = JsonNode.Parse(BlueprintJson.Serialize(New()))!.AsObject();
        json["palm"] = JsonNode.Parse("""{ "outline": [ { "u": 0, "s": 0.5 }, { "u": 1, "s": 0 }, { "u": 0, "s": -0.5 } ] }""");
        var back = BlueprintJson.Deserialize(json.ToJsonString());
        Assert.Equal(HandPointCount, back.Palm.Points.Count);
    }
}

public class ToeTests
{
    private static Blueprint New() => BlueprintGenerator.Create("1/4", 6.5);

    /// <summary>Outer side (4), five toes of 7 points less one per cleft between them, inner side (4).</summary>
    public static readonly int SoleOutlineCount = ProportionTable.SoleOutlineOuter.Count + 7 * ProportionTable.Toes.Count -
        (ProportionTable.Toes.Count - 1) + ProportionTable.SoleOutlineInner.Count;

    [Fact]
    public void Sole_outline_has_five_toes_and_the_big_toe_reaches_the_tip()
    {
        var bp = New();
        var f = FootGeometry.Frame(bp)!;
        Assert.Equal(SoleOutlineCount, bp.FootSole.Outline.Count);
        Assert.Equal(1, bp.FootSole.Outline.Max(p => p.U), 6);
        Assert.All(bp.FootSole.Outline, p => Assert.InRange(p.S, -1, 1));
        // Toe tips: local maxima along the foot in the toe region
        var pts = FootGeometry.OutlinePoints(bp, f);
        int tips = 0;
        for (int i = 1; i < pts.Count - 1; i++)
            if (pts[i].X > f.HeelZ + 0.8 * f.Length && pts[i].X > pts[i - 1].X && pts[i].X > pts[i + 1].X) tips++;
        Assert.Equal(5, tips);
    }

    [Fact]
    public void Untouched_older_sole_gets_toes_but_an_edited_one_is_kept()
    {
        var json = JsonNode.Parse(BlueprintJson.Serialize(New()))!.AsObject();
        var legacy = new JsonArray(ProportionTable.LegacySoleOutline.Select(p => (JsonNode)new JsonObject { ["u"] = p.U, ["s"] = p.S }).ToArray());
        json["footSole"]!["outline"] = legacy;
        Assert.Equal(SoleOutlineCount, BlueprintJson.Deserialize(json.ToJsonString()).FootSole.Outline.Count);

        legacy[3]!["s"] = 0.9; // edited
        json["footSole"]!["outline"] = JsonNode.Parse(legacy.ToJsonString());
        Assert.Equal(ProportionTable.LegacySoleOutline.Count, BlueprintJson.Deserialize(json.ToJsonString()).FootSole.Outline.Count);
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
        Assert.DoesNotContain(s.Scene.Handles, h => h.Kind == HandleKind.PalmPoint);
        // Still shown (faint), so the drawing has the same outlines
        Assert.Contains(s.Scene.Items.OfType<PathItem>(), p => p.Stroke?.Color == EditorScene.LockedColor);
        Assert.Contains(s.Scene.Handles, h => h.ContourId?.StartsWith("chest.") == true);
        s.SetPartEditable("upperarm", true);
        Assert.Contains(s.Scene.Handles, h => h.ContourId?.StartsWith("upperarm.") == true);
        Assert.True(s.Scene.Items.OfType<PathItem>().Count() >= outlinesBefore - 5);
    }
}

public class PalmSideTests
{
    private static Blueprint New() => BlueprintGenerator.Create("1/4", 6.5);

    [Fact]
    public void D14_file_with_side_contours_and_fraction_points_converts_to_mm()
    {
        // As saved in D14: hand side contours, points as fractions (u, s) of their width
        var bp = New();
        var json = JsonNode.Parse(BlueprintJson.Serialize(bp))!.AsObject();
        var contours = json["contours"]!.AsObject();
        double front = 0.024 * bp.Params.TotalHeight, back = 0.020 * bp.Params.TotalHeight; // the table's widest
        JsonObject Contour(string side, int sign, double[] ratios)
        {
            var pts = new JsonArray();
            double[] ts = { 0, 0.3, 0.6, 0.85, 1 };
            for (int i = 0; i < ts.Length; i++)
                pts.Add(new JsonObject { ["from"] = "fingertip", ["to"] = "wrist", ["t"] = ts[i], ["offset"] = ratios[i] * bp.Params.TotalHeight });
            return new JsonObject { ["view"] = "side", ["side"] = side, ["axisFrom"] = "wrist", ["axisTo"] = "wrist", ["points"] = pts };
        }
        contours["hand.side.front"] = Contour("positive", 1, new[] { 0.010, 0.020, 0.024, 0.020, 0.012 });
        contours["hand.side.back"] = Contour("negative", -1, new[] { 0.010, 0.019, 0.020, 0.016, 0.011 });
        json["palm"] = new JsonObject
        {
            ["points"] = new JsonArray(new JsonObject { ["u"] = 0, ["s"] = -0.5 }, new JsonObject { ["u"] = 0.5, ["s"] = 1.0 },
                new JsonObject { ["u"] = 1, ["s"] = 0 }, new JsonObject { ["u"] = 0, ["s"] = 0.5 }),
        };
        var back2 = BlueprintJson.Deserialize(json.ToJsonString());
        Assert.False(back2.Contours.ContainsKey("hand.side.front"));
        Assert.False(back2.Contours.ContainsKey("hand.side.back"));
        var p = back2.Palm.Points;
        Assert.Equal(4, p.Count);
        Assert.All(p, x => Assert.Null(x.S));
        Assert.Equal(front, p[1].X, 0);
        Assert.Equal(-0.5 * back, p[0].X, 0);
        Assert.DoesNotContain("\"s\":", JsonNode.Parse(BlueprintJson.Serialize(back2))!["palm"]!.ToJsonString());
    }
}

public class MultiSelectTests
{
    private static EditorSession NewSession() => new(BlueprintGenerator.Create("1/4", 6.5));

    [Fact]
    public void Ctrl_click_adds_outline_points_and_dragging_one_moves_them_all()
    {
        var s = NewSession();
        var pts = s.Scene.Handles.Where(h => h.Kind == HandleKind.PalmPoint && h.Index is >= 10 and <= 14).ToList();
        s.Select(pts[0]);
        foreach (var h in pts.Skip(1)) s.ToggleSelect(h);
        Assert.Equal(5, s.Selection.Count);
        Assert.StartsWith("5 点を選択中", s.SelectedTitle());
        Assert.Empty(s.SelectedValues());
        var before = s.Blueprint.Palm.Points.Select(p => (p.U, p.X)).ToList();
        s.BeginDrag(pts[2]);
        s.DragTo(pts[2].Position + new Vec2(3, 0));
        s.EndDrag();
        var after = s.Blueprint.Palm.Points;
        for (int i = 0; i < after.Count; i++)
        {
            if (i is >= 10 and <= 14) Assert.Equal(before[i].X + 3, after[i].X, 6);
            else Assert.Equal(before[i], (after[i].U, after[i].X));
        }
        Assert.Equal(5, s.Selection.Count);
        // One undo step for the whole move
        s.Undo();
        Assert.Equal(before, s.Blueprint.Palm.Points.Select(p => (p.U, p.X)));
    }

    [Fact]
    public void Toggling_again_takes_a_point_out()
    {
        var s = NewSession();
        var a = s.Scene.Handles.First(h => h.Kind == HandleKind.ControlPoint);
        var b = s.Scene.Handles.Where(h => h.Kind == HandleKind.ControlPoint).Skip(1).First();
        s.Select(a);
        s.ToggleSelect(b);
        Assert.Equal(2, s.Selection.Count);
        s.ToggleSelect(a);
        Assert.Single(s.Selection);
        Assert.True(s.IsSelected(b));
    }

    [Fact]
    public void Box_select_takes_outline_points_only()
    {
        var s = NewSession();
        // A box around the whole editor picks up no reference lines, joints or gauge heights
        var bounds = s.Scene.Bounds;
        s.SelectInRect(new RectMm(bounds.X - 1000, bounds.Y - 1000, bounds.Width + 2000, bounds.Height + 2000), add: false);
        Assert.NotEmpty(s.Selection);
        Assert.All(s.Selection, h => Assert.True(EditorSession.Groupable(h)));
        Assert.Equal(s.Scene.Handles.Count(EditorSession.Groupable), s.Selection.Count);
        // Clicking a single point (no Ctrl) selects it alone
        var one = s.Scene.Handles.First(h => h.Kind == HandleKind.Landmark);
        s.Select(one);
        Assert.Single(s.Selection);
    }

    [Fact]
    public void Group_move_of_a_whole_contour_upward_is_not_held_back_by_point_order()
    {
        var s = NewSession();
        var bp = s.Blueprint;
        var id = PartCatalog.Thigh.SideFront;
        var handles = s.Scene.Handles.Where(h => h.Kind == HandleKind.ControlPoint && h.ContourId == id).ToList();
        var ys = bp.Contours[id].Points.Select(p => BlueprintGeometry.PointY(bp, p)).ToList();
        s.Select(handles[1]);
        foreach (var h in handles.Skip(2).Take(handles.Count - 3)) s.ToggleSelect(h); // the interior points
        s.BeginDrag(handles[1]);
        s.DragTo(handles[1].Position + new Vec2(0, -1)); // 1 mm up
        s.EndDrag();
        var after = bp.Contours[id].Points.Select(p => BlueprintGeometry.PointY(bp, p)).ToList();
        for (int i = 1; i < ys.Count - 1; i++) Assert.Equal(ys[i] + 1, after[i], 6);
    }
}
