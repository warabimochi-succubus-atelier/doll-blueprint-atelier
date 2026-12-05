using System.IO;
using System.Collections.Concurrent;
using System.Globalization;
using System.Text;
using System.Windows;
using System.Windows.Media;
using DollBlueprintAtelier.Drawing;
using DollBlueprintAtelier.Geometry;
using static DollBlueprintAtelier.Rendering.PdfWriter;

namespace DollBlueprintAtelier.Rendering;

/// <summary>
/// Writes pages to an actual-size PDF (SPEC 6.5): page size and every coordinate are converted from mm to points
/// (1 mm = 72 / 25.4 pt), lines and curves stay vectors, and text (Japanese included) is drawn as filled glyph
/// outlines made with WPF, so the file needs no embedded font.
/// </summary>
public static class PdfExporter
{
    public const double PtPerMm = 72.0 / 25.4;
    public const string FontFamilyName = "Yu Gothic UI, Yu Gothic, Meiryo, Segoe UI";

    public static double MmToPt(double mm) => mm * PtPerMm;

    /// <summary>Writes the PDF to <paramref name="path"/>; when it fails, a file already there is left as it was.</summary>
    public static void Export(string path, IReadOnlyList<Page> pages, string title) =>
        DollBlueprintAtelier.Services.AtomicFile.Write(path, stream => Export(stream, pages, title));

    public static void Export(Stream stream, IReadOnlyList<Page> pages, string title)
    {
        // WPF text needs an STA thread; run there when called from elsewhere (e.g. tests)
        if (Thread.CurrentThread.GetApartmentState() == ApartmentState.STA)
        {
            ExportCore(stream, pages, title);
            return;
        }
        Exception? error = null;
        var t = new Thread(() =>
        {
            try { ExportCore(stream, pages, title); }
            catch (Exception ex) { error = ex; }
        });
        t.SetApartmentState(ApartmentState.STA);
        t.Start();
        t.Join();
        if (error is not null) throw new InvalidOperationException("PDF を書き出せませんでした: " + error.Message, error);
    }

    private static void ExportCore(Stream stream, IReadOnlyList<Page> pages, string title)
    {
        var writer = new PdfWriter(stream);
        foreach (var page in pages)
        {
            var sb = new StringBuilder();
            // Page coordinates are mm with y down; PDF is points with y up. One matrix does the whole conversion.
            sb.Append($"{N(PtPerMm)} 0 0 {N(-PtPerMm)} 0 {N(MmToPt(page.HeightMm))} cm\n");
            sb.Append("0 J 0 j\n"); // butt caps: scale ticks end exactly on their mm positions
            WriteItems(sb, page.Items);
            writer.AddPage(MmToPt(page.WidthMm), MmToPt(page.HeightMm), sb.ToString());
        }
        writer.Finish(title);
    }

    private static void WriteItems(StringBuilder sb, IEnumerable<DrawItem> items)
    {
        foreach (var item in items)
        {
            switch (item)
            {
                case PathItem p:
                    WritePath(sb, p);
                    break;
                case TextItem t:
                    WriteText(sb, t);
                    break;
                case GroupItem g:
                    sb.Append("q\n");
                    if (g.Clip is { } c)
                        sb.Append($"{N(c.X)} {N(c.Y)} {N(c.Width)} {N(c.Height)} re W n\n");
                    sb.Append($"1 0 0 1 {N(g.Offset.X)} {N(g.Offset.Y)} cm\n");
                    WriteItems(sb, g.Items);
                    sb.Append("Q\n");
                    break;
            }
        }
    }

