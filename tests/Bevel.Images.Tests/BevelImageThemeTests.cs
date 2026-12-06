using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace Bevel.Images.Tests;

/// <summary>Light and dark pairs through <c>&lt;BevelImage DarkSrc Theme&gt;</c>: both modes, passthrough dark, PathBase, no regressions.</summary>
public sealed class BevelImageThemeTests
{
    private static async Task<string> Render(ImageTestHost host, Dictionary<string, object?> p)
    {
        await using var r = new HtmlRenderer(host.Provider, NullLoggerFactory.Instance);
        return await r.Dispatcher.InvokeAsync(async () =>
            (await r.RenderComponentAsync<BevelImage>(ParameterView.FromDictionary(p))).ToHtmlString());
    }

    // Variant file names carry a content hash; the tests assert the structure around it.
    private static string Norm(string html) => Regex.Replace(html, @"\.[0-9a-f]{8}\.webp", ".HASH.webp");

    private const string Dark = "media=\"(prefers-color-scheme: dark)\"";

    [Fact]
    public async Task Without_DarkSrc_the_output_is_unchanged()
    {
        await using var host = new ImageTestHost();
        var plain = await Render(host, new() { ["Src"] = "/pics/light.jpg", ["Alt"] = "a" });
        var themed = await Render(host, new() { ["Src"] = "/pics/light.jpg", ["Alt"] = "a", ["Theme"] = BevelImageTheme.Attribute });
        Assert.Equal(plain, themed);
        Assert.DoesNotContain("data-bevel-theme", plain);
        Assert.DoesNotContain("prefers-color-scheme", plain);
    }

    [Fact]
    public async Task Media_mode_is_one_picture_with_dark_sources_first()
    {
        await using var host = new ImageTestHost();
        var html = Norm(await Render(host, new() { ["Src"] = "/pics/light.jpg", ["DarkSrc"] = "/pics/dark.png", ["Alt"] = "pic", ["Widths"] = new[] { 320 } }));
        Assert.Equal(
            "<picture>" +
            $"<source {Dark} type=\"image/webp\" srcset=\"/pics/dark.320w.HASH.webp 320w\" sizes=\"100vw\" />" +
            $"<source {Dark} srcset=\"/pics/dark.png\" />" +
            "<source type=\"image/webp\" srcset=\"/pics/light.320w.HASH.webp 320w, /pics/light.640w.HASH.webp 640w\" sizes=\"100vw\" />" +
            "<img src=\"/pics/light.jpg\" width=\"640\" height=\"480\" alt=\"pic\" loading=\"lazy\" decoding=\"async\" /></picture>",
            html);
        // Both images' variants are recorded for the export.
        var recorded = host.Provider.GetRequiredService<Bevel.Images.Internal.ImageRequirementCollector>().Snapshot();
        Assert.Equal(3, recorded.Count); // light 320+640, dark 320 (the 640 PNG variant is larger than the original and dropped)
    }

    [Fact]
    public async Task Attribute_mode_is_two_complete_sibling_pictures()
    {
        await using var host = new ImageTestHost();
        var html = Norm(await Render(host, new()
        {
            ["Src"] = "/pics/light.jpg", ["DarkSrc"] = "/pics/dark.png", ["Alt"] = "pic", ["Widths"] = new[] { 320 },
            ["Theme"] = BevelImageTheme.Attribute, ["Class"] = "shot",
        }));
        Assert.Equal(
            "<picture data-bevel-theme=\"light\"><source type=\"image/webp\" srcset=\"/pics/light.320w.HASH.webp 320w, /pics/light.640w.HASH.webp 640w\" sizes=\"100vw\" />" +
            "<img src=\"/pics/light.jpg\" width=\"640\" height=\"480\" alt=\"pic\" loading=\"lazy\" decoding=\"async\" class=\"shot\" /></picture>" +
            "<picture data-bevel-theme=\"dark\"><source type=\"image/webp\" srcset=\"/pics/dark.320w.HASH.webp 320w\" sizes=\"100vw\" />" +
            "<img src=\"/pics/dark.png\" width=\"640\" height=\"480\" alt=\"pic\" loading=\"lazy\" decoding=\"async\" class=\"shot\" /></picture>",
            html);
        Assert.DoesNotContain("prefers-color-scheme", html);
        Assert.DoesNotContain("<style", html);
    }

