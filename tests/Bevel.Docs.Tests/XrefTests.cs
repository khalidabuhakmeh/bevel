using Bevel.Docs.Data;
using Bevel.Docs.Data.Markdown;

namespace Bevel.Docs.Tests;

public sealed class XrefTests
{
    private static readonly DocsReference Reference = new(
        [new DiagnosticEntry("BEVEL012", "Error", "Duplicate dataset name", "s", "m", "BEVEL012: x", "f", [], "0.1")],
        [
            new OptionSet("BevelOptions", "BevelOptions", "Options", "/reference/options/", "",
                [new OptionEntry("PathBase", "string", "", "m", "0.1")])
        ]);

    private static (string Html, CollectingDiagnostics D) Render(string md)
    {
        var d = new CollectingDiagnostics();
        var home = Pages.Make("a/p.md", "P", md: md);
        var other = Pages.Make("get-started/quickstart.md", "Quickstart", md: "## Install the tool\n\nText\n") with
        {
            Url = "/get-started/quickstart/",
            Section = "get-started",
            Slug = "quickstart"
        };
        var custom = Pages.Make("a/custom.md", "Custom page") with { Url = "/a/custom/", Uid = "my.uid" };
        var pages = new List<DocPage> { home with { Url = "/a/p/" }, other, custom };
        var exts = new IDocsMarkdownExtension[] { new XrefExtension() };
        var result = DocsMarkdown.Render(md, new DocsRenderContext(pages[0], pages, d) { Reference = Reference },
            DocsMarkdown.CreatePipeline(exts), exts);
        return (result.Html, d);
    }

    [Fact]
    public void Diagnostic_wiki_link_resolves_to_the_code_page()
    {
        var (html, d) = Render("See [[BEVEL012]].\n");
        Assert.Empty(d.Items);
        Assert.Contains("<a href=\"/reference/diagnostics/bevel012/\">BEVEL012</a>", html);
    }

    [Fact]
    public void Autolink_and_text_forms_resolve_pages_options_and_headings()
    {
        var (html, d) =
            Render(
                "<xref:BevelOptions.PathBase> and [the tour](xref:get-started/quickstart) and <xref:my.uid> and [h](xref:get-started/quickstart#install-the-tool).\n");
        Assert.Empty(d.Items);
        Assert.Contains("<a href=\"/reference/options/#beveloptions-pathbase\">BevelOptions.PathBase</a>", html);
        Assert.Contains("<a href=\"/get-started/quickstart/\">the tour</a>", html);
        Assert.Contains("<a href=\"/a/custom/\">Custom page</a>", html);
        Assert.Contains("href=\"/get-started/quickstart/#install-the-tool\"", html);
    }

    [Fact]
    public void Unresolved_xref_is_an_error_with_line_and_nearest_matches()
    {
        var (_, d) = Render("Line one.\n\nBroken [[BEVEL999]] here.\n");
        var e = Assert.Single(d.Items);
        Assert.Equal("DOCS033", e.Code);
        Assert.Equal(3, e.Line);
        Assert.Contains("BEVEL999", e.Message);
        Assert.Contains("BEVEL012", e.Message);
    }

    [Fact]
    public void Brackets_in_code_are_left_alone()
    {
        var (html, d) = Render("Use `[[BEVEL999]]` literally.\n\n```\n[[BEVEL999]]\n```\n");
        Assert.Empty(d.Items);
        Assert.Contains("[[BEVEL999]]", html);
    }

    private static (IReadOnlyList<DocPage> Pages, CollectingDiagnostics D) Build(string linkMd)
    {
        var d = new CollectingDiagnostics();
        var items = new List<DocPage>
        {
            Pages.Make("index.md", "Home"),
            Pages.Make("a/_index.md", "A"),
            Pages.Make("a/log.md", "Log", md: "## Intro\n\n<<< @/CHANGELOG.md render\n"),
            Pages.Make("a/guide.md", "Guide",
                md:
                "## Tabs\n\n::: steps\n### Install it\nRun.\n\n### Build it\nGo.\n:::\n\n::: tabs\n== Linux\n#### Linux notes\nx\n== Mac\ny\n:::\n"),
            Pages.Make("a/links.md", "Links", md: linkMd)
        };
        var pages = DocsBuild.Build(items, null, d,
            p => p == "@/CHANGELOG.md"
                ? "# Changelog\n\n## Unreleased\n\n#### Deep heading\n\ntext\n"
                : throw new FileNotFoundException(p));
        return (pages, d);
    }

    [Fact]
    public void Xref_to_a_heading_that_only_exists_via_a_rendered_include_resolves()
    {
        var (pages, d) = Build("[x](xref:a/log#unreleased) and [y](xref:a/log#deep-heading)\n");
        Assert.DoesNotContain(d.Items, static i => i.Code == "DOCS033");
        var html = pages.Single(static p => p.Slug == "links").BodyHtml;
        Assert.Contains("href=\"/a/log/#unreleased\"", html);
        Assert.Contains("href=\"/a/log/#deep-heading\"", html);
    }

    [Fact]
    public void Xref_to_a_heading_inside_steps_resolves()
    {
        var (pages, d) = Build("[x](xref:a/guide#install-it)\n");
        Assert.DoesNotContain(d.Items, static i => i.Code == "DOCS033");
        Assert.Contains("href=\"/a/guide/#install-it\"", pages.Single(static p => p.Slug == "links").BodyHtml);
    }

    [Fact]
    public void Xref_to_a_heading_inside_tabs_resolves()
    {
        var (_, d) = Build("[x](xref:a/guide#linux-notes)\n");
        Assert.DoesNotContain(d.Items, static i => i.Code == "DOCS033");
    }

    [Fact]
    public void Missing_heading_still_errors_with_file_line_in_a_full_build()
    {
        var (_, d) = Build("Text.\n\n[x](xref:a/log#nope)\n");
        var e = Assert.Single(d.Items, static i => i.Code == "DOCS033");
        Assert.Contains("nope", e.Message);
        Assert.Equal(3, e.Line);
    }
}
