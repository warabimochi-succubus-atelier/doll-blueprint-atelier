using System.Globalization;
using DollBlueprintAtelier.Drawing;
using DollBlueprintAtelier.Geometry;
using DollBlueprintAtelier.Models;
using DollBlueprintAtelier.Parts;
using DollBlueprintAtelier.Underlays;

namespace DollBlueprintAtelier.Editing;

public enum HandleKind { ControlPoint, Landmark, JointCenter, JointDiameter, Section, SoleProfile, SoleOutline }

/// <summary>
/// Something the user can grab in the editor. <see cref="Position"/> is in world coordinates (mm, y down: world y =
/// −height), shared by both views; the side view is shifted right by <see cref="EditorScene.SideShift"/>.
/// </summary>
public sealed record Handle(HandleKind Kind, Vec2 Position, string? ContourId = null, int Index = -1,
    LandmarkId Landmark = default, JointId Joint = default, ViewKind View = ViewKind.Front);

/// <summary>
/// A draft to draw behind a view (SPEC 5.1): the straightened image fills <see cref="WorldRect"/> (world mm, y down),
/// mirrored when <see cref="FlipX"/>, clipped to <see cref="Clip"/> so it stays inside its own view.
/// </summary>
public sealed record UnderlayView(ViewKind View, string ImageId, Underlay Underlay, RectMm WorldRect, RectMm Clip,
    bool FlipX, double Opacity);

/// <summary>
/// What the editor draws (SPEC 5): front and side views side by side at the same height, reference lines running
/// across both, joints, the leg contours (front view mirrored), section heights, the sole view under the side view's
/// foot and the grab handles. Stroke widths and text sizes in these items are screen pixels; coordinates are world mm.
/// </summary>
public sealed class EditorScene
{
    public List<UnderlayView> Underlays { get; } = new();
    public List<DrawItem> Items { get; } = new();
    public List<Handle> Handles { get; } = new();
    public double SideShift { get; }
    public RectMm Bounds { get; }

    /// <summary>World y of the sole view's center line (below the side view's foot), or NaN without a foot.</summary>
    public double SoleCenterY { get; private set; } = double.NaN;

    /// <summary>Gap between the side view's sole line and the sole view, as a fraction of the total height.</summary>
    public const double SoleViewGap = 0.035;

    public static readonly Rgb ContourColor = new(30, 70, 160);
    public static readonly Rgb MirrorColor = Rgb.Gray(175);
    public static readonly Rgb JointColor = new(190, 110, 40);
    public static readonly Rgb SectionColor = new(40, 140, 90);

    private EditorScene(double sideShift, RectMm bounds)
    {
        SideShift = sideShift;
        Bounds = bounds;
    }

    public static double SideShiftFor(Blueprint bp) => Math.Round(bp.Params.TotalHeight * 0.4);

    public static EditorScene Build(Blueprint bp)
    {
        double h = bp.Params.TotalHeight;
        double shift = SideShiftFor(bp);
        double left = -h * 0.2, right = shift + h * 0.16;
        // Below the sole: room for the sole view under the side view's foot
        var scene = new EditorScene(shift, new RectMm(left - h * 0.1, -h - 10, right - left + h * 0.12, h + 20 + h * 0.13));
        scene.Populate(bp, left, right);
        return scene;
    }

    /// <summary>Which view a world x belongs to: the two views are split halfway between their center lines.</summary>
    public ViewKind ViewAt(double worldX) => worldX < SideShift / 2 ? ViewKind.Front : ViewKind.Side;

    public double ShiftOf(ViewKind view) => view == ViewKind.Side ? SideShift : 0;