    private static void WritePath(StringBuilder sb, PathItem p)
    {
        if (p.Stroke is null && p.Fill is null) return;
        sb.Append("q\n");
        if (p.Fill is { } f) sb.Append($"{Color(f)} rg\n");
        if (p.Stroke is { } s)
        {
            sb.Append($"{Color(s.Color)} RG {N(s.Width)} w ");
            sb.Append(s.Dash is { Count: > 0 } d ? $"[{string.Join(' ', d.Select(N))}] 0 d\n" : "[] 0 d\n");
        }
        AppendPathData(sb, p.Path);
        sb.Append(p.Fill is not null && p.Stroke is not null ? "B\n" : p.Fill is not null ? "f\n" : "S\n");
        sb.Append("Q\n");
    }

    internal static void AppendPathData(StringBuilder sb, PathData path)
    {
        foreach (var s in path.Segments)
        {
            switch (s.Kind)
            {
                case SegmentKind.Move: sb.Append($"{N(s.P.X)} {N(s.P.Y)} m\n"); break;
                case SegmentKind.Line: sb.Append($"{N(s.P.X)} {N(s.P.Y)} l\n"); break;
                case SegmentKind.Cubic: sb.Append($"{N(s.C1.X)} {N(s.C1.Y)} {N(s.C2.X)} {N(s.C2.Y)} {N(s.P.X)} {N(s.P.Y)} c\n"); break;
                case SegmentKind.Close: sb.Append("h\n"); break;
            }
        }
    }

    /// <summary>Glyph outlines by text, size and weight; shared by exports that may run at the same time.</summary>
    private static readonly ConcurrentDictionary<(string, double, bool), (string Path, double Width, double Baseline)> GlyphCache = new();

    private static void WriteText(StringBuilder sb, TextItem t)
    {
        if (string.IsNullOrWhiteSpace(t.Text)) return;
        var key = (t.Text, t.SizeMm, t.Bold);
        var glyphs = GlyphCache.GetOrAdd(key, k => BuildGlyphs(k.Item1, k.Item2, k.Item3));
        double x = t.Anchor switch
        {
            TextAnchor.Middle => t.Position.X - glyphs.Width / 2,
            TextAnchor.End => t.Position.X - glyphs.Width,
            _ => t.Position.X,
        };
        sb.Append("q\n");
        sb.Append($"1 0 0 1 {N(x)} {N(t.Position.Y - glyphs.Baseline)} cm\n");
        sb.Append($"{Color(t.Color)} rg\n");
        sb.Append(glyphs.Path);
        sb.Append("Q\n");
    }

    /// <summary>Glyph outlines in mm (y down, origin at the top-left of the text line), ready to fill.</summary>
    private static (string Path, double Width, double Baseline) BuildGlyphs(string text, double sizeMm, bool bold)
    {
        var ft = new FormattedText(text, CultureInfo.GetCultureInfo("ja-JP"), FlowDirection.LeftToRight,
            new Typeface(new FontFamily(FontFamilyName), FontStyles.Normal, bold ? FontWeights.Bold : FontWeights.Normal, FontStretches.Normal),
            sizeMm, Brushes.Black, 1.0);
        var geometry = ft.BuildGeometry(new Point(0, 0)).GetFlattenedPathGeometry(0.004, ToleranceType.Absolute);
        var sb = new StringBuilder();
        foreach (var figure in geometry.Figures)
        {
            sb.Append($"{N(figure.StartPoint.X)} {N(figure.StartPoint.Y)} m\n");
            foreach (var seg in figure.Segments)
            {
                switch (seg)
                {
                    case LineSegment l: sb.Append($"{N(l.Point.X)} {N(l.Point.Y)} l\n"); break;
                    case PolyLineSegment pl:
                        foreach (var pt in pl.Points) sb.Append($"{N(pt.X)} {N(pt.Y)} l\n");
                        break;
                }
            }
            sb.Append("h\n");
        }
        if (sb.Length > 0) sb.Append(geometry.FillRule == FillRule.EvenOdd ? "f*\n" : "f\n");
        return (sb.ToString(), ft.WidthIncludingTrailingWhitespace, ft.Baseline);
    }

    private static string Color(Rgb c) => $"{N(c.R / 255.0)} {N(c.G / 255.0)} {N(c.B / 255.0)}";
}
