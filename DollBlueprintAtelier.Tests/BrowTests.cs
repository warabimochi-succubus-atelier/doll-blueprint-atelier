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

public class BrowTests
{
    private static Blueprint New() => BlueprintGenerator.Create("1/4", 6.5);

    [Fact]
    public void Default_brows_sit_over_the_eyes_and_are_mirrored()
    {
        var bp = New();
        var brow = bp.Brow!;
        var eye = EyeGeometry.Center(bp, bp.Eye!, ViewKind.Front);
        var c = BrowGeometry.Center(bp, brow);
        Assert.True(c.Y > eye.Y + bp.Eye!.Width * 0.5, "above the eye's lash line");
        Assert.InRange(c.X, eye.X - 2, eye.X + 2);
        var front = BrowGeometry.Front(bp, brow);
        Assert.Equal(2, front.Count);
        Assert.Equal(-front[0].P0.X, front[1].P0.X, 9);
        // The side view's brow is over the eye there
        var side = BrowGeometry.Side(bp, brow)!.Value;
        Assert.InRange(EyeGeometry.Center(bp, bp.Eye, ViewKind.Side).X, side.P0.X - 1, side.P1.X + 1);
    }

    [Fact]
    public void Brow_is_moved_and_its_tail_sets_length_and_tilt()
    {
        var s = new EditorSession(New());
        var bp = s.Blueprint;
        var center = s.Scene.Handles.Single(h => h.Kind == HandleKind.BrowCenter);
        s.BeginDrag(center);
        s.DragTo(center.Position + new Vec2(1, -2)); // right and up
        s.EndDrag();
        var c = BrowGeometry.Center(bp, bp.Brow!);
        var tail = s.Scene.Handles.Single(h => h.Kind == HandleKind.BrowTail);
        s.BeginDrag(tail);
        s.DragTo(new Vec2(c.X + 7, -(c.Y + 1)));
        s.EndDrag();
        Assert.Equal(14, bp.Brow.Width, 6);
        Assert.Equal(2, bp.Brow.Tilt, 6);
        s.Select(s.Scene.Handles.Single(h => h.Kind == HandleKind.BrowCenter));
        Assert.StartsWith("眉の当たり", s.SelectedTitle());
        Assert.Equal(4, s.SelectedValues().Count);
        s.SetPartEditable("head", false);
        Assert.DoesNotContain(s.Scene.Handles, h => h.Kind is HandleKind.BrowCenter or HandleKind.BrowTail);
    }

    [Fact]
    public void Eye_picture_has_no_brow_of_its_own_and_the_template_prints_the_brows()
    {
        var bp = New();
        // Nothing of the eye picture reaches as high as the brow guide
        var browY = BrowGeometry.Center(bp, bp.Brow!).Y;
        var eye = EyeGeometry.Front(EyeGeometry.Center(bp, bp.Eye!, ViewKind.Front), bp.Eye!.Width);
        Assert.True(eye.SelectMany(sh => sh.Path).Max(b => Math.Max(b.P0.Y, b.P1.Y)) < browY);
        var sheet = PartSheetBuilder.Build(bp, PartCatalog.Head);
        Assert.Contains(sheet.Notes, n => n.Contains("眉"));
        Assert.Equal(3, sheet.Content.OfType<PathItem>().Count(p => p.Stroke is { } st && st.Width == 0.2 && st.Color == Rgb.Gray(110)));
        var json = JsonNode.Parse(BlueprintJson.Serialize(New()))!.AsObject();
        json.Remove("brow");
        Assert.NotNull(BlueprintJson.Deserialize(json.ToJsonString()).Brow);
    }
}
