using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace Bevel.Markdown.Tests;

public class MarkdownContentProseClassTests
{
    private static async Task<string> RenderAsync(Dictionary<string, object?> p)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<ISlotGreeter, SlotGreeter>();
        services.AddBevelMarkdown(o =>
        {
            o.ScanEntryAssembly = false;
            o.ComponentAssemblies.Add(typeof(SlotProbe).Assembly);
        });
        await using var sp = services.BuildServiceProvider();
        await using var renderer = new HtmlRenderer(sp, NullLoggerFactory.Instance);
        return await renderer.Dispatcher.InvokeAsync(async () =>
            (await renderer.RenderComponentAsync<MarkdownContent>(ParameterView.FromDictionary(p))).ToHtmlString());
    }

    private const string WithComponent = "before\n\n<SlotProbe Label=\"x\" />\n\nafter\n";

    [Fact]
    public async Task Default_class_is_unchanged()
    {
        var html = await RenderAsync(new() { ["Content"] = WithComponent });
        Assert.Equal("<div class=\"prose\"><p>before</p>\n<i>x|hello-di|</i><p>after</p>\n</div>", html);
    }

    [Fact]
    public async Task Custom_class_is_unchanged()
    {
        var html = await RenderAsync(new() { ["Content"] = "x", ["Class"] = "post" });
        Assert.StartsWith("<div class=\"post\">", html);
    }

    [Fact]
    public async Task Null_class_without_prose_class_still_renders_a_div()
    {
        var html = await RenderAsync(new() { ["Content"] = "x", ["Class"] = null });
        Assert.StartsWith("<div>", html);
    }

    [Fact]
    public async Task Empty_prose_class_behaves_like_null()
    {
        var a = await RenderAsync(new() { ["Content"] = WithComponent });
        var b = await RenderAsync(new() { ["Content"] = WithComponent, ["ProseClass"] = "" });
        Assert.Equal(a, b);
    }

    [Fact]
    public async Task Prose_class_alone_has_no_outer_div_and_components_are_siblings()
    {
        var html = await RenderAsync(new() { ["Content"] = WithComponent, ["ProseClass"] = "prose" });
        Assert.StartsWith("<div class=\"prose\"><p>before</p>", html);
        Assert.Equal(2, Count(html, "<div class=\"prose\">"));
        var comp = html.IndexOf("<i>x|hello-di|</i>", StringComparison.Ordinal);
        Assert.True(comp > html.IndexOf("</div>", StringComparison.Ordinal));
        Assert.True(comp < html.LastIndexOf("<div class=\"prose\">", StringComparison.Ordinal));
        Assert.DoesNotContain("<div class=\"prose\"><i>", html);
        Assert.EndsWith("</div>", html);
    }

    [Fact]
    public async Task Whitespace_only_segments_are_skipped()
    {
        var rendered = new RenderedMarkdown("", [])
        {
            Segments = [new MarkdownSegment(Html: "\n"), new MarkdownSegment(Component: "SlotProbe", Parameters: [new("Label", "y")]), new MarkdownSegment(Html: "  \n")]
        };
        var html = await RenderAsync(new() { ["Rendered"] = rendered, ["ProseClass"] = "prose" });
        Assert.Equal("<i>y|hello-di|</i>", html);
    }

    [Fact]
    public async Task Class_and_prose_class_nest_with_component_as_direct_child()
    {
        var html = await RenderAsync(new() { ["Content"] = WithComponent, ["Class"] = "article-body", ["ProseClass"] = "prose" });
        Assert.Equal(
            "<div class=\"article-body\"><div class=\"prose\"><p>before</p>\n</div><i>x|hello-di|</i><div class=\"prose\"><p>after</p>\n</div></div>",
            html);
    }

    [Fact]
    public async Task No_components_wraps_html_once_without_outer_div()
    {
        var html = await RenderAsync(new() { ["Content"] = "hello", ["ProseClass"] = "prose" });
        Assert.Equal("<div class=\"prose\"><p>hello</p>\n</div>", html);
    }

    private static int Count(string s, string needle)
    {
        int n = 0, i = 0;
        while ((i = s.IndexOf(needle, i, StringComparison.Ordinal)) >= 0) { n++; i += needle.Length; }
        return n;
    }
}
