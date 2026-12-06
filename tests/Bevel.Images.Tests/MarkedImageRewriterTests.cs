using System.Text.RegularExpressions;
using Bevel.Images.Internal;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace Bevel.Images.Tests;

/// <summary>The <c>data-bevel-image</c> rewrite pass and the <c>&lt;BevelHtml&gt;</c> component.</summary>
public sealed class MarkedImageRewriterTests
{
    private static readonly CancellationToken Ct = TestContext.Current.CancellationToken;

    private static string Norm(string html) => Regex.Replace(html, @"\.[0-9a-f]{8}\.webp", ".HASH.webp");

    [Fact]
    public async Task Html_without_a_marker_is_returned_as_the_same_instance()
    {
        await using var host = new ImageTestHost();
        var html = new string("<p>hi</p><img src=\"/pics/light.jpg\" alt=\"\">".AsSpan());
        Assert.Same(html, await host.Images.RewriteHtmlAsync(html, cancellationToken: Ct));
    }

    [Fact]
    public async Task An_unmarked_img_is_untouched_and_every_other_byte_is_copied()
    {
        await using var host = new ImageTestHost();
        var html = "<P CLASS=x>a &amp; b</P>\n<IMG src=/pics/light.jpg>\n<img data-bevel-image src=\"/pics/light.svg\" alt=\"l\">\t<br/>tail";
        var result = await host.Images.RewriteHtmlAsync(html, cancellationToken: Ct);
        Assert.Equal(
            "<P CLASS=x>a &amp; b</P>\n<IMG src=/pics/light.jpg>\n" +
            "<img src=\"/pics/light.svg\" width=\"8\" height=\"6\" alt=\"l\" loading=\"lazy\" decoding=\"async\" />\t<br/>tail", result);
    }

    [Fact]
    public async Task A_marked_local_image_becomes_a_picture_and_records_variants()
    {
        await using var host = new ImageTestHost();
        var result = Norm(await host.Images.RewriteHtmlAsync(
            "<p><img data-bevel-image src=\"/pics/light.jpg\" alt=\"A &lt;b&gt;\" class=\"hero\" data-bevel-widths=\"320\" data-bevel-sizes=\"50vw\" hidden></p>", cancellationToken: Ct));
        Assert.Equal(
            "<p><picture><source type=\"image/webp\" srcset=\"/pics/light.320w.HASH.webp 320w, /pics/light.640w.HASH.webp 640w\" sizes=\"50vw\" />" +
            "<img src=\"/pics/light.jpg\" width=\"640\" height=\"480\" alt=\"A &lt;b&gt;\" loading=\"lazy\" decoding=\"async\" class=\"hero\" hidden /></picture></p>",
            result);
        Assert.Equal(2, host.Provider.GetRequiredService<ImageRequirementCollector>().Snapshot().Count);
        Assert.DoesNotContain("data-bevel", result);
    }

    [Fact]
    public async Task Markers_without_sizes_use_the_option_default_then_the_configured_default()
    {
        await using var host = new ImageTestHost();
        var tag = "<img data-bevel-image src=\"/pics/light.jpg\" alt=\"\">";
        Assert.Contains("sizes=\"100vw\"", await host.Images.RewriteHtmlAsync(tag, cancellationToken: Ct));
        Assert.Contains("sizes=\"33vw\"", await host.Images.RewriteHtmlAsync(tag, new BevelHtmlRewriteOptions { Sizes = "33vw" }, Ct));
    }

