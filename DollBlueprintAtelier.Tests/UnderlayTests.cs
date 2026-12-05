using DollBlueprintAtelier.Editing;
using DollBlueprintAtelier.Geometry;
using DollBlueprintAtelier.Imaging;
using DollBlueprintAtelier.Models;
using DollBlueprintAtelier.Proportions;
using DollBlueprintAtelier.Services;
using DollBlueprintAtelier.Underlays;

namespace DollBlueprintAtelier.Tests;

public class UnderlayTests
{
    // A photographed A4 sheet: corners of a trapezoid (top edge farther from the camera, so shorter)
    private static readonly Vec2[] Quad = { new(120, 80), new(380, 95), new(430, 470), new(60, 450) };

    [Fact]
    public void Homography_maps_the_four_corners_exactly()
    {
        var h = Homography.RectToQuad(210, 297, Quad);
        Assert.Equal(Quad[0].X, h.Map(new Vec2(0, 0)).X, 6);
        Assert.Equal(Quad[1].Y, h.Map(new Vec2(210, 0)).Y, 6);
        Assert.Equal(Quad[2].X, h.Map(new Vec2(210, 297)).X, 6);
        Assert.Equal(Quad[3].Y, h.Map(new Vec2(0, 297)).Y, 6);
    }

    [Fact]
    public void Homography_keeps_straight_lines_straight()
    {
        var h = Homography.RectToQuad(210, 297, Quad);
        // Three points on the rectangle's diagonal stay on one line in the photo
        var a = h.Map(new Vec2(0, 0));
        var b = h.Map(new Vec2(105, 148.5));
        var c = h.Map(new Vec2(210, 297));
        double cross = (b.X - a.X) * (c.Y - a.Y) - (b.Y - a.Y) * (c.X - a.X);
        Assert.Equal(0, cross, 6);
    }

    [Fact]
    public void Homography_refuses_three_points_on_a_line()
    {
        var bad = new[] { new Vec2(0, 0), new Vec2(10, 0), new Vec2(20, 0), new Vec2(0, 10) };
        Assert.Throws<ArgumentException>(() => Homography.RectToQuad(10, 10, bad));
    }

    [Fact]
    public void Rectify_straightens_a_trapezoid_photo()
    {
        // Source: white photo with the "paper" (inside the quad) black; after straightening every pixel is black
        var src = new PixelImage(500, 520);
        var toPhoto = Homography.RectToQuad(210, 297, Quad);
        Array.Fill(src.Pixels, (byte)255);
        for (double y = 0.5; y < 297; y += 0.5)
            for (double x = 0.5; x < 210; x += 0.5)
            {
                var p = toPhoto.Map(new Vec2(x, y));
                int i = ((int)p.Y * src.Width + (int)p.X) * 4;
                src.Pixels[i] = src.Pixels[i + 1] = src.Pixels[i + 2] = 0;
            }
        var dst = Rectifier.Rectify(src, Quad, 210, 297);
        Assert.Equal(Math.Round(297 * Rectifier.PixelsPerMm(210, 297)), dst.Height);
        // Look away from the edges (anti-aliasing there is expected)
        int dark = 0, total = 0;
        for (int y = dst.Height / 10; y < dst.Height * 9 / 10; y += 7)
            for (int x = dst.Width / 10; x < dst.Width * 9 / 10; x += 7)
            {
                total++;
                if (dst.Pixels[(y * dst.Width + x) * 4] < 60) dark++;
            }
        Assert.True(dark > total * 0.98, $"{dark}/{total}");
    }

    [Fact]
    public void Rotate_quarter_turn_moves_the_top_left_pixel_to_the_top_right()
    {
        var img = new PixelImage(3, 2);
        img.Pixels[0] = 9;
        var r = img.Rotate(1);
        Assert.Equal((2, 3), (r.Width, r.Height));
        Assert.Equal(9, r.Pixels[(0 * 2 + 1) * 4]);
    }

