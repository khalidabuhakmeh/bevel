using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace Bevel.Markdown.Tests;

[MarkdownComponent]
public sealed class RawProbe : ComponentBase
{
    [Parameter] public string Text { get; set; } = "";
    protected override void BuildRenderTree(RenderTreeBuilder b) => b.AddContent(0, $"probe:{Text}");
}

[MarkdownComponent]
public sealed class UrlProbe : ComponentBase
{
    [Parameter] public string Url { get; set; } = "";
    protected override void BuildRenderTree(RenderTreeBuilder b)
    {
        b.OpenElement(0, "a");
        b.AddAttribute(1, "href", Url);
        b.AddContent(2, "go");
        b.CloseElement();
    }
}

public class ComponentAllowRawHtmlTests
{
    // Documents behaviour: component parameter values are untrusted author input and are NOT sanitized, in either mode.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Parameters_are_not_sanitized_component_must_validate(bool allow)
    {
        await using var sp = Sp(allow);
        var html = await ContentAsync(sp, "<UrlProbe Url=\"javascript:alert(1)\" />\n");
        Assert.Contains("href=\"javascript:alert(1)\"", html);
    }

    private static ServiceProvider Sp(bool allow)
    {
        var sc = new ServiceCollection();
        sc.AddLogging();
        sc.AddBevelMarkdown(o =>
        {
            o.ScanEntryAssembly = false;
            o.ComponentAssemblies.Add(typeof(RawProbe).Assembly);
            o.AllowRawHtml = allow;
        });
        return sc.BuildServiceProvider();
    }

    private static async Task<string> ContentAsync(ServiceProvider sp, string md)
    {
        await using var renderer = new HtmlRenderer(sp, NullLoggerFactory.Instance);
        return await renderer.Dispatcher.InvokeAsync(async () =>
            (await renderer.RenderComponentAsync<MarkdownContent>(ParameterView.FromDictionary(new Dictionary<string, object?> { ["Content"] = md }))).ToHtmlString());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Registered_component_renders_in_both_modes(bool allow)
    {
        await using var sp = Sp(allow);
        using var scope = sp.CreateScope();
        var r = await scope.ServiceProvider.GetRequiredService<IBevelMarkdownRenderer>()
            .RenderAsync("hi\n\n<RawProbe Text=\"t\" />\n", ct: TestContext.Current.CancellationToken);
        Assert.Equal(2, r.Segments!.Count);
        Assert.Equal("RawProbe", r.Segments[1].Component);
        Assert.Contains("probe:t", await ContentAsync(sp, "hi\n\n<RawProbe Text=\"t\" />\n"));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Raw_div_is_kept_only_when_allowed(bool allow)
    {
        await using var sp = Sp(allow);
        var html = await ContentAsync(sp, "<div class=\"x\">hi</div>\n\n<RawProbe />\n");
        Assert.Contains("probe:", html);
        if (allow) Assert.Contains("<div class=\"x\">hi</div>", html);
        else
        {
            Assert.DoesNotContain("<div class=\"x\">", html);
            Assert.Contains("&lt;div", html); // escaped, same as without components
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Unregistered_self_closing_tag_is_BEVELMD003(bool allow)
    {
        await using var sp = Sp(allow);
        var e = Assert.Throws<BevelMarkdownException>(() => sp.GetRequiredService<IBevelMarkdown>().Render("<Nope />"));
        Assert.Equal("BEVELMD003", e.Id);
        var e2 = await Assert.ThrowsAsync<BevelMarkdownException>(() => ContentAsync(sp, "<Nope />"));
        Assert.Equal("BEVELMD003", e2.Id);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Javascript_link_next_to_component_behaves_as_without_component(bool allow)
    {
        await using var sp = Sp(allow);
        var md = "[x](javascript:alert(1))\n";
        var plain = await ContentAsync(sp, md);
        var withComponent = await ContentAsync(sp, md + "\n<RawProbe />\n");
        Assert.Contains("probe:", withComponent);
        Assert.StartsWith(plain.Replace("</div>", ""), withComponent.Replace("probe:", "probe:"));
        if (allow) Assert.Contains("javascript:", withComponent);
        else
        {
            Assert.DoesNotContain("javascript:", withComponent);
            Assert.Contains("href=\"#\"", withComponent);
        }
    }
}
