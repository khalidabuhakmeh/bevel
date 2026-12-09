using Bevel.Docs.Data;
using Bevel.Docs.Data.Markdown;

namespace Bevel.Docs.Tests;

/// <summary>Every extension must work at any nesting depth: inside steps, tabs, cards, list items and quotes.</summary>
public sealed class NestingTests
{
    private static readonly DocsReference Reference = new(
        [new DiagnosticEntry("BEVEL012", "Error", "Duplicate dataset name", "s", "m", "BEVEL012: x", "f", [], "0.1")],
        []);

    private static string Read(string path) => path switch
    {
        "@/s/Program.cs" => "using System;\n// #region r\nclass A { }\n// #endregion r\n",
        "@/CHANGELOG.md" =>
            "# Changelog\n\n## Unreleased\n\n> [!NOTE]\n> In an include.\n\n```csharp\nvar x = 1;\n```\n",
        _ => throw new FileNotFoundException(path)
    };

    private static (DocsRendered R, CollectingDiagnostics D) Render(string md)
    {
        var d = new CollectingDiagnostics();
        var page = Pages.Make("a/p.md", "P", md: md) with { Url = "/a/p/" };
        var other = Pages.Make("a/other.md", "Other", md: "## Target heading\n\nx\n") with
        {
            Url = "/a/other/", Slug = "other"
        };
        var exts = DocsMarkdown.DiscoverExtensions();
        var ctx = new DocsRenderContext(page, [page, other], d, Read) { Reference = Reference };
        return (DocsMarkdown.Render(md, ctx, DocsMarkdown.CreatePipeline(exts), exts), d);
    }

    private static string Html(string md)
    {
        var (r, d) = Render(md);
        Assert.Empty(d.Items);
        Assert.DoesNotContain("[!", r.Html);
        Assert.DoesNotContain("&lt;&lt;&lt;", r.Html);
        Assert.DoesNotContain("<<<", r.Html);
        Assert.DoesNotContain(":since[", r.Html);
        Assert.DoesNotContain(":badge[", r.Html);
        Assert.DoesNotContain("[[", r.Html);
        return r.Html;
    }

    private static int Count(string html, string needle) => System.Text.RegularExpressions.Regex
        .Matches(html, System.Text.RegularExpressions.Regex.Escape(needle)).Count;

    private const string Alert = "> [!WARNING]\n> Careful with `x`.\n";

    [Theory]
    [InlineData("::: steps\n### One\nText\n\n{0}:::\n")]
    [InlineData("::: tabs\n### A\n{0}\n== B\n\nplain\n:::\n")]
    [InlineData("::: steps\n### One\n{0}:::\n")]
    [InlineData("- item\n\n  {1}")]
    [InlineData("> outer\n>\n> {1}")]
    public void Alert_renders_at_every_depth(string template)
    {
        var md = template.Contains("{1}")
            ? template.Replace("{1}", "> [!WARNING]\n  > Careful.\n").Replace("> outer\n>\n> ", "> outer\n>\n> > ")
                .Replace("  > Careful", "> Careful")
            : template.Replace("{0}", Alert);
        var (r, _) = Render(md);
        Assert.DoesNotContain("[!WARNING]", r.Html);
        Assert.Contains("alert alert--warning", r.Html);
    }

    [Fact]
    public void Alert_in_step_has_label_and_body()
    {
        var html = Html("::: steps\n### One\nText\n\n" + Alert + ":::\n");
        Assert.Contains("<li class=\"step\">", html);
        Assert.Contains("<aside class=\"alert alert--warning\" role=\"note\">", html);
        Assert.Contains("<p class=\"alert__label\">Warning</p>", html);
        Assert.Contains("Careful with <code>x</code>.", html);
        Assert.DoesNotContain("<blockquote>", html);
    }

    [Fact]
    public void Alert_in_list_item_and_in_quote()
    {
        var html = Html("- item\n\n  > [!TIP]\n  > Nested in list.\n\n> outer\n>\n> > [!NOTE]\n> > Nested in quote.\n");
        Assert.Contains("alert--tip", html);
        Assert.Contains("alert--note", html);
        Assert.Contains("<blockquote>", html);
    }

    [Fact]
    public void Alert_in_tabs_and_alert_with_code_and_list_inside_steps()
    {
        var html = Html(
            "::: tabs\n### A\n> [!NOTE]\n> In tab.\n\n== B\n\nx\n:::\n\n::: steps\n### S\n> [!IMPORTANT]\n> Do this:\n>\n> - one\n> - two\n>\n> ```bash title=\"run.sh\"\n> echo hi\n> ```\n:::\n");
        Assert.Contains("alert--note", html);
        Assert.Contains("alert--important", html);
        Assert.Contains("<li>one</li>", html);
        Assert.Contains("<span class=\"code-block__title\">run.sh</span>", html);
        Assert.Contains("<div class=\"tabs\"", html.Replace("class=\"tabs ", "class=\"tabs\" "));
    }

