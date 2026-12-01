using Bevel.Markdown.Internal;
using Markdig;

namespace Bevel.Markdown.Tests;

public class AssetBaseRewriterTests
{
    private static string Html(string md, string? assetBase)
    {
        var pipeline = new MarkdownPipelineBuilder().UseAdvancedExtensions().Build();
        var doc = Markdig.Markdown.Parse(md, pipeline);
        AssetBaseRewriter.Rewrite(doc, assetBase);
        return doc.ToHtml(pipeline);
    }

    [Theory]
    [InlineData("img.png", "/b/img.png")]
    [InlineData("./img.png", "/b/./img.png")]
    [InlineData("../img.png", "/b/../img.png")]
    [InlineData("sub/img.png", "/b/sub/img.png")]
    [InlineData("img.png?x=1#y", "/b/img.png?x=1#y")]
    [InlineData("/abs.png", "/abs.png")]
    [InlineData("//cdn/x.png", "//cdn/x.png")]
    [InlineData("https://x/y.png", "https://x/y.png")]
    [InlineData("mailto:a@b", "mailto:a@b")]
    [InlineData("data:image/png;base64,AAAA", "data:image/png;base64,AAAA")]
    [InlineData("custom+scheme:foo", "custom+scheme:foo")]
    [InlineData("#frag", "#frag")]
    [InlineData("?x=1", "?x=1")]
    public void Image_and_link_urls(string url, string expected)
    {
        Assert.Contains($"src=\"{expected}\"", Html($"![a]({url})", "/b"));
        Assert.Contains($"href=\"{expected}\"", Html($"[a]({url})", "/b"));
    }

    [Fact]
    public void Reference_style_links_and_images()
    {
        var html = Html("[a][r] ![b][i]\n\n[r]: doc.md\n[i]: pic.png\n", "/b");
        Assert.Contains("href=\"/b/doc.md\"", html);
        Assert.Contains("src=\"/b/pic.png\"", html);
    }

    [Fact]
    public void Reference_definition_used_twice_is_rewritten_once_each()
    {
        var html = Html("[a][r] [b][r]\n\n[r]: doc.md\n", "/b");
        Assert.Equal(2, html.Split("href=\"/b/doc.md\"").Length - 1);
    }

    [Theory]
    [InlineData("/b")]
    [InlineData("/b/")]
    [InlineData("/b//")]
    public void Trailing_slash_in_base_yields_single_slash(string b) =>
        Assert.Contains("src=\"/b/img.png\"", Html("![a](img.png)", b));

    [Fact]
    public void Leading_slash_not_required_in_base() =>
        Assert.Contains("src=\"b/img.png\"", Html("![a](img.png)", "b"));

    [Fact]
    public void Absolute_base_url() =>
        Assert.Contains("src=\"https://cdn.x/a/img.png\"", Html("![a](img.png)", "https://cdn.x/a/"));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void Null_or_empty_base_is_noop(string? b) =>
        Assert.Contains("src=\"img.png\"", Html("![a](img.png)", b));

    [Theory]
    [InlineData("\\evil.com")]
    [InlineData("\\\\evil.com")]
    [InlineData("/\\evil")]
    [InlineData("a\\evil.com/x")]
    [InlineData(" img.png")]
    [InlineData("\timg.png")]
    [InlineData("\nimg.png")]
    [InlineData("\u0001img.png")]
    [InlineData("/\t/evil.com")]
    [InlineData("ja\nvascript:alert(1)")]
    [InlineData("HTTPS://x/y")]
    [InlineData("htt\tps://x/y")]
    public void Unsafe_or_ambiguous_urls_are_not_rewritten(string url) => Assert.False(AssetBaseRewriter.IsRelative(url));

    [Fact]
    public void Embedded_tab_in_relative_url_is_still_relative() => Assert.True(AssetBaseRewriter.IsRelative("im\tg.png"));

    [Fact]
    public void Join_that_would_become_protocol_relative_is_skipped()
    {
        // Base "/" trims to "" so the join is "/" + url; a url that normalizes to "//..." must stay untouched.
        Assert.Contains("src=\"/%5Cevil\"", Html("![a](/\\evil)", "/"));
        Assert.Contains("src=\"/img.png\"", Html("![a](img.png)", "/"));
    }
}
