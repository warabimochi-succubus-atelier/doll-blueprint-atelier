using DollBlueprintAtelier.Editing;
using DollBlueprintAtelier.Geometry;
using DollBlueprintAtelier.Models;
using DollBlueprintAtelier.Parts;
using DollBlueprintAtelier.Proportions;
using DollBlueprintAtelier.Services;

namespace DollBlueprintAtelier.Tests;

public class GestureTests
{
    private static EditorSession NewSession() => new(BlueprintGenerator.Create(420, 6.5));

    private static Handle ThighPoint(EditorSession s) =>
        s.Scene.Handles.First(x => x.Kind == HandleKind.ControlPoint && x.ContourId == PartCatalog.Thigh.FrontOuter && x.Index == 2);

    private static double ThighOffset(EditorSession s) => s.Blueprint.Contours[PartCatalog.Thigh.FrontOuter].Points[2].Offset;

    [Fact]
    public void Esc_mid_drag_puts_the_point_back_and_leaves_nothing_to_undo_or_redo()
    {
        var s = NewSession();
        double before = ThighOffset(s);
        var h = ThighPoint(s);
        s.BeginDrag(h);
        s.DragTo(h.Position + new Vec2(5, 0));
        Assert.NotEqual(before, ThighOffset(s));
        s.CancelDrag();
        Assert.Equal(before, ThighOffset(s), 9);
        Assert.False(s.CanUndo);
        Assert.False(s.CanRedo);
        s.DragTo(h.Position + new Vec2(9, 0)); // the button still held: nothing moves
        Assert.Equal(before, ThighOffset(s), 9);
    }

    [Fact]
    public void Esc_on_a_drag_that_has_not_moved_keeps_the_earlier_steps()
    {
        var s = NewSession();
        var h = ThighPoint(s);
        s.NudgeSelected(new Vec2(1, 0)); // nothing selected: no step
        s.Select(h);
        s.NudgeSelected(new Vec2(1, 0));
        double nudged = ThighOffset(s);
        s.BeginDrag(ThighPoint(s));
        s.CancelDrag();
        Assert.Equal(nudged, ThighOffset(s), 9);
        Assert.True(s.CanUndo);
    }

    [Fact]
    public void Undo_mid_drag_ends_the_drag()
    {
        var s = NewSession();
        double before = ThighOffset(s);
        var h = ThighPoint(s);
        s.BeginDrag(h);
        s.DragTo(h.Position + new Vec2(5, 0));
        s.Undo(); // Ctrl+Z with the button held
        Assert.Equal(before, ThighOffset(s), 9);
        s.DragTo(h.Position + new Vec2(8, 0));
        Assert.Equal(before, ThighOffset(s), 9);
        Assert.False(s.DragMoved);
    }

    [Fact]
    public void Esc_mid_draft_move_puts_the_draft_back()
    {
        var s = NewSession();
        s.ImportUnderlay(new EmbeddedImage { PixelWidth = 1000, PixelHeight = 2000, Data = new string('A', 4000) }, new Underlay(), new[] { ViewKind.Front });
        double x = s.Blueprint.Underlays[ViewKind.Front].OffsetX;
        Assert.True(s.BeginUnderlayMove(new Vec2(1, -100)));
        s.MoveUnderlayBy(new Vec2(7, 0));
        s.CancelUnderlayMove();
        Assert.Equal(x, s.Blueprint.Underlays[ViewKind.Front].OffsetX, 9);
        Assert.False(s.CanRedo);
        s.MoveUnderlayBy(new Vec2(7, 0)); // no move in progress any more
        Assert.Equal(x, s.Blueprint.Underlays[ViewKind.Front].OffsetX, 9);
    }

    [Fact]
    public void Print_settings_out_of_range_in_a_file_are_brought_back_into_range()
    {
        var bp = BlueprintGenerator.Create(420, 6.5);
        string json = BlueprintJson.Serialize(bp)
            .Replace("\"marginMm\": 10", "\"marginMm\": 500")
            .Replace("\"overlapMm\": 10", "\"overlapMm\": -20")
            .Replace("\"paper\": \"a4\"", "\"paper\": 7");
        Assert.Contains("\"paper\": 7", json);
        var back = BlueprintJson.Deserialize(json);
        Assert.Equal(PrintSettings.MaxMarginMm, back.Print.MarginMm);
        Assert.Equal(0, back.Print.OverlapMm);
        Assert.Equal(PaperKind.A4, back.Print.Paper);
    }

    [Theory]
    [InlineData("12.5", 12.5)]
    [InlineData("１２．５", 12.5)]
    [InlineData("12,5", 12.5)]
    [InlineData("１２，５", 12.5)]
    [InlineData(" －３ ", -3)]
    public void Numbers_typed_with_the_Japanese_IME_are_read(string text, double expected)
    {
        Assert.True(NumberInput.TryParse(text, out double v));
        Assert.Equal(expected, v, 9);
    }
}
