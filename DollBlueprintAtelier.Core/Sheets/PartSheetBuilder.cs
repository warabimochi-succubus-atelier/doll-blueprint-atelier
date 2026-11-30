using System.Globalization;
using DollBlueprintAtelier.Drawing;
using DollBlueprintAtelier.Geometry;
using DollBlueprintAtelier.Models;
using DollBlueprintAtelier.Parts;

namespace DollBlueprintAtelier.Sheets;

/// <summary>
/// Part template (SPEC 6.3): front and side view side by side at the same height, cut outline, joint circles,
/// axis center line, reference lines and section heights. Paired parts are drawn for the left side only.
/// </summary>
public static class PartSheetBuilder
{
    public const double ViewGapMm = 28;
    /// <summary>How far the axis and reference lines run past the outline.</summary>
    public const double OverrunMm = 7;

    public static SheetSpec Build(Blueprint bp, PartDefinition part)
    {
        var items = new List<DrawItem>();

        // View space (x or z, y up) → sheet space (y down). The side view sits to the right of the front view.
        var frontBox = ViewBounds(bp, part, ViewKind.Front);
        var sideBox = ViewBounds(bp, part, ViewKind.Side);
        double sideShift = frontBox.Right + ViewGapMm - sideBox.X;
        Vec2 MapFront(Vec2 p) => new(p.X, -p.Y);
        Vec2 MapSide(Vec2 p) => new(p.X + sideShift, -p.Y);

        // Highest point: the top line, or the top joint's ball when it reaches above it
        double yTop = part.TopJoint is { } tj && bp.Joints.TryGetValue(tj, out var tjj)
            ? Math.Max(BlueprintGeometry.JointY(bp, tj) + tjj.Diameter / 2, bp.Y(part.Top))
            : bp.Y(part.Top);
        double left = frontBox.X - OverrunMm, right = sideBox.Right + sideShift + OverrunMm;

        // Reference lines across both views, with name and height
        foreach (var lm in new[] { part.Top, part.Bottom })
        {
            double y = -bp.Y(lm);
            items.Add(new PathItem(PathData.Line(left, y, right, y), StrokeStyle.Guide));
            items.Add(new TextItem(new Vec2(left - 1.5, y + 0.9), $"{Names.Japanese(lm)}", 2.6, TextAnchor.End, Rgb.Gray(50)));
            items.Add(new TextItem(new Vec2(left - 1.5, y + 4.2), $"足裏から {F(bp.Y(lm))} mm", 2.1, TextAnchor.End, Rgb.Gray(80)));
        }

        DrawView(items, bp, part, ViewKind.Front, MapFront);
        DrawView(items, bp, part, ViewKind.Side, MapSide);
        if (part == PartCatalog.Foot) DrawSoleView(items, bp, sideShift);
        if (part == PartCatalog.Head && bp.Eye is { } eye) DrawEyes(items, bp, eye, MapFront, MapSide);
        if (part == PartCatalog.Head && bp.Face is { } face) DrawFace(items, bp, face, MapFront, MapSide);
        if (part == PartCatalog.Head && bp.Brow is { } brow)
        {
            // The eyebrow guide (D23): thin lines, not cut lines
            var browLine = new StrokeStyle(0.2, Rgb.Gray(110));
            foreach (var b in BrowGeometry.Front(bp, brow))
                items.Add(new PathItem(new PathData().AppendBeziers(new[] { MapBezier(b, MapFront) }, false), browLine));
            if (BrowGeometry.Side(bp, brow) is { } side)
                items.Add(new PathItem(new PathData().AppendBeziers(new[] { MapBezier(side, MapSide) }, false), browLine));
        }
        if (part == PartCatalog.Head && bp.Ear is { } ear)
        {
            // The ear guide (D22): thin lines, not cut lines
            var earLine = new StrokeStyle(0.15, Rgb.Gray(110));
            foreach (var c in EarGeometry.Side(bp, ear))
                items.Add(new PathItem(new PathData().AppendBeziers(c.Select(b => MapBezier(b, MapSide)), false), earLine));
            foreach (var c in EarGeometry.Front(bp, ear))
                items.Add(new PathItem(new PathData().AppendBeziers(c.Select(b => MapBezier(b, MapFront)), false), earLine));
        }

        // Section heights (gauge positions)
        foreach (var s in bp.Sections.Where(s => s.Part == part.Id))
        {
            double y = BlueprintGeometry.SectionY(bp, s);
            var e = BlueprintGeometry.SectionAt(bp, part, y);
            if (e is null) continue;
            var sectionStyle = new StrokeStyle(0.15, Rgb.Gray(60), new[] { 0.8, 0.8 });
            var fa = MapFront(new Vec2(e.CenterX - e.Width / 2 - 4, y));
            var fb = MapFront(new Vec2(e.CenterX + e.Width / 2 + 4, y));
            var sa = MapSide(new Vec2(e.CenterZ - e.Depth / 2 - 4, y));
            var sb = MapSide(new Vec2(e.CenterZ + e.Depth / 2 + 4, y));
            items.Add(new PathItem(PathData.Line(fa, fb), sectionStyle));
            items.Add(new PathItem(PathData.Line(sa, sb), sectionStyle));
            items.Add(new TextItem(fb + new Vec2(1, 0.9), $"断面{s.Label}", 2.3, TextAnchor.Start, Rgb.Gray(50)));
            items.Add(new TextItem(sb + new Vec2(1, 0.9), $"断面{s.Label}", 2.3, TextAnchor.Start, Rgb.Gray(50)));
        }

        // View titles above each view
        double titleY = -yTop - 5;
        items.Add(new TextItem(new Vec2((frontBox.X + frontBox.Right) / 2, titleY), "正面", 3.2, TextAnchor.Middle, Bold: true));
        items.Add(new TextItem(new Vec2((sideBox.X + sideBox.Right) / 2 + sideShift, titleY), "側面", 3.2, TextAnchor.Middle, Bold: true));

        // Grid lines through the top joint center of the front view, so the grid can be used to measure from it
        var gridOrigin = MapFront(BlueprintGeometry.JointCenter(bp, part.AxisJoint, ViewKind.Front));

        var notes = new List<string>();
        if (part.Paired)
            notes.Add("左右共通：左側（人形の左）を出力しています。反対側は型紙を裏返して使ってください。");
        if (part.Symmetric)
            notes.Add("左右対称のパーツです。全体を出力しています（右半分を編集し、左半分は反転）。" +
                (part.OtherJoints.Count > 0 ? "点線の円は肩・股関節などの位置です。" : ""));
        string axis = part.BottomJoint is null ? "関節の中心を通る鉛直線" : "関節の中心を結ぶ軸";
        notes.Add($"太い実線が切り取り線、一点鎖線が中心線（{axis}）、灰色の円が関節球（直径つき）。{part.CutNote}");
        if (part == PartCatalog.Head && (bp.Eye is not null || bp.Face is not null))
            notes.Add("細い線の目・眉・耳・あごの線（点線）・鼻・口は当たりです（切り取り線ではありません）。正面の鼻は側面図の鼻の頂点（小さな丸）の高さです。");
        if (part == PartCatalog.Foot)
            notes.Add("足裏の形（側面図の下）は、長さを側面図、幅を正面図の一番広いところに合わせています。");
        if (part.PalmSide)
            notes.Add("側面図は手のひらの形です（手のひらを体に向けた向きなので、側面から手のひらが見えます）。切り取って粘土の手のひらに当ててください。");

        return new SheetSpec
        {
            Title = $"{part.Name} 型紙（正面・側面）",
            Notes = notes,
            Content = items,
            GridOrigin = gridOrigin,
        };
    }

