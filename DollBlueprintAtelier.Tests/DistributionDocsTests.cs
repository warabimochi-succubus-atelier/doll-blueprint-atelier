using System.IO;
using System.Text.RegularExpressions;

namespace DollBlueprintAtelier.Tests;

/// <summary>
/// The release zip (.github/workflows/release.yml) carries the documents in the same places as the repository, with
/// docs/README_DIST.md as README.md, so the links between them work offline after unzipping. A relative link to a
/// file the zip does not have would be broken for the users. Follows DistributionDocsTests of doll-iris-atelier.
/// </summary>
public class DistributionDocsTests
{
    /// <summary>Path in the zip → path in the repository.</summary>
    private static readonly (string Zip, string Repo)[] ZipDocuments =
    [
        ("README.md", "docs/README_DIST.md"),
        ("USER_MANUAL.md", "USER_MANUAL.md"),
        ("NOTICE.md", "NOTICE.md"),
        ("LICENSE", "LICENSE"),
    ];

    private static readonly Regex Link = new(@"\]\(([^)\s]+)\)", RegexOptions.Compiled);

    [Fact]
    public void Relative_links_point_to_files_in_the_zip()
    {
        string root = SheetTests.FindRepoRoot();
        var inZip = ZipDocuments.Select(d => d.Zip).ToHashSet(StringComparer.Ordinal);
        var broken = new List<string>();

        foreach (var (zip, repo) in ZipDocuments.Where(d => d.Zip.EndsWith(".md", StringComparison.Ordinal)))
        {
            string text = File.ReadAllText(Path.Combine(root, repo));
            foreach (Match m in Link.Matches(text))
            {
                string target = m.Groups[1].Value;
                if (target.StartsWith('#') || target.Contains("://", StringComparison.Ordinal)
                    || target.StartsWith("mailto:", StringComparison.Ordinal))
                    continue;
                int hash = target.IndexOf('#');
                if (hash >= 0) target = target[..hash];

                // Resolve against the document's folder in the zip
                string folder = Path.GetDirectoryName(zip)!.Replace('\\', '/');
                var parts = new List<string>(folder.Length == 0 ? [] : folder.Split('/'));
                foreach (string part in target.Split('/'))
                {
                    if (part == "..") { if (parts.Count > 0) parts.RemoveAt(parts.Count - 1); }
                    else if (part != ".") parts.Add(part);
                }
                string resolved = string.Join('/', parts);
                if (!inZip.Contains(resolved))
                    broken.Add($"{repo}: ({m.Groups[1].Value}) → {resolved}");
            }
        }

        Assert.True(broken.Count == 0, "zip に入っていないファイルへのリンク:\n" + string.Join("\n", broken));
    }

    [Fact]
    public void Zip_carries_the_documents()
    {
        string yml = File.ReadAllText(Path.Combine(SheetTests.FindRepoRoot(), ".github", "workflows", "release.yml"));
        Assert.Contains("Copy-Item LICENSE, NOTICE.md, USER_MANUAL.md \"dist/$env:PACKAGE\"", yml);
        Assert.Contains("Copy-Item docs/README_DIST.md \"dist/$env:PACKAGE/README.md\"", yml);
    }

    /// <summary>The 「バージョン情報」 dialog opens these next to the exe, so the zip must have them under these names.</summary>
    [Fact]
    public void About_dialog_opens_documents_the_zip_has()
    {
        var inZip = ZipDocuments.Select(d => d.Zip).ToHashSet(StringComparer.Ordinal);
        Assert.Contains(AppInfo.ManualFile, inZip);
        Assert.Contains(AppInfo.LicenseFile, inZip);
    }

    /// <summary>NOTICE.md names the files the MIT License leaves out: each must still be in the repository.</summary>
    [Fact]
    public void Notice_lists_files_that_exist()
    {
        string root = SheetTests.FindRepoRoot();
        string notice = File.ReadAllText(Path.Combine(root, "NOTICE.md"));
        var paths = Regex.Matches(notice, @"`([^`]+\.(?:png|ico|jpg|webp))`").Select(m => m.Groups[1].Value).ToList();
        Assert.NotEmpty(paths);
        Assert.All(paths, p => Assert.True(File.Exists(Path.Combine(root, p)), p));
    }

    /// <summary>
    /// The title bar and 「バージョン情報」 show &lt;Version&gt; as it is, so a pre-release tag (v0.2.0-beta) and its
    /// <c>Version</c> show the same suffix the release has (the release workflow checks the tag matches it).
    /// </summary>
    [Fact]
    public void Version_label_is_the_version_in_the_project()
    {
        string csproj = File.ReadAllText(Path.Combine(SheetTests.FindRepoRoot(), "DollBlueprintAtelier", "DollBlueprintAtelier.csproj"));
        string version = Regex.Match(csproj, @"<Version>([^<]+)</Version>").Groups[1].Value;
        Assert.NotEmpty(version);
        Assert.Equal("v" + version, AppInfo.VersionLabel);
    }

    /// <summary>The GitHub links in the documents and in 「バージョン情報」 go to the same repository.</summary>
    [Fact]
    public void Github_links_point_to_the_repository()
    {
        string root = SheetTests.FindRepoRoot();
        foreach (string doc in new[] { "docs/README_DIST.md", "USER_MANUAL.md" })
        {
            var links = Regex.Matches(File.ReadAllText(Path.Combine(root, doc)), @"https://github\.com/[^\s)>]+")
                .Select(m => m.Value).ToList();
            Assert.NotEmpty(links);
            Assert.All(links, url => Assert.StartsWith(AppInfo.RepositoryUrl, url));
        }
        Assert.StartsWith(AppInfo.RepositoryUrl + "/", AppInfo.IssuesUrl);
        Assert.Equal(AppInfo.RepositoryUrl + "/blob/main/USER_MANUAL.md", AppInfo.DocumentUrl(AppInfo.ManualFile));
    }
}
