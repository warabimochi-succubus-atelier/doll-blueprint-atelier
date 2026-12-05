using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;

namespace DollBlueprintAtelier;

/// <summary>
/// Remembers the main window's size (and whether it was maximized) and which folding sections of the side panel were
/// open at exit, so the next start looks the same: a section closed once (the help, say) stays out of the way.
/// Kept next to the autosave in LocalApplicationData; a missing or broken file just means the XAML defaults.
/// </summary>
internal static class WindowSizeStore
{
    private static readonly string FilePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DollBlueprintAtelier", "window.json");

    private const double MinWidth = 640, MinHeight = 480;

    // Sections: open or closed per section, in the order given; null in a file from before they were remembered
    private sealed record Saved(double Width, double Height, bool Maximized, bool[]? Sections = null);

    /// <summary>Apply the saved size, and the saved open / closed state of the sections, to a window not yet shown.</summary>
    public static void Restore(Window window, params Expander[] sections)
    {
        Saved? saved;
        try
        {
            if (!File.Exists(FilePath)) return;
            saved = JsonSerializer.Deserialize<Saved>(File.ReadAllText(FilePath));
        }
        catch (Exception) { return; }
        if (saved is null) return;
        // Only when the file has a state for every section: a section added since keeps its default
        if (saved.Sections is { } open && open.Length == sections.Length)
            for (int i = 0; i < sections.Length; i++) sections[i].IsExpanded = open[i];
        if (!double.IsFinite(saved.Width) || !double.IsFinite(saved.Height)) return;

        // Never larger than the screens now attached (a monitor may have been unplugged since).
        window.Width = Math.Clamp(saved.Width, MinWidth, Math.Max(MinWidth, SystemParameters.VirtualScreenWidth));
        window.Height = Math.Clamp(saved.Height, MinHeight, Math.Max(MinHeight, SystemParameters.VirtualScreenHeight));
        if (saved.Maximized) window.WindowState = WindowState.Maximized;
    }

    /// <summary>
    /// Save the window's size (when maximized or minimized, the normal size it returns to) and whether each section is
    /// open, given in the same order as to <see cref="Restore"/>.
    /// </summary>
    public static void Save(Window window, params Expander[] sections)
    {
        var bounds = window.WindowState == WindowState.Normal
            ? new Rect(0, 0, window.ActualWidth, window.ActualHeight)
            : window.RestoreBounds;
        if (bounds.IsEmpty || bounds.Width <= 0 || bounds.Height <= 0) return;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(
                new Saved(bounds.Width, bounds.Height, window.WindowState == WindowState.Maximized,
                    sections.Select(e => e.IsExpanded).ToArray())));
        }
        catch (Exception) { /* Not worth bothering the user about on exit. */ }
    }
}