    private static void DrawView(List<DrawItem> items, Blueprint bp, PartDefinition part, ViewKind view, Func<Vec2, Vec2> map)
    {
        // The hand's side view has no pair of sides: it is the hand outline (D15)
        var sides = BlueprintGeometry.Sides(bp, part, view);
        IReadOnlyList<CubicBezier>? sole = part == PartCatalog.Foot && view == ViewKind.Side && FootGeometry.Frame(bp) is { } frame
            ? FootGeometry.ProfileCurve(bp, frame)
            : null;
        if (BlueprintGeometry.OutlineLoop(bp, part, view, sole) is not { } loop) return;

        // Joint circles (behind the outline) with their diameter
        foreach (var jid in part.Joints)
        {
            var j = bp.Joints[jid];
            var c = map(BlueprintGeometry.JointCenter(bp, jid, view));
            items.Add(new PathItem(PathData.Circle(c, j.Diameter / 2), new StrokeStyle(0.15, Rgb.Gray(140))));
            items.Add(new PathItem(new PathData().MoveTo(c + new Vec2(-1.5, 0)).LineTo(c + new Vec2(1.5, 0))
                .MoveTo(c + new Vec2(0, -1.5)).LineTo(c + new Vec2(0, 1.5)), new StrokeStyle(0.15, Rgb.Gray(60))));
        }

        // Other joints on the part (shoulders on the chest, hips on the hips), on both sides of a symmetric part
        foreach (var jid in part.OtherJoints)
        {
            if (!bp.Joints.TryGetValue(jid, out var j)) continue;
            var center = BlueprintGeometry.JointCenter(bp, jid, view);
            var centers = view == ViewKind.Front && part.Symmetric && j.Paired
                ? new[] { center, new Vec2(-center.X, center.Y) }
                : new[] { center };
            foreach (var c0 in centers)
                items.Add(new PathItem(PathData.Circle(map(c0), j.Diameter / 2), new StrokeStyle(0.15, Rgb.Gray(140), new[] { 1.0, 0.8 })));
            var lc = map(centers[0]);
            items.Add(new TextItem(lc + new Vec2(j.Diameter / 2 + 1.5, -j.Diameter / 2 - 0.5), $"{Names.Japanese(jid)} φ{F(j.Diameter)}", 2.1, TextAnchor.Start, Rgb.Gray(90)));
        }

        // Closed cut outline. The foot's side view closes along the curved sole instead of a straight line (D9).
        var outline = new PathData().AppendBeziers(loop.Select(b => MapBezier(b, map)), continueFigure: false).Close();
        items.Add(new PathItem(outline, StrokeStyle.Cut));

        // Axis center line through the joint centers, a little past both ends. A part ending at the sole (the foot)
        // has one joint: its axis is the plumb line from the joint center down to the sole.
        // A part with one joint (foot, hand, hips, head) has a plumb line through it from the bottom line to the top.
        double axisX = BlueprintGeometry.JointCenter(bp, part.AxisJoint, view).X;
        var a = map(part.BottomJoint is { } bj ? BlueprintGeometry.JointCenter(bp, bj, view) : new Vec2(axisX, bp.Y(part.Bottom)));
        var b2 = map(part.TopJoint is { } tj2 ? BlueprintGeometry.JointCenter(bp, tj2, view) : new Vec2(axisX, bp.Y(part.Top)));
        var dir = (b2 - a) / Math.Max(Vec2.Distance(a, b2), 1e-6);
        double runBottom = (part.BottomJoint is { } bj2 ? bp.Joints[bj2].Diameter / 2 : 0) + OverrunMm;
        double runTop = (part.TopJoint is { } tj3 ? bp.Joints[tj3].Diameter / 2 : 0) + OverrunMm;
        items.Add(new PathItem(PathData.Line(a - dir * runBottom, b2 + dir * runTop), StrokeStyle.CenterLine));

        // Joint diameters next to the circles (below the bottom one, above the top one)
        foreach (var jid in part.Joints)
        {
            var j = bp.Joints[jid];
            var c = map(BlueprintGeometry.JointCenter(bp, jid, view));
            double below = jid == part.TopJoint ? -1 : 1;
            items.Add(new TextItem(c + new Vec2(j.Diameter / 2 + 1.5, below * (j.Diameter / 2) + (below > 0 ? 2.5 : -1)),
                $"{Names.Japanese(jid)} φ{F(j.Diameter)}", 2.1, TextAnchor.Start, Rgb.Gray(90)));
        }

        // Which side is which
        if (sides is null)
        {
            // The hand outline: front (thumb side) to the right of its widest point, back to the left
            var all = Sample(loop);
            var r = all.MaxBy(p => p.X);
            var l = all.MinBy(p => p.X);
            items.Add(new TextItem(map(r) + new Vec2(2, 1), "前（親指側）", 2.6, TextAnchor.Start, Rgb.Gray(70)));
            items.Add(new TextItem(map(l) + new Vec2(-2, 1), "後", 2.6, TextAnchor.End, Rgb.Gray(70)));
            return;
        }
        var mid = Sample(sides.Value.Pos);
        var midNeg = Sample(sides.Value.Neg);
        if (mid.Count > 0 && midNeg.Count > 0)
        {
            // At the height farthest from every section line, so the labels do not run into "断面…"
            var sectionYs = bp.Sections.Where(s => s.Part == part.Id).Select(s => BlueprintGeometry.SectionY(bp, s)).ToList();
            var p = map(LabelPoint(mid, sectionYs));
            var n = map(LabelPoint(midNeg, sectionYs));
            // Front view of a symmetric part: the right half of the drawing is the doll's left
            string posLabel = view == ViewKind.Side ? "前" : part.Symmetric ? "人形の左" : "外側";
            string negLabel = view == ViewKind.Side ? "後" : part.Symmetric ? "人形の右" : "内側";
            items.Add(new TextItem(p + new Vec2(2, 1), posLabel, 2.6, TextAnchor.Start, Rgb.Gray(70)));
            items.Add(new TextItem(n + new Vec2(-2, 1), negLabel, 2.6, TextAnchor.End, Rgb.Gray(70)));
        }
    }

