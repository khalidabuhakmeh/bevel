using System.Text.RegularExpressions;
using Bevel.Docs.Data;
using Bevel.Docs.Data.Markdown;
using Markdig;
using Markdig.Syntax;

namespace Bevel.Docs.Tests;

public sealed class MarkdownPipelineTests
{
    private static DocsRendered Render(string md)
    {
        var page = Pages.Make("a/p.md", "P", md: md);
        return DocsMarkdown.Render(md, new DocsRenderContext(page, [page], new CollectingDiagnostics()));
    }

    private static List<string> HtmlHeadingIds(string html)
        => Regex.Matches(html, "<h[1-6] id=\"([^\"]+)\"").Select(m => m.Groups[1].Value).ToList();

    [Fact]
    public void Toc_ids_equal_rendered_ids_and_only_h2_h3_are_listed()
    {
        var r = Render("# Title\n\n## One\n\n### Sub *thing*\n\n#### Deep\n\n## Two `code`\n");
        Assert.Equal([2, 3, 2], r.Headings.Select(h => h.Level));
        Assert.Equal(["one", "sub-thing", "two-code"], r.Headings.Select(h => h.Id));
        var rendered = HtmlHeadingIds(r.Html);
        foreach (var h in r.Headings) Assert.Contains(h.Id, rendered);
        Assert.Equal("Sub thing", r.Headings[1].Text);
    }

    [Fact]
    public void Duplicate_headings_get_numeric_suffixes_and_ids_are_unique()
    {
        var r = Render("## Setup\n\n## Setup\n\n### Setup\n\n## Setup 2\n");
        var ids = HtmlHeadingIds(r.Html);
        Assert.Equal(ids.Count, ids.Distinct().Count());
        Assert.Equal(["setup", "setup-2", "setup-3", "setup-2-2"], ids);
        Assert.Equal(ids, r.Headings.Select(h => h.Id));
    }

    [Fact]
    public void Pipeline_keeps_dollar_signs_and_supports_tables_and_alerts()
    {
        var r = Render("It costs $5 and $10.\n\n| a | b |\n|---|---|\n| 1 | 2 |\n\n> [!NOTE]\n> Hi\n");
        Assert.Contains("$5 and $10", r.Html);
        Assert.Contains("<table>", r.Html);
    }

    [Fact]
    public void Root_relative_links_are_left_alone()
        => Assert.Contains("href=\"/content/datasets/\"", Render("[x](/content/datasets/)").Html);

    private sealed class Marker : IDocsMarkdownExtension
    {
        public int Order => 1;

        public void Setup(MarkdownPipelineBuilder pipeline)
        {
        }

        public void Setup(MarkdownPipeline pipeline, Markdig.Renderers.IMarkdownRenderer renderer)
        {
        }

        public void Process(MarkdownDocument document, DocsRenderContext context)
            => document.Add(new HeadingBlock(null!)
            {
                Level = 2,
                Inline = new Markdig.Syntax.Inlines.ContainerInline().AppendChild(
                    new Markdig.Syntax.Inlines.LiteralInline("Added"))
            });
    }

    [Fact]
    public void Extensions_run_before_heading_ids_so_their_headings_are_included()
    {
        var page = Pages.Make("a/p.md", "P");
        var extensions = new IDocsMarkdownExtension[] { new Marker() };
        var r = DocsMarkdown.Render("## Added\n", new DocsRenderContext(page, [page], new CollectingDiagnostics()),
            DocsMarkdown.CreatePipeline(extensions), extensions);
        Assert.Equal(["added", "added-2"], r.Headings.Select(h => h.Id));
    }

    [Fact]
    public void Built_pages_carry_html_and_toc()
    {
        var pages = Pages.Build([
            Pages.Make("index.md", "Home"), Pages.Make("a/_index.md", "A"),
            Pages.Make("a/p.md", "P", md: "## Hi\n\ntext")
        ]);
        var p = pages.Single(x => x.SourcePath == "a/p.md");
        Assert.Contains("<h2 id=\"hi\">", p.BodyHtml);
        Assert.Equal("hi", Assert.Single(p.Toc!).Id);
    }
}