    private static (Underlay U, EmbeddedImage Image) Scan(int w = 1000, int h = 2000) =>
        (new Underlay { Scale = 0.5, OffsetX = 3, OffsetY = 7 }, new EmbeddedImage { PixelWidth = w, PixelHeight = h });

    [Fact]
    public void Plane_and_view_round_trip_with_mirror()
    {
        var (u, _) = Scan();
        u.FlipX = true;
        var v = UnderlayMath.PlaneToView(u, 1000, new Vec2(100, 300));
        var back = UnderlayMath.ViewToPlane(u, 1000, v);
        Assert.Equal(100, back.X, 9);
        Assert.Equal(300, back.Y, 9);
    }

    [Fact]
    public void Crown_and_sole_fit_scales_to_total_height_and_puts_sole_at_zero()
    {
        var (u, _) = Scan();
        // Clicked crown at plane (500, 100) and sole at plane (520, 1500), given as view points
        var crown = UnderlayMath.PlaneToView(u, 1000, new Vec2(500, 100));
        var sole = UnderlayMath.PlaneToView(u, 1000, new Vec2(520, 1500));
        UnderlayMath.Fit(u, 1000, UnderlayFit.CrownAndSole, new[] { crown, sole }, totalHeight: 420);
        Assert.Equal(420.0 / 1400, u.Scale, 9);
        var s = UnderlayMath.PlaneToView(u, 1000, new Vec2(520, 1500));
        Assert.Equal(0, s.X, 9);
        Assert.Equal(0, s.Y, 9);
        Assert.Equal(420, UnderlayMath.PlaneToView(u, 1000, new Vec2(500, 100)).Y, 9);
    }

    [Fact]
    public void Crown_below_sole_is_refused()
    {
        var (u, _) = Scan();
        var a = UnderlayMath.PlaneToView(u, 1000, new Vec2(500, 900));
        var b = UnderlayMath.PlaneToView(u, 1000, new Vec2(500, 100));
        Assert.Throws<ArgumentException>(() => UnderlayMath.Fit(u, 1000, UnderlayFit.CrownAndSole, new[] { a, b }, 420));
    }

    [Fact]
    public void Distance_fit_sets_the_length_and_keeps_the_first_point()
    {
        var (u, _) = Scan();
        var p1 = UnderlayMath.PlaneToView(u, 1000, new Vec2(100, 100));
        var p2 = UnderlayMath.PlaneToView(u, 1000, new Vec2(100, 500)); // 400 px apart
        UnderlayMath.Fit(u, 1000, UnderlayFit.Distance, new[] { p1, p2 }, 420, distanceMm: 100);
        Assert.Equal(0.25, u.Scale, 9);
        var after1 = UnderlayMath.PlaneToView(u, 1000, new Vec2(100, 100));
        Assert.Equal(p1, after1);
        Assert.Equal(100, Vec2.Distance(after1, UnderlayMath.PlaneToView(u, 1000, new Vec2(100, 500))), 9);
    }

    [Fact]
    public void Sole_fit_moves_without_scaling()
    {
        var (u, _) = Scan();
        var p = UnderlayMath.PlaneToView(u, 1000, new Vec2(400, 1800));
        UnderlayMath.Fit(u, 1000, UnderlayFit.Sole, new[] { p }, 420);
        Assert.Equal(0.5, u.Scale);
        var s = UnderlayMath.PlaneToView(u, 1000, new Vec2(400, 1800));
        Assert.Equal(0, s.X, 9);
        Assert.Equal(0, s.Y, 9);
    }

    [Fact]
    public void Rectified_draft_starts_at_actual_size()
    {
        var u = new Underlay { Corners = Quad.ToList(), RectWidthMm = 210, RectHeightMm = 297 };
        UnderlayMath.PlaceInitially(u, new EmbeddedImage { PixelWidth = 500, PixelHeight = 520 }, 420);
        Assert.Equal(1, u.Scale);
        Assert.Equal((210.0, 297.0), UnderlayMath.PlaneSize(u, new EmbeddedImage()));
    }

