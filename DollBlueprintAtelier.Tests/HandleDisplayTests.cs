using DollBlueprintAtelier.Editing;
using DollBlueprintAtelier.Geometry;
using DollBlueprintAtelier.Parts;
using DollBlueprintAtelier.Proportions;

namespace DollBlueprintAtelier.Tests;

/// <summary>Showing only the handle near the cursor, and picking the nearest one in screen pixels (SPEC 5).</summary>
public class HandleDisplayTests
{
    private static EditorSession NewSession() => new(BlueprintGenerator.Create(420, 6.5));

    private static Handle ThighPoint(EditorSession s, int index) =>
        s.Scene.Handles.First(h => h.Kind == HandleKind.ControlPoint && h.ContourId == PartCatalog.Thigh.FrontOuter && h.Index == index);

    [Fact]
    public void Nearest_picks_the_handle_closest_to_the_cursor()
    {
        var s = NewSession();
        var h = ThighPoint(s, 2);
        var near = s.NearestHandle(h.Position + new Vec2(0.5, 0.3), pxPerMm: 4, tolerancePx: 16);
        Assert.NotNull(near);
        Assert.True(EditorSession.SameItem(h, near!));
    }

    [Fact]
    public void Nearest_is_null_when_too_far_on_screen()
    {
        var s = NewSession();
        var h = ThighPoint(s, 2);
        // 6 mm away: 24 px at 4 px/mm is beyond 16 px; at 1 px/mm it is within reach of something
        var far = new Vec2(s.Scene.Bounds.X + 1, s.Scene.Bounds.Y + 1);
        Assert.Null(s.NearestHandle(far, pxPerMm: 4, tolerancePx: 16));
        Assert.Null(s.NearestHandle(h.Position, pxPerMm: 0, tolerancePx: 16));
    }

    [Fact]
    public void Tolerance_is_in_screen_pixels_so_zooming_in_shrinks_the_reach_in_mm()
    {
        var s = NewSession();
        var h = ThighPoint(s, 2);
        // A point 3 mm to the right of the thigh's outer outline, away from other handles
        var p = h.Position + new Vec2(3, 0);
        var zoomedOut = s.NearestHandle(p, pxPerMm: 2, tolerancePx: 16);   // 3 mm = 6 px: reached
        var zoomedIn = s.NearestHandle(p, pxPerMm: 20, tolerancePx: 16);   // 3 mm = 60 px: too far
        Assert.NotNull(zoomedOut);
        Assert.Null(zoomedIn);
    }

    [Fact]
    public void Locked_and_hidden_parts_are_never_picked()
    {
        var s = NewSession();
        var h = ThighPoint(s, 2);
        s.SetPartEditable("thigh", false);
        var locked = s.NearestHandle(h.Position, pxPerMm: 4, tolerancePx: 16);
        Assert.True(locked is null || locked.ContourId != PartCatalog.Thigh.FrontOuter);

        s.SetPartEditable("thigh", true);
        s.SetPartVisible("thigh", false);
        var hidden = s.NearestHandle(h.Position, pxPerMm: 4, tolerancePx: 16);
        Assert.True(hidden is null || hidden.ContourId != PartCatalog.Thigh.FrontOuter);
    }

    [Fact]
    public void All_draws_every_handle()
    {
        var s = NewSession();
        Assert.Equal(s.Scene.Handles.Count, s.HandlesToDraw(null, HandleDisplay.All).Count());
    }

    [Fact]
    public void Nearest_draws_only_the_selection_the_hovered_handle_and_the_line_markers()
    {
        var s = NewSession();
        var landmarks = s.Scene.Handles.Count(h => h.Kind == HandleKind.Landmark);
        Assert.Equal(landmarks, s.HandlesToDraw(null, HandleDisplay.Nearest).Count());

        var picked = ThighPoint(s, 2);
        var hover = ThighPoint(s, 1);
        s.Select(picked);
        var drawn = s.HandlesToDraw(hover, HandleDisplay.Nearest).Where(h => h.Kind != HandleKind.Landmark).ToList();
        Assert.Equal(2, drawn.Count);
        Assert.Contains(drawn, h => EditorSession.SameItem(h, picked));
        Assert.Contains(drawn, h => EditorSession.SameItem(h, hover));
        Assert.True(drawn.Count < s.Scene.Handles.Count / 4);
    }

    [Fact]
    public void Selected_points_stay_drawn_after_moving_them()
    {
        var s = NewSession();
        var a = ThighPoint(s, 1);
        var b = ThighPoint(s, 2);
        s.ToggleSelect(a);
        s.ToggleSelect(b);
        s.NudgeSelected(new Vec2(EditorSession.NudgeMm, 0));
        var drawn = s.HandlesToDraw(null, HandleDisplay.Nearest).Where(h => h.Kind != HandleKind.Landmark).ToList();
        Assert.Equal(2, drawn.Count);
        Assert.Contains(drawn, h => EditorSession.SameItem(h, a) && Math.Abs(h.Position.X - (a.Position.X + EditorSession.NudgeMm)) < 1e-6);
    }
}
