using System.Globalization;
using DollBlueprintAtelier.Drawing;
using DollBlueprintAtelier.Geometry;
using DollBlueprintAtelier.Models;
using DollBlueprintAtelier.Parts;
using DollBlueprintAtelier.Underlays;

namespace DollBlueprintAtelier.Editing;

/// <summary>
/// Groups of guides the editor can hide (display only): the body's reference lines with their names and heights (頭頂,
/// ウエスト…), the arm's own lines (肘, 手首, 指先), and the names of the views (正面, 側面, 足裏, 内側 / 外側). A hidden
/// reference line goes with its label and its grab handle.
/// </summary>
public enum LabelKind { BodyLine, ArmLine, ViewName }

/// <summary>How many handles the editor shows (SPEC 5): only the ones near the cursor and selected, or all of them.</summary>
public enum HandleDisplay { Nearest, All }

public enum HandleKind { ControlPoint, Landmark, JointCenter, JointDiameter, SoleProfile, SoleOutline, PalmPoint, EyeCenter, EyeSize, JawPoint, MouthCenter, MouthSize, EarCenter, EarSize, BrowCenter, BrowTail }

/// <summary>
/// Something the user can grab in the editor. <see cref="Position"/> is in world coordinates (mm, y down: world y =
/// −height), shared by both views; the side view is shifted right by <see cref="EditorScene.SideShift"/> and drawn
/// with the front (+z) to the left (<see cref="EditorScene.ToWorld"/>).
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

    private IReadOnlySet<LabelKind> _hiddenLabels = new HashSet<LabelKind>();

    private bool Shows(LabelKind kind) => !_hiddenLabels.Contains(kind);
    public List<Handle> Handles { get; } = new();
    public double SideShift { get; }
    private IReadOnlySet<string> _hidden = new HashSet<string>();
    private IReadOnlySet<string> _locked = new HashSet<string>();

    /// <summary>Outline color of a locked part: still visible for judging proportions, clearly not editable.</summary>
    public static readonly Rgb LockedColor = new(150, 165, 200);

    private bool Editable(PartDefinition part) => !_locked.Contains(part.Id);
    public RectMm Bounds { get; }

    /// <summary>World y of the sole view's center line (below the side view's foot), or NaN without a foot.</summary>
    public double SoleCenterY { get; private set; } = double.NaN;

    /// <summary>Gap between the side view's sole line and the sole view, as a fraction of the total height.</summary>
    public const double SoleViewGap = 0.035;

    /// <summary>World x of the palm view's center line (right of the side view, at the hand's height).</summary>

    /// <summary>Right end of the reference lines; the arm's lines are labeled beyond it.</summary>
    public double LinesRight { get; private set; }

    public static readonly Rgb ContourColor = new(30, 70, 160);
    public static readonly Rgb MirrorColor = Rgb.Gray(175);
    public static readonly Rgb JointColor = new(190, 110, 40);
    public static readonly Rgb ArmLineColor = new(150, 100, 170);

    private EditorScene(double sideShift, RectMm bounds)
    {
        SideShift = sideShift;
        Bounds = bounds;
    }

    public static double SideShiftFor(Blueprint bp) => Math.Round(bp.Params.TotalHeight * 0.3);

    public static EditorScene Build(Blueprint bp) => Build(bp, new HashSet<string>(), new HashSet<string>(), new HashSet<LabelKind>());

    /// <param name="hiddenParts">Ids of parts not shown (e.g. the arms, which cover the torso in the side view).</param>
    /// <param name="lockedParts">Ids of parts shown faintly without handles, so they cannot be grabbed (SPEC 5, D12).</param>
    /// <param name="hiddenLabels">Groups of guides left out (display only, SPEC 5).</param>
    public static EditorScene Build(Blueprint bp, IReadOnlySet<string> hiddenParts, IReadOnlySet<string> lockedParts,
        IReadOnlySet<LabelKind> hiddenLabels)
    {
        double h = bp.Params.TotalHeight;
        double shift = SideShiftFor(bp);
        // Right of the side view: room for the palm view and the arm's line labels
        double left = -h * 0.2, right = shift + h * 0.3;
        // Below the sole: room for the sole view under the side view's foot
        var scene = new EditorScene(shift, new RectMm(left - h * 0.1, -h - 10, right - left + h * 0.2, h + 20 + h * 0.13));
        scene.LinesRight = right;
        scene._hidden = hiddenParts;
        scene._locked = lockedParts;
        scene._hiddenLabels = hiddenLabels;
        scene.Populate(bp, left, right);
        return scene;
    }

    /// <summary>Which view a world x belongs to: the two views are split halfway between their center lines.</summary>
    public ViewKind ViewAt(double worldX) => worldX < SideShift / 2 ? ViewKind.Front : ViewKind.Side;

    /// <summary>Where a draft's view space starts (drafts are placed as they look on screen, not mirrored).</summary>
    public double ShiftOf(ViewKind view) => view == ViewKind.Side ? SideShift : 0;

    /// <summary>
    /// View space (x or z, y up) → world. The side view faces left: its front (+z) is drawn toward the front view.
    /// </summary>
    public Vec2 ToWorld(Vec2 p, ViewKind view) => view == ViewKind.Side ? new(SideShift - p.X, -p.Y) : new(p.X, -p.Y);

    /// <summary>World x → the view's own x (the side view's z). The inverse of <see cref="ToWorld"/> across.</summary>
    public double ViewX(double worldX, ViewKind view) => view == ViewKind.Side ? SideShift - worldX : worldX;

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
        if (Shows(LabelKind.ViewName))
        {
            Items.Add(new TextItem(new Vec2(0, top - 4), "正面", 14, TextAnchor.Middle, Bold: true));
            Items.Add(new TextItem(new Vec2(SideShift, top - 4), "側面（左が前）", 14, TextAnchor.Middle, Bold: true));
        }

        // Reference lines across both views. The body's are labeled and grabbed on the left; the arm's own lines
        // (elbow, wrist, fingertips) in another color on the right, so an elbow near the waist does not hide it.
        var armGuide = new StrokeStyle(1, ArmLineColor, new[] { 6.0, 4.0 });
        foreach (var id in Names.AllLandmarks)
        {
            if (!bp.Landmarks.ContainsKey(id)) continue;
            double y = -bp.Y(id);
            if (Names.IsArmOnly(id))
            {
                if (!Shows(LabelKind.ArmLine)) continue;
                Items.Add(new PathItem(PathData.Line(left, y, right, y), armGuide));
                Items.Add(new TextItem(new Vec2(right + 12, y + 4), $"{Names.Japanese(id)} {F(bp.Y(id))}", 12, TextAnchor.Start, ArmLineColor));
                Handles.Add(new Handle(HandleKind.Landmark, new Vec2(right, y), Landmark: id));
                continue;
            }
            if (!Shows(LabelKind.BodyLine)) continue;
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
            var side = new Vec2(SideShift - j.Z, y);
            var stroke = new StrokeStyle(1.2, JointColor);
            Items.Add(new PathItem(PathData.Circle(front, j.Diameter / 2), stroke));
            if (j.Paired) Items.Add(new PathItem(PathData.Circle(new Vec2(-j.X, y), j.Diameter / 2), new StrokeStyle(1, MirrorColor)));
            Items.Add(new PathItem(PathData.Circle(side, j.Diameter / 2), stroke));
            Handles.Add(new Handle(HandleKind.JointCenter, front, Joint: id, View: ViewKind.Front));
            Handles.Add(new Handle(HandleKind.JointCenter, side, Joint: id, View: ViewKind.Side));
            Handles.Add(new Handle(HandleKind.JointDiameter, front + new Vec2(j.Diameter / 2, 0), Joint: id, View: ViewKind.Front));
        }

        foreach (var part in PartCatalog.All.Where(p => !_hidden.Contains(p.Id))) AddPart(bp, part);
        if (!_hidden.Contains(PartCatalog.Head.Id) && bp.Eye is { } eye) AddEyes(bp, eye);
        if (!_hidden.Contains(PartCatalog.Head.Id) && bp.Face is { } face) AddFace(bp, face);
        if (!_hidden.Contains(PartCatalog.Head.Id) && bp.Ear is { } ear) AddEar(bp, ear);
        if (!_hidden.Contains(PartCatalog.Head.Id) && bp.Brow is { } brow) AddBrow(bp, brow);
        if (!_hidden.Contains(PartCatalog.Foot.Id)) AddSoleView(bp);
    }

    public static readonly Rgb EyeColor = new(90, 60, 130);

    /// <summary>
    /// The jaw line and mouth guides (SPEC 6.3, D20): the jaw in both views (front: the doll's left half edited, the
    /// other its mirror), the mouth as a short line. Points on the jaw, a diamond for the mouth's place, a dot for its width.
    /// </summary>
    private void AddFace(Blueprint bp, FaceGuide face)
    {
        bool editable = Editable(PartCatalog.Head);
        var stroke = new StrokeStyle(editable ? 1.4 : 1.1, editable ? EyeColor : LockedColor, new[] { 5.0, 2.5 });
        var mouth = new StrokeStyle(editable ? 1.6 : 1.1, editable ? EyeColor : LockedColor);
        Vec2 W(Vec2 p, ViewKind view) => ToWorld(p, view);
        PathData Path(IEnumerable<CubicBezier> curve, ViewKind view) =>
            new PathData().AppendBeziers(curve.Select(b => new CubicBezier(W(b.P0, view), W(b.C1, view), W(b.C2, view), W(b.P1, view))), false);

        Items.Add(new PathItem(Path(FaceGeometry.JawFront(bp, face), ViewKind.Front), stroke));
        Items.Add(new PathItem(Path(FaceGeometry.JawSide(bp, face), ViewKind.Side), stroke));
        Items.Add(new PathItem(Path(new[] { FaceGeometry.MouthFront(bp, face) }, ViewKind.Front), mouth));
        Items.Add(new PathItem(Path(new[] { FaceGeometry.MouthSide(bp, face) }, ViewKind.Side), mouth));
        // The nose tip from the side view's profile (D21), marked on the front view's center line, with a link between
        if (FaceGeometry.NoseTip(bp) is { } tip && FaceGeometry.NoseFront(bp) is { } nose)
        {
            Items.Add(new PathItem(PathData.Line(W(new Vec2(1.5, tip.Y), ViewKind.Front), W(new Vec2(tip.X + 1.5, tip.Y), ViewKind.Side)),
                new StrokeStyle(1, new Rgb(200, 185, 215), new[] { 2.0, 3.0 })));
            Items.Add(new PathItem(Path(new[] { nose }, ViewKind.Front), mouth));
            Items.Add(new PathItem(PathData.Circle(W(tip, ViewKind.Side), 1.0), new StrokeStyle(1.2, editable ? EyeColor : LockedColor)));
        }
        if (!editable) return;
        for (int i = 0; i < face.JawFront.Count; i++)
            Handles.Add(new Handle(HandleKind.JawPoint, W(FaceGeometry.Point(bp, face.JawFront[i], ViewKind.Front), ViewKind.Front), Index: i, View: ViewKind.Front));
        for (int i = 0; i < face.JawSide.Count; i++)
            Handles.Add(new Handle(HandleKind.JawPoint, W(FaceGeometry.Point(bp, face.JawSide[i], ViewKind.Side), ViewKind.Side), Index: i, View: ViewKind.Side));
        var mf = FaceGeometry.MouthCenter(bp, face, ViewKind.Front);
        Handles.Add(new Handle(HandleKind.MouthCenter, W(mf, ViewKind.Front), View: ViewKind.Front));
        Handles.Add(new Handle(HandleKind.MouthSize, W(mf + new Vec2(face.MouthWidth / 2, 0.06 * face.MouthWidth), ViewKind.Front), View: ViewKind.Front));
        Handles.Add(new Handle(HandleKind.MouthCenter, W(FaceGeometry.MouthCenter(bp, face, ViewKind.Side), ViewKind.Side), View: ViewKind.Side));
    }

    /// <summary>
    /// The eyebrow guide (SPEC 6.3, D23): both eyebrows in the front view (the doll's left one edited: a diamond in its
    /// middle moves it, the point at its tail sets its length and tilt), a short arch above the eye in the side view.
    /// </summary>
    private void AddBrow(Blueprint bp, BrowGuide brow)
    {
        bool editable = Editable(PartCatalog.Head);
        var stroke = new StrokeStyle(editable ? 1.6 : 1.1, editable ? new Rgb(55, 40, 70) : LockedColor);
        Vec2 W(Vec2 p, ViewKind view) => ToWorld(p, view);
        PathData Path(CubicBezier b, ViewKind view) =>
            new PathData().AppendBeziers(new[] { new CubicBezier(W(b.P0, view), W(b.C1, view), W(b.C2, view), W(b.P1, view)) }, false);
        foreach (var b in BrowGeometry.Front(bp, brow)) Items.Add(new PathItem(Path(b, ViewKind.Front), stroke));
        if (BrowGeometry.Side(bp, brow) is { } side) Items.Add(new PathItem(Path(side, ViewKind.Side), stroke));
        if (!editable) return;
        Handles.Add(new Handle(HandleKind.BrowCenter, W(BrowGeometry.Center(bp, brow), ViewKind.Front), View: ViewKind.Front));
        Handles.Add(new Handle(HandleKind.BrowTail, W(BrowGeometry.Tail(bp, brow), ViewKind.Front), View: ViewKind.Front));
    }

    /// <summary>
    /// The ear guide (SPEC 6.3, D22): its shape in the side view, where it is moved (diamond) and sized (the lobe);
    /// in the front view small bumps on both sides of the head's outline at the same heights.
    /// </summary>
    private void AddEar(Blueprint bp, EarGuide ear)
    {
        bool editable = Editable(PartCatalog.Head);
        var stroke = new StrokeStyle(editable ? 1.4 : 1.1, editable ? EyeColor : LockedColor);
        Vec2 W(Vec2 p, ViewKind view) => ToWorld(p, view);
        PathData Path(IEnumerable<CubicBezier> curve, ViewKind view) =>
            new PathData().AppendBeziers(curve.Select(b => new CubicBezier(W(b.P0, view), W(b.C1, view), W(b.C2, view), W(b.P1, view))), false);
        foreach (var curve in EarGeometry.Side(bp, ear)) Items.Add(new PathItem(Path(curve, ViewKind.Side), stroke));
        foreach (var curve in EarGeometry.Front(bp, ear)) Items.Add(new PathItem(Path(curve, ViewKind.Front), stroke));
        if (!editable) return;
        Handles.Add(new Handle(HandleKind.EarCenter, W(EarGeometry.Center(bp, ear), ViewKind.Side), View: ViewKind.Side));
        Handles.Add(new Handle(HandleKind.EarSize, W(EarGeometry.Lobe(bp, ear), ViewKind.Side), View: ViewKind.Side));
    }

    /// <summary>
    /// What to zoom to when focusing on a part (SPEC 5, D19), in world mm: its front and side views, with its joints.
    /// The hand is its side view only (the palm); the foot is its side view and the sole view below it.
    /// </summary>
    public RectMm PartBounds(Blueprint bp, PartDefinition part)
    {
        var pts = new List<Vec2>();
        var views = part == PartCatalog.Hand || part == PartCatalog.Foot ? new[] { ViewKind.Side } : new[] { ViewKind.Front, ViewKind.Side };
        foreach (var view in views)
        {
            if (BlueprintGeometry.OutlineLoop(bp, part, view) is { } loop)
                foreach (var b in loop)
                    for (int i = 0; i <= 8; i++)
                    {
                        var p = b.At(i / 8.0);
                        pts.Add(ToWorld(p, view));
                    }
            foreach (var jid in part.Joints)
            {
                if (!bp.Joints.TryGetValue(jid, out var j)) continue;
                var c = BlueprintGeometry.JointCenter(bp, jid, view);
                double r = j.Diameter / 2;
                var w = ToWorld(c, view);
                pts.Add(w - new Vec2(r, r));
                pts.Add(w + new Vec2(r, r));
            }
        }
        if (part == PartCatalog.Foot && FootGeometry.Frame(bp) is { } f && !double.IsNaN(SoleCenterY))
            pts.AddRange(FootGeometry.OutlinePoints(bp, f).Select(SoleToWorld));
        return Padded(pts);
    }

    /// <summary>
    /// The sole view alone (world mm, padded like <see cref="PartBounds"/>), to edit it toes up; null without one.
    /// </summary>
    public RectMm? SoleViewBounds(Blueprint bp)
    {
        if (double.IsNaN(SoleCenterY) || FootGeometry.Frame(bp) is not { } f || bp.FootSole.IsEmpty) return null;
        return Padded(FootGeometry.OutlinePoints(bp, f).Select(SoleToWorld).ToList());
    }

    /// <summary>
    /// What 画面に合わせる zooms to: the parts being edited together (<see cref="PartBounds"/> of each, combined), or
    /// <see cref="Bounds"/> (the whole design with its labels) when none or all of them are.
    /// </summary>
    public RectMm PartsBounds(Blueprint bp, IReadOnlyCollection<PartDefinition> parts)
    {
        if (parts.Count == 0 || parts.Count == PartCatalog.All.Count) return Bounds;
        var rects = parts.Select(p => PartBounds(bp, p)).ToList();
        double x0 = rects.Min(r => r.X), y0 = rects.Min(r => r.Y), x1 = rects.Max(r => r.Right), y1 = rects.Max(r => r.Bottom);
        return new RectMm(x0, y0, x1 - x0, y1 - y0);
    }

    private RectMm Padded(List<Vec2> pts)
    {
        if (pts.Count == 0) return Bounds;
        var r0 = RectMm.FromPoints(pts);
        double pad = Math.Max(r0.Width, r0.Height) * 0.08 + 5;
        return new RectMm(r0.X - pad, r0.Y - pad, r0.Width + 2 * pad, r0.Height + 2 * pad);
    }

    /// <summary>
    /// The placeholder eyes (SPEC 6.3, D16): both in the front view (the doll's left one edited, the other its mirror),
    /// one in the side view. The center moves the eye; the point at the outer corner (front view) sets its width.
    /// </summary>
    private void AddEyes(Blueprint bp, EyeGuide eye)
    {
        bool editable = Editable(PartCatalog.Head);
        var ink = editable ? new Rgb(55, 40, 70) : LockedColor;
        Vec2 W(Vec2 p, ViewKind view) => ToWorld(p, view);

        void Draw(IEnumerable<EyeShape> shapes, ViewKind view)
        {
            foreach (var s in shapes)
            {
                var path = new PathData().AppendBeziers(s.Path.Select(b =>
                    new CubicBezier(W(b.P0, view), W(b.C1, view), W(b.C2, view), W(b.P1, view))), false);
                if (s.Closed) path.Close();
                Items.Add(s.Part switch
                {
                    EyePart.White => new PathItem(path, null, Rgb.White),
                    EyePart.Iris => new PathItem(path, new StrokeStyle(1, ink), editable ? new Rgb(140, 110, 190) : Rgb.Gray(225)),
                    EyePart.Pupil => new PathItem(path, null, editable ? new Rgb(60, 35, 90) : Rgb.Gray(185)),
                    EyePart.Highlight => new PathItem(path, null, Rgb.White),
                    EyePart.Lash => new PathItem(path, null, ink),
                    _ => new PathItem(path, new StrokeStyle(1.3, ink)),
                });
            }
        }

        var front = EyeGeometry.Center(bp, eye, ViewKind.Front);
        Draw(EyeGeometry.Front(front, eye.Width, 1), ViewKind.Front);
        Draw(EyeGeometry.Front(new Vec2(-front.X, front.Y), eye.Width, -1), ViewKind.Front);
        var side = EyeGeometry.Center(bp, eye, ViewKind.Side);
        Draw(EyeGeometry.Side(side, eye.Width), ViewKind.Side);
        if (!editable) return;
        Handles.Add(new Handle(HandleKind.EyeCenter, W(front, ViewKind.Front), View: ViewKind.Front));
        Handles.Add(new Handle(HandleKind.EyeSize, W(front + new Vec2(eye.Width / 2, 0), ViewKind.Front), View: ViewKind.Front));
        Handles.Add(new Handle(HandleKind.EyeCenter, W(side, ViewKind.Side), View: ViewKind.Side));
    }

    /// <summary>
    /// The sole seen from below (SPEC 6.3, D9), straight under the side view's foot with the heel and toe lined up.
    /// Outer side up, inner side down: the side view faces left, so seen from below the sole is turned half round
    /// (<see cref="SoleToWorld"/>). Its size comes from the front and side views; only its shape is edited here.
    /// </summary>
    private void AddSoleView(Blueprint bp)
    {
        if (FootGeometry.Frame(bp) is not { } f || bp.FootSole.IsEmpty) return;
        double h = bp.Params.TotalHeight;
        SoleCenterY = SoleViewGap * h + f.OuterWidth;
        Vec2 Map(Vec2 sole) => SoleToWorld(sole);

        var link = new StrokeStyle(1, Rgb.Gray(190), new[] { 2.0, 3.0 });
        foreach (double z in new[] { f.HeelZ, f.ToeZ })
            Items.Add(new PathItem(PathData.Line(SideShift - z, 0, SideShift - z, SoleCenterY + f.InnerWidth), link));

        var curve = FootGeometry.OutlineCurve(bp, f).Select(b => new CubicBezier(Map(b.P0), Map(b.C1), Map(b.C2), Map(b.P1)));
        Items.Add(new PathItem(new PathData().AppendBeziers(curve, false).Close(),
            Editable(PartCatalog.Foot) ? new StrokeStyle(2, ContourColor) : new StrokeStyle(1.5, LockedColor)));
        var axis = new StrokeStyle(1, Rgb.Gray(170), new[] { 10.0, 3.0, 2.0, 3.0 });
        Items.Add(new PathItem(PathData.Line(Map(new Vec2(f.HeelZ - 5, 0)), Map(new Vec2(f.ToeZ + 5, 0))), axis));
        if (Shows(LabelKind.ViewName))
        {
            Items.Add(new TextItem(Map(new Vec2(f.HeelZ - 7, 0)) + new Vec2(0, 4), "足裏", 12, TextAnchor.Start, Rgb.Gray(70), Bold: true));
            Items.Add(new TextItem(Map(new Vec2(f.ToeZ + 3, -f.InnerWidth)), "内側", 11, TextAnchor.End, Rgb.Gray(90)));
            Items.Add(new TextItem(Map(new Vec2(f.ToeZ + 3, f.OuterWidth)), "外側", 11, TextAnchor.End, Rgb.Gray(90)));
        }

        if (!Editable(PartCatalog.Foot)) return;
        var pts = FootGeometry.OutlinePoints(bp, f);
        for (int i = 0; i < pts.Count; i++)
            Handles.Add(new Handle(HandleKind.SoleOutline, Map(pts[i]), Index: i, View: ViewKind.Side));
    }

    /// <summary>
    /// Sole view space (x along the foot = z, y outward = toward the outer side) → world. Turned half round from how it
    /// is stored, like the side view above it: the toe toward the front view, the outer side up.
    /// </summary>
    public Vec2 SoleToWorld(Vec2 sole) => new(SideShift - sole.X, SoleCenterY - sole.Y);

    /// <summary>World → sole view space: the inverse of <see cref="SoleToWorld"/>.</summary>
    public Vec2 SoleFromWorld(Vec2 world) => new(SideShift - world.X, SoleCenterY - world.Y);

    private void AddPart(Blueprint bp, PartDefinition part)
    {
        bool editable = Editable(part);
        var stroke = editable ? new StrokeStyle(2, ContourColor) : new StrokeStyle(1.5, LockedColor);
        foreach (var view in new[] { ViewKind.Front, ViewKind.Side })
        {
            if (BlueprintGeometry.OutlineLoop(bp, part, view) is null) continue;
            IReadOnlyList<CubicBezier>? sole = null;
            if (part == PartCatalog.Foot && view == ViewKind.Side && FootGeometry.Frame(bp) is { } frame)
            {
                sole = FootGeometry.ProfileCurve(bp, frame);
                var prof = bp.FootSole.Profile;
                for (int i = 0; i < prof.Count && editable; i++)
                {
                    var q = FootGeometry.ProfilePoints(bp, frame)[i + 1];
                    Handles.Add(new Handle(HandleKind.SoleProfile, ToWorld(q, ViewKind.Side), Index: i, View: ViewKind.Side));
                }
            }
            Items.Add(new PathItem(Outline(bp, part, view, p => ToWorld(p, view), sole), stroke));
            // A paired part's other side is shown mirrored in gray; a symmetric part already shows both halves
            if (view == ViewKind.Front && !part.Symmetric)
                Items.Add(new PathItem(Outline(bp, part, view, p => new Vec2(-p.X, -p.Y)), new StrokeStyle(1, MirrorColor)));

            // The hand's side view is the hand outline (D15): its points are edited there
            if (part.PalmSide && view == ViewKind.Side && editable && HandGeometry.Frame(bp) is { } hf)
            {
                var pts = HandGeometry.SidePoints(bp, hf);
                for (int i = 0; i < pts.Count; i++)
                    Handles.Add(new Handle(HandleKind.PalmPoint, ToWorld(pts[i], ViewKind.Side), Index: i, View: ViewKind.Side));
            }
            foreach (var id in part.ContourIds.Where(_ => editable))
            {
                var c = bp.Contours[id];
                if (c.View != view) continue;
                for (int i = 0; i < c.Points.Count; i++)
                {
                    var p = BlueprintGeometry.PointPosition(bp, c, c.Points[i]);
                    Handles.Add(new Handle(HandleKind.ControlPoint, ToWorld(p, view), id, i, View: view));
                }
            }
        }
    }

    /// <summary>
    /// Closed outline: positive side upward, across the top, negative side downward, then back along
    /// <paramref name="bottom"/> (a curved sole, from the negative side's end to the positive side's) or a straight line.
    /// </summary>
    private static PathData Outline(Blueprint bp, PartDefinition part, ViewKind view, Func<Vec2, Vec2> map,
        IReadOnlyList<CubicBezier>? bottom = null)
    {
        var loop = BlueprintGeometry.OutlineLoop(bp, part, view, bottom) ?? new List<CubicBezier>();
        return new PathData().AppendBeziers(loop.Select(q => new CubicBezier(map(q.P0), map(q.C1), map(q.C2), map(q.P1))), false).Close();
    }

    internal static string F(double v) => v.ToString("0.0", CultureInfo.InvariantCulture);
}
