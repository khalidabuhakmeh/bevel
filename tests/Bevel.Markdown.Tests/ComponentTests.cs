using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace Bevel.Markdown.Tests;

public class ComponentTests
{
    private const string Md = "# Title\n\n## Intro\n\ntext ![i](a.png)\n\n## Intro\n\n### Deep\n\n#### Deeper\n";

    private static async Task<string> RenderAsync<T>(Dictionary<string, object?> p, Action<BevelMarkdownOptions>? cfg = null, bool register = true)
        where T : IComponent
    {
        var services = new ServiceCollection();
        services.AddLogging();
        if (register) services.AddBevelMarkdown(cfg);
        await using var sp = services.BuildServiceProvider();
        await using var renderer = new HtmlRenderer(sp, NullLoggerFactory.Instance);
        return await renderer.Dispatcher.InvokeAsync(async () =>
        {
            var output = await renderer.RenderComponentAsync<T>(ParameterView.FromDictionary(p));
            return output.ToHtmlString();
        });
    }

    [Fact]
    public async Task Content_renders_in_prose_div_with_asset_base()
    {
        var html = await RenderAsync<MarkdownContent>(new() { ["Content"] = Md, ["AssetBase"] = "/p" });
        Assert.StartsWith("<div class=\"prose\">", html);
        Assert.Contains("<h2 id=\"intro\">Intro</h2>", html);
        Assert.Contains("src=\"/p/a.png\"", html);
    }

    [Fact]
    public async Task Custom_class()
    {
        var html = await RenderAsync<MarkdownContent>(new() { ["Content"] = "x", ["Class"] = "post" });
        Assert.StartsWith("<div class=\"post\">", html);
    }

    [Fact]
    public async Task Rendered_param_is_used_without_service()
    {
        var r = new RenderedMarkdown("<p>pre</p>", [new(2, "A", "a")]);
        var html = await RenderAsync<MarkdownContent>(new() { ["Rendered"] = r, ["Content"] = "ignored" }, register: false);
        Assert.Contains("<p>pre</p>", html);
        Assert.DoesNotContain("ignored", html);
    }

    [Fact]
    public async Task Toc_hrefs_match_heading_ids()
    {
        var services = new ServiceCollection().AddBevelMarkdown().BuildServiceProvider();
        var r = services.GetRequiredService<IBevelMarkdown>().Render(Md);
        var toc = await RenderAsync<TableOfContents>(new() { ["Rendered"] = r });
        Assert.StartsWith("<nav class=\"toc\" aria-label=\"On this page\"><h2>On this page</h2><ol>", toc);
        Assert.Contains("<li class=\"toc-level-2\"><a href=\"#intro\">Intro</a></li>", toc);
        Assert.Contains("<li class=\"toc-level-2\"><a href=\"#intro-1\">Intro</a></li>", toc);
        Assert.Contains("<li class=\"toc-level-3\"><a href=\"#deep\">Deep</a></li>", toc);
        Assert.Contains("id=\"intro-1\"", r.Html);
        Assert.DoesNotContain("Deeper", toc); // level 4 > MaxLevel 3
        Assert.DoesNotContain(">Title<", toc); // level 1 < MinLevel 2
    }

    [Fact]
    public async Task Toc_levels_and_title()
    {
        var r = new RenderedMarkdown("", [new(1, "T", "t"), new(2, "A", "a"), new(4, "D", "d")]);
        var toc = await RenderAsync<TableOfContents>(new() { ["Rendered"] = r, ["MinLevel"] = 1, ["MaxLevel"] = 4, ["Title"] = "Contents" });
        Assert.Contains("toc-level-1", toc);
        Assert.Contains("toc-level-4", toc);
        Assert.Contains("<h2>Contents</h2>", toc);
    }

    [Fact]
    public async Task Toc_title_content()
    {
        var r = new RenderedMarkdown("", [new(2, "A", "a")]);
        RenderFragment tc = b => b.AddMarkupContent(0, "<i>ic</i> Hi");
        var toc = await RenderAsync<TableOfContents>(new() { ["Rendered"] = r, ["TitleContent"] = tc });
        Assert.Contains("<h2><i>ic</i> Hi</h2>", toc);
    }

    [Fact]
    public async Task Empty_toc_renders_nothing()
    {
        var r = new RenderedMarkdown("", [new(1, "T", "t")]);
        Assert.Equal("", await RenderAsync<TableOfContents>(new() { ["Rendered"] = r }));
        Assert.Equal("", await RenderAsync<TableOfContents>(new()));
    }

    [Fact]
    public async Task Cascading_toc_inside_content()
    {
        RenderFragment child = b => { b.OpenComponent<TableOfContents>(0); b.CloseComponent(); };
        var html = await RenderAsync<MarkdownContent>(new() { ["Content"] = Md, ["ChildContent"] = child });
        Assert.Contains("<a href=\"#intro\">Intro</a>", html);
        Assert.Contains("<h2 id=\"intro\">", html);
    }

    [Fact]
    public async Task Missing_service_throws_BEVELMD002()
    {
        var ex = await Assert.ThrowsAsync<BevelMarkdownException>(() =>
            RenderAsync<MarkdownContent>(new() { ["Content"] = "x" }, register: false));
        Assert.Contains("BEVELMD002", ex.Message);
        Assert.Contains("shared extension method", ex.Message);
        Assert.Equal("BEVELMD002", ex.Id);
        Assert.Contains("AddBevelMarkdown", ex.Message);
        Assert.Contains("Help: https://khalidabuhakmeh.github.io/bevel/reference/diagnostics/bevelmd002/", ex.Message);
    }

    [Fact]
    public async Task Raw_html_passes_by_default_and_is_escaped_when_disallowed()
    {
        var on = await RenderAsync<MarkdownContent>(new() { ["Content"] = "<div class=\"x\">hi</div>" });
        Assert.Contains("<div class=\"x\">hi</div>", on);
        var off = await RenderAsync<MarkdownContent>(new() { ["Content"] = "<div class=\"x\">hi</div>" }, o => o.AllowRawHtml = false);
        Assert.DoesNotContain("<div class=\"x\">", off);
        Assert.Contains("&lt;div", off);
    }
}
