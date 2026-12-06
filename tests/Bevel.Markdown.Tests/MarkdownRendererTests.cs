using Microsoft.Extensions.DependencyInjection;

namespace Bevel.Markdown.Tests;

public class MarkdownRendererTests
{
    private const string Marked = "<img data-bevel-image src=\"/a.png\" alt=\"\">";

    private static ServiceProvider Build(ResponsiveImageRenderTests.FakeImages? images)
    {
        var s = new ServiceCollection().AddBevelMarkdown();
        if (images is not null) s.AddSingleton<IBevelResponsiveImages>(images);
        return s.BuildServiceProvider();
    }

    [Fact]
    public async Task Without_an_image_service_it_equals_the_synchronous_render()
    {
        await using var sp = Build(null);
        var src = "## A\n\n![x](/a.jpg)\n\n" + Marked;
        var r = await sp.GetRequiredService<IBevelMarkdownRenderer>().RenderAsync(src, new BevelMarkdownRenderOptions { AssetBase = "/p/" }, TestContext.Current.CancellationToken);
        var expected = sp.GetRequiredService<IBevelMarkdown>().Render(src, "/p/");
        Assert.Equal(expected.Html, r.Html);
        Assert.Equal(expected.Headings, r.Headings);
    }

    [Fact]
    public async Task The_marker_pass_runs_on_the_final_html_with_the_component_sizes_and_headings_are_unchanged()
    {
        var fake = new ResponsiveImageRenderTests.FakeImages(_ => null) { Rewrite = h => h.Replace("data-bevel-image", "rewritten") };
        await using var sp = Build(fake);
        var r = await sp.GetRequiredService<IBevelMarkdownRenderer>().RenderAsync("## A\n\n" + Marked, new BevelMarkdownRenderOptions { ImageSizes = "9vw" }, TestContext.Current.CancellationToken);
        Assert.Contains("rewritten", r.Html);
        Assert.Equal("9vw", Assert.Single(fake.MarkedCalls).Sizes);
        Assert.Equal("a", Assert.Single(r.Headings).Id);
    }

    [Fact]
    public async Task Optimize_false_never_calls_the_service_and_html_without_a_marker_skips_the_pass()
    {
        var fake = new ResponsiveImageRenderTests.FakeImages();
        await using var sp = Build(fake);
        var renderer = sp.GetRequiredService<IBevelMarkdownRenderer>();
        var off = await renderer.RenderAsync("![x](/a.jpg)\n\n" + Marked, new BevelMarkdownRenderOptions { OptimizeImages = false }, TestContext.Current.CancellationToken);
        Assert.Contains(Marked, off.Html);
        await renderer.RenderAsync("![x](/a.jpg)", ct: TestContext.Current.CancellationToken);
        Assert.Empty(fake.MarkedCalls);
        Assert.Single(fake.Calls);
    }
}