    /// <summary>
    /// The placeholder eyes (SPEC 6.3, D16) as a thin guide, not a cut line: both eyes in the front view, one in the
    /// side view. The pupil is filled light gray so the eye reads at a glance.
    /// </summary>
    private static void DrawEyes(List<DrawItem> items, Blueprint bp, EyeGuide eye, Func<Vec2, Vec2> mapFront, Func<Vec2, Vec2> mapSide)
    {
        var line = new StrokeStyle(0.15, Rgb.Gray(110));
        void Draw(IEnumerable<EyeShape> shapes, Func<Vec2, Vec2> map)
        {
            foreach (var s in shapes)
            {
                var path = new PathData().AppendBeziers(s.Path.Select(b => MapBezier(b, map)), false);
                if (s.Closed) path.Close();
                switch (s.Part)
                {
                    case EyePart.White: break; // the paper is white
                    case EyePart.Iris: items.Add(new PathItem(path, line, Rgb.Gray(228))); break;
                    case EyePart.Pupil: items.Add(new PathItem(path, null, Rgb.Gray(170))); break;
                    case EyePart.Highlight: items.Add(new PathItem(path, null, Rgb.White)); break;
                    case EyePart.Lash: items.Add(new PathItem(path, null, Rgb.Gray(120))); break;
                    default: items.Add(new PathItem(path, line)); break;
                }
            }
        }
        var front = EyeGeometry.Center(bp, eye, ViewKind.Front);
        Draw(EyeGeometry.Front(front, eye.Width, 1), mapFront);
        Draw(EyeGeometry.Front(new Vec2(-front.X, front.Y), eye.Width, -1), mapFront);
        Draw(EyeGeometry.Side(EyeGeometry.Center(bp, eye, ViewKind.Side), eye.Width), mapSide);
    }

