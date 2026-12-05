using System.Reflection;

namespace DollBlueprintAtelier;

/// <summary>
/// The app's name, version, author and license, its documents and its GitHub pages, shared by the toolbar and the 「バージョン情報」 dialog.
/// </summary>
public static class AppInfo
{
    public const string Name = "Doll Blueprint Atelier";
    public const string Author = "わらびもちサキュバス工房";
    public const string Copyright = "© 2026 わらびもちサキュバス工房";
    public const string License = "MIT License";

    /// <summary>The documents the release zip puts next to the exe (.github/workflows/release.yml).</summary>
    public const string ManualFile = "USER_MANUAL.md";
    public const string LicenseFile = "LICENSE";

    public const string RepositoryUrl = "https://github.com/warabimochi-succubus-atelier/doll-blueprint-atelier";
    public const string IssuesUrl = RepositoryUrl + "/issues";
    public const string ReleasesUrl = RepositoryUrl + "/releases";
    /// <summary>The page of <paramref name="fileName"/> on GitHub, for when it is not next to the exe (a build run from the IDE).</summary>
    public static string DocumentUrl(string fileName) => RepositoryUrl + "/blob/main/" + fileName;

    // Hyperlink.NavigateUri needs a Uri; an x:Static string is not converted
    public static readonly Uri RepositoryUri = new(RepositoryUrl);
    public static readonly Uri IssuesUri = new(IssuesUrl);

    /// <summary>Opens <paramref name="url"/> in the default browser.</summary>
    /// <returns>False when no browser could be started.</returns>
    public static bool OpenInBrowser(string url) =>
        TryStart(new System.Diagnostics.ProcessStartInfo(url) { UseShellExecute = true });

    /// <summary>
    /// Opens <paramref name="fileName"/> from the exe's folder with the app Windows uses for it, or with Notepad when
    /// there is none (a fresh Windows has no app for .md, and LICENSE has no extension at all).
    /// </summary>
    /// <returns>False when the file is not there (e.g. run from the build output) or nothing could open it.</returns>
    public static bool OpenDocument(string fileName)
    {
        string path = System.IO.Path.Combine(AppContext.BaseDirectory, fileName);
        if (!System.IO.File.Exists(path)) return false;
        if (System.IO.Path.HasExtension(path)
            && TryStart(new System.Diagnostics.ProcessStartInfo(path) { UseShellExecute = true }))
            return true;
        return TryStart(new System.Diagnostics.ProcessStartInfo("notepad.exe", $"\"{path}\"") { UseShellExecute = true });
    }

    private static bool TryStart(System.Diagnostics.ProcessStartInfo start)
    {
        try
        {
            System.Diagnostics.Process.Start(start);
            return true;
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            return false;
        }
    }

    /// <summary>
    /// "v0.1.0" or "v0.2.0-beta", from &lt;Version&gt; in DollBlueprintAtelier.csproj (the part before any "+commit"),
    /// so there is only one place to change it and a pre-release shows its suffix. Same as Doll Iris Atelier.
    /// </summary>
    public static string VersionLabel { get; } = "v" + (typeof(AppInfo).Assembly
        .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion.Split('+')[0]
        ?? typeof(AppInfo).Assembly.GetName().Version?.ToString(3) ?? "");
}
