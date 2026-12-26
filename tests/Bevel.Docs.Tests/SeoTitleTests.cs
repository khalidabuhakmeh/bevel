using Bevel.Docs.Data;

namespace Bevel.Docs.Tests;

public sealed class SeoTitleTests
{
    private static DocPage Page(string? seoTitle, string kind = DocKind.Page)
        => Pages.Make("a/p.md", "Quickstart") with { SeoTitle = seoTitle, Kind = kind };

    [Fact]
    public void Without_seoTitle_the_head_title_is_the_title_plus_the_site_suffix()
        => Assert.Equal("Quickstart — Bevel docs", Page(null).HeadTitle);

    [Fact]
    public void SeoTitle_replaces_the_title_and_gets_the_suffix()
    {
        var page = Page("Build a .NET static site");
        Assert.Equal("Build a .NET static site — Bevel docs", page.HeadTitle);
        Assert.Equal("Quickstart", page.Title);
    }

    [Theory]
    [InlineData("Quickstart: Build a .NET static site with Bevel")]
    [InlineData("quickstart for bevel")]
    public void SeoTitle_that_names_Bevel_is_used_as_written(string seo)
        => Assert.Equal(seo, Page(seo).HeadTitle);

    [Fact]
    public void Blank_seoTitle_is_ignored()
        => Assert.Equal("Quickstart — Bevel docs", Page("  ").HeadTitle);

    [Fact]
    public void Home_page_never_gets_the_suffix()
    {
        Assert.Equal("Home", (Pages.Make("index.md", "Home") with { Kind = DocKind.Home }).HeadTitle);
        Assert.Equal("Bevel: .NET static site generator", Page("Bevel: .NET static site generator", DocKind.Home).HeadTitle);
    }

    [Fact]
    public void Seo_head_uses_the_head_title_while_the_h1_source_keeps_the_title()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !Directory.Exists(Path.Combine(root.FullName, "docs", "Bevel.Docs"))) root = root.Parent;
        var docs = Path.Combine(root!.FullName, "docs", "Bevel.Docs", "Components");
        var head = File.ReadAllText(Path.Combine(docs, "Seo", "SeoHead.razor"));
        Assert.Contains("<title>@Title</title>", head);
        Assert.Contains("og:title\" content=\"@Title\"", head);
        Assert.Contains("twitter:title\" content=\"@Title\"", head);
        Assert.Contains("private string Title => Doc.HeadTitle;", head);
        Assert.Contains("<h1 class=\"doc-title\">@Doc.Title</h1>", File.ReadAllText(Path.Combine(docs, "DocArticle.razor")));
    }

    [Fact]
    public void All_docs_pages_have_unique_head_titles()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !Directory.Exists(Path.Combine(root.FullName, "docs", "Bevel.Docs"))) root = root.Parent;
        var docsRoot = Path.Combine(root!.FullName, "docs", "Bevel.Docs", "Data", "Docs");

        var seen = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        foreach (var file in Directory.EnumerateFiles(docsRoot, "*.md", SearchOption.AllDirectories).OrderBy(static f => f, StringComparer.Ordinal))
        {
            var rel = Path.GetRelativePath(docsRoot, file).Replace('\\', '/');
            var text = File.ReadAllText(file).Replace("\r\n", "\n");
            if (!text.StartsWith("---\n", StringComparison.Ordinal)) continue;
            var end = text.IndexOf("\n---\n", 4, StringComparison.Ordinal);
            if (end < 0) continue;
            var fm = text[4..end].Split('\n');
            string? Field(string key) => fm
                .Where(l => l.StartsWith(key + ":", StringComparison.OrdinalIgnoreCase))
                .Select(l => l[(key.Length + 1)..].Trim().Trim('"', '\''))
                .FirstOrDefault();

            var title = Field("title") ?? "";
            var seo = Field("seoTitle");
            var kind = rel.Equals("index.md", StringComparison.OrdinalIgnoreCase) ? DocKind.Home : DocKind.Page;
            var head = (Pages.Make(rel, title) with { SeoTitle = seo, Kind = kind }).HeadTitle;
            if (!seen.TryGetValue(head, out var list)) seen[head] = list = [];
            list.Add(rel);
        }

        var duplicates = seen.Where(static kv => kv.Value.Count > 1)
            .Select(static kv => $"{kv.Key}: {string.Join(", ", kv.Value)}")
            .ToList();
        Assert.Empty(duplicates);
    }
}