    /// <summary>The jaw line (dashed) and the mouth (SPEC 6.3, D20) as thin guides, not cut lines.</summary>
    private static void DrawFace(List<DrawItem> items, Blueprint bp, FaceGuide face, Func<Vec2, Vec2> mapFront, Func<Vec2, Vec2> mapSide)
    {
        var jaw = new StrokeStyle(0.15, Rgb.Gray(110), new[] { 1.2, 0.6 });
        var mouth = new StrokeStyle(0.2, Rgb.Gray(100));
        PathData Path(IEnumerable<CubicBezier> curve, Func<Vec2, Vec2> map) =>
            new PathData().AppendBeziers(curve.Select(b => MapBezier(b, map)), false);
        items.Add(new PathItem(Path(FaceGeometry.JawFront(bp, face), mapFront), jaw));
        items.Add(new PathItem(Path(FaceGeometry.JawSide(bp, face), mapSide), jaw));
        items.Add(new PathItem(Path(new[] { FaceGeometry.MouthFront(bp, face) }, mapFront), mouth));
        items.Add(new PathItem(Path(new[] { FaceGeometry.MouthSide(bp, face) }, mapSide), mouth));
        // The nose tip (D21): from the side view's profile, marked on the front view's center line
        if (FaceGeometry.NoseTip(bp) is { } tip && FaceGeometry.NoseFront(bp) is { } nose)
        {
            items.Add(new PathItem(Path(new[] { nose }, mapFront), mouth));
            items.Add(new PathItem(PathData.Circle(mapSide(tip), 0.5), mouth));
        }
    }

    /// <summary>Gap between the side view's sole line and the sole view on the sheet, mm.</summary>
    public const double SoleViewGapMm = 14;

