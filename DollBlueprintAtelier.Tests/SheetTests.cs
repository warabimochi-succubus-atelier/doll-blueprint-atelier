using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using DollBlueprintAtelier.Drawing;
using DollBlueprintAtelier.Models;
using DollBlueprintAtelier.Parts;
using DollBlueprintAtelier.Proportions;
using DollBlueprintAtelier.Rendering;
using DollBlueprintAtelier.Services;
using DollBlueprintAtelier.Sheets;

namespace DollBlueprintAtelier.Tests;

public class SheetTests
{
    private static readonly DateOnly Date = new(2026, 11, 29);

    [Theory]
    [InlineData(100, 178, 10, 1)]
    [InlineData(178, 178, 10, 1)]
    [InlineData(179, 178, 10, 2)]
    [InlineData(346, 178, 10, 2)]
    [InlineData(347, 178, 10, 3)]
    public void Tile_count_adds_area_minus_overlap_per_page(double content, double area, double overlap, int expected) =>
        Assert.Equal(expected, SheetComposer.Count(content, area, overlap));

    [Fact]
    public void Quarter_scale_thigh_fits_one_A4_page()
    {
        var bp = BlueprintGenerator.Create(420, 6.5);
        var pages = OutputDocument.ForPart(bp, PartCatalog.Thigh, Date);
        Assert.Single(pages);
        Assert.All(pages, p => Assert.Equal((210.0, 297.0), (p.WidthMm, p.HeightMm)));
    }

    [Fact]
    public void Every_page_has_two_10cm_scales_and_the_print_notice()
    {
        var bp = BlueprintGenerator.Create(1400, 7); // large: forces tiling
        var pages = OutputDocument.ForPart(bp, PartCatalog.Thigh, Date);
        Assert.True(pages.Count > 2);
        foreach (var page in pages)
        {
            var paths = page.Items.OfType<PathItem>().Select(p => p.Path).ToList();
            // Horizontal and vertical bars: their first segment is exactly 100 mm long
            int bars = paths.Count(p => p.Segments.Count > 2 && p.Segments[0].Kind == SegmentKind.Move &&
                Math.Abs(Geometry.Vec2.Distance(p.Segments[0].P, p.Segments[1].P) - 100) < 1e-9);
            Assert.Equal(2, bars);
            Assert.Contains(page.Items.OfType<TextItem>(), t => t.Text == SheetComposer.PrintNotice);
        }
    }

    [Fact]
    public void Paired_part_says_it_is_one_side_only()
    {
        var bp = BlueprintGenerator.Create(420, 6.5);
        var part = PartSheetBuilder.Build(bp, PartCatalog.Thigh);
        Assert.Contains(part.Notes, n => n.Contains("裏返して"));
    }

    [Fact]
    public void Pdf_has_actual_size_pages_and_no_fit_to_page()
    {
        var bp = BlueprintGenerator.Create(420, 6.5);
        var pages = OutputDocument.ForPart(bp, PartCatalog.Thigh, Date);
        using var ms = new MemoryStream();
        PdfExporter.Export(ms, pages, "test");
        string text = Encoding.Latin1.GetString(ms.ToArray());
        Assert.StartsWith("%PDF-1.7", text);
        Assert.Contains("/Count 1", text);
        Assert.Contains("/PrintScaling /None", text);
        // A4 = 595.276 × 841.89 pt
        Assert.Single(Regex.Matches(text, @"/MediaBox \[0 0 595\.276 841\.89\]"));
    }

    [Fact]
    public void Svg_is_sized_in_millimetres()
    {
        var bp = BlueprintGenerator.Create(420, 6.5);
        var svg = SvgWriter.Write(OutputDocument.ForPart(bp, PartCatalog.Thigh, Date)[0]);
        Assert.Contains("width=\"210mm\" height=\"297mm\" viewBox=\"0 0 210 297\"", svg);
    }

    /// <summary>Writes the sample outputs into SampleOutputs/ (not committed) for a look by eye.</summary>
    [Fact]
    public void Write_sample_outputs()
    {
        string dir = Path.Combine(FindRepoRoot(), "SampleOutputs");
        Directory.CreateDirectory(dir);
        foreach (var (name, bp) in new[]
        {
            ("thigh-1-4", BlueprintGenerator.Create(420, 6.5)),
            ("thigh-tiled", BlueprintGenerator.Create(1400, 7)),
        })
        {
            var pages = OutputDocument.ForPart(bp, PartCatalog.Thigh, Date);
            PdfExporter.Export(Path.Combine(dir, name + ".pdf"), pages, name);
            for (int i = 0; i < pages.Count; i++)
                File.WriteAllText(Path.Combine(dir, $"{name}-p{i + 1}.svg"), SvgWriter.Write(pages[i]));
            File.WriteAllText(Path.Combine(dir, name + BlueprintJson.FileExtension), BlueprintJson.Serialize(bp));
        }
    }

    internal static string FindRepoRoot()
    {
        var d = new DirectoryInfo(AppContext.BaseDirectory);
        while (d is not null && !File.Exists(Path.Combine(d.FullName, "global.json"))) d = d.Parent;
        return d?.FullName ?? throw new InvalidOperationException("repository root not found");
    }

    [Fact]
    public void Too_many_pages_are_refused()
    {
        Assert.Throws<ArgumentException>(() => SheetComposer.Count(1e9, 178, 10));
        Assert.Throws<ArgumentException>(() => SheetComposer.Count(1e300, 178, 10));
        Assert.Equal(SheetComposer.MaxPages, SheetComposer.Count(178 + 168.0 * (SheetComposer.MaxPages - 1), 178, 10));
    }
}