    private void Populate(Blueprint bp, double left, double right)
    {
        foreach (var (view, u) in bp.Underlays)
        {
            if (!u.Visible || !bp.Images.TryGetValue(u.ImageId, out var image)) continue;
            var (pw, ph) = UnderlayMath.PlaneSize(u, image);
            var r = UnderlayMath.ViewRect(u, pw, ph);
            double shift = ShiftOf(view);
            var world = new RectMm(r.X + shift, -(r.Y + r.Height), r.Width, r.Height);
            double far = bp.Params.TotalHeight * 10;
            var clip = view == ViewKind.Front
                ? new RectMm(-far, -far, far + SideShift / 2, 2 * far)
                : new RectMm(SideShift / 2, -far, far, 2 * far);
            Underlays.Add(new UnderlayView(view, u.ImageId, u, world, clip, u.FlipX, Math.Clamp(u.Opacity, 0.05, 1)));
        }

        var guide = new StrokeStyle(1, Rgb.Gray(150), new[] { 6.0, 4.0 });
        var axis = new StrokeStyle(1, Rgb.Gray(170), new[] { 10.0, 3.0, 2.0, 3.0 });
        double top = -bp.Params.TotalHeight - 5;

        // Center line of the body (front) and plumb line (side)
        Items.Add(new PathItem(PathData.Line(0, top, 0, 5), axis));
        Items.Add(new PathItem(PathData.Line(SideShift, top, SideShift, 5), axis));
        Items.Add(new TextItem(new Vec2(0, top - 4), "正面", 14, TextAnchor.Middle, Bold: true));
        Items.Add(new TextItem(new Vec2(SideShift, top - 4), "側面（右が前）", 14, TextAnchor.Middle, Bold: true));

        // Reference lines across both views
        foreach (var id in Names.LandmarksTopDown)
        {
            double y = -bp.Y(id);
            Items.Add(new PathItem(PathData.Line(left, y, right, y), guide));
            Items.Add(new TextItem(new Vec2(left - 2, y), $"{Names.Japanese(id)} {F(bp.Y(id))}", 12, TextAnchor.End, Rgb.Gray(70)));
            if (id != LandmarkId.Sole)
                Handles.Add(new Handle(HandleKind.Landmark, new Vec2(left, y), Landmark: id));
        }

        // Joints: front view on both sides (the left half mirrored), side view once
        foreach (var (id, j) in bp.Joints)
        {
            double y = -BlueprintGeometry.JointY(bp, id);
            var front = new Vec2(j.X, y);
            var side = new Vec2(SideShift + j.Z, y);
            var stroke = new StrokeStyle(1.2, JointColor);
            Items.Add(new PathItem(PathData.Circle(front, j.Diameter / 2), stroke));
            if (j.Paired) Items.Add(new PathItem(PathData.Circle(new Vec2(-j.X, y), j.Diameter / 2), new StrokeStyle(1, MirrorColor)));
            Items.Add(new PathItem(PathData.Circle(side, j.Diameter / 2), stroke));
            Handles.Add(new Handle(HandleKind.JointCenter, front, Joint: id, View: ViewKind.Front));
            Handles.Add(new Handle(HandleKind.JointCenter, side, Joint: id, View: ViewKind.Side));
            Handles.Add(new Handle(HandleKind.JointDiameter, front + new Vec2(j.Diameter / 2, 0), Joint: id, View: ViewKind.Front));
        }

        foreach (var part in PartCatalog.All) AddPart(bp, part);
        AddSoleView(bp);
    }

    /// <summary>
    /// The sole seen from below (SPEC 6.3, D9), straight under the side view's foot with the heel and toe lined up.
    /// Inner side up, outer side down. Its size comes from the front and side views; only its shape is edited here.
    /// </summary>
    private void AddSoleView(Blueprint bp)
    {
        if (FootGeometry.Frame(bp) is not { } f || bp.FootSole.IsEmpty) return;
        double h = bp.Params.TotalHeight;
        SoleCenterY = SoleViewGap * h + f.InnerWidth;
        Vec2 Map(Vec2 sole) => new(sole.X + SideShift, SoleCenterY + sole.Y);

        var link = new StrokeStyle(1, Rgb.Gray(190), new[] { 2.0, 3.0 });
        foreach (double z in new[] { f.HeelZ, f.ToeZ })
            Items.Add(new PathItem(PathData.Line(SideShift + z, 0, SideShift + z, SoleCenterY + f.OuterWidth), link));

        var curve = FootGeometry.OutlineCurve(bp, f).Select(b => new CubicBezier(Map(b.P0), Map(b.C1), Map(b.C2), Map(b.P1)));
        Items.Add(new PathItem(new PathData().AppendBeziers(curve, false).Close(), new StrokeStyle(2, ContourColor)));
        var axis = new StrokeStyle(1, Rgb.Gray(170), new[] { 10.0, 3.0, 2.0, 3.0 });
        Items.Add(new PathItem(PathData.Line(Map(new Vec2(f.HeelZ - 5, 0)), Map(new Vec2(f.ToeZ + 5, 0))), axis));
        Items.Add(new TextItem(Map(new Vec2(f.HeelZ - 7, 0)) + new Vec2(0, 4), "足裏", 12, TextAnchor.End, Rgb.Gray(70), Bold: true));
        Items.Add(new TextItem(Map(new Vec2(f.ToeZ + 3, -f.InnerWidth)), "内側", 11, TextAnchor.Start, Rgb.Gray(90)));
        Items.Add(new TextItem(Map(new Vec2(f.ToeZ + 3, f.OuterWidth)), "外側", 11, TextAnchor.Start, Rgb.Gray(90)));

        var pts = FootGeometry.OutlinePoints(bp, f);
        for (int i = 0; i < pts.Count; i++)
            Handles.Add(new Handle(HandleKind.SoleOutline, Map(pts[i]), Index: i, View: ViewKind.Side));
    }

