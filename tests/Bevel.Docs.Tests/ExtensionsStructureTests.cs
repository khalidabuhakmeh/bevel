namespace Bevel.Docs.Tests;

/// <summary>One extension = one group: see "One extension = one group" in CONTRIBUTING-DOCS.md.</summary>
public sealed class ExtensionsStructureTests
{
    private static readonly string[] NotExtensions = ["Bevel", "Bevel.Prebuild", "Bevel.Templates"];

    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Bevel.slnx"))) dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("Repo root not found.");
    }

    private const int MaxSubpages = 6;

    private static string[] PackageSlugs(string src)
        => Directory.GetDirectories(src)
            .Select(Path.GetFileName)
            .Where(n => n is not null && n.StartsWith("Bevel", StringComparison.Ordinal) &&
                        !NotExtensions.Contains(n) &&
                        File.Exists(Path.Combine(src, n, n + ".csproj")))
            .Select(n => n!.Replace('.', '-').ToLowerInvariant())
            .ToArray();

    /// <summary>Returns every rule violation under a docs root, given the extension package slugs.</summary>
    public static List<string> Check(string docsRoot, string[] slugs)
    {
        var errors = new List<string>();
        var ext = Path.Combine(docsRoot, "extensions");
        var owners = new Dictionary<string, string>();
        foreach (var entry in Directory.GetFileSystemEntries(ext).OrderBy(e => e, StringComparer.Ordinal))
        {
            var name = Path.GetFileName(entry);
            if (name == "_index.md") continue;
            var stem = Directory.Exists(entry) ? name : Path.GetFileNameWithoutExtension(name);
            if (!slugs.Contains(stem))
                errors.Add($"extensions/{name} is not a package slug; make it a subpage of its package folder.");
            else if (!owners.TryAdd(stem, name))
                errors.Add($"extensions/{name} and extensions/{owners[stem]} both claim '{stem}'; use one.");
            else if (Directory.Exists(entry))
                CheckGroup(entry, stem, errors);
        }
        foreach (var file in Directory.EnumerateFiles(docsRoot, "*.md", SearchOption.AllDirectories))
        {
            var rel = Path.GetRelativePath(docsRoot, file).Replace('\\', '/');
            if (rel.StartsWith("extensions/", StringComparison.Ordinal)) continue;
            var parts = rel[..^3].Split('/');
            if (parts.Any(p => slugs.Any(s => p.StartsWith(s, StringComparison.Ordinal))))
                errors.Add($"{rel} looks like an extension page outside extensions/.");
        }
        return errors;
    }

    private static void CheckGroup(string dir, string slug, List<string> errors)
    {
        var name = Path.GetFileName(dir);
        var index = Path.Combine(dir, "_index.md");
        if (!File.Exists(index)) { errors.Add($"extensions/{name}/ has no _index.md."); return; }
        var expected = slug.Replace("-", ".");
        var title = File.ReadLines(index).Take(10)
            .Select(l => l.StartsWith("title:", StringComparison.Ordinal) ? l[6..].Trim().Trim('"') : null)
            .FirstOrDefault(l => l is not null);
        if (!string.Equals(title, expected, StringComparison.OrdinalIgnoreCase))
            errors.Add($"extensions/{name}/_index.md title is '{title}'; use the package name '{expected}'.");
        var subpages = Directory.EnumerateFiles(dir, "*.md", SearchOption.AllDirectories)
            .Count(f => Path.GetFileName(f) != "_index.md");
        if (subpages > MaxSubpages)
            errors.Add($"extensions/{name}/ has {subpages} subpages; merge them into at most {MaxSubpages}.");
    }

    [Fact]
    public void Docs_follow_one_extension_one_group()
    {
        var root = RepoRoot();
        var slugs = PackageSlugs(Path.Combine(root, "src"));
        Assert.Contains("bevel-socialcards", slugs);
        Assert.DoesNotContain("bevel", slugs);
        Assert.Empty(Check(Path.Combine(root, "docs", "Bevel.Docs", "Data", "Docs"), slugs));
    }

    [Fact]
    public void Sprawl_is_reported()
    {
        var root = Path.Combine(Path.GetTempPath(), "bevel-ext-" + Guid.NewGuid().ToString("N"));
        try
        {
            foreach (var f in new[]
            {
                "extensions/_index.md", "extensions/bevel-foo.md", "extensions/bevel-foo-styles.md",
                "extensions/bevel-bar/_index.md", "extensions/bevel-bar.md", "recipes/bevel-foo-blog.md",
                "extensions/bevel-baz/_index.md", "extensions/bevel-baz/a.md", "extensions/bevel-baz/b.md",
                "extensions/bevel-baz/c.md", "extensions/bevel-baz/d.md", "extensions/bevel-baz/e.md",
                "extensions/bevel-baz/f.md", "extensions/bevel-baz/g.md",
            })
            {
                var p = Path.Combine(root, f);
                Directory.CreateDirectory(Path.GetDirectoryName(p)!);
                File.WriteAllText(p, "x");
            }
            var errors = Check(root, ["bevel-foo", "bevel-bar", "bevel-baz"]);
            Assert.Equal(6, errors.Count);
            Assert.Contains(errors, e => e.Contains("bevel-baz/_index.md title is"));
            Assert.Contains(errors, e => e.Contains("bevel-baz/ has 7 subpages"));
            Assert.Contains(errors, e => e.Contains("bevel-foo-styles.md is not a package slug"));
            Assert.Contains(errors, e => e.Contains("both claim 'bevel-bar'"));
            Assert.Contains(errors, e => e.Contains("recipes/bevel-foo-blog.md"));
        }
        finally { Directory.Delete(root, true); }
    }
}
