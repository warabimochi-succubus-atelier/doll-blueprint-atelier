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

public class EyeTests
{
    private static Blueprint New() => BlueprintGenerator.Create("1/4", 6.5);

    [Fact]
    public void Default_eyes_sit_inside_the_head_between_chin_and_crown()
    {
        var bp = New();
        var eye = bp.Eye!;
        double y = EyeGeometry.CenterY(bp, eye);
        Assert.InRange(y, bp.Y(LandmarkId.Chin), bp.Y(LandmarkId.Crown));
        // Front: both eyes inside the head's outline at that height
        var head = BlueprintGeometry.SectionAt(bp, PartCatalog.Head, y)!;
        Assert.True(eye.X + eye.Width / 2 < head.Width / 2);
        Assert.True(eye.X - eye.Width / 2 > 0, "the two eyes do not overlap");
        // Side: just inside the face's front
        double faceFront = head.CenterZ + head.Depth / 2;
        var side = EyeGeometry.Center(bp, eye, ViewKind.Side);
        Assert.InRange(side.X, faceFront - eye.Width, faceFront);
    }

    [Fact]
    public void Eyes_are_dragged_in_both_views_and_resized_at_the_corner()
    {
        var s = new EditorSession(New());
        var bp = s.Blueprint;
        var front = s.Scene.Handles.Single(h => h.Kind == HandleKind.EyeCenter && h.View == ViewKind.Front);
        s.BeginDrag(front);
        double chin = bp.Y(LandmarkId.Chin), crown = bp.Y(LandmarkId.Crown);
        s.DragTo(new Vec2(14, -(chin + 0.5 * (crown - chin))));
        s.EndDrag();
        Assert.Equal(14, bp.Eye!.X, 9);
        Assert.Equal(0.5, bp.Eye.T, 9);

        var side = s.Scene.Handles.Single(h => h.Kind == HandleKind.EyeCenter && h.View == ViewKind.Side);
        s.BeginDrag(side);
        s.DragTo(side.Position + new Vec2(-2, 0));
        s.EndDrag();
        Assert.Equal(14, bp.Eye.X, 9); // the front position stays
        var size = s.Scene.Handles.Single(h => h.Kind == HandleKind.EyeSize);
        s.BeginDrag(size);
        s.DragTo(new Vec2(14 + 8, size.Position.Y));
        s.EndDrag();
        Assert.Equal(16, bp.Eye.Width, 9);
        s.Select(s.Scene.Handles.Single(h => h.Kind == HandleKind.EyeCenter && h.View == ViewKind.Front));
        Assert.StartsWith("仮の目", s.SelectedTitle());
        Assert.Equal(4, s.SelectedValues().Count);
    }

    [Fact]
    public void Eyes_follow_the_head_lock_and_visibility()
    {
        var s = new EditorSession(New());
        s.SetPartEditable("head", false);
        Assert.DoesNotContain(s.Scene.Handles, h => h.Kind is HandleKind.EyeCenter or HandleKind.EyeSize);
        s.SetPartEditable("head", true);
        Assert.Equal(2, s.Scene.Handles.Count(h => h.Kind == HandleKind.EyeCenter));
        int filled = s.Scene.Items.OfType<PathItem>().Count(p => p.Fill is not null);
        s.SetPartVisible("head", false);
        Assert.True(s.Scene.Items.OfType<PathItem>().Count(p => p.Fill is not null) < filled);
    }

    [Fact]
    public void Head_template_prints_the_eyes_as_a_thin_guide()
    {
        var bp = New();
        var sheet = PartSheetBuilder.Build(bp, PartCatalog.Head);
        Assert.Contains(sheet.Notes, n => n.Contains("仮の位置"));
        // Two eyes in front and one in the side view: each a filled pupil
        Assert.Equal(3, sheet.Content.OfType<PathItem>().Count(p => p.Fill == Rgb.Gray(170)));
        // The cut lines are unchanged: front and side outlines
        Assert.Equal(2, sheet.Content.OfType<PathItem>().Count(p => p.Stroke == StrokeStyle.Cut));
        // Other parts have no eyes
        Assert.DoesNotContain(PartSheetBuilder.Build(bp, PartCatalog.Chest).Content.OfType<PathItem>(), p => p.Fill == Rgb.Gray(170));
    }

    [Fact]
    public void Older_file_gets_default_eyes()
    {
        var json = JsonNode.Parse(BlueprintJson.Serialize(New()))!.AsObject();
        json.Remove("eye");
        var back = BlueprintJson.Deserialize(json.ToJsonString());
        Assert.NotNull(back.Eye);
        Assert.True(back.Eye!.Width > 0);
    }
}