    [Fact]
    public void Unknown_alert_kind_nested_is_an_error()
    {
        var (_, d) = Render("::: steps\n### One\n> [!DANGER]\n> Nope.\n:::\n");
        Assert.Contains(d.Items, i => i.IsError && i.Code == "DOCS010");
    }

    [Fact]
    public void Code_block_contract_inside_steps_tabs_and_lists()
    {
        var html = Html(
            "::: steps\n### One\n```cs title=\"A.cs\" {2} showLineNumbers\na\nb\n```\n\n```diff\n- x\n+ y\n```\n:::\n\n::: tabs\n### T\n```bash title=\"t.sh\"\necho\n```\n:::\n\n- li\n\n  ```json\n  {}\n  ```\n");
        Assert.Equal(4, Count(html, "<figure class=\"code-block\""));
        Assert.Contains("data-highlight=\"2\"", html);
        Assert.Contains("data-line-numbers", html);
        Assert.Contains("code-block__title\">t.sh<", html);
    }

    [Fact]
    public void Snippet_includes_inside_steps_tabs_and_lists()
    {
        var html = Html(
            "::: steps\n### One\n<<< @/s/Program.cs#r\n:::\n\n::: tabs\n### T\n<<< @/s/Program.cs#r {1}\n:::\n\n- li\n\n  <<< @/s/Program.cs#r\n");
        Assert.Equal(3, Count(html, "<figure class=\"code-block\""));
        Assert.Contains("class A { }", html);
    }

    [Fact]
    public void Rendered_include_inside_steps_renders_its_alerts_and_code()
    {
        var html = Html("::: steps\n### One\n<<< @/CHANGELOG.md render\n:::\n");
        Assert.Contains("alert--note", html);
        Assert.Contains("code-block", html);
        Assert.Contains("In an include.", html);
    }

    [Fact]
    public void Tree_block_inside_steps_and_tabs()
    {
        var html = Html(
            "::: steps\n### One\n```tree\nsrc/\n  A.cs\n```\n:::\n\n::: tabs\n### T\n```tree\nb/\n  B.cs\n```\n:::\n");
        Assert.Contains("A.cs", html);
        Assert.Contains("B.cs", html);
        Assert.DoesNotContain("language-tree", html);
        Assert.DoesNotContain("src/\n", html);
    }

    [Fact]
    public void Badges_inside_steps_tabs_cards_lists_and_quotes()
    {
        const string md =
            "::: steps\n### One :since[0.5]\nText :badge[new]\n:::\n\n::: tabs\n### T\n:badge[experimental]\n:::\n\n::: cards\n- [A](/a/other/) - Desc :since[0.2]\n:::\n\n- li :badge[deprecated]\n\n> q :since[0.1]\n";
        using (DocsFeatures.OverrideShowSinceBadges(true))
            Assert.Equal(6, Count(Html(md), "class=\"badge badge--"));
        Assert.Equal(3, Count(Html(md), "class=\"badge badge--"));
    }

    [Fact]
    public void Xrefs_inside_steps_tabs_and_cards()
    {
        var html = Html(
            "::: steps\n### One\nSee [[BEVEL012]] and <xref:a/other> and [x](xref:a/other).\n:::\n\n::: tabs\n### T\nSee [[BEVEL012]].\n:::\n\n::: cards\n- [A](/a/other/) - See [[BEVEL012]]\n:::\n");
        Assert.DoesNotContain("xref:", html);
        Assert.Equal(3, Count(html, "BEVEL012"));
    }

    [Fact]
    public void Components_inside_containers_are_allowed_and_become_segments()
    {
        var (r, d) = Render("::: steps\n### One\n<DiagnosticTable />\n:::\n");
        Assert.Empty(d.Items);
        Assert.Contains(r.Segments!, s => s.Component == "DiagnosticTable");
        Assert.DoesNotContain("docs:component", r.Html);
        Assert.DoesNotContain("<DiagnosticTable", r.Html);
    }

    [Fact]
    public void Steps_inside_tabs_and_tabs_inside_steps()
    {
        var html = Html(
            ":::: tabs\n### A\n::: steps\n### One\nx\n:::\n\n== B\n\ny\n::::\n\n:::: steps\n### Outer\n::: tabs\n### T1\nz\n\n== T2\n\nw\n:::\n::::\n");
        Assert.Equal(2, Count(html, "<ol class=\"steps\">"));
        Assert.False(html.Length < 0, html);
        Assert.Equal(2, Count(html, "<div class=\"tabs\" data-tabs>"));
        Assert.DoesNotContain(":::", html);
    }

    [Fact]
    public void Cards_inside_tabs()
    {
        var html = Html(":::: tabs\n### A\n::: cards\n- [One](/a/other/) - First\n:::\n::::\n");
        Assert.Contains("<li class=\"card\">", html);
        Assert.DoesNotContain(":::", html);
    }
}
