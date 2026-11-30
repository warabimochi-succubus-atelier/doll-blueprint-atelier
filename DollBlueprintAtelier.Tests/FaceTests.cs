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

public class FaceTests
{
    private static Blueprint New() => BlueprintGenerator.Create("1/4", 6.5);

    [Fact]
    public void Jaw_grows_out_of_the_outline_points_and_runs_to_the_chin_mirrored()
    {
        var bp = New();
        var face = bp.Face!;
        Assert.Equal(0, face.JawFront[^1].X);
        Assert.Equal(bp.Y(LandmarkId.Chin), FaceGeometry.Point(bp, face.JawFront[^1], ViewKind.Front).Y, 6);
        // Front: it starts on the head's front outline point it is anchored to (the cheek), cheek to cheek
        var outline = bp.Contours[PartCatalog.Head.FrontOuter];
        var cheek = BlueprintGeometry.PointPosition(bp, outline, outline.Points[face.JawFrontFrom]);
        var curve = FaceGeometry.JawFront(bp, face);
        Assert.Equal(cheek, curve[0].P0);
        Assert.Equal(-cheek.X, curve[^1].P1.X, 6);
        Assert.True(cheek.Y > bp.Y(LandmarkId.Chin));
        // Side: it starts on the profile point at the chin
        var profile = bp.Contours[PartCatalog.Head.SideFront];
        var chin = BlueprintGeometry.PointPosition(bp, profile, profile.Points[face.JawSideFrom]);
        Assert.Equal(chin, FaceGeometry.JawSide(bp, face)[0].P0);
        Assert.InRange(chin.Y, bp.Y(LandmarkId.Chin) - 3, bp.Y(LandmarkId.Chin) + 3);
        // Mouth between the chin and the eyes
        Assert.InRange(FaceGeometry.Y(bp, face.MouthT), bp.Y(LandmarkId.Chin), EyeGeometry.CenterY(bp, bp.Eye!));
    }

    [Fact]
    public void Moving_the_outline_point_moves_the_jaw_with_it()
    {
        var s = new EditorSession(New());
        var face = s.Blueprint.Face!;
        var h = s.Scene.Handles.Single(x => x.Kind == HandleKind.ControlPoint && x.ContourId == PartCatalog.Head.FrontOuter && x.Index == face.JawFrontFrom);
        s.Select(h);
        Assert.EndsWith("（あごの線がここから出ています）", s.SelectedTitle());
        Assert.Empty(s.SelectedActions());
        s.BeginDrag(h);
        s.DragTo(h.Position + new Vec2(2, 0));
        s.EndDrag();
        var outline = s.Blueprint.Contours[PartCatalog.Head.FrontOuter];
        Assert.Equal(BlueprintGeometry.PointPosition(s.Blueprint, outline, outline.Points[face.JawFrontFrom]), FaceGeometry.JawFront(s.Blueprint, face)[0].P0);
    }

    [Fact]
    public void Another_outline_point_can_be_chosen_and_the_choice_survives_inserts_and_deletes()
    {
        var s = new EditorSession(New());
        var face = s.Blueprint.Face!;
        int from = face.JawFrontFrom;
        var other = s.Scene.Handles.Single(x => x.Kind == HandleKind.ControlPoint && x.ContourId == PartCatalog.Head.FrontOuter && x.Index == from + 1);
        s.Select(other);
        var action = Assert.Single(s.SelectedActions());
        Assert.Contains("あごの線（正面）", action.Label);
        action.Run();
        Assert.Equal(from + 1, face.JawFrontFrom);
        s.Undo();
        Assert.Equal(from, s.Blueprint.Face!.JawFrontFrom);

        // A point added below the anchor: the jaw stays on the same outline point
        face = s.Blueprint.Face!;
        var pts = s.Scene.Handles.Where(x => x.Kind == HandleKind.ControlPoint && x.ContourId == PartCatalog.Head.FrontOuter).OrderBy(x => x.Index).Select(x => x.Position).ToList();
        var anchorBefore = FaceGeometry.Anchor(s.Blueprint, face, ViewKind.Front);
        Assert.True(s.InsertPointAt(CatmullRom.ToBeziers(pts)[from - 1].At(0.5), 1));
        Assert.Equal(from + 1, face.JawFrontFrom);
        Assert.Equal(anchorBefore, FaceGeometry.Anchor(s.Blueprint, face, ViewKind.Front));
        // Deleting the anchor point moves the jaw to the point taking its place
        s.Select(s.Scene.Handles.Single(x => x.Kind == HandleKind.ControlPoint && x.ContourId == PartCatalog.Head.FrontOuter && x.Index == face.JawFrontFrom));
        s.DeleteSelected();
        Assert.InRange(face.JawFrontFrom, 0, s.Blueprint.Contours[PartCatalog.Head.FrontOuter].Points.Count - 1);
    }

