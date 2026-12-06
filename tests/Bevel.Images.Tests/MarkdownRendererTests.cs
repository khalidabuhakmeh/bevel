using Bevel.Images.Internal;
using Bevel.Markdown;
using Microsoft.Extensions.DependencyInjection;

namespace Bevel.Images.Tests;

/// <summary>The scoped <see cref="IBevelMarkdownRenderer"/> with a real Bevel.Images: final HTML, option gating and scope failures.</summary>
public sealed class MarkdownRendererTests
{
    private static readonly CancellationToken Ct = TestContext.Current.CancellationToken;
    private const string Marked = "<img data-bevel-image src=\"/pics/light.jpg\" alt=\"m\">";

    [Fact]
    public async Task Markdown_image_and_marked_html_image_both_become_pictures()
    {
        await using var host = new ImageTestHost();
        var r = await host.Renderer.RenderAsync("# T\n\n![a](/pics/light.jpg)\n\n" + Marked + "\n", ct: Ct);
        Assert.Equal(2, System.Text.RegularExpressions.Regex.Matches(r.Html, "<picture>").Count);
        Assert.DoesNotContain("data-bevel-image", r.Html);
        Assert.Equal("t", Assert.Single(r.Headings).Id);
        Assert.NotEmpty(host.Provider.GetRequiredService<ImageRequirementCollector>().Snapshot());
    }

    [Fact]
    public async Task Marked_html_image_is_left_as_written_when_the_option_is_off()
    {
        await using var host = new ImageTestHost(configure: o => o.ProcessMarkedHtmlImages = false);
        var r = await host.Renderer.RenderAsync("![a](/pics/light.jpg)\n\n" + Marked + "\n", ct: Ct);
        Assert.Contains(Marked, r.Html);
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(r.Html, "<picture>"));
    }

    [Fact]
    public async Task Optimize_false_equals_the_synchronous_render()
    {
        await using var host = new ImageTestHost();
        var md = host.Provider.GetRequiredService<IBevelMarkdown>();
        var src = "![a](/pics/light.jpg)\n\n" + Marked + "\n";
        var r = await host.Renderer.RenderAsync(src, new BevelMarkdownRenderOptions { OptimizeImages = false }, Ct);
        Assert.Equal(md.Render(src).Html, r.Html);
        Assert.Empty(host.Provider.GetRequiredService<ImageRequirementCollector>().Snapshot());
    }

    [Fact]
    public async Task Without_Bevel_Images_it_just_renders()
    {
        await using var host = new ImageTestHost(withImages: false);
        var src = "![a](/pics/light.jpg)\n\n" + Marked + "\n";
        var r = await host.Renderer.RenderAsync(src, ct: Ct);
        Assert.Equal(host.Provider.GetRequiredService<IBevelMarkdown>().Render(src).Html, r.Html);
        Assert.Equal(string.Empty, (await host.Renderer.RenderAsync(null, ct: Ct)).Html);
    }

    [Fact]
    public async Task Without_a_run_it_throws_instead_of_recording_variants_nothing_exports()
    {
        await using var host = new ImageTestHost(withRun: false);
        await Assert.ThrowsAsync<InvalidOperationException>(async () =>
            await host.Renderer.RenderAsync("![a](/pics/light.jpg)", ct: Ct));
        await Assert.ThrowsAsync<InvalidOperationException>(async () =>
            await host.Renderer.RenderAsync(Marked, ct: Ct));
        Assert.Empty(host.Provider.GetRequiredService<ImageRequirementCollector>().Snapshot());
        Assert.Equal("<p>plain</p>\n", (await host.Renderer.RenderAsync("plain", ct: Ct)).Html);
    }
}
