using Bevel.Docs.Data.Markdown;
using Bevel.Docs.Data.Markdown.Extensions;

namespace Bevel.Docs.Tests;

public sealed class RenderedIncludeTests
{
    private const string Doc = """
                               # Changelog

                               ## Unreleased

                               ### Added

                               - See [the docs](docs/guide.md#top) and [site](/content/) and [web](https://x.dev/) and [anchor](#added).
                               - Image ![shot](img/a.png)

                               # Second H1

                               ```csharp
                               var x = 1;
                               ```
                               """;

    private static (string Html, CollectingDiagnostics Diag, List<string> Reads) R(string md,
        string path = "@/CHANGELOG.md")
    {
        var diag = new CollectingDiagnostics();
        var reads = new List<string>();
        var page = Pages.Make("a/p.md", "P", md: md);
        var ctx = new DocsRenderContext(page, [page], diag, p =>
        {
            reads.Add(p);
            return p == path ? Doc : throw new FileNotFoundException(p);
        });
        IDocsMarkdownExtension[] exts = [new SnippetIncludeExtension(), new CodeBlockExtension()];
        return (DocsMarkdown.Render(md, ctx, DocsMarkdown.CreatePipeline(exts), exts).Html, diag, reads);
    }

    [Fact]
    public void Renders_blocks_drops_first_h1_and_keeps_h2()
    {
        var (html, d, reads) = R("Intro.\n\n<<< @/CHANGELOG.md render\n");
        Assert.Empty(d.Items);
        Assert.Equal(["@/CHANGELOG.md"], reads);
        Assert.DoesNotContain("Changelog</h1>", html);
        Assert.Contains("<h2 id=\"unreleased\">Unreleased</h2>", html);
        Assert.Contains("<h3 id=\"added\">Added</h3>", html);
        Assert.Contains("<h2 id=\"second-h1\">Second H1</h2>", html);
        Assert.DoesNotContain("<h1", html);
        Assert.Contains("code-block", html);
        Assert.DoesNotContain("&lt;h2", html);
    }

    [Fact]
    public void Relative_links_and_images_point_at_github_and_others_are_kept()
    {
        var (html, _, _) = R("<<< @/CHANGELOG.md render\n");
        Assert.Contains("href=\"https://github.com/khalidabuhakmeh/bevel/blob/main/docs/guide.md#top\"", html);
        Assert.Contains("src=\"https://raw.githubusercontent.com/khalidabuhakmeh/bevel/main/img/a.png\"", html);
        Assert.Contains("href=\"/content/\"", html);
        Assert.Contains("href=\"https://x.dev/\"", html);
        Assert.Contains("href=\"#added\"", html);
    }

    [Fact]
    public void Links_resolve_against_the_included_files_directory()
    {
        Assert.Equal("https://github.com/khalidabuhakmeh/bevel/blob/main/src/a/b.md",
            SnippetIncludeExtension.RewriteUrl("../a/b.md", "src/x", false));
        Assert.Equal("../../up.md", SnippetIncludeExtension.RewriteUrl("../../up.md", "x", false));
    }

    [Fact]
    public void Missing_file_and_extra_options_are_errors()
    {
        var (_, d1, _) = R("<<< @/NOPE.md render\n");
        Assert.Equal("DOCS026", Assert.Single(d1.Items).Code);
        var (_, d2, _) = R("<<< @/CHANGELOG.md render title=\"x\"\n");
        Assert.Equal("DOCS025", Assert.Single(d2.Items).Code);
    }

    [Fact]
    public void Without_render_flag_the_file_is_still_a_code_block()
    {
        var (html, d, _) = R("<<< @/CHANGELOG.md\n");
        Assert.Empty(d.Items);
        Assert.Contains("data-lang=\"markdown\"", html);
    }
}
