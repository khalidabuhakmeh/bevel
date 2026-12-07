using Bevel.Markdown.Internal;
using Markdig;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.Extensions.DependencyInjection;

namespace Bevel.Markdown.Tests;

[MarkdownComponent]
public sealed class RcNote : ComponentBase
{
    [Parameter, EditorRequired] public string Kind { get; set; } = "";
    [Parameter] public int Count { get; set; }
    protected override void BuildRenderTree(RenderTreeBuilder b) => b.AddContent(0, $"note:{Kind}:{Count}");
}

public class ComponentRenderTests
{
    private static BevelMarkdown With(Action<BevelMarkdownOptions>? configure = null, params Type[] components)
    {
        var o = new BevelMarkdownOptions { ScanEntryAssembly = false };
        o.ComponentAssemblies.Add(typeof(RcNote).Assembly);
        configure?.Invoke(o);
        return new BevelMarkdown(o, new ComponentRegistry(o, _ => components));
    }

    private static BevelMarkdown Registered(Action<BevelMarkdownOptions>? configure = null) => With(configure, typeof(RcNote));

    private sealed class Rewriter : IBevelResponsiveImages
    {
        public ValueTask<BevelResponsiveImage?> PrepareAsync(BevelResponsiveImageRequest request, CancellationToken ct) => ValueTask.FromResult<BevelResponsiveImage?>(null);
        public ValueTask<string> RewriteMarkedHtmlAsync(string html, string? sizes, CancellationToken ct) => ValueTask.FromResult(html.Replace("data-bevel-image", "REWRITTEN"));
    }

    [Fact]
    public async Task Bad_tag_error_carries_source_and_file_line()
    {
        var md = Registered();
        var src = "one\n\n<RcNote Kind=\"a\" Bogus=\"b\" />\n";
        var ex = await Assert.ThrowsAsync<BevelMarkdownException>(async () =>
            await md.RenderAsync(src, null, null, null, TestContext.Current.CancellationToken, "Data/Posts/a.md", 6));
        Assert.Equal("BEVELMD005", ex.Id);
        Assert.StartsWith("Data/Posts/a.md(9,1): error BEVELMD005:", ex.Message);
        Assert.Equal(9, ex.Line);
        Assert.Equal("Data/Posts/a.md", ex.SourceName);
    }

    [Fact]
    public async Task Renderer_service_passes_source_options()
    {
        var sp = new ServiceCollection().AddBevelMarkdown(o =>
        {
            o.ScanEntryAssembly = false;
            o.ComponentTags = MarkdownComponentTags.Always;
        }).BuildServiceProvider();
        using var scope = sp.CreateScope();
        // Always + empty registry: no binding, no error.
        var r = await scope.ServiceProvider.GetRequiredService<IBevelMarkdownRenderer>()
            .RenderAsync("<Nope A=\"1\" />", new BevelMarkdownRenderOptions { SourceName = "x.md", LineOffset = 2 }, TestContext.Current.CancellationToken);
        Assert.Equal("Nope", Assert.Single(r.Segments!).Component);
    }

    [Fact]
    public void Without_source_the_message_names_the_body_line()
    {
        var ex = Assert.Throws<BevelMarkdownException>(() => Registered().Render("one\n\n<RcNote Kind=\"a\" Bogus=\"b\" />\n"));
        Assert.Contains("line 3 of the Markdown body", ex.Message);
        Assert.Equal(3, ex.Line);
        Assert.Null(ex.SourceName);
    }

    [Fact]
    public void Parse_problem_throws_first_with_offset()
    {
        var ex = Assert.Throws<BevelMarkdownException>(() => Registered().Render("<RcNote Kind=a />\n"));
        Assert.Equal("BEVELMD005", ex.Id);
        var open = Assert.Throws<BevelMarkdownException>(() => Registered().Render("x\n\n<RcNote Kind=\"a\">\n"));
        Assert.Equal("BEVELMD004", open.Id);
        Assert.Equal(3, open.Line);
    }