    /// <summary>
    /// The sole seen from below (SPEC 6.3, D9), under the side view with the heel and toe lined up, inner side up.
    /// It is a cut line: cut it from card and hold it against the clay sole.
    /// </summary>
    private static void DrawSoleView(List<DrawItem> items, Blueprint bp, double sideShift)
    {
        if (FootGeometry.Frame(bp) is not { } f || bp.FootSole.IsEmpty) return;
        double soleY = -bp.Y(PartCatalog.Foot.Bottom);
        double centerY = soleY + SoleViewGapMm + f.InnerWidth;
        Vec2 Map(Vec2 q) => new(q.X + sideShift, centerY + q.Y);

        var link = new StrokeStyle(0.15, Rgb.Gray(150), new[] { 0.8, 1.2 });
        foreach (double z in new[] { f.HeelZ, f.ToeZ })
            items.Add(new PathItem(PathData.Line(new Vec2(z + sideShift, soleY), Map(new Vec2(z, f.OuterWidth + 2))), link));

        var curve = FootGeometry.OutlineCurve(bp, f).Select(b => new CubicBezier(Map(b.P0), Map(b.C1), Map(b.C2), Map(b.P1)));
        items.Add(new PathItem(new PathData().AppendBeziers(curve, false).Close(), StrokeStyle.Cut));
        items.Add(new PathItem(PathData.Line(Map(new Vec2(f.HeelZ - OverrunMm, 0)), Map(new Vec2(f.ToeZ + OverrunMm, 0))), StrokeStyle.CenterLine));

        var gray = Rgb.Gray(70);
        items.Add(new TextItem(Map(new Vec2((f.HeelZ + f.ToeZ) / 2, -f.InnerWidth)) + new Vec2(0, -2), "足裏（裏から見た形）", 3.0, TextAnchor.Middle, Bold: true));
        // Under the center line's ends, so they stay inside the drawing's width
        items.Add(new TextItem(Map(new Vec2(f.HeelZ - OverrunMm, 0)) + new Vec2(0, 3.5), "かかと", 2.4, TextAnchor.Start, gray));
        items.Add(new TextItem(Map(new Vec2(f.ToeZ + OverrunMm, 0)) + new Vec2(0, 3.5), "つま先", 2.4, TextAnchor.End, gray));
        items.Add(new TextItem(Map(new Vec2(f.ToeZ + 2, -f.InnerWidth)) + new Vec2(0, 1), "内側", 2.4, TextAnchor.Start, gray));
        items.Add(new TextItem(Map(new Vec2(f.ToeZ + 2, f.OuterWidth)) + new Vec2(0, 1), "外側", 2.4, TextAnchor.Start, gray));
        items.Add(new TextItem(Map(new Vec2(f.HeelZ, f.OuterWidth)) + new Vec2(0, 5),
            $"長さ {F(f.Length)} mm（側面図）× 幅 {F(f.OuterWidth + f.InnerWidth)} mm（正面図）", 2.2, TextAnchor.Start, Rgb.Gray(80)));
    }

    /// <summary>A point on the middle half of a sampled contour whose height is farthest from <paramref name="avoidYs"/>.</summary>
    private static Vec2 LabelPoint(IReadOnlyList<Vec2> samples, IReadOnlyList<double> avoidYs)
    {
        int from = samples.Count / 4, to = Math.Max(from + 1, samples.Count * 3 / 4);
        var best = samples[(from + to) / 2];
        if (avoidYs.Count == 0) return best;
        double bestD = -1;
        for (int i = from; i < to; i++)
        {
            double d = avoidYs.Min(y => Math.Abs(samples[i].Y - y));
            if (d > bestD) { bestD = d; best = samples[i]; }
        }
        return best;
    }

    /// <summary>Bounds of a view (outline and joint circles) in view space with y up.</summary>
    public static RectMm ViewBounds(Blueprint bp, PartDefinition part, ViewKind view)
    {
        var pts = new List<Vec2>();
        if (BlueprintGeometry.OutlineLoop(bp, part, view) is { } loop) pts.AddRange(Sample(loop));
        foreach (var jid in part.Joints)
        {
            var c = BlueprintGeometry.JointCenter(bp, jid, view);
            double r = bp.Joints[jid].Diameter / 2;
            pts.Add(c + new Vec2(-r, -r));
            pts.Add(c + new Vec2(r, r));
        }
        return RectMm.FromPoints(pts);
    }

    /// <summary>Points along Béziers (for bounds and label positions).</summary>
    private static List<Vec2> Sample(IReadOnlyList<CubicBezier> curve)
    {
        var pts = new List<Vec2>();
        if (curve.Count == 0) return pts;
        pts.Add(curve[0].P0);
        foreach (var b in curve)
            for (int i = 1; i <= 24; i++) pts.Add(b.At(i / 24.0));
        return pts;
    }

    private static CubicBezier MapBezier(CubicBezier b, Func<Vec2, Vec2> map) => new(map(b.P0), map(b.C1), map(b.C2), map(b.P1));

    internal static string F(double mm) => mm.ToString("0.0", CultureInfo.InvariantCulture);
}
