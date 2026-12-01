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

public class FootSoleTests
{
    private static Blueprint New() => BlueprintGenerator.Create(420, 6.5);

    private static List<Vec2> SampleProfile(Blueprint bp)
    {
        var f = FootGeometry.Frame(bp)!;
        return FootGeometry.ProfileCurve(bp, f).SelectMany(b => Enumerable.Range(0, 33).Select(i => b.At(i / 32.0))).ToList();
    }

    [Fact]
    public void Side_sole_rises_at_the_arch_and_never_sinks_below_the_floor()
    {
        var bp = New();
        var pts = SampleProfile(bp);
        Assert.True(pts.Max(p => p.Y) > 0.007 * bp.Params.TotalHeight, "土踏まずが持ち上がる");
        Assert.True(pts.Min(p => p.Y) > -0.3, $"足裏より下に出ない（{pts.Min(p => p.Y):0.00} mm）");
        var f = FootGeometry.Frame(bp)!;
        // Ends are the side contours' bottom ends
        Assert.Equal(f.HeelEndZ, pts[0].X, 9);
        Assert.Equal(f.ToeEndZ, pts[^1].X, 9);
    }

    [Fact]
    public void Sole_outline_spans_the_length_of_the_side_view_and_the_width_of_the_front_view()
    {
        var bp = New();
        var f = FootGeometry.Frame(bp)!;
        var pts = FootGeometry.OutlinePoints(bp, f);
        Assert.Equal(f.HeelZ, pts.Min(p => p.X), 6);
        Assert.Equal(f.ToeZ, pts.Max(p => p.X), 6);
        Assert.Equal(-f.InnerWidth, pts.Min(p => p.Y), 6);
        Assert.True(pts.Max(p => p.Y) > 0.9 * f.OuterWidth);
    }

    [Fact]
    public void Sole_outline_stretches_when_the_front_and_side_views_change()
    {
        var bp = New();
        var before = FootGeometry.Frame(bp)!;
        // Longer toe in the side view, wider outer side in the front view
        foreach (var p in bp.Contours[PartCatalog.Foot.SideFront].Points) p.Offset += 6;
        foreach (var p in bp.Contours[PartCatalog.Foot.FrontOuter].Points) p.Offset += 3;
        var after = FootGeometry.Frame(bp)!;
        Assert.Equal(before.ToeZ + 6, after.ToeZ, 1);
        Assert.Equal(before.OuterWidth + 3, after.OuterWidth, 1);
        var pts = FootGeometry.OutlinePoints(bp, after);
        Assert.Equal(after.ToeZ, pts.Max(p => p.X), 6);
    }

    [Fact]
    public void Dragging_a_sole_line_point_lifts_it_but_not_below_the_floor()
    {
        var s = new EditorSession(New());
        var h = s.Scene.Handles.First(x => x.Kind == HandleKind.SoleProfile && x.Index == 1);
        s.BeginDrag(h);
        s.DragTo(h.Position + new Vec2(0, -2)); // up by 2 mm
        Assert.Equal(BlueprintGenerator.DefaultFootSole(New()).Profile[1].Lift + 2, s.Blueprint.FootSole.Profile[1].Lift, 6);
        s.DragTo(h.Position + new Vec2(0, 50));
        Assert.Equal(0, s.Blueprint.FootSole.Profile[1].Lift);
        // Cannot pass its neighbor
        s.DragTo(h.Position + new Vec2(500, 0)); // toward the heel (the side view faces left)
        Assert.True(s.Blueprint.FootSole.Profile[1].U > s.Blueprint.FootSole.Profile[0].U);
    }

    [Fact]
    public void Dragging_a_sole_outline_point_changes_the_fractions_only()
    {
        var s = new EditorSession(New());
        var f = FootGeometry.Frame(s.Blueprint)!;
        var h = s.Scene.Handles.First(x => x.Kind == HandleKind.SoleOutline && x.Index == 3);
        double before = s.Blueprint.FootSole.Outline[3].S;
        s.BeginDrag(h);
        s.DragTo(h.Position + new Vec2(0, -1000)); // far outward (the outer side is on top): clamped to the front view's width
        Assert.Equal(1, s.Blueprint.FootSole.Outline[3].S);
        Assert.Equal(f.OuterWidth, FootGeometry.Frame(s.Blueprint)!.OuterWidth, 9);
        s.Undo();
        Assert.Equal(before, s.Blueprint.FootSole.Outline[3].S);
    }

    [Fact]
    public void Sole_view_sits_under_the_side_view_with_heel_and_toe_lined_up()
    {
        var s = new EditorSession(New());
        var f = FootGeometry.Frame(s.Blueprint)!;
        var sole = s.Scene.Handles.Where(x => x.Kind == HandleKind.SoleOutline).ToList();
        Assert.Equal(ToeTests.SoleOutlineCount, sole.Count);
        Assert.All(sole, h => Assert.True(h.Position.Y > 0, "足裏より下に置く"));
        // Toe toward the front view, like the side view above it
        Assert.Equal(s.Scene.SideShift - f.ToeZ, sole.Min(h => h.Position.X), 6);
        Assert.Equal(s.Scene.SideShift - f.HeelZ, sole.Max(h => h.Position.X), 6);
        Assert.True(s.Scene.Bounds.Bottom > sole.Max(h => h.Position.Y));
    }

    [Fact]
    public void Foot_template_prints_the_sole_view_as_a_cut_line()
    {
        var sheet = PartSheetBuilder.Build(New(), PartCatalog.Foot);
        Assert.Contains(sheet.Content.OfType<TextItem>(), t => t.Text == "足裏（裏から見た形）");
        Assert.Contains(sheet.Notes, n => n.Contains("長さを側面図、幅を正面図"));
        // Template outlines: front, side, sole
        Assert.Equal(3, sheet.Content.OfType<PathItem>().Count(p => p.Stroke == StrokeStyle.Cut));
    }

    [Fact]
    public void Older_file_without_a_sole_gets_the_default()
    {
        var json = JsonNode.Parse(BlueprintJson.Serialize(New()))!.AsObject();
        json.Remove("footSole");
        var bp = BlueprintJson.Deserialize(json.ToJsonString());
        Assert.Equal(ToeTests.SoleOutlineCount, bp.FootSole.Outline.Count);
        Assert.Equal(ProportionTable.SoleProfile.Count, bp.FootSole.Profile.Count);
    }
}
