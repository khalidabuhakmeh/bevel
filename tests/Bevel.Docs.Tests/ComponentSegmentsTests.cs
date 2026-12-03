using Bevel.Docs.Data;
using Bevel.Docs.Data.Markdown;

namespace Bevel.Docs.Tests;

public sealed class ComponentSegmentsTests
{
    private static (DocsRendered Result, CollectingDiagnostics D) Render(string md)
    {
        var d = new CollectingDiagnostics();
        var page = Pages.Make("a/p.md", "P", md: md);
        var exts = new IDocsMarkdownExtension[] { new ComponentSegments() };
        var result = DocsMarkdown.Render(md, new DocsRenderContext(page, [page], d), DocsMarkdown.CreatePipeline(exts),
            exts);
        return (result, d);
    }

    [Fact]
    public void Block_tags_split_the_body_into_html_and_component_segments()
    {
        var (r, d) =
            Render(
                "# Title\n\n<Since Version=\"0.2\" />\n\nText\n\n<DiagnosticTable />\n\n<OptionsTable For=\"MSBuild\" />\n\n<TemplatePicker />\n\n<Screenshot Src=\"/img/a.png\" Alt=\"A\" Caption=\"Cap\" Dark=\"/img/a-dark.png\" />\n");
        Assert.Empty(d.Items);
        var comps = r.Segments!.Where(s => s.Component is not null).ToList();
        Assert.Equal(["Since", "DiagnosticTable", "OptionsTable", "TemplatePicker", "Screenshot"],
            comps.Select(c => c.Component));
        Assert.Equal("0.2", comps[0].Params!.Single().Value);
        Assert.Equal(4, comps[4].Params!.Count);
        Assert.Contains("<h1", r.Segments![0].Html);
        Assert.DoesNotContain("docs:component", r.Html);
        Assert.DoesNotContain("<Since", r.Html);
    }

    [Fact]
    public void Plain_page_is_one_html_segment()
    {
        var (r, _) = Render("Just text.\n");
        var only = Assert.Single(r.Segments!);
        Assert.Contains("Just text.", only.Html);
    }

    [Fact]
    public void Unknown_tag_lists_allowed_names_with_file_line()
    {
        var (_, d) = Render("Intro\n\n<Bogus />\n");
        var e = Assert.Single(d.Items);
        Assert.Equal("DOCS030", e.Code);
        Assert.Equal(3, e.Line);
        Assert.Contains("Allowed: Since, DiagnosticTable, OptionsTable, Screenshot, TemplatePicker, SocialCardBuilder", e.Message);
    }

    [Theory]
    [InlineData("<Since />", "missing the required parameter 'Version'")]
    [InlineData("<Since Version=\"1\" Extra=\"x\" />", "no parameter 'Extra'")]
    [InlineData("<OptionsTable For=\"Nope\" />", "must be one of")]
    [InlineData("<Since Version=1 />", "cannot read")]
    public void Bad_parameters_are_errors(string tag, string expected)
    {
        var (_, d) = Render(tag + "\n");
        var e = Assert.Single(d.Items);
        Assert.Equal("DOCS031", e.Code);
        Assert.Equal(1, e.Line);
        Assert.Contains(expected, e.Message);
    }

    [Fact]
    public void Tags_in_code_fences_and_inline_context_are_ignored()
    {
        var (r, d) = Render("```html\n<Bogus />\n```\n\nSome `<Bogus />` and text <Bogus /> inline.\n");
        Assert.Empty(d.Items);
        Assert.Single(r.Segments!);
    }

    [Fact]
    public void Registry_knows_the_components()
        => Assert.Equal("Since, DiagnosticTable, OptionsTable, Screenshot, TemplatePicker, SocialCardBuilder",
            ComponentRegistry.AllowedList);
}
