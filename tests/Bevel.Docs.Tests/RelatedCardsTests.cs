using Bevel.Docs.Data;
using Bevel.Docs.Data.Markdown;

namespace Bevel.Docs.Tests;

public sealed class RelatedCardsTests
{
    private static readonly DocsReference Reference = new(
        [
            new DiagnosticEntry("BEVEL012", "Error", "Duplicate dataset name", "s", "m", "BEVEL012: x", "f", [], "0.1"),
            new DiagnosticEntry("BEVEL013", "Error", "Missing file", "s", "m", "BEVEL013: x", "f", ["BEVEL012", "get-started/quickstart"],
                "0.1")
        ],
        []);

    private static (string Html, IReadOnlyList<DocHeading> Toc, CollectingDiagnostics D) Render(string md,
        DocPage? current = null)
    {
        var d = new CollectingDiagnostics();
        var home = current ?? Pages.Make("a/p.md", "P", md: md) with { Url = "/a/p/" };
        var other = Pages.Make("get-started/quickstart.md", "Quickstart", description: "Create a site in five minutes.") with
        {
            Url = "/get-started/quickstart/",
            Slug = "quickstart"
        };
        var pages = new List<DocPage> { home, other };
        IDocsMarkdownExtension[] exts = [new XrefExtension(), new RelatedCardsExtension()];
        var r = DocsMarkdown.Render(md, new DocsRenderContext(home, pages, d) { Reference = Reference },
            DocsMarkdown.CreatePipeline(exts), exts);
        return (r.Html, r.Headings, d);
    }

    [Fact]
    public void Related_xrefs_become_cards_with_the_target_title_and_description()
    {
        var (html, toc, d) = Render("## Related\n\n- <xref:get-started/quickstart>\n- [[BEVEL012]]\n");
        Assert.Empty(d.Items);
        Assert.Contains("<ul class=\"cards cards--related\">", html);
        Assert.Equal(2, System.Text.RegularExpressions.Regex.Matches(html, "<li class=\"card\">").Count);
        Assert.Contains("class=\"card__link\"", html);
        Assert.Contains(">Quickstart</a>", html);
        Assert.Contains("<p class=\"card__desc\">Create a site in five minutes.</p>", html);
        Assert.Contains("<p class=\"card__desc\">s</p>", html);
        Assert.DoesNotContain("<ul>", html);
        // The H2 keeps its id and stays in the TOC.
        Assert.Contains("<h2 id=\"related\">Related</h2>", html);
        Assert.Equal(["related"], toc.Select(t => t.Id));
    }

    [Fact]
    public void Next_list_uses_trailing_text_over_the_page_description()
    {
        var (html, _, d) = Render("## Next\n\n- [Install it](xref:get-started/quickstart) — Do this first.\n");
        Assert.Empty(d.Items);
        Assert.Contains("cards--related", html);
        Assert.Contains(">Install it</a>", html);
        Assert.Contains("<p class=\"card__desc\">Do this first.</p>", html);
        Assert.DoesNotContain("Create a site in five minutes.", html);
    }

    [Fact]
    public void Unresolved_xref_still_fails()
    {
        var (_, _, d) = Render("## Related\n\n- <xref:nope/missing>\n");
        Assert.Equal("DOCS033", Assert.Single(d.Items).Code);
    }

    [Fact]
    public void Prose_next_section_and_mixed_lists_are_left_alone()
    {
        var (html, _, d) = Render("## Next\n\nGo read the [quickstart](xref:get-started/quickstart).\n\n## Related\n\n- Plain text\n- [Quickstart](xref:get-started/quickstart)\n");
        Assert.Empty(d.Items);
        Assert.DoesNotContain("cards--related", html);
        Assert.Contains("<ul>", html);
        Assert.Contains("<p>Go read the", html);
    }

    [Fact]
    public void Only_exact_related_and_next_h2_headings_are_converted()
    {
        var (html, _, _) = Render("## Related links\n\n- <xref:get-started/quickstart>\n\n### Related\n\n- <xref:get-started/quickstart>\n");
        Assert.DoesNotContain("cards--related", html);
    }

    [Fact]
    public void Inline_see_links_stay_plain_links()
    {
        var (html, _, _) = Render("See <xref:get-started/quickstart> first.\n");
        Assert.Contains("<p>See <a href=\"/get-started/quickstart/\">Quickstart</a> first.</p>", html);
    }

    [Fact]
    public void Synthesized_diagnostics_related_renders_as_cards()
    {
        var page = Reference.DiagnosticPages().Single(p => p.Title == "BEVEL013");
        var (html, toc, d) = Render(page.RawMarkdown, page with { Url = "/reference/diagnostics/bevel013/" });
        Assert.Empty(d.Items);
        Assert.Contains("<ul class=\"cards cards--related\">", html);
        Assert.Contains("<p class=\"card__desc\">s</p>", html);
        Assert.Contains("<p class=\"card__desc\">Create a site in five minutes.</p>", html);
        Assert.Contains("related", toc.Select(t => t.Id));
    }
}
