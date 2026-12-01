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

public class EarTests
{
    private static Blueprint New() => BlueprintGenerator.Create(420, 6.5);

    [Fact]
    public void Default_ear_is_behind_the_face_between_eyes_and_chin_and_shows_on_both_sides_in_front()
    {
        var bp = New();
        var ear = bp.Ear!;
        var c = EarGeometry.Center(bp, ear);
        Assert.True(c.X < EyeGeometry.AxisZ(bp), "behind the head's center in the side view");
        Assert.InRange(c.Y, bp.Y(LandmarkId.Chin), EyeGeometry.CenterY(bp, bp.Eye!) + 2);
        var front = EarGeometry.Front(bp, ear);
        Assert.Equal(2, front.Count);
        // Each bump starts and ends on the head's outline and stands out past it
        var outline = BlueprintGeometry.Sampled(bp, bp.Contours[PartCatalog.Head.FrontOuter]);
        var right = front[0];
        Assert.Equal(Polyline.XAtY(outline, right[0].P0.Y)!.Value, right[0].P0.X, 6);
        Assert.True(right.Max(b => b.P1.X) > right[0].P0.X + 1);
        Assert.Equal(-right[0].P0.X, front[1][0].P0.X, 6);
    }

    [Fact]
    public void Ear_is_moved_and_sized_in_the_side_view()
    {
        var s = new EditorSession(New());
        var bp = s.Blueprint;
        var center = s.Scene.Handles.Single(h => h.Kind == HandleKind.EarCenter);
        double z = bp.Ear!.Z;
        s.BeginDrag(center);
        s.DragTo(center.Position + new Vec2(2, 0)); // back: to the right in the side view
        s.EndDrag();
        Assert.Equal(z - 2, bp.Ear.Z, 6);
        var lobe = s.Scene.Handles.Single(h => h.Kind == HandleKind.EarSize);
        s.BeginDrag(lobe);
        s.DragTo(new Vec2(lobe.Position.X, -(FaceGeometry.Y(bp, bp.Ear.T) - 9)));
        s.EndDrag();
        Assert.Equal(18, bp.Ear.Height, 6);
        s.Select(s.Scene.Handles.Single(h => h.Kind == HandleKind.EarCenter));
        Assert.StartsWith("耳の当たり", s.SelectedTitle());
        Assert.Equal(3, s.SelectedValues().Count);
        s.SetPartEditable("head", false);
        Assert.DoesNotContain(s.Scene.Handles, h => h.Kind is HandleKind.EarCenter or HandleKind.EarSize);
    }

    [Fact]
    public void Head_template_prints_the_ears_and_older_files_get_them()
    {
        var sheet = PartSheetBuilder.Build(New(), PartCatalog.Head);
        Assert.Contains(sheet.Notes, n => n.Contains("耳"));
        Assert.Equal(2, sheet.Content.OfType<PathItem>().Count(p => p.Stroke == StrokeStyle.Cut));
        var json = JsonNode.Parse(BlueprintJson.Serialize(New()))!.AsObject();
        json.Remove("ear");
        Assert.NotNull(BlueprintJson.Deserialize(json.ToJsonString()).Ear);
    }
}
