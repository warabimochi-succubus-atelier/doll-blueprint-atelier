using DollBlueprintAtelier.Drawing;
using DollBlueprintAtelier.Geometry;
using DollBlueprintAtelier.Models;

namespace DollBlueprintAtelier.Sheets;

/// <summary>
/// One sheet before it is put on paper: a title, notes for the header and the drawing in its own millimetre
/// coordinates (y down). <see cref="SheetComposer"/> puts it on one or more pages.
/// </summary>
public sealed class SheetSpec
{
    public required string Title { get; init; }
    public IReadOnlyList<string> Notes { get; init; } = Array.Empty<string>();
    public required IReadOnlyList<DrawItem> Content { get; init; }
    /// <summary>A point of the content the 10 mm grid lines pass through (e.g. a joint center).</summary>
    public Vec2 GridOrigin { get; init; }
}

/// <summary>Information printed in every page header.</summary>
public sealed record DocumentInfo(string DesignName, string SizeText, DateOnly Date);

/// <summary>How a sheet is split into pages (SPEC 6.2).</summary>
public sealed record TilePlan(bool Landscape, int Columns, int Rows, RectMm Area, double ContentX, double ContentY,
    double ContentWidth, double ContentHeight)
{
    public int Count => Columns * Rows;
}

/// <summary>
/// Puts sheets on paper (SPEC 6.1, 6.2): header with the print notice, 10 cm calibration scales (horizontal and
/// vertical), 10 mm grid, and tiling with glue strips and registration marks when the drawing does not fit.
/// </summary>
public static class SheetComposer
{
    public const double LeftStripMm = 12;
    public const double HeaderMm = 27;
    public const double FooterMm = 16;
    public const double ScaleLengthMm = 100;
    public const double GridStepMm = 10;
    /// <summary>Empty space kept around the drawing inside the printable area.</summary>
    public const double ContentPaddingMm = 4;
    public const double MarkSpacingMm = 60;

    public const string PrintNotice = "印刷は「実際のサイズ／100%」で（「用紙に合わせる」は不可）。下と左の 10 cm スケールを定規で測って確認してください。";

    /// <summary>Printable area (for the drawing) of a page.</summary>
    public static RectMm ContentArea(double pageW, double pageH, double margin) =>
        new(margin + LeftStripMm, margin + HeaderMm, pageW - 2 * margin - LeftStripMm, pageH - 2 * margin - HeaderMm - FooterMm);

    public static TilePlan Plan(SheetSpec sheet, PrintSettings print)
    {
        var bounds = DrawBounds.Of(sheet.Content).Inflate(ContentPaddingMm);
        TilePlan PlanFor(bool landscape)
        {
            var (w, h) = Paper.Size(print.Paper, landscape);
            var area = ContentArea(w, h, print.MarginMm);
            int cols = Count(bounds.Width, area.Width, print.OverlapMm);
            int rows = Count(bounds.Height, area.Height, print.OverlapMm);
            return new TilePlan(landscape, cols, rows, area, bounds.X, bounds.Y, bounds.Width, bounds.Height);
        }

        return print.Orientation switch
        {
            PaperOrientation.Portrait => PlanFor(false),
            PaperOrientation.Landscape => PlanFor(true),
            _ => PlanFor(true).Count < PlanFor(false).Count ? PlanFor(true) : PlanFor(false),
        };
    }

    /// <summary>Most pages one output may have; a design needing more is refused instead of filling the memory.</summary>
    public const int MaxPages = 500;

    /// <summary>Pages needed along one direction: each further page adds (area − overlap).</summary>
    /// <exception cref="ArgumentException">The overlap leaves no room, or more than <see cref="MaxPages"/> pages.</exception>
    public static int Count(double content, double area, double overlap)
    {
        if (content <= area + 1e-9) return 1;
        double step = area - overlap;
        if (step <= 1) throw new ArgumentException("のりしろが用紙に対して大きすぎます。");
        double n = 1 + Math.Ceiling((content - area) / step - 1e-9);
        if (!(n <= MaxPages)) throw TooManyPages();
        return (int)n;
    }

