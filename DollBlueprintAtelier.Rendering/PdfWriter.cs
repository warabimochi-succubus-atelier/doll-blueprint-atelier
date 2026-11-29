using System.IO;
using System.Globalization;
using System.IO.Compression;
using System.Text;

namespace DollBlueprintAtelier.Rendering;

/// <summary>
/// Minimal PDF 1.7 writer (same approach as doll-iris-atelier): pages with Flate-compressed content streams, no fonts
/// and no images. Text is drawn as filled glyph outlines by <see cref="PdfExporter"/>.
/// </summary>
internal sealed class PdfWriter
{
    private readonly Stream _stream;
    private readonly List<long> _offsets = new() { 0 };
    private readonly List<int> _pageIds = new();
    private const int PagesId = 1;

    public PdfWriter(Stream stream)
    {
        _stream = stream;
        WriteAscii("%PDF-1.7\n%âãÏÓ\n");
        _offsets.Add(0); // object 1 = page tree, written last
    }

    private int Allocate()
    {
        _offsets.Add(0);
        return _offsets.Count - 1;
    }

    public void AddPage(double widthPt, double heightPt, string content)
    {
        int contentId = Allocate();
        byte[] raw = Encoding.ASCII.GetBytes(content);
        byte[] packed;
        using (var ms = new MemoryStream())
        {
            using (var z = new ZLibStream(ms, CompressionLevel.Optimal, leaveOpen: true)) z.Write(raw);
            packed = ms.ToArray();
        }
        BeginObject(contentId);
        WriteAscii($"<< /Length {packed.Length} /Filter /FlateDecode >>\nstream\n");
        _stream.Write(packed);
        WriteAscii("\nendstream\nendobj\n");

        int pageId = Allocate();
        BeginObject(pageId);
        WriteAscii($"<< /Type /Page /Parent {PagesId} 0 R /MediaBox [0 0 {N(widthPt)} {N(heightPt)}] " +
                   $"/Resources << >> /Contents {contentId} 0 R >>\nendobj\n");
        _pageIds.Add(pageId);
    }

    public void Finish(string title)
    {
        BeginObject(PagesId);
        WriteAscii($"<< /Type /Pages /Kids [{string.Join(' ', _pageIds.Select(id => $"{id} 0 R"))}] /Count {_pageIds.Count} >>\nendobj\n");

        int infoId = Allocate();
        BeginObject(infoId);
        WriteAscii($"<< /Title {Utf16String(title)} /Producer (Doll Blueprint Atelier) >>\nendobj\n");

        // Ask viewers to print at actual size, not "fit to page" (SPEC 6.1)
        int prefsId = Allocate();
        BeginObject(prefsId);
        WriteAscii("<< /PrintScaling /None >>\nendobj\n");

        int catalogId = Allocate();
        BeginObject(catalogId);
        WriteAscii($"<< /Type /Catalog /Pages {PagesId} 0 R /ViewerPreferences {prefsId} 0 R >>\nendobj\n");

        long xref = _stream.Position;
        var sb = new StringBuilder();
        sb.Append($"xref\n0 {_offsets.Count}\n0000000000 65535 f \n");
        for (int i = 1; i < _offsets.Count; i++) sb.Append($"{_offsets[i]:D10} 00000 n \n");
        sb.Append($"trailer\n<< /Size {_offsets.Count} /Root {catalogId} 0 R /Info {infoId} 0 R >>\nstartxref\n{xref}\n%%EOF\n");
        WriteAscii(sb.ToString());
    }

    private void BeginObject(int id)
    {
        _offsets[id] = _stream.Position;
        WriteAscii($"{id} 0 obj\n");
    }

    private static string Utf16String(string s)
    {
        var sb = new StringBuilder("<FEFF");
        foreach (char c in s) sb.Append(((int)c).ToString("X4"));
        return sb.Append('>').ToString();
    }

    private void WriteAscii(string s)
    {
        // Latin-1 so the binary-marker comment keeps its high bytes
        byte[] bytes = Encoding.Latin1.GetBytes(s);
        _stream.Write(bytes, 0, bytes.Length);
    }

    internal static string N(double v) => Math.Round(v, 3).ToString("0.###", CultureInfo.InvariantCulture);
}
