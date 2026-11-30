using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DollBlueprintAtelier.Parts;
using DollBlueprintAtelier.Proportions;
using DollBlueprintAtelier.Sheets;
using Core = DollBlueprintAtelier.Drawing;

namespace DollBlueprintAtelier.Tests;

/// <summary>Draws sample pages to PNG (SampleOutputs/page-*.png) for a look by eye, without a PDF or SVG viewer.</summary>
public class PageImageTests
{
    private const double PxPerMm = 4;

    [Fact]
    public void Write_page_images()
    {
        Exception? error = null;
        var t = new Thread(() =>
        {
            try
            {
                string dir = Path.Combine(SheetTests.FindRepoRoot(), "SampleOutputs");
                Directory.CreateDirectory(dir);
                var bp = BlueprintGenerator.Create("1/4", 6.5);
                foreach (var part in new[] { PartCatalog.Head, PartCatalog.Hand })
                {
                    var page = OutputDocument.ForPart(bp, part, new DateOnly(2026, 11, 30))[0];
                    File.WriteAllBytes(Path.Combine(dir, $"page-{part.Id}.png"), Render(page));
                }
                // Fingers bent at their knuckles in the palm's plane (D13), printed as drawn: spread little finger,
                // ring and middle fingers leaning toward it, thumb tip turned toward the index finger
                double[][] bends = { new[] { -12.0, -10, -8 }, new[] { -4.0, -6, -6 }, new[] { 0.0, -4, -4 }, new[] { 6.0, 4, 4 } };
                for (int i = 0; i < 4; i++)
                    for (int k = 0; k < 3; k++) bp.Palm.Fingers[i].Phalanges[k].Bend = bends[i][k];
                bp.Palm.Fingers[4].Phalanges[1].Bend = -30;
                var bent = OutputDocument.ForPart(bp, PartCatalog.Hand, new DateOnly(2026, 11, 30))[0];
                File.WriteAllBytes(Path.Combine(dir, "page-hand-bent.png"), Render(bent));
            }
            catch (Exception ex) { error = ex; }
        });
        t.SetApartmentState(ApartmentState.STA);
        t.Start();
        t.Join();
        Assert.Null(error);
    }

    private static byte[] Render(Core.Page page)
    {
        var dv = new DrawingVisual();
        using (var dc = dv.RenderOpen())
        {
            dc.DrawRectangle(Brushes.White, null, new Rect(0, 0, page.WidthMm * PxPerMm, page.HeightMm * PxPerMm));
            dc.PushTransform(new ScaleTransform(PxPerMm, PxPerMm));
            Draw(dc, page.Items);
            dc.Pop();
        }
        var bmp = new RenderTargetBitmap((int)(page.WidthMm * PxPerMm), (int)(page.HeightMm * PxPerMm), 96, 96, PixelFormats.Pbgra32);
        bmp.Render(dv);
        var enc = new PngBitmapEncoder();
        enc.Frames.Add(BitmapFrame.Create(bmp));
        using var ms = new MemoryStream();
        enc.Save(ms);
        return ms.ToArray();
    }

    private static void Draw(DrawingContext dc, IEnumerable<Core.DrawItem> items)
    {
        foreach (var item in items)
        {
            switch (item)
            {
                case Core.PathItem p:
                {
                    var geo = new StreamGeometry();
                    using (var g = geo.Open())
                    {
                        Point start = default;
                        foreach (var s in p.Path.Segments)
                        {
                            var pt = new Point(s.P.X, s.P.Y);
                            switch (s.Kind)
                            {
                                case Core.SegmentKind.Move: g.BeginFigure(pt, p.Fill is not null, false); start = pt; break;
                                case Core.SegmentKind.Line: g.LineTo(pt, true, false); break;
                                case Core.SegmentKind.Cubic: g.BezierTo(new Point(s.C1.X, s.C1.Y), new Point(s.C2.X, s.C2.Y), pt, true, false); break;
                                case Core.SegmentKind.Close: g.LineTo(start, true, false); break;
                            }
                        }
                    }
                    var pen = p.Stroke is { } st ? new Pen(new SolidColorBrush(Color.FromRgb(st.Color.R, st.Color.G, st.Color.B)), st.Width) : null;
                    dc.DrawGeometry(p.Fill is { } f ? new SolidColorBrush(Color.FromRgb(f.R, f.G, f.B)) : null, pen, geo);
                    break;
                }
                case Core.TextItem tx:
                {
                    var ft = new FormattedText(tx.Text, CultureInfo.GetCultureInfo("ja-JP"), FlowDirection.LeftToRight,
                        new Typeface("Yu Gothic UI"), tx.SizeMm, new SolidColorBrush(Color.FromRgb(tx.Color.R, tx.Color.G, tx.Color.B)), 1.0)
                    {
                        TextAlignment = tx.Anchor switch { Core.TextAnchor.Middle => TextAlignment.Center, Core.TextAnchor.End => TextAlignment.Right, _ => TextAlignment.Left },
                    };
                    dc.DrawText(ft, new Point(tx.Position.X, tx.Position.Y - ft.Baseline));
                    break;
                }
                case Core.GroupItem gr:
                    if (gr.Clip is { } c) dc.PushClip(new RectangleGeometry(new Rect(c.X, c.Y, c.Width, c.Height)));
                    dc.PushTransform(new TranslateTransform(gr.Offset.X, gr.Offset.Y));
                    Draw(dc, gr.Items);
                    dc.Pop();
                    if (gr.Clip is not null) dc.Pop();
                    break;
            }
        }
    }
}