    [Fact]
    public void Unknown_name_with_a_registry_is_BEVELMD003()
    {
        var ex = Assert.Throws<BevelMarkdownException>(() => Registered().Render("<Nope />\n"));
        Assert.Equal("BEVELMD003", ex.Id);
    }

    [Theory]
    [InlineData("<RcNote />", "missing required parameter 'Kind'")]
    [InlineData("<RcNote Kind=\"a\" Kind=\"b\" />", "more than once")]
    [InlineData("<RcNote Kind=\"a\" Bogus=\"b\" />", "no parameter 'Bogus'")]
    [InlineData("<RcNote Kind=\"a\" Count=\"x\" />", "is not a valid")]
    [InlineData("<RcNote Kind=a />", "cannot read")]
    public void Bad_tags_are_BEVELMD005_with_helpful_messages(string tag, string expected)
    {
        var e = Assert.Throws<BevelMarkdownException>(() => Registered().Render(tag));
        Assert.Equal("BEVELMD005", e.Id);
        Assert.Contains(expected, e.Message);
    }

    [Fact]
    public void Code_fence_inline_and_lowercase_html_are_untouched()
    {
        var md = "```html\n<RcNote Kind=\"x\" />\n```\n\ntext `<RcNote Kind=\"x\" />` end\n\n<div>hi</div>\n";
        var r = Registered().Render(md);
        Assert.Null(r.Segments);
        Assert.Contains("&lt;RcNote", r.Html);
        Assert.Contains("<div>hi</div>", r.Html);
    }

