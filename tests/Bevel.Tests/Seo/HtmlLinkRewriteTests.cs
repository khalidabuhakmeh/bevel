using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Bevel.Tests;

public sealed class HtmlLinkRewriteTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"bevel-rewrite-{Guid.NewGuid():N}");

    public HtmlLinkRewriteTests()
    {
        Directory.CreateDirectory(Path.Combine(_root, "wwwroot"));
    }

    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, true);
    }

    [Theory]
    [InlineData("<a href=\"/content/x/\">x</a>", "<a href=\"/bevel/content/x/\">x</a>")]
    [InlineData("<a href='/content/x/'>x</a>", "<a href='/bevel/content/x/'>x</a>")]
    [InlineData("<a href=/content/x/>x</a>", "<a href=/bevel/content/x/>x</a>")]
    [InlineData("<A HREF=\"/x\">", "<A HREF=\"/bevel/x\">")]
    [InlineData("<a href=\"/\">", "<a href=\"/bevel/\">")]
    [InlineData("<img src=\"/img/a.png\" alt=\"/not-this\">", "<img src=\"/bevel/img/a.png\" alt=\"/not-this\">")]
    [InlineData("<img srcset=\"/a.png 1x, /b.png 2x\">", "<img srcset=\"/bevel/a.png 1x, /bevel/b.png 2x\">")]
    [InlineData("<img srcset=\"/a.png 480w,\n /b.png 800w\">",
        "<img srcset=\"/bevel/a.png 480w,\n /bevel/b.png 800w\">")]
    [InlineData("<a href=\"/x?y=1#z\">", "<a href=\"/bevel/x?y=1#z\">")]
    // Left alone
    [InlineData("<a href=\"https://a.test/x\">", "<a href=\"https://a.test/x\">")]
    [InlineData("<a href=\"//cdn.test/x\">", "<a href=\"//cdn.test/x\">")]
    [InlineData("<a href=\"#top\">", "<a href=\"#top\">")]
    [InlineData("<a href=\"mailto:a@b.test\">", "<a href=\"mailto:a@b.test\">")]
    [InlineData("<a href=\"tel:123\">", "<a href=\"tel:123\">")]
    [InlineData("<a href=\"relative/x\">", "<a href=\"relative/x\">")]
    [InlineData("<a href=\"/bevel/x\">", "<a href=\"/bevel/x\">")]
    [InlineData("<a href=\"/bevel\">", "<a href=\"/bevel\">")]
    [InlineData("<a href=\"/bevelx\">", "<a href=\"/bevel/bevelx\">")]
    [InlineData("<script>var s = '<a href=\"/x\">';</script>", "<script>var s = '<a href=\"/x\">';</script>")]
    [InlineData("<!-- <a href=\"/x\"> -->", "<!-- <a href=\"/x\"> -->")]
    [InlineData("<pre><code>&lt;a href=\"/x\"&gt;</code></pre>", "<pre><code>&lt;a href=\"/x\"&gt;</code></pre>")]
    [InlineData("<p>href=\"/x\" in text</p>", "<p>href=\"/x\" in text</p>")]
    [InlineData("<SCRIPT>const x = '<a href=\"/x\">';</SCRIPT>", "<SCRIPT>const x = '<a href=\"/x\">';</SCRIPT>")]
    [InlineData("<script type=\"module\">'<a href=\"/x\">'</script ><a href=\"/y\">",
        "<script type=\"module\">'<a href=\"/x\">'</script ><a href=\"/bevel/y\">")]
    [InlineData("<style>a[href=\"/x\"]{}</style><textarea><a href=\"/x\"></textarea><title><a href=\"/x\"></title>",
        "<style>a[href=\"/x\"]{}</style><textarea><a href=\"/x\"></textarea><title><a href=\"/x\"></title>")]
    [InlineData("<a title=\"see href='/x'\" href='/real'>", "<a title=\"see href='/x'\" href='/bevel/real'>")]
    [InlineData("<a   download   href = \"/x\"  data-href=\"/y\" >",
        "<a   download   href = \"/bevel/x\"  data-href=\"/y\" >")]
    [InlineData("<a title=\"a>b\" href=\"/x\">", "<a title=\"a>b\" href=\"/bevel/x\">")]
    [InlineData("<a data-href=\"/x\" HREF=/y>", "<a data-href=\"/x\" HREF=/bevel/y>")]
    [InlineData("<img SRCSET='/a.png 1x,/b.png 2x, /c.png'>",
        "<img SRCSET='/bevel/a.png 1x,/bevel/b.png 2x, /bevel/c.png'>")]
    [InlineData("<!-- <a href=\"/x\"> --><a href=\"/y\">", "<!-- <a href=\"/x\"> --><a href=\"/bevel/y\">")]
    [InlineData("<svg><![CDATA[<a href=\"/x\">]]><a href=\"/y\"/></svg>",
        "<svg><![CDATA[<a href=\"/x\">]]><a href=\"/bevel/y\"/></svg>")]
    public void Rewrite_Cases(string input, string expected)
    {
        Assert.Equal(expected, BevelHtmlLinkRewriter.Rewrite(input, "/bevel"));
        // Idempotent.
        Assert.Equal(expected, BevelHtmlLinkRewriter.Rewrite(expected, "/bevel"));
    }

    [Fact]
    public void Rewrite_NoPathBase_ReturnsInputUnchanged()
    {
        const string html = "<a href=\"/x\">";
        Assert.Same(html, BevelHtmlLinkRewriter.Rewrite(html, ""));
    }

    private WebApplication Build(bool rewrite, string pathBase = "/bevel", bool live = false)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { ContentRootPath = _root });
        if (live) builder.WebHost.UseTestServer();
        builder.Services.AddBevel(o =>
        {
            o.ExportOnStart = false;
            o.IsDevelopment = true;
            o.OutputPath = Path.Combine(_root, "dist");
            o.PathBase = pathBase;
            o.RewriteHtmlLinks = rewrite;
        });
        var app = builder.Build();
        app.MapStatic("/", () => BevelResults.Html(
            "<p><a href=\"/content/x/\">x</a> <a href=\"/bevel/y/\">y</a> <img src=\"/img/a.png\"></p>"));
        app.MapStatic("/feed.xml", () => BevelResults.Xml("<a href=\"/content/x/\"/>"));
        app.MapStatic("/helper",
            (ISiteLinks links) => BevelResults.Html(links.RewriteHtmlLinks("<a href=\"/content/x/\">x</a>")));
        return app;
    }

    [Fact]
    public async Task Export_WithRewriteOn_PrefixesContentLinks_NeverDoublePrefixes_AndLeavesNonHtml()
    {
        await using var app = Build(true);
        await app.ExportStaticSiteAsync(cancellationToken: TestContext.Current.CancellationToken);
        var dist = Path.Combine(_root, "dist");

        Assert.Equal(
            "<p><a href=\"/bevel/content/x/\">x</a> <a href=\"/bevel/y/\">y</a> <img src=\"/bevel/img/a.png\"></p>",
            await File.ReadAllTextAsync(Path.Combine(dist, "index.html"), TestContext.Current.CancellationToken));
        Assert.Equal("<a href=\"/content/x/\"/>",
            await File.ReadAllTextAsync(Path.Combine(dist, "feed.xml"), TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Export_WithRewriteOff_LeavesHtmlAlone_ButHelperStillWorks()
    {
        await using var app = Build(false);
        await app.ExportStaticSiteAsync(cancellationToken: TestContext.Current.CancellationToken);
        var dist = Path.Combine(_root, "dist");

        Assert.Contains("<a href=\"/content/x/\">x</a>",
            await File.ReadAllTextAsync(Path.Combine(dist, "index.html"), TestContext.Current.CancellationToken));
        Assert.Equal("<a href=\"/bevel/content/x/\">x</a>",
            await File.ReadAllTextAsync(Path.Combine(dist, "helper", "index.html"),
                TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Live_WithRewriteOn_PrefixesContentLinks()
    {
        await using var app = Build(true, live: true);
        await app.StartAsync(TestContext.Current.CancellationToken);
        var html = await app.GetTestClient().GetStringAsync("/", TestContext.Current.CancellationToken);
        Assert.Contains("<a href=\"/bevel/content/x/\">x</a>", html);
        Assert.DoesNotContain("/bevel/bevel", html);
        await app.StopAsync(TestContext.Current.CancellationToken);
    }
}