    [Fact]
    public void Jaw_points_and_the_mouth_are_dragged()
    {
        var s = new EditorSession(New());
        var bp = s.Blueprint;
        var chin = s.Scene.Handles.Single(h => h.Kind == HandleKind.JawPoint && h.View == ViewKind.Front && h.Index == bp.Face!.JawFront.Count - 1);
        s.BeginDrag(chin);
        s.DragTo(chin.Position + new Vec2(5, -2)); // sideways is ignored: the chin stays on the center line
        s.EndDrag();
        Assert.Equal(0, bp.Face!.JawFront[^1].X);
        Assert.True(bp.Face.JawFront[^1].T > 0);
        s.Select(s.Scene.Handles.Single(h => h.Kind == HandleKind.JawPoint && h.View == ViewKind.Front && h.Index == bp.Face.JawFront.Count - 1));
        Assert.Equal("あごの線（正面）：あご先", s.SelectedTitle());
        Assert.Single(s.SelectedValues());

        var side = s.Scene.Handles.First(h => h.Kind == HandleKind.JawPoint && h.View == ViewKind.Side && h.Index == 2);
        double before = bp.Face.JawSide[2].X;
        s.BeginDrag(side);
        s.DragTo(side.Position + new Vec2(-3, 0));
        s.EndDrag();
        Assert.Equal(before - 3, bp.Face.JawSide[2].X, 6);

        var size = s.Scene.Handles.Single(h => h.Kind == HandleKind.MouthSize);
        s.BeginDrag(size);
        s.DragTo(new Vec2(5, size.Position.Y));
        s.EndDrag();
        Assert.Equal(10, bp.Face.MouthWidth, 6);
        var mouthSide = s.Scene.Handles.Single(h => h.Kind == HandleKind.MouthCenter && h.View == ViewKind.Side);
        double z = bp.Face.MouthZ;
        s.BeginDrag(mouthSide);
        s.DragTo(mouthSide.Position + new Vec2(1, 0));
        s.EndDrag();
        Assert.Equal(z + 1, bp.Face.MouthZ, 6);
    }

    [Fact]
    public void Face_guides_follow_the_head_lock()
    {
        var s = new EditorSession(New());
        s.SetPartEditable("head", false);
        Assert.DoesNotContain(s.Scene.Handles, h => h.Kind is HandleKind.JawPoint or HandleKind.MouthCenter or HandleKind.MouthSize);
        s.FocusPart("head");
        Assert.Contains(s.Scene.Handles, h => h.Kind == HandleKind.JawPoint);
    }

    [Fact]
    public void Head_template_prints_the_jaw_and_mouth_as_thin_guides()
    {
        var sheet = PartSheetBuilder.Build(New(), PartCatalog.Head);
        // Dashed jaw lines in both views
        Assert.Equal(2, sheet.Content.OfType<PathItem>().Count(p => p.Stroke is { Dash: { Count: 2 } d } && d[0] == 1.2 && d[1] == 0.6));
        Assert.Equal(2, sheet.Content.OfType<PathItem>().Count(p => p.Stroke is { } st && st.Width == 0.2 && st.Color == Rgb.Gray(100)));
        Assert.Equal(2, sheet.Content.OfType<PathItem>().Count(p => p.Stroke == StrokeStyle.Cut));
    }

    [Fact]
    public void Older_file_gets_default_face_guides()
    {
        var json = JsonNode.Parse(BlueprintJson.Serialize(New()))!.AsObject();
        json.Remove("face");
        var back = BlueprintJson.Deserialize(json.ToJsonString());
        Assert.NotNull(back.Face);
        Assert.Equal(2, back.Face!.JawFront.Count);
    }
}
