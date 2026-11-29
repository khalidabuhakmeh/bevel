using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Bevel.Tests.Components;
using Xunit;

namespace Bevel.Tests;

public sealed class SeoTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"bevel-seo-{Guid.NewGuid():N}");

    public SeoTests()
    {
        Directory.CreateDirectory(Path.Combine(_root, "wwwroot"));
    }

    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, true);
    }

    private string Dist => Path.Combine(_root, "dist");

    private WebApplication Build(string pathBase = "/bevel", string? siteUrl = "https://example.test",
        BevelOutputStyle style = BevelOutputStyle.DirectoryIndex, bool live = false,
        Action<WebApplication>? configure = null)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { ContentRootPath = _root });
        if (live) builder.WebHost.UseTestServer();
        builder.Services.AddSingleton<TestArticleStore>();
        builder.Services.AddBevel(o =>
        {
            o.ExportOnStart = false;
            o.IsDevelopment = true;
            o.OutputPath = Dist;
            o.OutputStyle = style;
            o.PathBase = pathBase;
            o.SiteUrl = siteUrl;
        });
        var app = builder.Build();
        app.MapStatic<TestHomePage>("/");
        app.MapStatic<TestPostPage>("/posts/{Slug}", (TestArticleStore s) => s.Articles);
        app.MapStatic("/rss.xml", () => BevelResults.Xml("<rss/>"));
        app.MapStatic("/404.html", () => BevelResults.Html("nope"));
        app.MapStatic("/calendar.ics", () => BevelResults.Text("x", "text/calendar"));
        app.MapStatic("/private", () => BevelResults.Html("p")).ExcludeFromSitemap();
        app.MapStatic("/drafts", () => BevelResults.Html("d")).ExcludeFromStaticExport();
        app.MapSitemap(lastModified: item =>
            item is null ? null : new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.Zero));
        app.MapRobots(disallow: ["/private"]);
        configure?.Invoke(app);
        return app;
    }

    [Fact]
    public async Task Sitemap_ListsHtmlRoutesOnly_WithPathBaseAndSiteUrl()
    {
        await using var app = Build();
        await app.ExportStaticSiteAsync(cancellationToken: TestContext.Current.CancellationToken);

        var xml = await File.ReadAllTextAsync(Path.Combine(Dist, "sitemap.xml"), TestContext.Current.CancellationToken);

        Assert.Contains("<loc>https://example.test/bevel/</loc>", xml);
        Assert.Contains("<loc>https://example.test/bevel/posts/first</loc>", xml);
        Assert.Contains("<lastmod>2026-01-02T03:04:05Z</lastmod>", xml);
        Assert.DoesNotContain("rss.xml", xml);
        Assert.DoesNotContain("calendar.ics", xml);
        Assert.DoesNotContain("404", xml);
        Assert.DoesNotContain("sitemap.xml", xml);
        Assert.DoesNotContain("robots.txt", xml);
        Assert.DoesNotContain("private", xml);
        Assert.DoesNotContain("drafts", xml);
        Assert.DoesNotContain("http://example.test/posts", xml);
    }

    [Fact]
    public async Task Sitemap_TrailingSlash_AppendsSlashToDirectoryUrls()
    {
        await using var app = Build(configure: a => a.MapSitemap("/sitemap2.xml", trailingSlash: true));
        await app.ExportStaticSiteAsync(cancellationToken: TestContext.Current.CancellationToken);

        var xml = await File.ReadAllTextAsync(Path.Combine(Dist, "sitemap2.xml"),
            TestContext.Current.CancellationToken);
        Assert.Contains("<loc>https://example.test/bevel/</loc>", xml);
        Assert.Contains("<loc>https://example.test/bevel/posts/first/</loc>", xml);
        Assert.DoesNotContain("<loc>https://example.test/bevel/posts/first</loc>", xml);
        Assert.DoesNotContain("rss.xml/", xml);
    }

    [Fact]
    public async Task Sitemap_FlatHtml_UsesHtmlUrls()
    {
        await using var app = Build(style: BevelOutputStyle.FlatHtml);
        await app.ExportStaticSiteAsync(cancellationToken: TestContext.Current.CancellationToken);

        var xml = await File.ReadAllTextAsync(Path.Combine(Dist, "sitemap.xml"), TestContext.Current.CancellationToken);
        Assert.Contains("<loc>https://example.test/bevel/posts/first.html</loc>", xml);
    }

    [Fact]
    public async Task Sitemap_ServedLive_Works()
    {
        await using var app = Build(live: true);
        await app.StartAsync(TestContext.Current.CancellationToken);
        var xml = await app.GetTestClient().GetStringAsync("/sitemap.xml", TestContext.Current.CancellationToken);
        Assert.Contains("<loc>https://example.test/bevel/posts/first</loc>", xml);
        await app.StopAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task Sitemap_WithoutSiteUrl_FailsExportWithHelpfulMessage()
    {
        await using var app = Build(siteUrl: null);
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            app.ExportStaticSiteAsync(cancellationToken: TestContext.Current.CancellationToken));
        Assert.Contains("SiteUrl", ex.Message);
    }

    [Fact]
    public async Task Robots_HasDisallowAndAbsolutePrefixedSitemapUrl()
    {
        await using var app = Build();
        await app.ExportStaticSiteAsync(cancellationToken: TestContext.Current.CancellationToken);

        var txt = await File.ReadAllTextAsync(Path.Combine(Dist, "robots.txt"), TestContext.Current.CancellationToken);
        Assert.Equal("User-agent: *\nDisallow: /bevel/private\n\nSitemap: https://example.test/bevel/sitemap.xml\n",
            txt);
    }

    [Fact]
    public async Task AbsoluteUrl_PrependsSiteUrl_ToLinks_AndLeavesAbsoluteUrlsAlone()
    {
        await using var app = Build(live: true);
        using var scope = app.Services.CreateScope();
        var links = scope.ServiceProvider.GetRequiredService<ISiteLinks>();

        Assert.Equal("https://example.test/bevel/posts/first",
            links.AbsoluteUrl(links.To<TestPostPage>(new { Slug = "first" })));
        Assert.Equal("https://example.test/bevel/", links.AbsoluteUrl(links.To<TestHomePage>()));
        Assert.Equal("https://example.test/bevel/img/a.png", links.AbsoluteUrl(links.Asset("/img/a.png")));
        Assert.Equal("https://other.test/x", links.AbsoluteUrl("https://other.test/x"));
        Assert.Equal("https://cdn.test/x", links.AbsoluteUrl("//cdn.test/x"));
        Assert.Throws<ArgumentException>(() => links.AbsoluteUrl("relative"));
    }

    [Fact]
    public async Task AbsoluteUrl_WithoutSiteUrl_Throws()
    {
        await using var app = Build(siteUrl: null, live: true);
        using var scope = app.Services.CreateScope();
        var links = scope.ServiceProvider.GetRequiredService<ISiteLinks>();
        Assert.Contains("SiteUrl", Assert.Throws<InvalidOperationException>(() => links.AbsoluteUrl("/x")).Message);
    }

    [Theory]
    [InlineData("https://example.test", "https://example.test")]
    [InlineData("https://example.test/", "https://example.test")]
    [InlineData("https://example.test/ignored/path", "https://example.test")]
    [InlineData("http://localhost:5000/", "http://localhost:5000")]
    [InlineData("", null)]
    public void SiteUrl_Normalizes(string input, string? expected)
    {
        Assert.Equal(expected, new BevelOptions { SiteUrl = input }.SiteUrl);
    }

    [Theory]
    [InlineData("example.test")]
    [InlineData("ftp://example.test")]
    [InlineData("/relative")]
    public void SiteUrl_RejectsNonHttp(string input)
    {
        Assert.Throws<ArgumentException>(() => new BevelOptions { SiteUrl = input });
    }
}