    private static ArgumentException TooManyPages() =>
        new($"印刷するページが多すぎます（{MaxPages} ページまで）。パーツの大きさや用紙の設定を確かめてください。");

    public static List<Page> Compose(IReadOnlyList<SheetSpec> sheets, PrintSettings print, DocumentInfo info)
    {
        var plans = sheets.Select(s => Plan(s, print)).ToList();
        long total = plans.Sum(p => (long)p.Count);
        if (total > MaxPages) throw TooManyPages();
        var pages = new List<Page>();
        int pageNo = 0;
        for (int i = 0; i < sheets.Count; i++)
        {
            var plan = plans[i];
            for (int r = 0; r < plan.Rows; r++)
                for (int c = 0; c < plan.Columns; c++)
                    pages.Add(ComposeTile(sheets[i], plan, r, c, print, info, ++pageNo, (int)total));
        }
        return pages;
    }

    private static Page ComposeTile(SheetSpec sheet, TilePlan plan, int row, int col, PrintSettings print,
        DocumentInfo info, int pageNo, int pageTotal)
    {
        var (w, h) = Paper.Size(print.Paper, plan.Landscape);
        var page = new Page(w, h);
        var area = plan.Area;
        double o = print.OverlapMm;
        bool tiled = plan.Count > 1;

        // Window of the content shown on this page
        double stepX = area.Width - o, stepY = area.Height - o;
        double winX, winY;
        if (tiled)
        {
            winX = plan.Columns == 1 ? plan.ContentX - (area.Width - plan.ContentWidth) / 2 : plan.ContentX + col * stepX;
            winY = plan.Rows == 1 ? plan.ContentY - (area.Height - plan.ContentHeight) / 2 : plan.ContentY + row * stepY;
        }
        else
        {
            // Single page: centered horizontally, at the top of the area
            winX = plan.ContentX - (area.Width - plan.ContentWidth) / 2;
            winY = plan.ContentY;
        }
        var window = new RectMm(winX, winY, area.Width, area.Height);

        var inner = new List<DrawItem>();
        AddGrid(inner, window, sheet.GridOrigin);

        // Glue strips (SPEC 6.2): the strip at the right / bottom edge is glued under the next page
        var seamsX = Enumerable.Range(1, plan.Columns - 1).Select(k => plan.ContentX + k * stepX).ToList();
        var seamsY = Enumerable.Range(1, plan.Rows - 1).Select(k => plan.ContentY + k * stepY).ToList();
        if (plan.Columns > 1 && col < plan.Columns - 1)
            AddGlueStrip(inner, new RectMm(seamsX[col], window.Y, o, window.Height), vertical: true);
        if (plan.Rows > 1 && row < plan.Rows - 1)
            AddGlueStrip(inner, new RectMm(window.X, seamsY[row], window.Width, o), vertical: false);

        inner.AddRange(sheet.Content);

        // Registration marks centered on each seam line, repeated along it; both pages print the same marks
        var contentRect = new RectMm(plan.ContentX, plan.ContentY, plan.ContentWidth, plan.ContentHeight);
        foreach (double sx in seamsX)
            foreach (double y in MarkPositions(contentRect.Y, contentRect.Bottom))
                inner.AddRange(RegistrationMark(new Vec2(sx, y)));
        foreach (double sy in seamsY)
            foreach (double x in MarkPositions(contentRect.X, contentRect.Right))
                inner.AddRange(RegistrationMark(new Vec2(x, sy)));

        page.Items.Add(new GroupItem(inner, new Vec2(area.X - window.X, area.Y - window.Y), area));

        // Cut edges: the left / top edge of a page that is laid over its neighbor
        if (tiled && col > 0)
        {
            page.Items.Add(new PathItem(PathData.Line(area.X, area.Y, area.X, area.Bottom), new StrokeStyle(0.25, Rgb.Black)));
            page.Items.Add(new TextItem(new Vec2(area.X + 1.2, area.Y + 3.5), "← この線で切る", 2.2, TextAnchor.Start, Rgb.Gray(60)));
        }
        if (tiled && row > 0)
        {
            page.Items.Add(new PathItem(PathData.Line(area.X, area.Y, area.Right, area.Y), new StrokeStyle(0.25, Rgb.Black)));
            if (col == 0)
                page.Items.Add(new TextItem(new Vec2(area.Right - 1.2, area.Y + 3.5), "↑ この線で切る", 2.2, TextAnchor.End, Rgb.Gray(60)));
        }

        AddHeader(page, sheet, info, print, plan, row, col, pageNo, pageTotal);
        AddCalibration(page, area, print.MarginMm);
        if (tiled) AddTileMap(page, plan, row, col, print.MarginMm);
        return page;
    }