    private void AddPart(Blueprint bp, PartDefinition part)
    {
        foreach (var view in new[] { ViewKind.Front, ViewKind.Side })
        {
            string posId = view == ViewKind.Front ? part.FrontOuter : part.SideFront;
            string negId = view == ViewKind.Front ? part.FrontInner : part.SideBack;
            if (!bp.Contours.TryGetValue(posId, out var pos) || !bp.Contours.TryGetValue(negId, out var neg)) continue;
            double shift = view == ViewKind.Side ? SideShift : 0;

            IReadOnlyList<CubicBezier>? sole = null;
            if (part == PartCatalog.Foot && view == ViewKind.Side && FootGeometry.Frame(bp) is { } frame)
            {
                sole = FootGeometry.ProfileCurve(bp, frame);
                var prof = bp.FootSole.Profile;
                for (int i = 0; i < prof.Count; i++)
                {
                    var q = FootGeometry.ProfilePoints(bp, frame)[i + 1];
                    Handles.Add(new Handle(HandleKind.SoleProfile, new Vec2(q.X + shift, -q.Y), Index: i, View: ViewKind.Side));
                }
            }
            Items.Add(new PathItem(Outline(bp, pos, neg, p => new Vec2(p.X + shift, -p.Y), sole), new StrokeStyle(2, ContourColor)));
            if (view == ViewKind.Front)
                Items.Add(new PathItem(Outline(bp, pos, neg, p => new Vec2(-p.X, -p.Y)), new StrokeStyle(1, MirrorColor)));

            foreach (var (id, c) in new[] { (posId, pos), (negId, neg) })
                for (int i = 0; i < c.Points.Count; i++)
                {
                    var p = BlueprintGeometry.PointPosition(bp, c, c.Points[i]);
                    Handles.Add(new Handle(HandleKind.ControlPoint, new Vec2(p.X + shift, -p.Y), id, i, View: view));
                }
        }

        // Section heights (gauge positions)
        for (int i = 0; i < bp.Sections.Count; i++)
        {
            var s = bp.Sections[i];
            if (s.Part != part.Id) continue;
            double y = BlueprintGeometry.SectionY(bp, s);
            var e = BlueprintGeometry.SectionAt(bp, part, y);
            if (e is null) continue;
            var style = new StrokeStyle(1, SectionColor, new[] { 3.0, 3.0 });
            double x1 = e.CenterX + e.Width / 2 + 6, z1 = SideShift + e.CenterZ + e.Depth / 2 + 6;
            Items.Add(new PathItem(PathData.Line(e.CenterX - e.Width / 2 - 6, -y, x1, -y), style));
            Items.Add(new PathItem(PathData.Line(SideShift + e.CenterZ - e.Depth / 2 - 6, -y, z1, -y), style));
            Items.Add(new TextItem(new Vec2(z1 + 2, -y + 4), $"断面{s.Label}", 12, TextAnchor.Start, SectionColor));
            Handles.Add(new Handle(HandleKind.Section, new Vec2(x1, -y), Index: i));
        }
    }

    /// <summary>
    /// Closed outline: positive side upward, across the top, negative side downward, then back along
    /// <paramref name="bottom"/> (a curved sole, from the negative side's end to the positive side's) or a straight line.
    /// </summary>
    internal static PathData Outline(Blueprint bp, Contour pos, Contour neg, Func<Vec2, Vec2> map,
        IReadOnlyList<CubicBezier>? bottom = null)
    {
        CubicBezier M(CubicBezier q) => new(map(q.P0), map(q.C1), map(q.C2), map(q.P1));
        var a = BlueprintGeometry.Curve(bp, pos).Select(M);
        var b = BlueprintGeometry.Curve(bp, neg).Reverse().Select(q => new CubicBezier(map(q.P1), map(q.C2), map(q.C1), map(q.P0)));
        var path = new PathData().AppendBeziers(a, false).AppendBeziers(b, true);
        if (bottom is not null) path.AppendBeziers(bottom.Select(M), true);
        return path.Close();
    }

    internal static string F(double v) => v.ToString("0.0", CultureInfo.InvariantCulture);
}
