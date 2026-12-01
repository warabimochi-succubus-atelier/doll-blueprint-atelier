namespace DollBlueprintAtelier;

/// <summary>
/// The app's name, version and author, shared by the toolbar and the 「バージョン情報」 dialog.
/// </summary>
public static class AppInfo
{
    public const string Name = "Doll Blueprint Atelier";
    public const string Author = "わらびもちサキュバス工房";
    public const string Copyright = "© 2026 わらびもちサキュバス工房";

    /// <summary>"v0.1.0", read from &lt;Version&gt; in DollBlueprintAtelier.csproj so there is only one place to change it.</summary>
    public static string VersionLabel { get; } = MakeVersionLabel();

    private static string MakeVersionLabel()
    {
        var version = typeof(AppInfo).Assembly.GetName().Version;
        return version is null ? "" : $"v{version.Major}.{version.Minor}.{version.Build}";
    }
}