    private static EditorSession SessionWithDraft(out ViewKind[] views)
    {
        var s = new EditorSession(BlueprintGenerator.Create(420, 6.5));
        views = new[] { ViewKind.Front, ViewKind.Side };
        s.ImportUnderlay(new EmbeddedImage { PixelWidth = 1000, PixelHeight = 2000, Data = new string('A', 4000) }, new Underlay(), views);
        return s;
    }

    [Fact]
    public void Import_puts_one_image_behind_both_views_clipped_to_each()
    {
        var s = SessionWithDraft(out _);
        Assert.Single(s.Blueprint.Images);
        Assert.Equal(2, s.Scene.Underlays.Count);
        var front = s.Scene.Underlays.Single(x => x.View == ViewKind.Front);
        var side = s.Scene.Underlays.Single(x => x.View == ViewKind.Side);
        Assert.Equal(s.Scene.SideShift / 2, front.Clip.Right, 9);
        Assert.Equal(s.Scene.SideShift / 2, side.Clip.X, 9);
    }

    [Fact]
    public void Fit_by_clicks_goes_through_the_session_and_can_be_undone()
    {
        var s = SessionWithDraft(out _);
        double before = s.Blueprint.Underlays[ViewKind.Side].Scale;
        s.StartFit(ViewKind.Side, UnderlayFit.CrownAndSole);
        double shift = s.Scene.SideShift;
        Assert.Null(s.AddFitPoint(new Vec2(shift + 5, -400)));
        Assert.NotNull(s.Fitting);
        Assert.Null(s.AddFitPoint(new Vec2(shift + 8, -10)));
        Assert.Null(s.Fitting);
        Assert.NotEqual(before, s.Blueprint.Underlays[ViewKind.Side].Scale);
        s.Undo();
        Assert.Equal(before, s.Blueprint.Underlays[ViewKind.Side].Scale);
        // Undo keeps the embedded image even though snapshots leave it out
        Assert.Single(s.Blueprint.Images);
    }

    [Fact]
    public void Bad_clicks_report_an_error_and_change_nothing()
    {
        var s = SessionWithDraft(out _);
        var u = s.Blueprint.Underlays[ViewKind.Front];
        double scale = u.Scale;
        bool couldUndo = s.CanUndo;
        s.StartFit(ViewKind.Front, UnderlayFit.CrownAndSole);
        s.AddFitPoint(new Vec2(0, -10));
        string? error = s.AddFitPoint(new Vec2(0, -300)); // "sole" above "crown"
        Assert.NotNull(error);
        Assert.Equal(scale, s.Blueprint.Underlays[ViewKind.Front].Scale);
        Assert.Equal(couldUndo, s.CanUndo);
    }

    [Fact]
    public void Shift_drag_moves_the_draft_of_the_view_under_the_cursor()
    {
        var s = SessionWithDraft(out _);
        var u = s.Blueprint.Underlays[ViewKind.Side];
        double x = u.OffsetX, y = u.OffsetY;
        Assert.True(s.BeginUnderlayMove(new Vec2(s.Scene.SideShift + 1, -100)));
        s.MoveUnderlayBy(new Vec2(4, -6)); // world y down: −6 is up
        s.EndUnderlayMove();
        Assert.Equal(x + 4, s.Blueprint.Underlays[ViewKind.Side].OffsetX, 9);
        Assert.Equal(y + 6, s.Blueprint.Underlays[ViewKind.Side].OffsetY, 9);
    }

