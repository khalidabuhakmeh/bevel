using System.Net;
using Bevel.Tests.Components;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Bevel.Tests;

/// <summary>The opt-in canonical trailing-slash 301 on Bevel page endpoints (live and exported serving).</summary>
public sealed class TrailingSlashServingTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"bevel-slashserve-{Guid.NewGuid():N}");

    public TrailingSlashServingTests()
    {
        Directory.CreateDirectory(Www);
    }

    private string Www => Path.Combine(_root, "wwwroot");

    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, true);
    }

    private WebApplication Build(BevelTrailingSlash slash, bool live = true, bool redirect = true,
        string pathBase = "", string? requestPathBase = null, string? outputPath = null,
        Action<WebApplication>? map = null, bool devTools = false)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            ContentRootPath = _root, WebRootPath = Www,
            EnvironmentName = live ? "Development" : "Production"
        });
        builder.WebHost.UseTestServer();
        builder.Services.AddSingleton<TestArticleStore>();
        builder.Services.AddAuthentication("Test")
            .AddScheme<AuthenticationSchemeOptions, TestAuthHandler>("Test", _ => { });
        builder.Services.AddAuthorization();
        builder.Services.AddBevel(o =>
        {
            o.ExportOnStart = false;
            o.IsDevelopment = live;
            o.TrailingSlash = slash;
            o.RedirectToCanonicalSlash = redirect;
            o.PathBase = pathBase;
            o.OutputPath = outputPath;
            o.SiteUrl = "https://example.test";
        });
        var app = builder.Build();
        if (requestPathBase is not null) app.UsePathBase(requestPathBase);
        app.UseAuthentication();
        app.UseAuthorization();
        app.MapStatic<TestHomePage>("/");
        app.MapStatic<TestPostPage>("/posts/{Slug}", (TestArticleStore s) => s.Articles);
        app.MapStatic("/rss.xml", () => BevelResults.Xml("<rss/>"));
        app.MapStaticPaged<TestPagedPage>("/archive/page/{PageNumber}", (TestArticleStore s) => s.Articles,
            2, true, "/archive");
        app.MapGet("/other", () => Results.Text("other"));
        map?.Invoke(app);
        return app;
    }

    private static async Task<HttpResponseMessage> Send(WebApplication app, string url, string method = "GET",
        params (string, string)[] headers)
    {
        var client = app.GetTestClient();
        var request = new HttpRequestMessage(new HttpMethod(method), url);
        foreach (var (k, v) in headers) request.Headers.TryAddWithoutValidation(k, v);
        return await client.SendAsync(request, TestContext.Current.CancellationToken);
    }

    private async Task<WebApplication> Started(Func<WebApplication> factory, bool export)
    {
        var app = factory();
        if (export) await app.ExportStaticSiteAsync(cancellationToken: TestContext.Current.CancellationToken);
        await app.StartAsync(TestContext.Current.CancellationToken);
        return app;
    }

    // ---- 8.4 redirect matrix (live and production) ----

    [Theory]
    [InlineData(true, BevelTrailingSlash.Always, "/posts/first?x=1", "/posts/first/?x=1")]
    [InlineData(true, BevelTrailingSlash.Always, "/posts/first", "/posts/first/")]
    [InlineData(true, BevelTrailingSlash.Never, "/posts/first/?x=1", "/posts/first?x=1")]
    [InlineData(false, BevelTrailingSlash.Always, "/posts/first?x=1", "/posts/first/?x=1")]
    [InlineData(false, BevelTrailingSlash.Never, "/posts/first/", "/posts/first")]
    public async Task NonCanonicalForm_Redirects301(bool live, BevelTrailingSlash slash, string url, string location)
    {
        await using var app = await Started(() => Build(slash, live), !live);
        var resp = await Send(app, url);
        Assert.Equal(HttpStatusCode.MovedPermanently, resp.StatusCode);
        Assert.Equal(location, resp.Headers.Location?.OriginalString);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task CanonicalForm_Serves200(bool live)
    {
        await using var app = await Started(() => Build(BevelTrailingSlash.Always, live), !live);
        Assert.Equal(HttpStatusCode.OK, (await Send(app, "/posts/first/")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Send(app, "/")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Send(app, "/rss.xml")).StatusCode);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Redirect_CarriesConfiguredPathBase(bool live)
    {
        await using var app = await Started(
            () => Build(BevelTrailingSlash.Always, live, pathBase: "/bevel"), !live);
        var resp = await Send(app, "/posts/first?x=1");
        Assert.Equal(HttpStatusCode.MovedPermanently, resp.StatusCode);
        Assert.Equal("/bevel/posts/first/?x=1", resp.Headers.Location?.OriginalString);
    }

    [Fact]
    public async Task Redirect_CarriesRequestPathBase_WhenNoneConfigured()
    {
        await using var app = await Started(
            () => Build(BevelTrailingSlash.Always, requestPathBase: "/repo"), false);
        var resp = await Send(app, "/repo/posts/first?x=1");
        Assert.Equal(HttpStatusCode.MovedPermanently, resp.StatusCode);
        Assert.Equal("/repo/posts/first/?x=1", resp.Headers.Location?.OriginalString);
    }

    [Fact]
    public async Task Head_GetsRedirect_Post_DoesNot()
    {
        await using var app = await Started(() => Build(BevelTrailingSlash.Always), false);
        Assert.Equal(HttpStatusCode.MovedPermanently, (await Send(app, "/posts/first", "HEAD")).StatusCode);
        var post = await Send(app, "/posts/first", "POST");
        Assert.NotEqual(HttpStatusCode.MovedPermanently, post.StatusCode);
    }

    [Fact]
    public async Task Aliases_NonBevelEndpoints_RootAndExtensions_AreNotRedirected()
    {
        await using var app = await Started(() => Build(BevelTrailingSlash.Always), false);
        Assert.Equal(HttpStatusCode.OK, (await Send(app, "/posts/first/index.html")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Send(app, "/index.html")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Send(app, "/other")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Send(app, "/")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Send(app, "/rss.xml")).StatusCode);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Default_BothFormsServe200(bool live)
    {
        await using var app = await Started(() => Build(BevelTrailingSlash.Default, live), !live);
        Assert.Equal(HttpStatusCode.OK, (await Send(app, "/posts/first")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Send(app, "/posts/first/")).StatusCode);
    }

    [Theory]
    [InlineData(BevelTrailingSlash.Always)]
    [InlineData(BevelTrailingSlash.Never)]
    public async Task RedirectDisabled_BothFormsServe200(BevelTrailingSlash slash)
    {
        await using var app = await Started(() => Build(slash, redirect: false), false);
        Assert.Equal(HttpStatusCode.OK, (await Send(app, "/posts/first")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Send(app, "/posts/first/")).StatusCode);
    }

    // ---- open redirect guard and redirect scope ----

    private static void MapCatchAll(WebApplication app)
    {
        // A component page on a catch-all (redirect applies) and a handler catch-all.
        app.MapStatic<TestPostPage>("/{**Slug}", (TestArticleStore s) => s.Articles);
    }

    private static void AssertSafeLocation(HttpResponseMessage resp)
    {
        var loc = resp.Headers.Location?.OriginalString;
        if (loc is null) return;
        Assert.StartsWith("/", loc);
        Assert.False(loc.StartsWith("//", StringComparison.Ordinal), loc);
        Assert.False(loc.StartsWith("/\\", StringComparison.Ordinal), loc);
    }

    [Theory]
    [InlineData(BevelTrailingSlash.Always, "http://localhost//evil.example/x")]
    [InlineData(BevelTrailingSlash.Never, "http://localhost//evil.example/x/")]
    [InlineData(BevelTrailingSlash.Always, "http://localhost/\\evil.example/x")]
    [InlineData(BevelTrailingSlash.Never, "http://localhost/\\evil.example/x/")]
    [InlineData(BevelTrailingSlash.Always, "http://localhost/%2F%2Fevil.example/x")]
    [InlineData(BevelTrailingSlash.Never, "http://localhost/%2F%2Fevil.example/x/")]
    [InlineData(BevelTrailingSlash.Always, "http://localhost/%5Cevil.example/x")]
    [InlineData(BevelTrailingSlash.Never, "http://localhost/%5Cevil.example/x/")]
    public async Task CatchAll_ProtocolRelativePaths_NeverRedirectToAnotherOrigin(BevelTrailingSlash slash, string url)
    {
        await using var app = await Started(() => Build(slash, map: MapCatchAll), false);
        var resp = await Send(app, url);
        AssertSafeLocation(resp);
        if (url.Contains("//evil", StringComparison.Ordinal) || url.Contains("/\\evil", StringComparison.Ordinal))
            Assert.NotEqual(HttpStatusCode.MovedPermanently, resp.StatusCode);
    }

    [Theory]
    [InlineData("/ok/", true)]
    [InlineData("/", true)]
    [InlineData("//evil.example/x", false)]
    [InlineData("/\\evil.example/x", false)]
    [InlineData("evil", false)]
    [InlineData("", false)]
    [InlineData("/a\r\nSet-Cookie: x=1", false)]
    [InlineData("/%2F%2Fevil.example/x/", true)]
    public void IsLocal(string location, bool expected)
    {
        Assert.Equal(expected, BevelSafeUrl.IsLocal(location));
    }

    [Fact]
    public async Task RequestPathBase_ThatWouldProduceDoubleSlash_IsNotRedirected()
    {
        await using var app = await Started(
            () => Build(BevelTrailingSlash.Always, requestPathBase: "/", map: MapCatchAll), false);
        AssertSafeLocation(await Send(app, "http://localhost//evil.example/x"));
    }

    [Fact]
    public async Task ConfiguredPathBase_WithBackslash_NeverProducesUnsafeLocation()
    {
        // BevelPathBase.Normalize permits a backslash inside a segment; the result stays a single-slash local URL.
        await using var app = await Started(
            () => Build(BevelTrailingSlash.Always, pathBase: "/a\\b", map: MapCatchAll), false);
        var resp = await Send(app, "/posts/first");
        AssertSafeLocation(resp);
        Assert.StartsWith("/a", resp.Headers.Location?.OriginalString);
    }

    [Theory]
    [InlineData(BevelTrailingSlash.Default)]
    [InlineData(BevelTrailingSlash.Always)]
    public async Task PagedFirstPage_WithUnsafePathBase_IsNotRedirectedOffOrigin(BevelTrailingSlash slash)
    {
        // A path base starting "/\" would turn the page-1 redirect into "/\evil.example/archive/" (another origin).
        await using var app = await Started(() => Build(slash, pathBase: "/\\evil.example"), false);
        foreach (var url in new[] { "/archive/page/1", "/archive/page/1/" })
        {
            var resp = await Send(app, url);
            AssertSafeLocation(resp);
            Assert.NotEqual(HttpStatusCode.MovedPermanently, resp.StatusCode);
        }
    }

    [Theory]
    [InlineData(BevelTrailingSlash.Always, true)]
    [InlineData(BevelTrailingSlash.Always, false)]
    [InlineData(BevelTrailingSlash.Never, true)]
    [InlineData(BevelTrailingSlash.Never, false)]
    public async Task HandlerRoutes_AreNotRedirected_BothFormsServe200(BevelTrailingSlash slash, bool live)
    {
        await using var app = await Started(() => Build(slash, live, map: a =>
        {
            a.MapStatic("/data", () => Results.Json(new { ok = true }));
            a.MapStaticItems("/items/{Slug}", (TestArticleStore s) => s.Articles,
                (TestBlogArticle i, IServiceProvider _, CancellationToken _) =>
                    Task.FromResult(BevelResults.Html(i.Slug)));
        }), !live);
        foreach (var url in new[] { "/data", "/data/", "/items/first", "/items/first/" })
        {
            var resp = await Send(app, url);
            Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
            Assert.Null(resp.Headers.Location);
        }
    }

    [Fact]
    public async Task ComponentPage_StillRedirects_WhileHandlerRouteDoesNot()
    {
        await using var app = await Started(() => Build(BevelTrailingSlash.Always, map: a =>
            a.MapStatic("/data", () => Results.Json(new { ok = true }))), false);
        Assert.Equal(HttpStatusCode.MovedPermanently, (await Send(app, "/posts/first")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Send(app, "/data")).StatusCode);
    }

    // ---- 8.5 paging one hop ----

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Paging_FirstPage_OneHopToCanonicalRoot(bool live)
    {
        await using var app = await Started(() => Build(BevelTrailingSlash.Always, live), !live);
        foreach (var url in new[] { "/archive/page/1", "/archive/page/1/" })
        {
            var resp = await Send(app, url);
            Assert.Equal(HttpStatusCode.MovedPermanently, resp.StatusCode);
            Assert.Equal("/archive/", resp.Headers.Location?.OriginalString);
        }

        var page2 = await Send(app, "/archive/page/2");
        Assert.Equal(HttpStatusCode.MovedPermanently, page2.StatusCode);
        Assert.Equal("/archive/page/2/", page2.Headers.Location?.OriginalString);
        Assert.Equal(HttpStatusCode.OK, (await Send(app, "/archive/page/2/")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Send(app, "/archive/")).StatusCode);
        Assert.Equal(HttpStatusCode.MovedPermanently, (await Send(app, "/archive")).StatusCode);
    }

    // ---- 8.6 authorization runs before the redirect ----

    [Fact]
    public async Task NonCanonicalForm_OfProtectedRoute_ChallengesInsteadOfRedirecting()
    {
        await using var app = await Started(() => Build(BevelTrailingSlash.Always, map: a =>
            a.MapStatic<TestPostPage>("/secret/{Slug}", (TestArticleStore s) => s.Articles)
                .RequireAuthorization()), false);
        var anon = await Send(app, "/secret/first");
        Assert.Equal(HttpStatusCode.Unauthorized, anon.StatusCode);
        Assert.Null(anon.Headers.Location);

        var user = await Send(app, "/secret/first", "GET", ("X-Test-User", "1"));
        Assert.Equal(HttpStatusCode.MovedPermanently, user.StatusCode);
    }

    // ---- 8.7 export is unaffected ----

    [Fact]
    public async Task Export_Always_ProducesSameFileSetAndRoutesAsDefault()
    {
        var sets = new List<string[]>();
        foreach (var slash in new[] { BevelTrailingSlash.Default, BevelTrailingSlash.Always })
        {
            var dist = Path.Combine(_root, "dist-" + slash);
            await using var app = Build(slash, live: false, outputPath: dist);
            var result = await app.ExportStaticSiteAsync(cancellationToken: TestContext.Current.CancellationToken);
            Assert.All(result.Files, f => Assert.True(File.Exists(Path.Combine(dist, f.Route.TrimStart('/'))) ||
                                                      Directory.Exists(Path.Combine(dist, f.Route.TrimStart('/')))));
            sets.Add(Directory.EnumerateFiles(dist, "*", SearchOption.AllDirectories)
                .Select(f => Path.GetRelativePath(dist, f)).Order().ToArray());
        }

        Assert.Equal(sets[0], sets[1]);
        Assert.Contains(Path.Combine("posts", "first", "index.html"), sets[1]);
        Assert.DoesNotContain(sets[1], f => f.Contains("301", StringComparison.Ordinal));
        var html = await File.ReadAllTextAsync(Path.Combine(_root, "dist-Always", "posts", "first", "index.html"),
            TestContext.Current.CancellationToken);
        Assert.DoesNotContain("Moved Permanently", html);
    }

    // ---- 8.8 dev tools unaffected ----

    [Fact]
    public async Task DevToolsEndpoints_AreNotRedirected()
    {
        await using var host = await DevTools.DevToolsTestHost.StartAsync(o => o.TrailingSlash = BevelTrailingSlash.Always);
        var api = await host.SendAsync("/_bevel/api/v1/site");
        Assert.Equal(200, api.Status);
        var api2 = await host.SendAsync("/api/ping", devToolsHeader: false);
        Assert.Equal(200, api2.Status);
        var page = await host.SendAsync("/posts/first", devToolsHeader: false);
        Assert.Equal(301, page.Status);
    }
}