    private static void AddGrid(List<DrawItem> items, RectMm window, Vec2 origin)
    {
        var path = new PathData();
        double x = origin.X + Math.Ceiling((window.X - origin.X) / GridStepMm) * GridStepMm;
        for (; x <= window.Right; x += GridStepMm)
            path.MoveTo(new(x, window.Y)).LineTo(new(x, window.Bottom));
        double y = origin.Y + Math.Ceiling((window.Y - origin.Y) / GridStepMm) * GridStepMm;
        for (; y <= window.Bottom; y += GridStepMm)
            path.MoveTo(new(window.X, y)).LineTo(new(window.Right, y));
        items.Add(new PathItem(path, StrokeStyle.Grid));
    }

    private static void AddGlueStrip(List<DrawItem> items, RectMm strip, bool vertical)
    {
        items.Add(new PathItem(PathData.Rect(strip), null, Rgb.Gray(238)));
        var guide = new StrokeStyle(0.2, Rgb.Gray(60), new[] { 1.5, 1.0 });
        // The edge of the next page is laid on this line
        items.Add(new PathItem(vertical
            ? PathData.Line(strip.X, strip.Y, strip.X, strip.Bottom)
            : PathData.Line(strip.X, strip.Y, strip.Right, strip.Y), guide));
        const string label = "のりしろ";
        if (vertical)
        {
            // Stacked characters read top to bottom inside the narrow strip, repeated down the strip
            for (double y0 = strip.Y + 30; y0 + 12 < strip.Bottom; y0 += 80)
                for (int i = 0; i < label.Length; i++)
                    items.Add(new TextItem(new Vec2(strip.X + strip.Width / 2, y0 + i * 3.2), label[i].ToString(), 2.6, TextAnchor.Middle, Rgb.Gray(120)));
        }
        else
        {
            for (double x0 = strip.X + 30; x0 + 15 < strip.Right; x0 += 80)
                items.Add(new TextItem(new Vec2(x0, strip.Y + strip.Height / 2 + 1), label, 2.6, TextAnchor.Start, Rgb.Gray(120)));
        }
    }

    private static IEnumerable<double> MarkPositions(double from, double to)
    {
        double len = to - from;
        if (len <= 0) yield break;
        int n = Math.Max(2, (int)Math.Floor(len / MarkSpacingMm) + 1);
        double margin = Math.Min(10, len / 4);
        for (int i = 0; i < n; i++) yield return from + margin + (len - 2 * margin) * i / (n - 1);
    }

    /// <summary>Crosshair with a circle (SPEC 6.2); when the top page is cut on the seam the two halves meet.</summary>
    public static IEnumerable<DrawItem> RegistrationMark(Vec2 c)
    {
        var s = new StrokeStyle(0.15, Rgb.Black);
        yield return new PathItem(PathData.Circle(c, 2.5), s);
        yield return new PathItem(new PathData().MoveTo(c + new Vec2(-5, 0)).LineTo(c + new Vec2(5, 0))
            .MoveTo(c + new Vec2(0, -5)).LineTo(c + new Vec2(0, 5)), s);
    }