    [Fact]
    public void Removing_both_drafts_lets_the_image_be_pruned_and_json_round_trips()
    {
        var s = SessionWithDraft(out _);
        string json = BlueprintJson.Serialize(s.Blueprint);
        Assert.Contains("\"underlays\"", json);
        Assert.Contains("\"front\"", json);
        var back = BlueprintJson.Deserialize(json);
        Assert.Equal(2, back.Underlays.Count);
        s.RemoveUnderlay(ViewKind.Front);
        s.RemoveUnderlay(ViewKind.Side);
        s.PruneImages();
        Assert.Empty(s.Blueprint.Images);
    }

    [Fact]
    public void Undo_brings_a_removed_draft_back_with_its_image_even_after_saving_pruned_it()
    {
        var s = SessionWithDraft(out _);
        string id = s.Blueprint.Underlays[ViewKind.Front].ImageId;
        s.RemoveUnderlay(ViewKind.Front);
        s.RemoveUnderlay(ViewKind.Side);
        s.PruneImages(); // what saving does
        s.Undo();
        s.Undo();
        Assert.True(s.Blueprint.Images.ContainsKey(id));
        Assert.Null(s.AddFitPointAfterStart(ViewKind.Front));
    }

    [Fact]
    public void Undo_after_replacing_the_design_brings_the_drafts_images_back()
    {
        var s = SessionWithDraft(out _);
        string id = s.Blueprint.Underlays[ViewKind.Front].ImageId;
        s.Replace(BlueprintGenerator.Create(420, 6.5)); // a design without drafts
        s.Undo();
        Assert.True(s.Blueprint.Images.ContainsKey(id));
    }

    [Fact]
    public void A_fit_on_a_draft_whose_image_is_missing_says_so_instead_of_throwing()
    {
        var s = SessionWithDraft(out _);
        s.Blueprint.Images.Clear(); // e.g. a file from elsewhere
        s.StartFit(ViewKind.Front, UnderlayFit.Sole);
        string? error = s.AddFitPoint(new Vec2(0, 0));
        Assert.NotNull(error);
        Assert.Null(s.Fitting);
    }

    [Fact]
    public void Shift_click_on_a_draft_without_moving_is_no_undo_step()
    {
        var s = SessionWithDraft(out _);
        s.SetUnderlayDisplay(ViewKind.Side, flipX: true);
        s.Undo(); // something to redo
        Assert.True(s.BeginUnderlayMove(new Vec2(s.Scene.SideShift + 1, -100)));
        s.MoveUnderlayBy(new Vec2(0, 0));
        s.EndUnderlayMove();
        Assert.True(s.CanRedo); // nothing moved: the redo is still there

        Assert.True(s.BeginUnderlayMove(new Vec2(s.Scene.SideShift + 1, -100)));
        s.MoveUnderlayBy(new Vec2(3, 0));
        s.EndUnderlayMove();
        Assert.False(s.CanRedo); // a real move is a step of its own
        double x = s.Blueprint.Underlays[ViewKind.Side].OffsetX;
        s.Undo();
        Assert.Equal(x - 3, s.Blueprint.Underlays[ViewKind.Side].OffsetX, 9);
    }
}

internal static class FitTestExtensions
{
    /// <summary>Starts a sole fit on <paramref name="view"/> and clicks one point: null when the fit went through.</summary>
    public static string? AddFitPointAfterStart(this EditorSession s, ViewKind view)
    {
        s.StartFit(view, UnderlayFit.Sole);
        return s.AddFitPoint(new Vec2(0, 0));
    }
}

public class QuadOrderTests
{
    [Fact]
    public void Corners_in_the_wrong_order_are_refused()
    {
        // TL, BR, TR, BL: a crossed shape
        var crossed = new[] { new Geometry.Vec2(0, 0), new Geometry.Vec2(10, 10), new Geometry.Vec2(10, 0), new Geometry.Vec2(0, 10) };
        var ex = Assert.Throws<ArgumentException>(() => Geometry.Homography.RectToQuad(10, 10, crossed));
        Assert.Contains("順番", ex.Message);
    }
}
