using Bevel.Docs.Data.Markdown;
using Bevel.Docs.Data.Markdown.Extensions;

namespace Bevel.Docs.Tests;

public sealed class CodeBlockTests
{
    internal static (string Html, CollectingDiagnostics Diag) Render(string md, Func<string, string>? read = null)
    {
        var diag = new CollectingDiagnostics();
        var page = Pages.Make("a/p.md", "P", md: md);
        var ctx = new DocsRenderContext(page, [page], diag, read);
        IDocsMarkdownExtension[] exts = [new SnippetIncludeExtension(), new CodeBlockExtension()];
        return (DocsMarkdown.Render(md, ctx, DocsMarkdown.CreatePipeline(exts), exts).Html, diag);
    }

    [Fact]
    public void Title_range_and_line_numbers_are_emitted_and_code_is_escaped()
    {
        var (html, d) = Render("```cs title=\"Program.cs\" {3-5,8} showLineNumbers\n1<a>\n2\n3\n4\n5\n6\n7\n8\n```\n");
        Assert.Empty(d.Items);
        Assert.Contains("<figure class=\"code-block\" data-lang=\"csharp\">", html);
        Assert.Contains("<span class=\"code-block__title\">Program.cs</span>", html);
        Assert.Contains("<span class=\"code-block__lang\">csharp</span>", html);
        Assert.Contains("data-line-numbers", html);
        Assert.Contains("data-highlight=\"3-5,8\"", html);
        Assert.Contains("class=\"language-csharp\">1&lt;a&gt;\n2", html);
    }

    private const string Eight = "1\n2\n3\n4\n5\n6\n7\n8\n";

    [Theory]
    [InlineData("{5}", "5")]
    [InlineData("{5-7}", "5-7")]
    [InlineData("{1-2,5-7}", "1-2,5-7")]
    [InlineData("{1,5,7}", "1,5,7")]
    [InlineData("{5-7,1-2}", "1-2,5-7")]
    [InlineData("{1-2,3}", "1-3")]
    [InlineData("{3,4,5}", "3-5")]
    [InlineData("{2-5,4-6}", "2-6")]
    public void Highlight_ranges_are_normalized_into_runs(string option, string expected)
    {
        var (html, d) = Render($"```csharp {option}\n{Eight}```\n");
        Assert.Empty(d.Items);
        Assert.Contains($"data-highlight=\"{expected}\"", html);
    }

    [Fact]
    public void Highlighting_does_not_change_the_copied_code()
    {
        var plain = Render($"```csharp\n{Eight}```\n").Html;
        var marked = Render($"```csharp {{5-7}}\n{Eight}```\n").Html;
        const string code = "<code class=\"language-csharp\">1\n2\n3\n4\n5\n6\n7\n8</code>";
        Assert.Contains(code, plain);
        Assert.Contains(code, marked);
    }

    [Fact]
    public void Page_script_and_styles_draw_one_block_per_run()
    {
        var wwwroot = Path.Combine(DocsRoot(), "wwwroot");
        var js = File.ReadAllText(Path.Combine(wwwroot, "js", "code-blocks.js"));
        var css = File.ReadAllText(Path.Combine(wwwroot, "css", "code-theme.css"));
        Assert.Contains("is-hl-start", js);
        Assert.Contains("is-hl-end", js);
        Assert.Contains(".code-block__row.is-hl-start {", css);
        Assert.Contains(".code-block__row.is-hl-end {", css);
        // The base highlight rule carries the tint only: no rules between the rows of a run.
        var rule = css[css.IndexOf(".code-block__row.is-hl {", StringComparison.Ordinal)..];
        rule = rule[..rule.IndexOf('}')];
        Assert.DoesNotContain("box-shadow", rule);
    }

    private static string DocsRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !Directory.Exists(Path.Combine(dir.FullName, "docs", "Bevel.Docs"))) dir = dir.Parent;
        return Path.Combine(dir?.FullName ?? throw new InvalidOperationException("Repo root not found."), "docs", "Bevel.Docs");
    }

    [Theory]
    [InlineData("yml", "yaml")]
    [InlineData("sh", "bash")]
    [InlineData("csproj", "xml")]
    [InlineData("cshtml", "razor")]
    public void Aliases(string alias, string expected)
        => Assert.Contains($"data-lang=\"{expected}\"", Render($"```{alias}\nx\n```\n").Html);

    [Fact]
    public void Plain_block_has_no_optional_attributes()
    {
        var html = Render("```json\n{}\n```\n").Html;
        Assert.DoesNotContain("data-line-numbers", html);
        Assert.DoesNotContain("code-block__title", html);
        Assert.DoesNotContain("data-highlight", html);
    }

    [Fact]
    public void Diff_markers_are_stripped_and_lines_recorded()
    {
        var (html, d) = Render("```csharp diff\n  keep\n- old\n+ new\n\n+ new2\n```\n");
        Assert.Empty(d.Items);
        Assert.Contains("data-diff-added=\"3,5\"", html);
        Assert.Contains("data-diff-removed=\"2\"", html);
        Assert.Contains(">keep\nold\nnew\n\nnew2</code>", html);
    }

    [Fact]
    public void Diff_line_without_marker_is_an_error()
    {
        var (_, d) = Render("```csharp diff\n  ok\nbad\n```\n");
        Assert.Contains(d.Items, i => i is { IsError: true, Code: "DOCS021" });
    }

    [Theory]
    [InlineData("{0}")]
    [InlineData("{5-3}")]
    [InlineData("{9}")]
    [InlineData("{3-}")]
    public void Bad_ranges_are_errors(string range)
        => Assert.Contains(Render($"```csharp {range}\na\nb\nc\n```\n").Diag.Items,
            i => i is { IsError: true, Code: "DOCS020" });

    [Fact]
    public void Tree_blocks_are_left_alone()
        => Assert.DoesNotContain("code-block", Render("```tree\nsrc/\n```\n").Html);
}
