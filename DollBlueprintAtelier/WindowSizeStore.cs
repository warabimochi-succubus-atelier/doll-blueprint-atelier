using System.IO;
using System.Text.Json;
using System.Windows;

namespace DollBlueprintAtelier;

/// <summary>
/// Remembers the main window's size (and whether it was maximized) at exit, so the next start opens the same size.
/// Kept next to the autosave in LocalApplicationData; a missing or broken file just means the XAML default size.
/// </summary>
internal static class WindowSizeStore
{
    private static readonly string FilePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DollBlueprintAtelier", "window.json");

    private const double MinWidth = 640, MinHeight = 480;

    private sealed record Saved(double Width, double Height, bool Maximized);

    /// <summary>Apply the saved size to a window that has not been shown yet.</summary>
    public static void Restore(Window window)
    {
        Saved? saved;
        try
        {
            if (!File.Exists(FilePath)) return;
            saved = JsonSerializer.Deserialize<Saved>(File.ReadAllText(FilePath));
        }
        catch (Exception) { return; }
        if (saved is null || !double.IsFinite(saved.Width) || !double.IsFinite(saved.Height)) return;

        // Never larger than the screens now attached (a monitor may have been unplugged since).
        window.Width = Math.Clamp(saved.Width, MinWidth, Math.Max(MinWidth, SystemParameters.VirtualScreenWidth));
        window.Height = Math.Clamp(saved.Height, MinHeight, Math.Max(MinHeight, SystemParameters.VirtualScreenHeight));
        if (saved.Maximized) window.WindowState = WindowState.Maximized;
    }

    /// <summary>Save the window's size; when maximized or minimized, the normal size it returns to.</summary>
    public static void Save(Window window)
    {
        var bounds = window.WindowState == WindowState.Normal
            ? new Rect(0, 0, window.ActualWidth, window.ActualHeight)
            : window.RestoreBounds;
        if (bounds.IsEmpty || bounds.Width <= 0 || bounds.Height <= 0) return;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(
                new Saved(bounds.Width, bounds.Height, window.WindowState == WindowState.Maximized)));
        }
        catch (Exception) { /* Not worth bothering the user about on exit. */ }
    }
}
