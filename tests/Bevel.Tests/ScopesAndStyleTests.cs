using System.Net;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Bevel.Tests.Components;
using Xunit;

namespace Bevel.Tests;

public sealed class ScopedArticles
{
    public IReadOnlyList<TestBlogArticle> Items { get; } = new TestArticleStore().Articles;
}

public sealed class ScopesAndStyleTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"bevel-scope-{Guid.NewGuid():N}");

    public ScopesAndStyleTests()
    {
        Directory.CreateDirectory(Path.Combine(_root, "wwwroot"));
        File.WriteAllText(Path.Combine(_root, "wwwroot", "site.css"), "x{}");
    }

    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, true);
    }

    private WebApplication Build(Action<BevelOptions>? configure = null, string env = "Development",
        bool testServer = false)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
            { ContentRootPath = _root, EnvironmentName = env });
        builder.Host.UseDefaultServiceProvider(o =>
        {
            o.ValidateScopes = true;
            o.ValidateOnBuild = true;
        });
        if (testServer) builder.WebHost.UseTestServer();
        builder.Services.AddScoped<ScopedArticles>();
        builder.Services.AddSingleton<TestArticleStore>();
        builder.Services.AddBevel(o =>
        {
            o.ExportOnStart = false;
            o.IsDevelopment = true;
            configure?.Invoke(o);
        });
        return builder.Build();
    }

    // ---- 1. scopes -------------------------------------------------------------------------

    [Fact]
    public async Task Export_WithScopedFromSource_Works_UnderScopeValidation()
    {
        await using var app = Build(o => o.OutputPath = Path.Combine(_root, "scoped"));
        app.MapStatic<TestPostPage>("/posts/{Slug}", (ScopedArticles s) => s.Items);
        app.MapStatic("/sitemap", async (BevelEndpointRegistry registry, IServiceProvider sp) =>
            BevelResults.Json(await registry.GetAllRoutesAsync(sp)));

        var result = await app.ExportStaticSiteAsync(cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(4, result.Files.Count);
        Assert.True(File.Exists(Path.Combine(_root, "scoped", "posts", "first", "index.html")));
        Assert.Contains("/posts/third", File.ReadAllText(Path.Combine(_root, "scoped", "sitemap", "index.html")));
    }

    [Fact]
    public async Task RouteTable_WithScopedSource_DoesNotThrow_AndStartupSucceeds()
    {
        await using var app = Build(testServer: true);
        app.MapStatic<TestPostPage>("/posts/{Slug}", (ScopedArticles s) => s.Items);
        await app.StartAsync(TestContext.Current.CancellationToken); // Development → logger expands with a scope
        await app.StopAsync(TestContext.Current.CancellationToken);

        await using var scope = app.Services.CreateAsyncScope();
        var lines = await BevelRouteTableLogger.FormatAsync(
            app.Services.GetRequiredService<BevelEndpointRegistry>(), scope.ServiceProvider,
            TestContext.Current.CancellationToken);
        Assert.DoesNotContain("unavailable", Assert.Single(lines));
    }

    // ---- 3. provenance ---------------------------------------------------------------------

    [Fact]
    public async Task RouteTable_Lines_SayWherePagesComeFrom()
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { ContentRootPath = _root });
        builder.Services.AddSingleton<TestArticleStore>();
        builder.Services.AddBevel(o => o.ExportOnStart = false);
        await using var app = builder.Build();
        app.MapStatic<TestPostPage>("/posts/{Slug}", (TestArticleStore s) => s.Articles);
        app.MapStatic<TestPostPage>("/from/{Slug}", () => new[] { new TestBlogArticle("a", "A", "b") });
        app.MapStatic<TestHomePage>("/about");
        app.MapStatic("/rss.xml", () => BevelResults.Xml("<rss/>"));
        app.MapStaticPaged<TestPagedPage>("/archive/page/{PageNumber}", (TestArticleStore s) => s.Articles, 2);

        await using var scope = app.Services.CreateAsyncScope();
        var lines = await BevelRouteTableLogger.FormatAsync(
            app.Services.GetRequiredService<BevelEndpointRegistry>(), scope.ServiceProvider,
            TestContext.Current.CancellationToken);

        Assert.Equal(
        [
            "/posts/{Slug} → TestPostPage · 3 pages · items: TestBlogArticle",
            "/from/{Slug} → TestPostPage · 1 page · items: TestBlogArticle",
            "/about → TestHomePage · 1 page · single page",
            "/rss.xml → handler · 1 page · handler",
            "/archive/page/{PageNumber} → TestPagedPage · 2 pages · paged collection (TestBlogArticle)"
        ], lines);
    }

    // ---- 2. output style -------------------------------------------------------------------

    [Theory]
    [InlineData("/", BevelOutputStyle.FlatHtml, "/")]
    [InlineData("/about", BevelOutputStyle.FlatHtml, "/about.html")]
    [InlineData("/posts/x", BevelOutputStyle.FlatHtml, "/posts/x.html")]
    [InlineData("/rss.xml", BevelOutputStyle.FlatHtml, "/rss.xml")]
    [InlineData("/about", BevelOutputStyle.DirectoryIndex, "/about")]
    [InlineData("/", BevelOutputStyle.DirectoryIndex, "/")]
    public void ResolveLinkUrl(string route, BevelOutputStyle style, string expected)
    {
        Assert.Equal(expected, BevelOutputPathResolver.ResolveLinkUrl(route, style));
    }

    private static void MapSite(WebApplication app)
    {
        app.MapStatic<TestHomePage>("/about");
        app.MapStatic<TestPostPage>("/posts/{Slug}", (TestArticleStore s) => s.Articles);
        app.MapStatic("/rss.xml", () => BevelResults.Xml("<rss/>"));
        app.MapStatic("/links", (ISiteLinks links, TestArticleStore store) =>
        {
            var hrefs = new List<string> { links.To<TestHomePage>(), "/rss.xml" };
            hrefs.AddRange(store.Articles.Select(a => links.To(a)));
            hrefs.Add(links.To<TestPostPage>(new { Slug = "second" }));
            return BevelResults.Html("<html><body>" + string.Concat(hrefs.Select(h => $"<a href=\"{h}\">x</a>")) +
                                     "</body></html>");
        });
    }

    [Theory]
    [InlineData(BevelOutputStyle.DirectoryIndex)]
    [InlineData(BevelOutputStyle.FlatHtml)]
    public async Task EveryLink_ResolvesToExportedFile(BevelOutputStyle style)
    {
        var dist = Path.Combine(_root, $"dist-{style}");
        await using var app = Build(o =>
        {
            o.OutputStyle = style;
            o.OutputPath = dist;
        });
        MapSite(app);
        await app.ExportStaticSiteAsync(cancellationToken: TestContext.Current.CancellationToken);

        var hrefs = Directory.GetFiles(dist, "*.html", SearchOption.AllDirectories)
            .SelectMany(f => Regex.Matches(File.ReadAllText(f), "href=\"(/[^\"]*)\"").Select(m => m.Groups[1].Value))
            .Distinct().ToList();
        Assert.True(hrefs.Count >= 5, string.Join(",", hrefs));

        foreach (var href in hrefs)
        {
            var rel = href.TrimStart('/');
            var exact = Path.Combine(dist, rel);
            var ok = style == BevelOutputStyle.FlatHtml
                ? File.Exists(exact)
                : File.Exists(exact) || File.Exists(Path.Combine(exact, "index.html"));
            Assert.True(ok, $"{style}: href '{href}' does not resolve to an exported file");
        }

        if (style == BevelOutputStyle.FlatHtml)
        {
            Assert.True(File.Exists(Path.Combine(dist, "about.html")));
            Assert.True(File.Exists(Path.Combine(dist, "posts", "first.html")));
            Assert.Contains("href=\"/posts/first.html\"", File.ReadAllText(Path.Combine(dist, "links.html")));
        }
    }

    [Fact]
    public async Task FlatHtml_LiveApp_ServesLinkedUrls()
    {
        await using var app = Build(o => o.OutputStyle = BevelOutputStyle.FlatHtml, testServer: true);
        MapSite(app);
        await app.StartAsync(TestContext.Current.CancellationToken);
        var client = app.GetTestClient();
        foreach (var url in new[] { "/about.html", "/about", "/posts/first.html", "/posts/first", "/rss.xml" })
        {
            var resp = await client.GetAsync(url, TestContext.Current.CancellationToken);
            Assert.True(resp.IsSuccessStatusCode, $"{url} -> {(int)resp.StatusCode}");
        }

        Assert.Equal(HttpStatusCode.NotFound,
            (await client.GetAsync("/posts/nope.html", TestContext.Current.CancellationToken)).StatusCode);
        await app.StopAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task DirectoryIndex_LiveApp_DoesNotMapHtmlAlias()
    {
        await using var app = Build(testServer: true);
        MapSite(app);
        await app.StartAsync(TestContext.Current.CancellationToken);
        var resp = await app.GetTestClient().GetAsync("/about.html", TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.NotFound, resp.StatusCode);
        await app.StopAsync(TestContext.Current.CancellationToken);
    }
}