    [Fact]
    public async Task External_data_and_protocol_relative_sources_lose_only_the_marker_attributes()
    {
        await using var host = new ImageTestHost();
        var result = await host.Images.RewriteHtmlAsync(
            "<img data-bevel-image src=\"https://x.test/a.png\" alt=\"a\" data-bevel-sizes=\"1px\"/>" +
            "<img alt=b src='//cdn.test/a.png' DATA-BEVEL-IMAGE>" +
            "<img data-bevel-image src=\"data:image/gif;base64,R0lGODlhAQABAAAAACw=\" alt=\"\">", cancellationToken: Ct);
        Assert.Equal(
            "<img src=\"https://x.test/a.png\" alt=\"a\"/>" +
            "<img alt=b src='//cdn.test/a.png'>" +
            "<img src=\"data:image/gif;base64,R0lGODlhAQABAAAAACw=\" alt=\"\">", result);
        Assert.DoesNotContain(host.Log, static m => m.StartsWith("Warning", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_missing_local_file_warns_with_BEVEL131_keeps_the_tag_and_does_not_throw_during_export()
    {
        await using var host = new ImageTestHost();
        var result = await host.Images.RewriteHtmlAsync("<img data-bevel-image src=\"/pics/nope.png\" alt=\"x\">", cancellationToken: Ct);
        Assert.Equal("<img src=\"/pics/nope.png\" alt=\"x\">", result);
        Assert.Single(host.Log, static m => m.StartsWith("Warning: warning BEVEL131:", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("<img data-bevel-image alt=\"x\">")]
    [InlineData("<img data-bevel-image src=\"\" alt=\"x\">")]
    [InlineData("<img data-bevel-image src=\"/pics/light.jpg\" data-bevel-widths=\"320,abc\">")]
    [InlineData("<img data-bevel-image src=\"/pics/light.jpg\" data-bevel-widths=\"0\">")]
    [InlineData("<img data-bevel-image src=\"/pics/light.jpg\" data-bevel-widths>")]
    [InlineData("<img data-bevel-image src=\"/pics/light.jpg\" data-bevel-theme=\"neon\">")]
    [InlineData("<img data-bevel-image src=\"https://x.test/a.png\" data-bevel-dark=\"/pics/dark.png\">")]
    public async Task A_malformed_marker_warns_BEVEL136_and_is_kept_exactly_as_authored(string tag)
    {
        await using var host = new ImageTestHost();
        var html = "<p>a</p>" + tag + "<p>b</p>";
        Assert.Equal(html, await host.Images.RewriteHtmlAsync(html, cancellationToken: Ct));
        Assert.Single(host.Log, static m => m.Contains("warning BEVEL136:", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Markers_in_pre_code_script_style_textarea_and_comments_stay_literal()
    {
        await using var host = new ImageTestHost();
        var m = BevelImageMarkers.Img("/pics/light.jpg", "x");
        var html = $"<pre><code>{m}</code></pre><code>{m}</code><script>var s = '{m}';</script><style>/* {m} */</style>" +
                   $"<textarea>{m}</textarea><!-- {m} --><PRE>{m}</PRE>";
        Assert.Same(html, await host.Images.RewriteHtmlAsync(html, cancellationToken: Ct));

        // After a skipped region, a real marker is still rewritten.
        var mixed = $"<pre>{m}</pre>{m}";
        var result = await host.Images.RewriteHtmlAsync(mixed, cancellationToken: Ct);
        Assert.StartsWith($"<pre>{m}</pre><picture>", result, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Marker_text_inside_another_tags_attribute_value_is_not_a_tag()
    {
        await using var host = new ImageTestHost();
        var html = "<a title=\"<img data-bevel-image src='/pics/light.jpg'>\">x</a>";
        Assert.Same(html, await host.Images.RewriteHtmlAsync(html, cancellationToken: Ct));
    }

    [Theory]
    [InlineData("<img data-bevel-image src=\"/pics/light.svg\" alt=\"a\">")]
    [InlineData("<img data-bevel-image src='/pics/light.svg' alt='a'>")]
    [InlineData("<img data-bevel-image src=/pics/light.svg alt=a>")]
    [InlineData("<IMG\n  DATA-BEVEL-IMAGE\n  SRC = \"/pics/light.svg\"\n  ALT = 'a' />")]
    [InlineData("<img data-bevel-image=\"\" src=\"/pics/light.svg\" alt=\"a\" />")]
    [InlineData("<img data-bevel-image src=\"/pics/light.svg\" src=\"/other.png\" alt=\"a\">")]
    public async Task Attribute_quoting_and_casing_variants_are_all_understood(string tag)
    {
        await using var host = new ImageTestHost();
        Assert.Equal("<img src=\"/pics/light.svg\" width=\"8\" height=\"6\" alt=\"a\" loading=\"lazy\" decoding=\"async\" />",
            await host.Images.RewriteHtmlAsync(tag, cancellationToken: Ct));
    }

    [Fact]
    public async Task A_greater_than_inside_a_quoted_value_does_not_end_the_tag()
    {
        await using var host = new ImageTestHost();
        var result = await host.Images.RewriteHtmlAsync("<img data-bevel-image src=\"/pics/light.svg\" alt=\"a > b\" title=\"<x>\">after", cancellationToken: Ct);
        Assert.Equal("<img src=\"/pics/light.svg\" width=\"8\" height=\"6\" alt=\"a &gt; b\" loading=\"lazy\" decoding=\"async\" title=\"&lt;x&gt;\" />after", result);
    }

    [Fact]
    public async Task An_unterminated_tag_is_left_literal_and_never_throws()
    {
        await using var host = new ImageTestHost();
        var html = "<p>x</p><img data-bevel-image src=\"/pics/light.svg\" alt=\"oops";
        Assert.Equal(html, await host.Images.RewriteHtmlAsync(html, cancellationToken: Ct));
    }

    [Theory]
    [InlineData("/sub/pics/light.jpg")]
    [InlineData("/pics/light.jpg")]
    public async Task PathBase_is_applied_once(string src)
    {
        await using var host = new ImageTestHost("/sub");
        var result = await host.Images.RewriteHtmlAsync(BevelImageMarkers.Img(src, "x"), cancellationToken: Ct);
        Assert.Contains("srcset=\"/sub/pics/light.", result);
        Assert.Contains("<img src=\"/sub/pics/light.jpg\"", result);
        Assert.DoesNotContain("/sub/sub", result);
        Assert.All(host.Provider.GetRequiredService<ImageRequirementCollector>().Snapshot(), e => Assert.StartsWith("pics/", e.Key));
    }

    [Fact]
    public async Task Output_is_deterministic_across_two_runs_and_repeated_markers_agree()
    {
        var html = BevelImageMarkers.Img("/pics/light.jpg", "a") + "<hr>" + BevelImageMarkers.Img("/pics/light.jpg", "a") +
                   BevelImageMarkers.Img("/pics/light.jpg", "b", sizes: "50vw");
        await using var one = new ImageTestHost();
        await using var two = new ImageTestHost();
        var a = await one.Images.RewriteHtmlAsync(html, cancellationToken: Ct);
        var b = await two.Images.RewriteHtmlAsync(html, cancellationToken: Ct);
        Assert.Equal(a, b);
        var pictures = Regex.Matches(a, "<picture>.*?</picture>").Select(static m => m.Value).ToArray();
        Assert.Equal(3, pictures.Length);
        Assert.Equal(pictures[0], pictures[1]);
        Assert.Equal(2, one.Provider.GetRequiredService<ImageRequirementCollector>().Snapshot().Count);
    }

    [Fact]
    public async Task A_dark_pair_is_written_in_both_modes_and_the_theme_marker_beats_the_default()
    {
        await using var host = new ImageTestHost();
        var media = Norm(await host.Images.RewriteHtmlAsync(BevelImageMarkers.Img("/pics/light.jpg", "x", darkSrc: "/pics/dark.svg"), cancellationToken: Ct));
        Assert.StartsWith("<picture><source media=\"(prefers-color-scheme: dark)\" srcset=\"/pics/dark.svg\" /><source type=\"image/webp\"", media);

        var byDefault = await host.Images.RewriteHtmlAsync(BevelImageMarkers.Img("/pics/light.jpg", "x", darkSrc: "/pics/dark.svg"),
            new BevelHtmlRewriteOptions { Theme = BevelImageTheme.Attribute }, Ct);
        Assert.Contains("<picture data-bevel-theme=\"light\">", byDefault);
        Assert.Contains("<picture data-bevel-theme=\"dark\"><img src=\"/pics/dark.svg\"", byDefault);

        var byMarker = await host.Images.RewriteHtmlAsync(
            BevelImageMarkers.Img("/pics/light.jpg", "x", darkSrc: "/pics/dark.svg", attributes: new Dictionary<string, string> { ["data-bevel-theme"] = "ATTRIBUTE" }),
            cancellationToken: Ct);
        Assert.Equal(byDefault, byMarker);
    }

    [Fact]
    public async Task BevelImageMarkers_output_round_trips_and_matches_BevelImage_markup()
    {
        await using var host = new ImageTestHost();
        var marker = BevelImageMarkers.Img("/pics/light.jpg", "He said \"hi\" <3", sizes: "(min-width: 64rem) 22rem, 100vw",
            attributes: new Dictionary<string, string> { ["class"] = "x\"y", ["loading"] = "eager", ["data-bevel-widths"] = "320" });
        var rewritten = await host.Images.RewriteHtmlAsync(marker, cancellationToken: Ct);
        await using var r = new HtmlRenderer(host.Provider, NullLoggerFactory.Instance);
        var component = await r.Dispatcher.InvokeAsync(async () => (await r.RenderComponentAsync<BevelImage>(ParameterView.FromDictionary(new Dictionary<string, object?>
        {
            ["Src"] = "/pics/light.jpg", ["Alt"] = "He said \"hi\" <3", ["Sizes"] = "(min-width: 64rem) 22rem, 100vw", ["Class"] = "x\"y",
            ["Widths"] = new[] { 320 }, ["loading"] = "eager",
        }))).ToHtmlString());
        Assert.Equal(component, rewritten);
    }

    [Fact]
    public async Task Cancellation_propagates()
    {
        await using var host = new ImageTestHost();
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
            await host.Images.RewriteHtmlAsync(BevelImageMarkers.Img("/pics/light.jpg", "x"), cancellationToken: cts.Token));
    }

    [Fact]
    public async Task BevelHtml_renders_the_rewritten_html_and_leaves_other_markup_alone()
    {
        await using var host = new ImageTestHost();
        await using var r = new HtmlRenderer(host.Provider, NullLoggerFactory.Instance);
        var html = await r.Dispatcher.InvokeAsync(async () => (await r.RenderComponentAsync<BevelHtml>(ParameterView.FromDictionary(new Dictionary<string, object?>
        {
            ["Html"] = "<p class='a'>x</p>" + BevelImageMarkers.Img("/pics/light.jpg", "x") + "<img src=\"/pics/light.jpg\">",
            ["Sizes"] = "40vw",
            ["Theme"] = BevelImageTheme.Attribute,
        }))).ToHtmlString());
        Assert.StartsWith("<p class='a'>x</p><picture><source type=\"image/webp\"", html, StringComparison.Ordinal);
        Assert.Contains("sizes=\"40vw\"", html);
        Assert.EndsWith("</picture><img src=\"/pics/light.jpg\">", html, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("script")]
    [InlineData("pre")]
    [InlineData("style")]
    [InlineData("code")]
    [InlineData("textarea")]
    public async Task A_longer_end_tag_name_does_not_end_a_raw_text_region(string tag)
    {
        await using var host = new ImageTestHost();
        const string marked = "<img data-bevel-image src=\"/pics/light.svg\" alt=\"l\">";
        // </{tag}x> and </{tag}2> are not the end tag: the marker after them is still literal text.
        var html = $"<{tag}>a </{tag}x> {marked} </{tag}2> {marked}</{tag}>";
        Assert.Equal(html, await host.Images.RewriteHtmlAsync(html, cancellationToken: Ct));
        // The real end tag (also with attributes, a slash or different case) ends it.
        var after = await host.Images.RewriteHtmlAsync($"<{tag}>x</{tag.ToUpperInvariant()} >{marked}", cancellationToken: Ct);
        Assert.DoesNotContain("data-bevel-image", after);
    }

    [Theory]
    [InlineData("prefix")]
    [InlineData("codex")]
    [InlineData("scripts")]
    [InlineData("styles")]
    [InlineData("textareas")]
    public async Task A_longer_start_tag_name_does_not_start_a_raw_text_region(string tag)
    {
        await using var host = new ImageTestHost();
        var html = $"<{tag}><img data-bevel-image src=\"/pics/light.svg\" alt=\"l\"></{tag}>";
        var result = await host.Images.RewriteHtmlAsync(html, cancellationToken: Ct);
        Assert.DoesNotContain("data-bevel-image", result);
        Assert.Contains("width=\"8\"", result);
    }

    [Fact]
    public async Task A_tag_named_imgx_is_not_an_img()
    {
        await using var host = new ImageTestHost();
        var html = "<imgx data-bevel-image src=\"/pics/light.svg\" alt=\"l\">";
        Assert.Equal(html, await host.Images.RewriteHtmlAsync(html, cancellationToken: Ct));
    }
}
