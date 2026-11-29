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

public class TorsoTests
{
    private static Blueprint New() => BlueprintGenerator.Create("1/4", 6.5);

    [Fact]
    public void Torso_parts_are_symmetric_with_no_inner_front_contour()
    {
        var bp = New();
        foreach (var part in new[] { PartCatalog.Chest, PartCatalog.Pelvis })
        {
            Assert.True(part.Symmetric);
            Assert.True(bp.Contours.ContainsKey(part.FrontOuter));
            Assert.False(bp.Contours.ContainsKey(part.FrontInner));
            Assert.True(bp.Contours.ContainsKey(part.SideFront));
        }
        Assert.True(bp.Joints.ContainsKey(JointId.Waist));
        Assert.False(bp.Joints[JointId.Waist].Paired);
    }

    [Fact]
    public void Symmetric_outline_mirrors_the_right_half_about_the_center_line()
    {
        var bp = New();
        var sides = BlueprintGeometry.Sides(bp, PartCatalog.Chest, ViewKind.Front)!.Value;
        for (int i = 0; i < sides.Pos.Count; i++)
        {
            Assert.Equal(-sides.Pos[i].P0.X, sides.Neg[i].P0.X, 9);
            Assert.Equal(sides.Pos[i].P0.Y, sides.Neg[i].P0.Y, 9);
        }
        var loop = BlueprintGeometry.OutlineLoop(bp, PartCatalog.Chest, ViewKind.Front)!;
        Assert.Equal(loop[0].P0, loop[^1].P1); // closed
    }

    [Fact]
    public void Section_width_of_a_symmetric_part_is_twice_the_half_width()
    {
        var bp = New();
        var p = bp.Contours[PartCatalog.Chest.FrontOuter].Points[2];
        double y = BlueprintGeometry.PointY(bp, p);
        var e = BlueprintGeometry.SectionAt(bp, PartCatalog.Chest, y)!;
        Assert.Equal(2 * p.Offset, e.Width, 3);
        Assert.Equal(0, e.CenterX, 6);
    }

    [Fact]
    public void Chest_and_hips_meet_at_the_waist()
    {
        var bp = New();
        double waist = bp.Y(LandmarkId.Waist);
        var chest = BlueprintGeometry.SectionAt(bp, PartCatalog.Chest, waist)!;
        var hips = BlueprintGeometry.SectionAt(bp, PartCatalog.Pelvis, waist)!;
        Assert.Equal(chest.Width, hips.Width, 1);
        Assert.Equal(chest.Depth, hips.Depth, 1);
    }

    [Fact]
    public void Torso_gauges_are_labeled_G_to_L_and_say_left_and_right()
    {
        var bp = New();
        Assert.Equal(new[] { "G", "H", "I" }, GaugeSheetBuilder.Gauges(bp, PartCatalog.Chest).Select(g => g.Section.Label));
        Assert.Equal(new[] { "J", "K", "L" }, GaugeSheetBuilder.Gauges(bp, PartCatalog.Pelvis).Select(g => g.Section.Label));
        var sheet = GaugeSheetBuilder.Build(bp, PartCatalog.Chest);
        Assert.Contains(sheet.Content.OfType<TextItem>(), t => t.Text == "左");
        Assert.DoesNotContain(sheet.Notes, n => n.Contains("左脚"));
    }

    [Fact]
    public void Torso_template_prints_the_whole_piece_with_shoulder_circles()
    {
        var sheet = PartSheetBuilder.Build(New(), PartCatalog.Chest);
        Assert.Contains(sheet.Notes, n => n.Contains("左右対称"));
        Assert.DoesNotContain(sheet.Notes, n => n.Contains("裏返して"));
        Assert.Contains(sheet.Content.OfType<TextItem>(), t => t.Text.StartsWith("肩関節 φ"));
        Assert.Contains(sheet.Content.OfType<TextItem>(), t => t.Text == "人形の左");
    }

    [Fact]
    public void Editor_has_handles_only_on_the_right_half_of_the_torso()
    {
        var s = new EditorSession(New());
        var front = s.Scene.Handles.Where(h => h.ContourId == PartCatalog.Chest.FrontOuter).ToList();
        Assert.NotEmpty(front);
        Assert.All(front, h => Assert.True(h.Position.X >= 0));
        var h = front[2];
        s.Select(h);
        Assert.Equal("制御点：胸 正面（右半分） 3 番目", s.SelectedTitle());
        double before = s.Blueprint.Contours[PartCatalog.Chest.FrontOuter].Points[2].Offset;
        s.BeginDrag(h);
        s.DragTo(h.Position + new Vec2(5, 0));
        Assert.Equal(before + 5, s.Blueprint.Contours[PartCatalog.Chest.FrontOuter].Points[2].Offset, 6);
    }

    [Fact]
    public void Older_file_gets_the_waist_joint_and_torso_and_keeps_the_legs()
    {
        var bp = New();
        bp.Contours[PartCatalog.Thigh.FrontOuter].Points[1].Offset = 77;
        var json = JsonNode.Parse(BlueprintJson.Serialize(bp))!.AsObject();
        json["joints"]!.AsObject().Remove("waist");
        var contours = json["contours"]!.AsObject();
        foreach (var id in PartCatalog.Chest.ContourIds.Concat(PartCatalog.Pelvis.ContourIds)) contours.Remove(id);
        var sections = json["sections"]!.AsArray();
        for (int i = sections.Count - 1; i >= 0; i--)
            if ((string)sections[i]!["part"]! is "chest" or "pelvis") sections.RemoveAt(i);

        var back = BlueprintJson.Deserialize(json.ToJsonString());
        Assert.True(back.Joints.ContainsKey(JointId.Waist));
        Assert.True(back.Contours.ContainsKey(PartCatalog.Chest.FrontOuter));
        Assert.Equal(77, back.Contours[PartCatalog.Thigh.FrontOuter].Points[1].Offset);
        Assert.Equal(18, back.Sections.Count);
    }
}
