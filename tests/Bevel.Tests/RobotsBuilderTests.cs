using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;
using Xunit;

namespace Bevel.Tests;

public sealed class RobotsBuilderTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"bevel-robots-{Guid.NewGuid():N}");

    public RobotsBuilderTests()
    {
        Directory.CreateDirectory(Path.Combine(_root, "wwwroot"));
    }

    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, true);
    }

    private string Dist => Path.Combine(_root, "dist");

    private WebApplication Build(Action<RobotsBuilder>? robots, string? pathBase = null,
        string? siteUrl = "https://example.test", bool live = true)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { ContentRootPath = _root });
        if (live) builder.WebHost.UseTestServer();
        builder.Services.AddBevel(o =>
        {
            o.ExportOnStart = false;
            o.IsDevelopment = true;
            o.OutputPath = Dist;
            o.PathBase = pathBase ?? "";
            o.SiteUrl = siteUrl;
        });
        var app = builder.Build();
        app.MapStatic("/", () => BevelResults.Html("home"));
        if (robots is null) app.MapRobots();
        else app.MapRobots(robots);
        return app;
    }

    private async Task<string> Get(Action<RobotsBuilder> robots, string? pathBase = null,
        string? siteUrl = "https://example.test")
    {
        await using var app = Build(robots, pathBase, siteUrl);
        await app.StartAsync(TestContext.Current.CancellationToken);
        var client = app.GetTestClient();
        var path = "/robots.txt";
        var text = await client.GetStringAsync(path, TestContext.Current.CancellationToken);
        await app.StopAsync(TestContext.Current.CancellationToken);
        return text;
    }

    [Fact]
    public async Task Empty_Builder_AllowsEverything_WithDefaultSitemap()
    {
        var txt = await Get(_ => { });
        Assert.Equal("User-agent: *\nDisallow:\n\nSitemap: https://example.test/sitemap.xml\n", txt);
    }

    [Fact]
    public async Task MultipleAgents_PreserveOrder_Comments_CrawlDelay()
    {
        var txt = await Get(r => r
            .Comment("Hello\r\nWorld")
            .Agent("Googlebot", a => a.Disallow("/private").Allow("/private/ok").CrawlDelay(5))
            .AllowAll("Bingbot", "DuckDuckBot")
            .DisallowAll("BadBot")
            .NoDefaultSitemap());
        Assert.Equal(
            "# Hello\n# World\nUser-agent: Googlebot\nDisallow: /private\nAllow: /private/ok\nCrawl-delay: 5\n\n" +
            "User-agent: Bingbot\nUser-agent: DuckDuckBot\nDisallow:\n\n" +
            "User-agent: BadBot\nDisallow: /\n", txt);
    }

    [Fact]
    public async Task AllowAll_And_DisallowAll_DefaultToStar()
    {
        Assert.StartsWith("User-agent: *\nDisallow:\n", await Get(r => r.AllowAll()));
        Assert.StartsWith("User-agent: *\nDisallow: /\n", await Get(r => r.DisallowAll()));
    }

    [Fact]
    public void CrawlDelay_Negative_Throws()
    {
        var rule = new RobotsAgentRule();
        Assert.Throws<ArgumentOutOfRangeException>(() => rule.CrawlDelay(-1));
        Assert.Same(rule, rule.CrawlDelay(0));
    }

    [Fact]
    public void Arguments_AreValidated()
    {
        var b = new RobotsBuilder();
        Assert.Throws<ArgumentNullException>(() => b.Comment(null!));
        Assert.Throws<ArgumentException>(() => b.AllowAll(" "));
        Assert.Throws<ArgumentException>(() => b.DisallowAll(""));
        Assert.Throws<ArgumentException>(() => b.Agent(" ", _ => { }));
        Assert.Throws<ArgumentNullException>(() => b.Agent("x", null!));
        Assert.Throws<ArgumentException>(() => b.Sitemap(""));
        Assert.Throws<ArgumentException>(() => b.DefaultSitemap(" "));
    }

    [Fact]
    public async Task PathBase_PrefixesPathsAndSitemaps()
    {
        var txt = await Get(r => r
            .Agent("*", a => a.Disallow("/private").Allow("/public"))
            .Sitemap("/news.xml"), "/bevel");
        Assert.Equal(
            "User-agent: *\nDisallow: /bevel/private\nAllow: /bevel/public\n\n" +
            "Sitemap: https://example.test/bevel/sitemap.xml\nSitemap: https://example.test/bevel/news.xml\n", txt);
    }

    [Fact]
    public async Task DisallowAll_WithPathBase_UsesPrefixedRoot()
    {
        var txt = await Get(r => r.DisallowAll().NoDefaultSitemap(), "/bevel");
        Assert.Contains("Disallow: /bevel/", txt);
    }

    [Fact]
    public async Task Sitemaps_Default_OptOut_Override_Extra_Duplicate_Absolute()
    {
        Assert.DoesNotContain("Sitemap:", await Get(r => r.NoDefaultSitemap()));
        var over = await Get(r => r.DefaultSitemap("/main.xml"));
        Assert.Contains("Sitemap: https://example.test/main.xml\n", over);
        Assert.DoesNotContain("/sitemap.xml", over);

        var many = await Get(r => r
            .Sitemap("/sitemap.xml")
            .Sitemap("/extra.xml")
            .Sitemap("/extra.xml")
            .Sitemap("https://other.test/s.xml")
            .Sitemap("https://other.test/s.xml"));
        Assert.Equal(
            "User-agent: *\nDisallow:\n\nSitemap: https://example.test/sitemap.xml\n" +
            "Sitemap: https://example.test/extra.xml\nSitemap: https://other.test/s.xml\n", many);
    }

    [Fact]
    public async Task WithoutSiteUrl_SkipsRelativeSitemaps_KeepsAbsolute()
    {
        var txt = await Get(r => r.Sitemap("/extra.xml").Sitemap("https://other.test/s.xml"), siteUrl: null);
        Assert.Equal("User-agent: *\nDisallow:\n\nSitemap: https://other.test/s.xml\n", txt);
        Assert.Equal("User-agent: *\nDisallow:\n", await Get(_ => { }, siteUrl: null));
    }

    [Fact]
    public async Task Output_IsLfOnly_WithSingleTrailingNewline()
    {
        var txt = await Get(r => r.Comment("a\nb").Agent("x", a => a.Disallow("/y")).AllowAll("z"));
        Assert.DoesNotContain('\r', txt);
        Assert.EndsWith("\n", txt);
        Assert.DoesNotContain("\n\n\n", txt);
        Assert.False(txt.EndsWith("\n\n", StringComparison.Ordinal));
    }

    [Fact]
    public async Task ExistingOverloads_AreByteIdentical()
    {
        await using var a = Build(null, "/bevel");
        await a.StartAsync(TestContext.Current.CancellationToken);
        var txt = await a.GetTestClient().GetStringAsync("/robots.txt", TestContext.Current.CancellationToken);
        Assert.Equal("User-agent: *\nDisallow:\n\nSitemap: https://example.test/bevel/sitemap.xml\n", txt);
        await a.StopAsync(TestContext.Current.CancellationToken);

        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { ContentRootPath = _root });
        builder.Services.AddBevel(o => { o.ExportOnStart = false; o.OutputPath = Dist; });
        await using var app = builder.Build();
        app.MapRobots("/robots.txt");
        app.MapRobots(disallow: ["/x"]);
    }

    [Fact]
    public async Task LiveAndExport_AreIdentical()
    {
        Action<RobotsBuilder> cfg = r => r
            .Comment("c")
            .Agent("Googlebot", a => a.Disallow("/p").CrawlDelay(2))
            .Sitemap("/more.xml");

        var live = await Get(cfg, "/bevel");

        await using var app = Build(cfg, "/bevel", live: false);
        await app.ExportStaticSiteAsync(cancellationToken: TestContext.Current.CancellationToken);
        var exported = await File.ReadAllTextAsync(Path.Combine(Dist, "robots.txt"),
            TestContext.Current.CancellationToken);
        Assert.Equal(live, exported);
    }

    [Theory]
    [InlineData("a\nb")]
    [InlineData("a\rb")]
    public void LineBreaks_AreRejected(string bad)
    {
        Assert.Throws<ArgumentException>(() => new RobotsBuilder().AllowAll(bad));
        Assert.Throws<ArgumentException>(() => new RobotsBuilder().DisallowAll(bad));
        Assert.Throws<ArgumentException>(() => new RobotsBuilder().Agent(bad, _ => { }));
        Assert.Throws<ArgumentException>(() => new RobotsBuilder().Agent("*", r => r.Allow(bad)));
        Assert.Throws<ArgumentException>(() => new RobotsBuilder().Agent("*", r => r.Disallow(bad)));
        Assert.Throws<ArgumentException>(() => new RobotsBuilder().Sitemap(bad));
        Assert.Throws<ArgumentException>(() => new RobotsBuilder().DefaultSitemap(bad));
    }

    [Fact]
    public async Task MultilineComment_CannotInjectDirective()
    {
        var txt = await Get(r => r.Comment("line1\nDisallow: /"));
        Assert.Contains("# line1\n# Disallow: /\n", txt);
    }
}
