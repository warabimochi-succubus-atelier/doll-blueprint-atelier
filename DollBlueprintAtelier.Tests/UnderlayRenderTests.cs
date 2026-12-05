using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DollBlueprintAtelier.Editing;
using DollBlueprintAtelier.Geometry;
using DollBlueprintAtelier.Imaging;
using DollBlueprintAtelier.Models;
using DollBlueprintAtelier.Proportions;
using DollBlueprintAtelier.Underlays;
using Vec2 = DollBlueprintAtelier.Geometry.Vec2;

namespace DollBlueprintAtelier.Tests;

public class UnderlayRenderTests
{
    // Where the A4 sheet's corners land in the fake photo (taken at an angle)
    private static readonly Vec2[] Quad = { new(330, 160), new(1010, 210), new(1130, 1500), new(180, 1430) };

    private static void RunSta(Action action)
    {
        Exception? error = null;
        var t = new Thread(() => { try { action(); } catch (Exception ex) { error = ex; } });
        t.SetApartmentState(ApartmentState.STA);
        t.Start();
        t.Join();
        if (error is not null) throw new Exception(error.ToString());
    }

    /// <summary>
    /// A 1300 × 1700 px "photo": gray table, the A4 sheet (white) seen at an angle, a 10 mm grid and a thigh-like
    /// outline drawn on the sheet, all mapped through the same perspective.
    /// </summary>
    private static string MakeFakePhoto(string dir)
    {
        var toPhoto = Homography.RectToQuad(210, 297, Quad);
        Point P(double x, double y) { var p = toPhoto.Map(new Vec2(x, y)); return new Point(p.X, p.Y); }
        var dv = new DrawingVisual();
        using (var dc = dv.RenderOpen())
        {
            dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(120, 110, 100)), null, new Rect(0, 0, 1300, 1700));
            var sheet = new StreamGeometry();
            using (var g = sheet.Open())
            {
                g.BeginFigure(P(0, 0), true, true);
                g.LineTo(P(210, 0), true, false);
                g.LineTo(P(210, 297), true, false);
                g.LineTo(P(0, 297), true, false);
            }
            dc.DrawGeometry(Brushes.White, null, sheet);
            var grid = new Pen(new SolidColorBrush(Color.FromRgb(170, 190, 230)), 1.2);
            for (int x = 10; x < 210; x += 10) dc.DrawLine(grid, P(x, 0), P(x, 297));
            for (int y = 10; y < 297; y += 10) dc.DrawLine(grid, P(0, y), P(210, y));
            var ink = new Pen(Brushes.Black, 3);
            // A thigh drawn in pencil: hip at y = 60, knee at y = 170 (110 mm long), around x = 105
            for (double t = 0; t < 1; t += 0.02)
            {
                double y0 = 60 + 110 * t, y1 = 60 + 110 * (t + 0.02);
                double w0 = 21 - 9 * t, w1 = 21 - 9 * (t + 0.02);
                dc.DrawLine(ink, P(105 + w0, y0), P(105 + w1, y1));
                dc.DrawLine(ink, P(105 - w0 * 0.8, y0), P(105 - w1 * 0.8, y1));
            }
        }
        var bmp = new RenderTargetBitmap(1300, 1700, 96, 96, PixelFormats.Pbgra32);
        bmp.Render(dv);
        var enc = new JpegBitmapEncoder { QualityLevel = 92 };
        enc.Frames.Add(BitmapFrame.Create(bmp));
        string path = Path.Combine(dir, "fake-draft-photo.jpg");
        using var f = File.Create(path);
        enc.Save(f);
        return path;
    }

    [Fact]
    public void Angled_photo_is_straightened_to_actual_size_and_shown_in_the_editor()
    {
        RunSta(() =>
        {
            string dir = Path.Combine(SheetTests.FindRepoRoot(), "SampleOutputs");
            Directory.CreateDirectory(dir);
            var image = UnderlayImages.Load(MakeFakePhoto(dir));
            Assert.Equal((1300, 1700), (image.PixelWidth, image.PixelHeight));

            var u = new Underlay { Corners = Quad.ToList(), RectWidthMm = 210, RectHeightMm = 297 };
            var plane = UnderlayImages.ToPixels(UnderlayImages.Plane(image, u));
            double ppm = Rectifier.PixelsPerMm(210, 297);
            Assert.Equal(Math.Round(297 * ppm), plane.Height);
            File.WriteAllBytes(Path.Combine(dir, "fake-draft-straightened.png"), Png(UnderlayImages.ToBitmap(plane)));

            // Grid lines (blue-ish: B high, R lower) come out vertical at x = 10, 20, … mm along the whole height
            foreach (int mm in new[] { 30, 100, 180 })
            {
                int x = (int)Math.Round(mm * ppm);
                foreach (int ymm in new[] { 15, 150, 285 })
                {
                    int y = (int)Math.Round(ymm * ppm);
                    bool found = Enumerable.Range(x - 4, 9).Any(xx =>
                    {
                        int i = (y * plane.Width + xx) * 4; // BGRA
                        return plane.Pixels[i] - plane.Pixels[i + 2] > 8;
                    });
                    Assert.True(found, $"{mm} mm の縦線が y = {ymm} mm で見つからない");
                }
            }

            // In the editor: front view, straightened, sole aligned to the bottom of the drawn knee + some margin
            var session = new EditorSession(BlueprintGenerator.Create(420, 6.5));
            session.ImportUnderlay(image, u, new[] { ViewKind.Front, ViewKind.Side });
            var front = session.Blueprint.Underlays[ViewKind.Front];
            Assert.Equal(1, front.Scale);
            // Put the drawn hip (plane y = 60 mm, x = 105) on the design's hip joint center height
            var hip = UnderlayMath.PlaneToView(front, 210, new Vec2(105, 60));
            double hipY = BlueprintGeometry.JointY(session.Blueprint, JointId.Hip);
            front.OffsetX += 19 - hip.X;
            front.OffsetY += hipY - hip.Y;
            session.Rebuild();

            var canvas = new BlueprintCanvas();
            canvas.Measure(new Size(1000, 800));
            canvas.Arrange(new Rect(0, 0, 1000, 800));
            canvas.Session = session;
            canvas.FitToView();
            session.StartFit(ViewKind.Side, UnderlayFit.CrownAndSole);
            session.AddFitPoint(new Vec2(session.Scene.SideShift, -300));
            canvas.UpdateLayout();
            var rtb = new RenderTargetBitmap(1000, 800, 96, 96, PixelFormats.Pbgra32);
            rtb.Render(canvas);
            File.WriteAllBytes(Path.Combine(dir, "editor-with-draft.png"), Png(rtb));
        });
    }

    private static byte[] Png(BitmapSource b)
    {
        var enc = new PngBitmapEncoder();
        enc.Frames.Add(BitmapFrame.Create(b));
        using var ms = new MemoryStream();
        enc.Save(ms);
        return ms.ToArray();
    }

    [Fact]
    public void Import_window_opens_with_the_photo_and_asks_for_corners()
    {
        RunSta(() =>
        {
            // The window uses styles from App.xaml
            if (Application.Current is null) new App().InitializeComponent();
            string dir = Path.Combine(SheetTests.FindRepoRoot(), "SampleOutputs");
            Directory.CreateDirectory(dir);
            var image = UnderlayImages.Load(MakeFakePhoto(dir));
            var w = new UnderlayImportWindow(image);
            Assert.Equal(new[] { ViewKind.Front }, w.Views);
            Assert.Empty(w.Picker.Corners);
            w.Close();
        });
    }

    /// <summary>
    /// A design file from elsewhere may embed a small PNG that expands to a huge image: it is refused from its header,
    /// before the pixels are allocated.
    /// </summary>
    [Fact]
    public void Oversized_embedded_image_is_refused_before_decoding()
    {
        RunSta(() =>
        {
            int w = UnderlayImages.MaxEmbeddedLongSide + 1;
            var bmp = BitmapSource.Create(w, 1, 96, 96, PixelFormats.Gray8, null, new byte[w], w);
            var enc = new PngBitmapEncoder();
            enc.Frames.Add(BitmapFrame.Create(bmp));
            using var ms = new MemoryStream();
            enc.Save(ms);
            var image = new EmbeddedImage { MediaType = "image/png", Data = Convert.ToBase64String(ms.ToArray()) };
            Assert.Throws<NotSupportedException>(() => UnderlayImages.Decode(image));
        });
    }

    [Fact]
    public void Pixel_buffer_size_that_would_overflow_is_refused()
    {
        Assert.Throws<ArgumentException>(() => PixelImage.ByteCount(50000, 50000));
        Assert.Equal(16, PixelImage.ByteCount(2, 2));
    }

    [Fact]
    public void Oversized_image_file_is_refused_before_decoding()
    {
        RunSta(() =>
        {
            string dir = Path.Combine(Path.GetTempPath(), "dba-test-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                int w = UnderlayImages.MaxSourceLongSide + 1;
                var bmp = BitmapSource.Create(w, 1, 96, 96, PixelFormats.Gray8, null, new byte[w], w);
                var enc = new PngBitmapEncoder();
                enc.Frames.Add(BitmapFrame.Create(bmp));
                string path = Path.Combine(dir, "wide.png");
                using (var fs = File.Create(path)) enc.Save(fs);
                var ex = Assert.Throws<NotSupportedException>(() => UnderlayImages.Load(path));
                Assert.Contains("大きすぎます", ex.Message);
            }
            finally { Directory.Delete(dir, true); }
        });
    }
}
