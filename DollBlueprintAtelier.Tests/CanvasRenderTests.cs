using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DollBlueprintAtelier.Editing;
using DollBlueprintAtelier.Proportions;

namespace DollBlueprintAtelier.Tests;

public class CanvasRenderTests
{
    /// <summary>Draws the editor canvas off screen into SampleOutputs/editor.png (for a look by eye) without errors.</summary>
    [Fact]
    public void Editor_canvas_renders()
    {
        Exception? error = null;
        var t = new Thread(() =>
        {
            try
            {
                var session = new EditorSession(BlueprintGenerator.Create(420, 6.5));
                var canvas = new BlueprintCanvas();
                canvas.Measure(new Size(1000, 800));
                canvas.Arrange(new Rect(0, 0, 1000, 800));
                canvas.Session = session;
                canvas.FitToView();
                session.Select(session.Scene.Handles.First(h => h.Kind == HandleKind.ControlPoint));
                // The arms shown faintly (locked), as when adjusting the torso while judging the balance
                session.SetPartEditable("upperarm", false);
                session.SetPartEditable("forearm", false);
                canvas.UpdateLayout();
                var bmp = new RenderTargetBitmap(1000, 800, 96, 96, PixelFormats.Pbgra32);
                bmp.Render(canvas);
                var enc = new PngBitmapEncoder();
                enc.Frames.Add(BitmapFrame.Create(bmp));
                string dir = Path.Combine(SheetTests.FindRepoRoot(), "SampleOutputs");
                Directory.CreateDirectory(dir);
                using (var f = File.Create(Path.Combine(dir, "editor.png"))) enc.Save(f);

                // Focused on the hand (D19): zoomed to the palm, the rest faint
                session.FocusPart("hand");
                canvas.FitTo(session.Scene.PartBounds(session.Blueprint, Parts.PartCatalog.Hand));
                canvas.UpdateLayout();
                var focused = new RenderTargetBitmap(1000, 800, 96, 96, PixelFormats.Pbgra32);
                focused.Render(canvas);
                var enc2 = new PngBitmapEncoder();
                enc2.Frames.Add(BitmapFrame.Create(focused));
                using (var f = File.Create(Path.Combine(dir, "editor-focus-hand.png"))) enc2.Save(f);

                void Save(string name)
                {
                    canvas.UpdateLayout();
                    var b = new RenderTargetBitmap(1000, 800, 96, 96, PixelFormats.Pbgra32);
                    b.Render(canvas);
                    var e = new PngBitmapEncoder();
                    e.Frames.Add(BitmapFrame.Create(b));
                    using var f = File.Create(Path.Combine(dir, name));
                    e.Save(f);
                }

                // The palm fingers up (turned half round), then also mirrored
                canvas.FitTo(session.Scene.PartBounds(session.Blueprint, Parts.PartCatalog.Hand), 180);
                Save("editor-palm-up.png");
                canvas.Mirror = true;
                Save("editor-palm-up-mirrored.png");
                canvas.Mirror = false;

                // The sole toes up (turned a quarter clockwise)
                session.FocusPart("foot");
                canvas.FitTo(session.Scene.SoleViewBounds(session.Blueprint)!.Value, 90);
                Save("editor-sole-up.png");

                // The whole design mirrored
                session.ExitFocus();
                canvas.FitToView();
                canvas.Mirror = true;
                Save("editor-mirrored.png");
            }
            catch (Exception ex) { error = ex; }
        });
        t.SetApartmentState(ApartmentState.STA);
        t.Start();
        t.Join();
        Assert.Null(error);
    }
}
