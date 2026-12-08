using Bevel.Tests.Components;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Xunit;

namespace Bevel.Tests;

public sealed class TrailingSlashTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"bevel-slash-{Guid.NewGuid():N}");

    public TrailingSlashTests()
    {
        Directory.CreateDirectory(Path.Combine(_root, "wwwroot"));
    }

    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, true);
    }

    private string Dist => Path.Combine(_root, "dist");

    private WebApplication Build(BevelTrailingSlash slash, BevelOutputStyle style = BevelOutputStyle.DirectoryIndex,
        string pathBase = "/bevel", bool live = true, string[]? args = null,
        Action<WebApplication>? configure = null)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
            { ContentRootPath = _root, Args = args });
        if (live) builder.WebHost.UseTestServer();
        builder.Services.AddSingleton<TestArticleStore>();
        builder.Services.AddBevel(o =>
        {
            o.ExportOnStart = args is null ? false : null;
            o.IsDevelopment = true;
            o.OutputPath = Dist;
            o.OutputStyle = style;
            o.TrailingSlash = slash;
            o.PathBase = pathBase;
            o.SiteUrl = "https://example.test";
        });
        var app = builder.Build();
        app.MapStatic<TestHomePage>("/");
        app.MapStatic<TestPostPage>("/posts/{Slug}", (TestArticleStore s) => s.Articles);
        app.MapStatic("/rss.xml", () => BevelResults.Xml("<rss/>"));
        app.MapStatic("/404.html", () => BevelResults.Html("nope"));
        configure?.Invoke(app);
        return app;
    }

    // ---- 8.1 resolver shaping ----

    [Theory]
    [InlineData("/", BevelOutputStyle.DirectoryIndex, BevelTrailingSlash.Always, "/")]
    [InlineData("/posts/first", BevelOutputStyle.DirectoryIndex, BevelTrailingSlash.Always, "/posts/first/")]
    [InlineData("/posts/first/", BevelOutputStyle.DirectoryIndex, BevelTrailingSlash.Always, "/posts/first/")]
    [InlineData("/rss.xml", BevelOutputStyle.DirectoryIndex, BevelTrailingSlash.Always, "/rss.xml")]
    [InlineData("/404.html", BevelOutputStyle.DirectoryIndex, BevelTrailingSlash.Always, "/404.html")]
    [InlineData("/posts/a%20b", BevelOutputStyle.DirectoryIndex, BevelTrailingSlash.Always, "/posts/a%20b/")]
    [InlineData("/posts/v1.0%20x", BevelOutputStyle.DirectoryIndex, BevelTrailingSlash.Always, "/posts/v1.0%20x")]
    [InlineData("/posts/first", BevelOutputStyle.DirectoryIndex, BevelTrailingSlash.Never, "/posts/first")]
    [InlineData("/posts/first", BevelOutputStyle.DirectoryIndex, BevelTrailingSlash.Default, "/posts/first")]
    [InlineData("/posts/first", BevelOutputStyle.FlatHtml, BevelTrailingSlash.Never, "/posts/first.html")]
    [InlineData("/posts/first", BevelOutputStyle.FlatHtml, BevelTrailingSlash.Default, "/posts/first.html")]
    [InlineData("/", BevelOutputStyle.FlatHtml, BevelTrailingSlash.Never, "/")]
    public void ResolveLinkUrl_ShapesByPolicy(string route, BevelOutputStyle style, BevelTrailingSlash slash,
        string expected)
    {
        Assert.Equal(expected, BevelOutputPathResolver.ResolveLinkUrl(route, style, slash));
    }

    [Theory]
    [InlineData("/", "/")]
    [InlineData("/posts/first", "/posts/first")]
    [InlineData("/rss.xml", "/rss.xml")]
    public void ResolveLinkUrl_DefaultAndNever_MatchTwoArgumentOverload(string route, string expected)
    {
        foreach (var style in Enum.GetValues<BevelOutputStyle>())
        {
            var legacy = BevelOutputPathResolver.ResolveLinkUrl(route, style);
            Assert.Equal(legacy, BevelOutputPathResolver.ResolveLinkUrl(route, style, BevelTrailingSlash.Default));
            Assert.Equal(legacy, BevelOutputPathResolver.ResolveLinkUrl(route, style, BevelTrailingSlash.Never));
        }

        Assert.Equal(expected, BevelOutputPathResolver.ResolveLinkUrl(route, BevelOutputStyle.DirectoryIndex));
    }

    [Fact]
    public void ResolveLinkUrl_AlwaysWithFlatHtml_ThrowsBevel137()
    {
        var ex = Assert.Throws<InvalidOperationException>(() =>
            BevelOutputPathResolver.ResolveLinkUrl("/about", BevelOutputStyle.FlatHtml, BevelTrailingSlash.Always));
        Assert.Contains("BEVEL137", ex.Message);
        Assert.Contains("/reference/diagnostics/bevel137/", ex.Message);
    }

    [Theory]
    [InlineData("/", false)]
    [InlineData("/a", true)]
    [InlineData("/a/", false)]
    [InlineData("/a.xml", false)]
    [InlineData("/a/b%20c", true)]
    public void IsSlashEligible(string route, bool expected)
    {
        Assert.Equal(expected, BevelOutputPathResolver.IsSlashEligible(route));
    }

    [Fact]
    public async Task SiteLinks_Always_ShapesToAndRoute_WithPathBase()
    {
        await using var app = Build(BevelTrailingSlash.Always);
        using var scope = app.Services.CreateScope();
        var links = scope.ServiceProvider.GetRequiredService<ISiteLinks>();

        Assert.Equal("/bevel/posts/first/", links.To<TestPostPage>(new { Slug = "first" }));
        Assert.Equal("/bevel/", links.To<TestHomePage>());
        Assert.Equal("/bevel/rss.xml", links.Route("/rss.xml"));
    }

    [Fact]
    public async Task SiteLinks_Default_And_Never_AreIdentical()
    {
        string[] results = new string[2];
        var i = 0;
        foreach (var slash in new[] { BevelTrailingSlash.Default, BevelTrailingSlash.Never })
        {
            await using var app = Build(slash);
            using var scope = app.Services.CreateScope();
            var links = scope.ServiceProvider.GetRequiredService<ISiteLinks>();
            results[i++] = links.To<TestPostPage>(new { Slug = "first" }) + "|" + links.To<TestHomePage>();
        }

        Assert.Equal("/bevel/posts/first|/bevel/", results[0]);
        Assert.Equal(results[0], results[1]);
    }

    // ---- 8.2 options validation ----

    [Fact]
    public void Start_AlwaysWithFlatHtml_FailsWithBevel137()
    {
        // Fires in Build() (options are read by the export-mode check) and, regardless, at start (BevelOptionsStartupValidator).
        var ex = Assert.Throws<OptionsValidationException>(() =>
            Build(BevelTrailingSlash.Always, BevelOutputStyle.FlatHtml));
        Assert.Contains("BEVEL137", ex.Message);
        Assert.Contains("/reference/diagnostics/bevel137/", ex.Message);
    }

    [Fact]
    public async Task StartupValidator_AlwaysWithFlatHtml_ThrowsBevel137_WithoutAnyBevelEndpoint()
    {
        var calls = 0;
        var services = new ServiceCollection();
        services.AddBevel(o =>
        {
            calls++;
            o.OutputStyle = BevelOutputStyle.FlatHtml;
            o.TrailingSlash = BevelTrailingSlash.Always;
        });
        await using var sp = services.BuildServiceProvider();
        var validator = ActivatorUtilities.CreateInstance<BevelOptionsStartupValidator>(sp);

        var ex = await Assert.ThrowsAsync<OptionsValidationException>(() =>
            validator.StartAsync(TestContext.Current.CancellationToken));
        Assert.Contains("BEVEL137", ex.Message);
        Assert.Equal(1, calls);
    }

    [Fact]
    public async Task StartupValidator_ValidOptions_RunsConfigureOnce()
    {
        var calls = 0;
        var services = new ServiceCollection();
        services.AddBevel(_ => calls++);
        await using var sp = services.BuildServiceProvider();
        await ActivatorUtilities.CreateInstance<BevelOptionsStartupValidator>(sp)
            .StartAsync(TestContext.Current.CancellationToken);
        _ = sp.GetRequiredService<Microsoft.Extensions.Options.IOptions<BevelOptions>>().Value;
        Assert.Equal(1, calls);
    }

    [Theory]
    [InlineData(BevelTrailingSlash.Default, BevelOutputStyle.DirectoryIndex)]
    [InlineData(BevelTrailingSlash.Default, BevelOutputStyle.FlatHtml)]
    [InlineData(BevelTrailingSlash.Never, BevelOutputStyle.DirectoryIndex)]
    [InlineData(BevelTrailingSlash.Never, BevelOutputStyle.FlatHtml)]
    [InlineData(BevelTrailingSlash.Always, BevelOutputStyle.DirectoryIndex)]
    public async Task Start_OtherCombinations_Succeed(BevelTrailingSlash slash, BevelOutputStyle style)
    {
        await using var app = Build(slash, style);
        await app.StartAsync(TestContext.Current.CancellationToken);
        await app.StopAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public void ExportMode_AlwaysWithFlatHtml_Fails()
    {
        // In --bevel-build mode the options are resolved while the host is built (ConsoleLifetime options), so
        // validation fires there rather than at StartAsync.
        var ex = Record.Exception(() => Build(BevelTrailingSlash.Always, BevelOutputStyle.FlatHtml, live: false,
            args: ["--bevel-build", Dist]));
        Assert.NotNull(ex);
        Assert.Contains("BEVEL137", ex.ToString());
    }

    [Fact]
    public void Validator_ReportsOnlyInvalidCombination()
    {
        var v = new BevelOptionsValidator();
        Assert.True(v.Validate(null, new BevelOptions
            { TrailingSlash = BevelTrailingSlash.Always, OutputStyle = BevelOutputStyle.FlatHtml }).Failed);
        Assert.True(v.Validate(null, new BevelOptions { TrailingSlash = BevelTrailingSlash.Always }).Succeeded);
        Assert.True(v.Validate(null, new BevelOptions()).Succeeded);
    }

    [Fact]
    public void Defaults_AreUnchanged()
    {
        var o = new BevelOptions();
        Assert.Equal(BevelTrailingSlash.Default, o.TrailingSlash);
        Assert.True(o.RedirectToCanonicalSlash);
    }

    // ---- 8.3 sitemap matrix ----

    public static TheoryData<BevelTrailingSlash, bool?, bool> SitemapMatrix => new()
    {
        { BevelTrailingSlash.Default, null, false },
        { BevelTrailingSlash.Never, null, false },
        { BevelTrailingSlash.Always, null, true },
        { BevelTrailingSlash.Always, false, false },
        { BevelTrailingSlash.Always, true, true },
        { BevelTrailingSlash.Default, true, true },
        { BevelTrailingSlash.Default, false, false },
        { BevelTrailingSlash.Never, true, true }
    };

    [Theory]
    [MemberData(nameof(SitemapMatrix))]
    public async Task Sitemap_OptionByParameter(BevelTrailingSlash slash, bool? param, bool expectSlash)
    {
        await using var app = Build(slash, live: false, configure: a => a.MapSitemap(trailingSlash: param));
        await app.ExportStaticSiteAsync(cancellationToken: TestContext.Current.CancellationToken);
        var xml = await File.ReadAllTextAsync(Path.Combine(Dist, "sitemap.xml"), TestContext.Current.CancellationToken);

        Assert.Contains("<loc>https://example.test/bevel/</loc>", xml);
        Assert.Contains(expectSlash
            ? "<loc>https://example.test/bevel/posts/first/</loc>"
            : "<loc>https://example.test/bevel/posts/first</loc>", xml);
        Assert.DoesNotContain("rss.xml/", xml);
    }

    [Fact]
    public async Task Sitemap_ExplicitTrue_WithFlatHtml_DoesNotThrow()
    {
        await using var app = Build(BevelTrailingSlash.Default, BevelOutputStyle.FlatHtml, live: false,
            configure: a => a.MapSitemap(trailingSlash: true));
        await app.ExportStaticSiteAsync(cancellationToken: TestContext.Current.CancellationToken);
        var xml = await File.ReadAllTextAsync(Path.Combine(Dist, "sitemap.xml"), TestContext.Current.CancellationToken);
        Assert.Contains("<loc>https://example.test/bevel/posts/first.html</loc>", xml);
    }
}
