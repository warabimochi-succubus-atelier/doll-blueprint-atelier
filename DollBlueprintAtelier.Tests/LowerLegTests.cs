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
        var bp = BlueprintGenerator.Create(420, 6.5);
        foreach (var part in PartCatalog.All)
            foreach (var id in part.ContourIds)
                Assert.True(bp.Contours.ContainsKey(id), id);
    }

    [Fact]
    public void Shin_meets_the_thigh_at_the_knee()
    {
        var bp = BlueprintGenerator.Create(420, 6.5);
        double knee = bp.Y(LandmarkId.Knee);
        var thigh = BlueprintGeometry.SectionAt(bp, PartCatalog.Thigh, knee)!;
        var shin = BlueprintGeometry.SectionAt(bp, PartCatalog.Shin, knee)!;
        Assert.Equal(thigh.Width, shin.Width, 1);
        Assert.Equal(thigh.Depth, shin.Depth, 1);
    }

    [Fact]
    public void Calf_is_deeper_than_the_ankle()
    {
        var bp = BlueprintGenerator.Create(420, 6.5);
        var shin = PartCatalog.Shin;
        double Y(double t) => bp.Y(shin.Bottom) + (bp.Y(shin.Top) - bp.Y(shin.Bottom)) * t;
        var calf = BlueprintGeometry.SectionAt(bp, shin, Y(0.70))!;
        var ankle = BlueprintGeometry.SectionAt(bp, shin, Y(0.20))!;
        Assert.True(calf.Depth > ankle.Depth);
    }

    [Fact]
    public void Foot_sole_is_flat_and_the_toe_points_forward()
    {
        var bp = BlueprintGenerator.Create(420, 6.5);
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
    public void Foot_template_has_one_joint_and_one_page()
    {
        var bp = BlueprintGenerator.Create(420, 6.5);
        var sheet = PartSheetBuilder.Build(bp, PartCatalog.Foot);
        Assert.Contains(sheet.Notes, n => n.Contains("足裏"));
        // One joint, labeled once in each of the two views
        Assert.Equal(2, sheet.Content.OfType<TextItem>().Count(t => t.Text.Contains(" φ")));
        var pages = OutputDocument.ForPart(bp, PartCatalog.Foot, Date);
        Assert.Single(pages);
    }

    [Fact]
    public void All_parts_print_their_templates_in_order()
    {
        var bp = BlueprintGenerator.Create(420, 6.5);
        var pages = OutputDocument.ForParts(bp, PartCatalog.All, Date);
        Assert.Equal(9, pages.Count);
        var titles = pages.Select(p => p.Items.OfType<TextItem>().First().Text).ToList();
        Assert.Equal(new[]
        {
            "頭 型紙（正面・側面）", "胸 型紙（正面・側面）", "腰 型紙（正面・側面）",
            "上腕 型紙（正面・側面）", "前腕 型紙（正面・側面）", "手 型紙（正面・側面）",
            "太もも 型紙（正面・側面）", "すね 型紙（正面・側面）", "足 型紙（正面・側面）",
        }, titles);
        Assert.Contains("ページ 9/9", pages[8].Items.OfType<TextItem>().Select(t => t.Text));
    }

    [Fact]
    public void Older_file_with_only_the_thigh_gets_shin_and_foot_and_keeps_the_thigh()
    {
        var bp = BlueprintGenerator.Create(420, 6.5);
        bp.Contours[PartCatalog.Thigh.FrontOuter].Points[2].Offset = 99;
        var json = JsonNode.Parse(BlueprintJson.Serialize(bp))!.AsObject();
        var contours = json["contours"]!.AsObject();
        foreach (var id in PartCatalog.Shin.ContourIds.Concat(PartCatalog.Foot.ContourIds)) contours.Remove(id);

        var back = BlueprintJson.Deserialize(json.ToJsonString());
        Assert.Equal(99, back.Contours[PartCatalog.Thigh.FrontOuter].Points[2].Offset);
        Assert.True(back.Contours.ContainsKey(PartCatalog.Shin.SideBack));
        Assert.True(back.Contours.ContainsKey(PartCatalog.Foot.SideFront));
    }

    [Fact]
    public void Older_file_with_gauge_heights_opens_and_saves_without_them()
    {
        var json = JsonNode.Parse(BlueprintJson.Serialize(BlueprintGenerator.Create(420, 6.5)))!.AsObject();
        json["sections"] = JsonNode.Parse("""[{ "part": "thigh", "label": "A", "from": "knee", "to": "crotch", "t": 0.75 }]""");
        var back = BlueprintJson.Deserialize(json.ToJsonString());
        Assert.True(back.Extra is null || !back.Extra.ContainsKey("sections"));
        Assert.DoesNotContain("\"sections\"", BlueprintJson.Serialize(back));
    }

    [Fact]
    public void Editor_offers_handles_for_shin_and_foot_and_names_them()
    {
        var s = new EditorSession(BlueprintGenerator.Create(420, 6.5));
        var h = s.Scene.Handles.First(x => x.ContourId == PartCatalog.Foot.SideFront && x.Index == 1);
        s.Select(h);
        Assert.Equal("制御点：足 側面・前 2 番目", s.SelectedTitle());
        double before = s.Blueprint.Contours[PartCatalog.Foot.SideFront].Points[1].Offset;
        s.BeginDrag(h);
        s.DragTo(h.Position + new Vec2(-4, 0)); // forward: to the left in the side view
        Assert.Equal(before + 4, s.Blueprint.Contours[PartCatalog.Foot.SideFront].Points[1].Offset, 6);
        Assert.Contains(s.Scene.Handles, x => x.ContourId == PartCatalog.Shin.FrontInner);
    }

    [Fact]
    public void Write_lower_leg_samples()
    {
        string dir = Path.Combine(SheetTests.FindRepoRoot(), "SampleOutputs");
        Directory.CreateDirectory(dir);
        var bp = BlueprintGenerator.Create(420, 6.5);
        var pages = OutputDocument.ForParts(bp, PartCatalog.All, Date);
        PdfExporter.Export(Path.Combine(dir, "all-parts-1-4.pdf"), pages, "all parts");
        for (int i = 0; i < pages.Count; i++)
            File.WriteAllText(Path.Combine(dir, $"all-parts-1-4-p{i + 1}.svg"), SvgWriter.Write(pages[i]));
    }
}
