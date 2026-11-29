using System.IO;
using System.Text.Json.Nodes;
using DollBlueprintAtelier.Drawing;
using DollBlueprintAtelier.Editing;
using DollBlueprintAtelier.Geometry;
using DollBlueprintAtelier.Models;
using DollBlueprintAtelier.Parts;
using DollBlueprintAtelier.Proportions;
using DollBlueprintAtelier.Rendering;
using DollBlueprintAtelier.Services;
using DollBlueprintAtelier.Sheets;

namespace DollBlueprintAtelier.Tests;

public class LowerLegTests
{
    private static readonly DateOnly Date = new(2026, 11, 29);

    [Fact]
    public void New_design_has_thigh_shin_and_foot()
    {
        var bp = BlueprintGenerator.Create("1/4", 6.5);
        foreach (var part in PartCatalog.All)
            foreach (var id in part.ContourIds)
                Assert.True(bp.Contours.ContainsKey(id), id);
        Assert.Equal(new[] { "S", "T", "U", "G", "H", "I", "J", "K", "L", "M", "N", "O", "P", "Q", "R", "A", "B", "C", "D", "E", "F" }, bp.Sections.Select(s => s.Label));
        Assert.DoesNotContain(bp.Sections, s => s.Part == "foot");
    }

    [Fact]
    public void Shin_meets_the_thigh_at_the_knee()
    {
        var bp = BlueprintGenerator.Create("1/4", 6.5);
        double knee = bp.Y(LandmarkId.Knee);
        var thigh = BlueprintGeometry.SectionAt(bp, PartCatalog.Thigh, knee)!;
        var shin = BlueprintGeometry.SectionAt(bp, PartCatalog.Shin, knee)!;
        Assert.Equal(thigh.Width, shin.Width, 1);
        Assert.Equal(thigh.Depth, shin.Depth, 1);
    }

    [Fact]
    public void Calf_is_deepest_near_gauge_D()
    {
        var bp = BlueprintGenerator.Create("1/4", 6.5);
        var gauges = GaugeSheetBuilder.Gauges(bp, PartCatalog.Shin);
        Assert.Equal(new[] { "D", "E", "F" }, gauges.Select(g => g.Section.Label));
        Assert.True(gauges[0].Ellipse.Depth > gauges[2].Ellipse.Depth);
    }

    [Fact]
    public void Foot_sole_is_flat_and_the_toe_points_forward()
    {
        var bp = BlueprintGenerator.Create("1/4", 6.5);
        var foot = PartCatalog.Foot;
        var front = BlueprintGeometry.Sampled(bp, bp.Contours[foot.SideFront]);
        var back = BlueprintGeometry.Sampled(bp, bp.Contours[foot.SideBack]);
        // Both side contours start on the sole, so the closing line along the bottom is the flat sole
        Assert.Equal(0, front[0].Y, 9);
        Assert.Equal(0, back[0].Y, 9);
        // The curves do not sink far below the sole between points
        Assert.True(front.Concat(back).Min(p => p.Y) > -0.5);
        // The toe reaches well ahead of the ankle, the heel a little behind it
        double ankleZ = BlueprintGeometry.JointCenter(bp, JointId.Ankle, ViewKind.Side).X;
        Assert.True(front.Max(p => p.X) - ankleZ > 0.1 * bp.Params.TotalHeight);
        Assert.True(ankleZ - back.Min(p => p.X) > 0.02 * bp.Params.TotalHeight);
    }

    [Fact]
    public void Foot_template_has_one_joint_and_no_gauge_page()
    {
        var bp = BlueprintGenerator.Create("1/4", 6.5);
        var sheet = PartSheetBuilder.Build(bp, PartCatalog.Foot);
        Assert.Contains(sheet.Notes, n => n.Contains("足裏"));
        // One joint, labeled once in each of the two views
        Assert.Equal(2, sheet.Content.OfType<TextItem>().Count(t => t.Text.Contains(" φ")));
        var pages = OutputDocument.ForPart(bp, PartCatalog.Foot, Date);
        Assert.Single(pages);
    }

