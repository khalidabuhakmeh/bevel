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
}
