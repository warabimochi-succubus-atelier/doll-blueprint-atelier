using DollBlueprintAtelier.Drawing;
using DollBlueprintAtelier.Geometry;
using DollBlueprintAtelier.Models;
using DollBlueprintAtelier.Parts;
using static DollBlueprintAtelier.Sheets.PartSheetBuilder;

namespace DollBlueprintAtelier.Sheets;

/// <summary>
/// Cross-section gauges (SPEC 6.4, 11.1 D2): one card per section height with the ellipse (width from the front view,
/// depth from the side view), the front–back and left–right split lines and the center cross, so a card can be cut
/// as a hole, as the outer shape or in halves.
/// </summary>
public static class GaugeSheetBuilder
{
    /// <summary>Space between the ellipse and the card edge.</summary>
    public const double CardPaddingMm = 7;
    public const double CardTextMm = 13;
    public const double CardGapMm = 6;
    /// <summary>Cards are wrapped into rows no wider than this (A4 portrait area less the padding).</summary>
    public const double RowWidthMm = 166;
    public const double MinCardWidthMm = 48;

    public sealed record Gauge(Section Section, SectionEllipse Ellipse);

    public static IReadOnlyList<Gauge> Gauges(Blueprint bp, PartDefinition part) =>
        bp.Sections
            .Where(s => s.Part == part.Id)
            .OrderByDescending(s => BlueprintGeometry.SectionY(bp, s))
            .Select(s => (s, e: BlueprintGeometry.SectionAt(bp, part, BlueprintGeometry.SectionY(bp, s))))
            .Where(t => t.e is not null && t.e.Width > 0 && t.e.Depth > 0)
            .Select(t => new Gauge(t.s, t.e!))
            .ToList();

    public static SheetSpec Build(Blueprint bp, PartDefinition part)
    {
        var items = new List<DrawItem>();
        double x = 0, y = 0, rowHeight = 0;
        foreach (var g in Gauges(bp, part))
        {
            double w = Math.Max(g.Ellipse.Width + 2 * CardPaddingMm, MinCardWidthMm);
            double h = g.Ellipse.Depth + 2 * CardPaddingMm + CardTextMm;
            if (x > 0 && x + w > RowWidthMm)
            {
                x = 0;
                y += rowHeight + CardGapMm;
                rowHeight = 0;
            }
            DrawCard(items, part, g, new RectMm(x, y, w, h));
            x += w + CardGapMm;
            rowHeight = Math.Max(rowHeight, h);
        }
        if (items.Count == 0)
            items.Add(new TextItem(new Vec2(0, 5), "断面を作れる高さがありません（輪郭がその高さまで届いていません）。", 3));

        var notes = new List<string>
        {
            "楕円近似です。実際の断面とは異なります（正面図の幅と側面図の奥行きから作った楕円）。",
            "外側の枠でカードを切り、楕円を切り抜けば穴（雌型）、楕円で切れば外形（雄型）。十字の線で切れば前後・左右の半割になります。",
        };
        if (part.Paired)
            notes.Add("上から見た図（前が上）、左脚の向きです。右脚はカードを裏返して使ってください。");

        return new SheetSpec { Title = $"{part.Name} 断面ゲージ", Notes = notes, Content = items };
    }

    private static void DrawCard(List<DrawItem> items, PartDefinition part, Gauge g, RectMm card)
    {
        var e = g.Ellipse;
        double rx = e.Width / 2, ry = e.Depth / 2;
        var c = new Vec2(card.X + card.Width / 2, card.Y + CardPaddingMm + ry);

        items.Add(new PathItem(PathData.Rect(card), new StrokeStyle(0.2, Rgb.Gray(60))));
        // Split lines (front–back and left–right) through the center, out to the card edge
        items.Add(new PathItem(PathData.Line(card.X, c.Y, card.Right, c.Y), StrokeStyle.CenterLine));
        items.Add(new PathItem(PathData.Line(c.X, card.Y, c.X, c.Y + ry + CardPaddingMm), StrokeStyle.CenterLine));
        items.Add(new PathItem(PathData.Ellipse(c, rx, ry), StrokeStyle.Cut));
        items.Add(new PathItem(new PathData().MoveTo(c + new Vec2(-2, 0)).LineTo(c + new Vec2(2, 0))
            .MoveTo(c + new Vec2(0, -2)).LineTo(c + new Vec2(0, 2)), new StrokeStyle(0.25, Rgb.Black)));

        // Directions: looking down with the front up, the left leg's outer side is on the left
        var gray = Rgb.Gray(70);
        items.Add(new TextItem(new Vec2(c.X + 1.2, card.Y + 3.2), "前", 2.4, TextAnchor.Start, gray));
        items.Add(new TextItem(new Vec2(c.X + 1.2, c.Y + ry + CardPaddingMm - 1.2), "後", 2.4, TextAnchor.Start, gray));
        items.Add(new TextItem(new Vec2(card.X + 1.2, c.Y - 1.2), part.Paired ? "外側" : "左", 2.2, TextAnchor.Start, gray));
        items.Add(new TextItem(new Vec2(card.Right - 1.2, c.Y - 1.2), part.Paired ? "内側" : "右", 2.2, TextAnchor.End, gray));

        double ty = c.Y + ry + CardPaddingMm + 4.2;
        var s = g.Section;
        double pct = s.T * 100;
        items.Add(new TextItem(new Vec2(card.X + 2, ty),
            $"断面{s.Label}  {Names.Japanese(s.From)}→{Names.Japanese(s.To)} の {pct:0}%", 2.6, Bold: true));
        items.Add(new TextItem(new Vec2(card.X + 2, ty + 3.8),
            $"高さ 足裏から {F(e.Y)} mm", 2.3, Color: Rgb.Gray(50)));
        items.Add(new TextItem(new Vec2(card.X + 2, ty + 7.4),
            $"幅 {F(e.Width)} × 奥行き {F(e.Depth)} mm", 2.3, Color: Rgb.Gray(50)));
    }
}