    [Fact]
    public void All_parts_print_template_and_gauges_in_order()
    {
        var bp = BlueprintGenerator.Create("1/4", 6.5);
        var pages = OutputDocument.ForParts(bp, PartCatalog.All, Date);
        // head, chest, hips, upper arm, forearm, thigh, shin: template + gauges each; hand, foot: template only
        Assert.Equal(16, pages.Count);
        var titles = pages.Select(p => p.Items.OfType<TextItem>().First().Text).ToList();
        Assert.Equal(new[]
        {
            "頭 型紙（正面・側面）", "頭 断面ゲージ",
            "胸 型紙（正面・側面）", "胸 断面ゲージ", "腰 型紙（正面・側面）", "腰 断面ゲージ",
            "上腕 型紙（正面・側面）", "上腕 断面ゲージ", "前腕 型紙（正面・側面）", "前腕 断面ゲージ", "手 型紙（正面・側面）",
            "太もも 型紙（正面・側面）", "太もも 断面ゲージ", "すね 型紙（正面・側面）", "すね 断面ゲージ", "足 型紙（正面・側面）",
        }, titles);
        Assert.Contains("ページ 16/16", pages[15].Items.OfType<TextItem>().Select(t => t.Text));
    }

    [Fact]
    public void Older_file_with_only_the_thigh_gets_shin_and_foot_and_keeps_the_thigh()
    {
        var bp = BlueprintGenerator.Create("1/4", 6.5);
        bp.Contours[PartCatalog.Thigh.FrontOuter].Points[2].Offset = 99;
        var json = JsonNode.Parse(BlueprintJson.Serialize(bp))!.AsObject();
        var contours = json["contours"]!.AsObject();
        foreach (var id in PartCatalog.Shin.ContourIds.Concat(PartCatalog.Foot.ContourIds)) contours.Remove(id);
        var sections = json["sections"]!.AsArray();
        for (int i = sections.Count - 1; i >= 0; i--)
            if ((string)sections[i]!["part"]! is "shin" or "foot") sections.RemoveAt(i);

        var back = BlueprintJson.Deserialize(json.ToJsonString());
        Assert.Equal(99, back.Contours[PartCatalog.Thigh.FrontOuter].Points[2].Offset);
        Assert.True(back.Contours.ContainsKey(PartCatalog.Shin.SideBack));
        Assert.True(back.Contours.ContainsKey(PartCatalog.Foot.SideFront));
        Assert.Equal(21, back.Sections.Count);
    }

    [Fact]
    public void Editor_offers_handles_for_shin_and_foot_and_names_them()
    {
        var s = new EditorSession(BlueprintGenerator.Create("1/4", 6.5));
        var h = s.Scene.Handles.First(x => x.ContourId == PartCatalog.Foot.SideFront && x.Index == 1);
        s.Select(h);
        Assert.Equal("制御点：足 側面・前 2 番目", s.SelectedTitle());
        double before = s.Blueprint.Contours[PartCatalog.Foot.SideFront].Points[1].Offset;
        s.BeginDrag(h);
        s.DragTo(h.Position + new Vec2(4, 0));
        Assert.Equal(before + 4, s.Blueprint.Contours[PartCatalog.Foot.SideFront].Points[1].Offset, 6);
        Assert.Contains(s.Scene.Handles, x => x.ContourId == PartCatalog.Shin.FrontInner);
    }

    [Fact]
    public void Write_lower_leg_samples()
    {
        string dir = Path.Combine(SheetTests.FindRepoRoot(), "SampleOutputs");
        Directory.CreateDirectory(dir);
        var bp = BlueprintGenerator.Create("1/4", 6.5);
        var pages = OutputDocument.ForParts(bp, PartCatalog.All, Date);
        PdfExporter.Export(Path.Combine(dir, "all-parts-1-4.pdf"), pages, "all parts");
        for (int i = 0; i < pages.Count; i++)
            File.WriteAllText(Path.Combine(dir, $"all-parts-1-4-p{i + 1}.svg"), SvgWriter.Write(pages[i]));
    }
}