    [Fact]
    public void Valid_component_gives_segments_and_markerless_html()
    {
        var r = Registered().Render("before\n\n<RcNote Kind=\"k\" Count=\"2\" />\n\nafter\n");
        Assert.Equal(3, r.Segments!.Count);
        Assert.Equal("RcNote", r.Segments[1].Component);
        Assert.Equal("Count", r.Segments[1].Parameters![1].Name);
        Assert.Contains("before", r.Segments[0].Html);
        Assert.Contains("after", r.Segments[2].Html);
        Assert.DoesNotContain("bevelmd", r.Html);
        Assert.DoesNotContain("RcNote", r.Html);
        Assert.Equal(r.Html, r.Segments[0].Html + r.Segments[2].Html);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Always_with_empty_registry_defers_binding(bool allowHtml)
    {
        var md = With(o => { o.ComponentTags = MarkdownComponentTags.Always; o.AllowRawHtml = allowHtml; });
        var r = md.Render("a\n\n<Whatever Anything=\"1\" Other=\"x\" />\n\nb\n");
        var c = r.Segments![1];
        Assert.Equal("Whatever", c.Component);
        Assert.Equal(["Anything", "Other"], c.Parameters!.Select(p => p.Name));
        Assert.Equal("1", c.Parameters![0].Value);
    }

    [Fact]
    public void Excerpt_plain_text_headings_and_word_count_never_throw_on_a_bad_tag()
    {
        var md = Registered();
        var src = "Intro text.\n\n<RcNote Bogus=\"x\" />\n\n<Nope />\n\n<RcNote Kind=\"a\">\n\n# Title\n";
        Assert.Equal("Intro text.", md.Excerpt(src));
        Assert.DoesNotContain("RcNote", md.PlainText(src));
        Assert.Equal("Title", Assert.Single(md.Headings(src)).Text);
        Assert.True(md.WordCount(src) > 0);
    }

    [Fact]
    public void Auto_with_empty_registry_is_identical_to_a_pipeline_without_the_extension()
    {
        var md = With();
        Assert.DoesNotContain(md.Pipeline.Extensions, static e => e is ComponentExtension);
        var plain = new MarkdownPipelineBuilder().UseAdvancedExtensions()
            .UseAutoIdentifiers(Markdig.Extensions.AutoIdentifiers.AutoIdentifierOptions.GitHub).Build();
        var src = "# Hi\n\n<Foo Bar=\"1\" />\n\n<div>x</div>\n\n- a\n- b\n\n```\n<Foo />\n```\n";
        var r = md.Render(src);
        Assert.Equal(Markdig.Markdown.ToHtml(src, plain), r.Html);
        Assert.Null(r.Segments);
    }

    [Fact]
    public void Off_never_adds_the_extension_even_with_components()
    {
        var md = Registered(o => o.ComponentTags = MarkdownComponentTags.Off);
        Assert.DoesNotContain(md.Pipeline.Extensions, static e => e is ComponentExtension);
        Assert.Null(md.Render("<RcNote Kind=\"a\" />\n").Segments);
    }

    [Fact]
    public async Task Marker_survives_the_image_rewrite_and_split_runs_after()
    {
        var r = await Registered().RenderAsync(
            "<img data-bevel-image src=\"a.png\">\n\n<RcNote Kind=\"k\" />\n\n![x](b.png)\n", null, new Rewriter(), null, TestContext.Current.CancellationToken);
        Assert.Equal(3, r.Segments!.Count);
        Assert.Contains("REWRITTEN", r.Segments[0].Html);
        Assert.Equal("RcNote", r.Segments[1].Component);
        Assert.DoesNotContain("bevelmd", r.Html);
    }

    [Fact]
    public void Split_consumes_all_CR_LF_and_ignores_a_foreign_nonce()
    {
        var md = Registered();
        var doc = Markdig.Markdown.Parse("<RcNote Kind=\"k\" />\n", md.Pipeline);
        var nonce = ComponentExtension.NonceOf(doc);
        var html = $"<p>a</p>\r\n<!--bevelmd:{nonce}:0-->\r\n\n\r<p>b</p>\n<!--bevelmd:FFFF:0-->\n";
        var (clean, segments) = MarkdownComponents.Split(doc, html);
        Assert.Equal(3, segments!.Count);
        Assert.Equal("<p>a</p>\r\n", segments[0].Html);
        Assert.Equal("<p>b</p>\n<!--bevelmd:FFFF:0-->\n", segments[2].Html);
        Assert.Equal("<p>a</p>\r\n<p>b</p>\n<!--bevelmd:FFFF:0-->\n", clean);
        Assert.Null(MarkdownComponents.Split(doc, "<!--bevelmd:FFFF:0-->").Segments);
    }

    [Fact]
    public void Problems_and_Split_work_on_a_custom_pipeline_with_user_configuration()
    {
        var services = new ServiceCollection().AddBevelMarkdown(o =>
        {
            o.ScanEntryAssembly = false;
            o.ComponentTags = MarkdownComponentTags.Always;
            o.Pipeline(b => b.UseYamlFrontMatter());
        }).BuildServiceProvider();
        var pipeline = services.GetRequiredService<IBevelMarkdown>().Pipeline;
        var doc = Markdig.Markdown.Parse("---\na: b\n---\n\n<Since V=a />\n\n<Since V=\"1\" />\n", pipeline);
        var problem = Assert.Single(MarkdownComponents.Problems(doc));
        Assert.Equal("BEVELMD005", problem.Id);
        Assert.Equal(5, problem.Line);
        var (_, segments) = MarkdownComponents.Split(doc, doc.ToHtml(pipeline));
        Assert.Equal(2, segments!.Count(s => s.Component is not null));
    }

    [Fact]
    public void Cached_documents_do_not_share_state_with_Render()
    {
        var md = Registered();
        var src = "<RcNote Kind=\"k\" />\n";
        var first = md.Render(src);
        var second = md.Render(src);
        Assert.Equal(first.Segments!.Count, second.Segments!.Count);
        Assert.Equal("", md.Excerpt(src));
        Assert.Single(md.Render(src).Segments!, static s => s.Component is not null);
    }
}
