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
        DocPage? current = null, DocLink? prev = null, DocLink? next = null)
    {
        var d = new CollectingDiagnostics();
        var home = current ?? Pages.Make("a/p.md", "P", md: md) with { Url = "/a/p/", Prev = prev, Next = next };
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
        Assert.Contains("<ul class=\"link-rows\">", html);
        Assert.Equal(2, System.Text.RegularExpressions.Regex.Matches(html, "<li class=\"link-row\">").Count);
        Assert.Contains("class=\"link-row__link\"", html);
        Assert.Contains(">Quickstart</a>", html);
        Assert.Contains("<p class=\"link-row__desc\">Create a site in five minutes.</p>", html);
        Assert.Contains("<p class=\"link-row__desc\">s</p>", html);
        Assert.DoesNotContain("<ul>", html);
        Assert.DoesNotContain("card__icon", html);
        Assert.Equal(2, System.Text.RegularExpressions.Regex.Matches(html, "link-row__arrow").Count);
        // The H2 keeps its id and stays in the TOC.
        Assert.Contains("<h2 id=\"related\">Related</h2>", html);
        Assert.Equal(["related"], toc.Select(t => t.Id));
    }

    [Fact]
    public void Next_list_uses_trailing_text_over_the_page_description()
    {
        var (html, _, d) = Render("## Next\n\n- [Install it](xref:get-started/quickstart) — Do this first.\n");
        Assert.Empty(d.Items);
        Assert.Contains("link-rows", html);
        Assert.Contains(">Install it</a>", html);
        Assert.Contains("<p class=\"link-row__desc\">Do this first.</p>", html);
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
        Assert.DoesNotContain("link-rows", html);
        Assert.Contains("<ul>", html);
        Assert.Contains("<p>Go read the", html);
    }

    [Fact]
    public void Only_exact_related_and_next_h2_headings_are_converted()
    {
        var (html, _, _) = Render("## Related links\n\n- <xref:get-started/quickstart>\n\n### Related\n\n- <xref:get-started/quickstart>\n");
        Assert.DoesNotContain("link-rows", html);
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
        Assert.Contains("<ul class=\"link-rows\">", html);
        Assert.Contains("<p class=\"link-row__desc\">s</p>", html);
        Assert.Contains("<p class=\"link-row__desc\">Create a site in five minutes.</p>", html);
        Assert.Contains("related", toc.Select(t => t.Id));
    }

    [Fact]
    public void Items_matching_prev_or_next_are_dropped()
    {
        var (html, toc, _) = Render("## Related\n\n- <xref:get-started/quickstart>\n- [[BEVEL012]]\n",
            next: new DocLink("Quickstart", "/get-started/quickstart"));
        Assert.DoesNotContain(">Quickstart</a>", html);
        Assert.Contains("BEVEL012", html);
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(html, "<li class=\"link-row\">"));
        Assert.Equal(["related"], toc.Select(t => t.Id));
    }

    [Fact]
    public void Emptied_section_is_removed_with_its_heading()
    {
        var (html, toc, _) = Render("Intro.\n\n## Next\n\n- <xref:get-started/quickstart>\n",
            prev: new DocLink("Quickstart", "/get-started/quickstart/"));
        Assert.DoesNotContain("Next", html);
        Assert.DoesNotContain("link-rows", html);
        Assert.Empty(toc);
    }

    [Fact]
    public void Fragment_link_to_the_neighbor_is_not_a_duplicate()
    {
        var (html, _, _) = Render("## Related\n\n- [Part](/get-started/quickstart/#part) — More.\n",
            next: new DocLink("Quickstart", "/get-started/quickstart/"));
        Assert.Contains("link-rows", html);
        Assert.Contains("href=\"/get-started/quickstart/#part\"", html);
    }
}
