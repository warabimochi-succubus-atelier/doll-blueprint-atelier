using System.Globalization;
using System.Security;
using System.Text;
using System.Xml;
using DollBlueprintAtelier.Drawing;

namespace DollBlueprintAtelier.Services;

/// <summary>
/// Writes a page as an SVG whose size is given in millimetres (SPEC 6.5), so it prints at actual size and can be
/// checked in a browser. The PDF is the main print output; text here uses the system's Japanese fonts.
/// </summary>
public static class SvgWriter
{
    public const string FontFamily = "'Yu Gothic UI', 'Yu Gothic', Meiryo, 'Hiragino Sans', sans-serif";
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    public static string Write(Page page)
    {
        var sb = new StringBuilder();
        sb.Append($"<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"{N(page.WidthMm)}mm\" height=\"{N(page.HeightMm)}mm\" ");
        sb.Append($"viewBox=\"0 0 {N(page.WidthMm)} {N(page.HeightMm)}\" font-family=\"{FontFamily}\">\n");
        sb.Append($"<rect width=\"{N(page.WidthMm)}\" height=\"{N(page.HeightMm)}\" fill=\"#FFFFFF\"/>\n");
        int clipId = 0;
        WriteItems(sb, page.Items, ref clipId);
        sb.Append("</svg>\n");
        return sb.ToString();
    }

    private static void WriteItems(StringBuilder sb, IEnumerable<DrawItem> items, ref int clipId)
    {
        foreach (var item in items)
        {
            switch (item)
            {
                case PathItem p:
                    sb.Append($"<path d=\"{PathText(p.Path)}\" fill=\"{(p.Fill is { } f ? f.ToHex() : "none")}\"");
                    if (p.Stroke is { } s)
                    {
                        sb.Append($" stroke=\"{s.Color.ToHex()}\" stroke-width=\"{N(s.Width)}\"");
                        if (s.Dash is { Count: > 0 } d) sb.Append($" stroke-dasharray=\"{string.Join(' ', d.Select(N))}\"");
                    }
                    sb.Append("/>\n");
                    break;
                case TextItem t:
                    string anchor = t.Anchor switch { TextAnchor.Middle => "middle", TextAnchor.End => "end", _ => "start" };
                    sb.Append($"<text x=\"{N(t.Position.X)}\" y=\"{N(t.Position.Y)}\" font-size=\"{N(t.SizeMm)}\" text-anchor=\"{anchor}\" fill=\"{t.Color.ToHex()}\"");
                    if (t.Bold) sb.Append(" font-weight=\"bold\"");
                    sb.Append($">{SecurityElement.Escape(XmlChars(t.Text))}</text>\n");
                    break;
                case GroupItem g:
                    if (g.Clip is { } c)
                    {
                        int id = ++clipId;
                        sb.Append($"<clipPath id=\"c{id}\"><rect x=\"{N(c.X)}\" y=\"{N(c.Y)}\" width=\"{N(c.Width)}\" height=\"{N(c.Height)}\"/></clipPath>\n");
                        sb.Append($"<g clip-path=\"url(#c{id})\"><g transform=\"translate({N(g.Offset.X)} {N(g.Offset.Y)})\">\n");
                        WriteItems(sb, g.Items, ref clipId);
                        sb.Append("</g></g>\n");
                    }
                    else
                    {
                        sb.Append($"<g transform=\"translate({N(g.Offset.X)} {N(g.Offset.Y)})\">\n");
                        WriteItems(sb, g.Items, ref clipId);
                        sb.Append("</g>\n");
                    }
                    break;
            }
        }
    }

    public static string PathText(PathData path)
    {
        var sb = new StringBuilder();
        foreach (var s in path.Segments)
        {
            switch (s.Kind)
            {
                case SegmentKind.Move: sb.Append($"M{N(s.P.X)} {N(s.P.Y)}"); break;
                case SegmentKind.Line: sb.Append($"L{N(s.P.X)} {N(s.P.Y)}"); break;
                case SegmentKind.Cubic: sb.Append($"C{N(s.C1.X)} {N(s.C1.Y)} {N(s.C2.X)} {N(s.C2.Y)} {N(s.P.X)} {N(s.P.Y)}"); break;
                case SegmentKind.Close: sb.Append('Z'); break;
            }
        }
        return sb.ToString();
    }

    /// <summary>
    /// <paramref name="text"/> without the characters XML 1.0 does not allow (control characters, lone surrogates),
    /// which a design name from a file made elsewhere may hold: one of them would make the whole SVG unreadable.
    /// </summary>
    public static string XmlChars(string text)
    {
        var sb = new StringBuilder(text.Length);
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (char.IsHighSurrogate(c) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]))
                sb.Append(c).Append(text[++i]); // a pair: one character outside the BMP (e.g. an emoji)
            else if (XmlConvert.IsXmlChar(c))
                sb.Append(c);
        }
        return sb.Length == text.Length ? text : sb.ToString();
    }

    private static string N(double v) => Math.Round(v, 4).ToString("0.####", Inv);
}