    [Fact]
    public async Task A_passthrough_dark_image_is_rendered_in_media_mode_and_never_dropped()
    {
        await using var host = new ImageTestHost();
        var html = Norm(await Render(host, new() { ["Src"] = "/pics/light.jpg", ["DarkSrc"] = "/pics/dark.svg", ["Alt"] = "pic", ["Widths"] = new[] { 320 } }));
        Assert.Equal(
            $"<picture><source {Dark} srcset=\"/pics/dark.svg\" />" +
            "<source type=\"image/webp\" srcset=\"/pics/light.320w.HASH.webp 320w, /pics/light.640w.HASH.webp 640w\" sizes=\"100vw\" />" +
            "<img src=\"/pics/light.jpg\" width=\"640\" height=\"480\" alt=\"pic\" loading=\"lazy\" decoding=\"async\" /></picture>",
            html);
    }

    [Fact]
    public async Task A_passthrough_dark_image_is_rendered_in_attribute_mode_and_a_passthrough_light_is_still_wrapped()
    {
        await using var host = new ImageTestHost();
        var html = await Render(host, new() { ["Src"] = "/pics/light.svg", ["DarkSrc"] = "/pics/dark.svg", ["Alt"] = "", ["Theme"] = BevelImageTheme.Attribute });
        Assert.Equal(
            "<picture data-bevel-theme=\"light\"><img src=\"/pics/light.svg\" width=\"8\" height=\"6\" alt=\"\" loading=\"lazy\" decoding=\"async\" /></picture>" +
            "<picture data-bevel-theme=\"dark\"><img src=\"/pics/dark.svg\" width=\"10\" height=\"5\" alt=\"\" loading=\"lazy\" decoding=\"async\" /></picture>",
            html);
    }

    [Fact]
    public async Task PathBase_is_applied_once_to_both_images_in_both_modes()
    {
        await using var host = new ImageTestHost("/sub");
        foreach (var mode in new[] { BevelImageTheme.Media, BevelImageTheme.Attribute })
        {
            var html = await Render(host, new() { ["Src"] = "/sub/pics/light.jpg", ["DarkSrc"] = "/pics/dark.png", ["Alt"] = "", ["Theme"] = mode, ["Widths"] = new[] { 320 } });
            Assert.Contains("srcset=\"/sub/pics/light.", html);
            Assert.Contains("srcset=\"/sub/pics/dark.", html);
            Assert.Contains("src=\"/sub/pics/light.jpg\"", html);
            Assert.Contains(mode == BevelImageTheme.Media ? "srcset=\"/sub/pics/dark.png\"" : "src=\"/sub/pics/dark.png\"", html);
            Assert.DoesNotContain("/sub/sub", html);
        }
    }

    [Fact]
    public async Task Different_aspect_ratios_log_a_debug_note_in_media_mode_only()
    {
        await using var host = new ImageTestHost();
        await Render(host, new() { ["Src"] = "/pics/light.jpg", ["DarkSrc"] = "/pics/dark.svg", ["Alt"] = "" });
        Assert.Contains(host.Log, m => m.StartsWith("Debug:", StringComparison.Ordinal) && m.Contains("different aspect ratios", StringComparison.Ordinal));

        host.Log.Clear();
        await Render(host, new() { ["Src"] = "/pics/light.jpg", ["DarkSrc"] = "/pics/dark.png", ["Alt"] = "" });
        await Render(host, new() { ["Src"] = "/pics/light.jpg", ["DarkSrc"] = "/pics/dark.svg", ["Alt"] = "", ["Theme"] = BevelImageTheme.Attribute });
        Assert.DoesNotContain(host.Log, static m => m.Contains("aspect ratios", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_true_attribute_is_written_bare_exactly_as_Blazor_renders_it()
    {
        // Blazor's HtmlRenderer writes a bool true attribute as ` hidden` (no ="" value); false omits it.
        await using var host = new ImageTestHost();
        var html = await Render(host, new() { ["Src"] = "/pics/light.svg", ["Alt"] = "", ["hidden"] = true, ["inert"] = false });
        Assert.Equal("<img src=\"/pics/light.svg\" width=\"8\" height=\"6\" alt=\"\" loading=\"lazy\" decoding=\"async\" hidden />", html);

        await using var r = new HtmlRenderer(host.Provider, NullLoggerFactory.Instance);
        var blazor = await r.Dispatcher.InvokeAsync(async () =>
            (await r.RenderComponentAsync<BareProbe>()).ToHtmlString());
        Assert.Equal("<img hidden />", blazor);
    }

    private sealed class BareProbe : ComponentBase
    {
        protected override void BuildRenderTree(Microsoft.AspNetCore.Components.Rendering.RenderTreeBuilder b)
        {
            b.OpenElement(0, "img");
            b.AddMultipleAttributes(1, new Dictionary<string, object> { ["hidden"] = true, ["inert"] = false });
            b.CloseElement();
        }
    }
}
