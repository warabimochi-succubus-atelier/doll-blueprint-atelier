using DollBlueprintAtelier.Geometry;

namespace DollBlueprintAtelier.Drawing;

/// <summary>
/// Output-neutral drawing items (SPEC 6.5): the sheets are built once from these and then written to PDF, SVG or the
/// screen. Coordinates are millimetres with y pointing down (like SVG), origin at the top-left of the page.
/// </summary>
public readonly record struct Rgb(byte R, byte G, byte B)
{
    public static readonly Rgb Black = new(0, 0, 0);
    public static readonly Rgb White = new(255, 255, 255);
    public static Rgb Gray(byte level) => new(level, level, level);
    public string ToHex() => $"#{R:X2}{G:X2}{B:X2}";
}

public sealed record StrokeStyle(double Width, Rgb Color, IReadOnlyList<double>? Dash = null)
{
    /// <summary>Cut line: the outline you cut along (SPEC 6.1: about 0.3 mm).</summary>
    public static readonly StrokeStyle Cut = new(0.3, Rgb.Black);
    public static readonly StrokeStyle Thin = new(0.15, Rgb.Gray(90));
    public static readonly StrokeStyle Guide = new(0.15, Rgb.Gray(110), new[] { 2.0, 1.2 });
    public static readonly StrokeStyle CenterLine = new(0.15, Rgb.Gray(90), new[] { 4.0, 1.0, 0.8, 1.0 });
    public static readonly StrokeStyle Grid = new(0.1, Rgb.Gray(205));
}

public enum TextAnchor { Start, Middle, End }

public abstract record DrawItem;

public sealed record PathItem(PathData Path, StrokeStyle? Stroke, Rgb? Fill = null) : DrawItem;

/// <param name="Position">Baseline point of the text (the anchor decides which end).</param>
/// <param name="SizeMm">Em size, mm (2.5 mm ≈ 7 pt).</param>
public sealed record TextItem(Vec2 Position, string Text, double SizeMm, TextAnchor Anchor = TextAnchor.Start,
    Rgb Color = default, bool Bold = false) : DrawItem;

/// <summary>Children moved by <paramref name="Offset"/> and, when given, clipped to <paramref name="Clip"/>.</summary>
/// <param name="Clip">Clip rectangle in the group's parent coordinates (before the offset).</param>
public sealed record GroupItem(IReadOnlyList<DrawItem> Items, Vec2 Offset, RectMm? Clip = null) : DrawItem;

public enum SegmentKind { Move, Line, Cubic, Close }

public readonly record struct PathSegment(SegmentKind Kind, Vec2 P, Vec2 C1 = default, Vec2 C2 = default);

public sealed class PathData
{
    public List<PathSegment> Segments { get; } = new();

    public PathData MoveTo(Vec2 p) { Segments.Add(new(SegmentKind.Move, p)); return this; }
    public PathData LineTo(Vec2 p) { Segments.Add(new(SegmentKind.Line, p)); return this; }
    public PathData CubicTo(Vec2 c1, Vec2 c2, Vec2 p) { Segments.Add(new(SegmentKind.Cubic, p, c1, c2)); return this; }
    public PathData Close() { Segments.Add(new(SegmentKind.Close, default)); return this; }

    public static PathData Line(Vec2 a, Vec2 b) => new PathData().MoveTo(a).LineTo(b);
    public static PathData Line(double x1, double y1, double x2, double y2) => Line(new Vec2(x1, y1), new Vec2(x2, y2));

    public static PathData Rect(RectMm r) => new PathData()
        .MoveTo(new(r.X, r.Y)).LineTo(new(r.Right, r.Y)).LineTo(new(r.Right, r.Bottom)).LineTo(new(r.X, r.Bottom)).Close();

    public static PathData Polyline(IEnumerable<Vec2> points)
    {
        var path = new PathData();
        bool first = true;
        foreach (var p in points)
        {
            if (first) path.MoveTo(p); else path.LineTo(p);
            first = false;
        }
        return path;
    }

    /// <summary>Ellipse as four Bézier quarters (error below 0.03% of the radius).</summary>
    public static PathData Ellipse(Vec2 c, double rx, double ry)
    {
        const double k = 0.5522847498307936;
        double kx = rx * k, ky = ry * k;
        return new PathData()
            .MoveTo(new(c.X + rx, c.Y))
            .CubicTo(new(c.X + rx, c.Y + ky), new(c.X + kx, c.Y + ry), new(c.X, c.Y + ry))
            .CubicTo(new(c.X - kx, c.Y + ry), new(c.X - rx, c.Y + ky), new(c.X - rx, c.Y))
            .CubicTo(new(c.X - rx, c.Y - ky), new(c.X - kx, c.Y - ry), new(c.X, c.Y - ry))
            .CubicTo(new(c.X + kx, c.Y - ry), new(c.X + rx, c.Y - ky), new(c.X + rx, c.Y))
            .Close();
    }

    public static PathData Circle(Vec2 c, double r) => Ellipse(c, r, r);

    /// <summary>Appends Béziers (already in page coordinates); starts a new figure unless <paramref name="continueFigure"/>.</summary>
    public PathData AppendBeziers(IEnumerable<CubicBezier> beziers, bool continueFigure)
    {
        bool first = true;
        foreach (var b in beziers)
        {
            if (first && !continueFigure) MoveTo(b.P0);
            else if (first) LineTo(b.P0);
            CubicTo(b.C1, b.C2, b.P1);
            first = false;
        }
        return this;
    }

    public IEnumerable<Vec2> AllPoints()
    {
        foreach (var s in Segments)
        {
            if (s.Kind == SegmentKind.Close) continue;
            if (s.Kind == SegmentKind.Cubic) { yield return s.C1; yield return s.C2; }
            yield return s.P;
        }
    }
}

/// <summary>One printed page.</summary>
public sealed class Page
{
    public Page(double widthMm, double heightMm)
    {
        WidthMm = widthMm;
        HeightMm = heightMm;
    }

    public double WidthMm { get; }
    public double HeightMm { get; }
    public List<DrawItem> Items { get; } = new();
}

public static class DrawBounds
{
    /// <summary>Rough bounds of items (control points included; text counted as a box of its size).</summary>
    public static RectMm Of(IEnumerable<DrawItem> items)
    {
        var pts = new List<Vec2>();
        Collect(items, new Vec2(0, 0), pts);
        return RectMm.FromPoints(pts);
    }

    /// <summary>Rough text width: Latin characters about 0.6 em, others (Japanese) 1 em.</summary>
    public static double EstimateWidth(string text, double sizeMm) =>
        text.Sum(ch => ch < 0x2000 ? 0.6 : 1.0) * sizeMm;

    private static void Collect(IEnumerable<DrawItem> items, Vec2 offset, List<Vec2> pts)
    {
        foreach (var item in items)
        {
            switch (item)
            {
                case PathItem p:
                    pts.AddRange(p.Path.AllPoints().Select(q => q + offset));
                    break;
                case TextItem t:
                    double w = EstimateWidth(t.Text, t.SizeMm);
                    double x0 = t.Anchor switch { TextAnchor.Middle => -w / 2, TextAnchor.End => -w, _ => 0 };
                    pts.Add(t.Position + offset + new Vec2(x0, -t.SizeMm));
                    pts.Add(t.Position + offset + new Vec2(x0 + w, t.SizeMm * 0.3));
                    break;
                case GroupItem g:
                    Collect(g.Items, offset + g.Offset, pts);
                    break;
            }
        }
    }
}