    private static void AddHeader(Page page, SheetSpec sheet, DocumentInfo info, PrintSettings print, TilePlan plan,
        int row, int col, int pageNo, int pageTotal)
    {
        double m = print.MarginMm, x = m;
        string tile = plan.Count > 1 ? $"（分割 {row * plan.Columns + col + 1}/{plan.Count}：行{row + 1}・列{col + 1}）" : "";
        page.Items.Add(new TextItem(new Vec2(x, m + 4.5), sheet.Title, 4.2, Bold: true));
        page.Items.Add(new TextItem(new Vec2(page.WidthMm - m, m + 4.5), $"ページ {pageNo}/{pageTotal}{tile}", 2.6, TextAnchor.End));
        page.Items.Add(new TextItem(new Vec2(x, m + 9.5),
            $"設計: {info.DesignName}｜{info.SizeText}｜{Paper.Name(print.Paper)}｜出力 {info.Date:yyyy-MM-dd}｜Doll Blueprint Atelier", 2.5, Color: Rgb.Gray(60)));
        page.Items.Add(new TextItem(new Vec2(x, m + 14), PrintNotice, 2.6, Bold: true));
        double y = m + 18.2;
        var notes = sheet.Notes.ToList();
        if (plan.Count > 1)
            notes.Add("分割：「この線で切る」の線でページを切り、隣のページののりしろの点線に合わせて重ね、十字のマークを合わせて貼ってください。");
        foreach (var note in notes)
        {
            page.Items.Add(new TextItem(new Vec2(x, y), note, 2.4, Color: Rgb.Gray(40)));
            y += 3.4;
        }
    }

    /// <summary>10 cm scales (SPEC 6.1): horizontal in the footer, vertical in the left strip, 1 mm ticks.</summary>
    private static void AddCalibration(Page page, RectMm area, double m)
    {
        var s = new StrokeStyle(0.15, Rgb.Black);
        double x0 = area.X, y0 = page.HeightMm - m - 4;
        var h = new PathData().MoveTo(new(x0, y0)).LineTo(new(x0 + ScaleLengthMm, y0));
        for (int mm = 0; mm <= ScaleLengthMm; mm++)
        {
            double tick = mm % 10 == 0 ? 3.2 : mm % 5 == 0 ? 2.0 : 1.2;
            h.MoveTo(new(x0 + mm, y0)).LineTo(new(x0 + mm, y0 - tick));
            if (mm % 10 == 0)
                page.Items.Add(new TextItem(new Vec2(x0 + mm, y0 - 4.2), (mm / 10).ToString(), 2.0, TextAnchor.Middle));
        }
        page.Items.Add(new PathItem(h, s));
        page.Items.Add(new TextItem(new Vec2(x0 + ScaleLengthMm + 3, y0 - 0.3),
            "← 10 cm（100 mm なら等倍）", 2.4, Color: Rgb.Gray(40)));

        double vx = m + 2, vy0 = area.Y;
        var v = new PathData().MoveTo(new(vx, vy0)).LineTo(new(vx, vy0 + ScaleLengthMm));
        for (int mm = 0; mm <= ScaleLengthMm; mm++)
        {
            double tick = mm % 10 == 0 ? 3.2 : mm % 5 == 0 ? 2.0 : 1.2;
            v.MoveTo(new(vx, vy0 + mm)).LineTo(new(vx + tick, vy0 + mm));
            if (mm % 10 == 0)
                page.Items.Add(new TextItem(new Vec2(vx + 4.2, vy0 + mm + 0.7), (mm / 10).ToString(), 2.0));
        }
        page.Items.Add(new PathItem(v, s));
        page.Items.Add(new TextItem(new Vec2(vx, vy0 + ScaleLengthMm + 4), "10cm", 2.2));
    }

    private static void AddTileMap(Page page, TilePlan plan, int row, int col, double m)
    {
        const double cell = 4;
        double x0 = page.WidthMm - m - plan.Columns * cell, y0 = page.HeightMm - m - plan.Rows * cell;
        for (int r = 0; r < plan.Rows; r++)
            for (int c = 0; c < plan.Columns; c++)
            {
                var rect = new RectMm(x0 + c * cell, y0 + r * cell, cell, cell);
                page.Items.Add(new PathItem(PathData.Rect(rect), new StrokeStyle(0.15, Rgb.Gray(80)),
                    r == row && c == col ? Rgb.Gray(120) : null));
            }
        page.Items.Add(new TextItem(new Vec2(x0 - 2, page.HeightMm - m - 0.5), "配置", 2.2, TextAnchor.End, Rgb.Gray(60)));
    }
}
