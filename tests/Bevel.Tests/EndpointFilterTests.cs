using System.Net;
using System.Text;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Bevel.Tests.Components;
using Xunit;

namespace Bevel.Tests;

/// <summary>
///     User endpoint filters (tenant checks, feature flags, filter-based authorization) run before Bevel serves or
///     renders anything.
/// </summary>
public sealed class EndpointFilterTests : IDisposable
{
    // ---- every way of adding a filter beats exported-file serving --------------------------

    public enum Placement
    {
        AddEndpointFilter,
        FilterFactory,
        FinallyFactory,
        GroupAddEndpointFilter,
        GroupFinally
    }

    private readonly string _root = Path.Combine(Path.GetTempPath(), $"bevel-filters-{Guid.NewGuid():N}");
    private int _calls;

    public EndpointFilterTests()
    {
        Directory.CreateDirectory(Www);
    }

    private string Www => Path.Combine(_root, "wwwroot");

    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, true);
    }

    private WebApplication Build(string env, Action<WebApplication> map)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
            { ContentRootPath = _root, WebRootPath = Www, EnvironmentName = env });
        builder.WebHost.UseTestServer();
        builder.Services.AddSingleton<TestArticleStore>();
        builder.Services.AddBevel(o => o.ExportOnStart = false);
        var app = builder.Build();
        map(app);
        return app;
    }

    /// <summary>
    ///     Development renders live; Production serves exported files (exported first, without the user filters: export
    ///     never runs them).
    /// </summary>
    private async Task<WebApplication> Start(string env, Action<WebApplication> map,
        Action<WebApplication>? seedMap = null)
    {
        if (env == "Production")
        {
            await using var seed = Build("Development", seedMap ?? map);
            await seed.ExportStaticSiteAsync(cancellationToken: TestContext.Current.CancellationToken);
        }

        var app = Build(env, map);
        await app.StartAsync(TestContext.Current.CancellationToken);
        return app;
    }

    private static async Task<(HttpResponseMessage Response, string Body)> Get(HttpClient client, string url,
        HttpMethod? method = null)
    {
        var response = await client.SendAsync(new HttpRequestMessage(method ?? HttpMethod.Get, url),
            TestContext.Current.CancellationToken);
        return (response, await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
    }

    private void Pages(WebApplication app, Func<RouteHandlerBuilder, RouteHandlerBuilder> configure)
    {
        configure(app.MapStatic<TestHomePage>("/secret"));
        configure(app.MapStatic<TestPostPage>("/posts/{Slug}",
            () => new[] { new TestBlogArticle("first", "First", "b") }));
        configure(app.MapStatic("/data.json", () => BevelResults.Json(new { ok = true })));
    }

    [Theory]
    [InlineData("Development")]
    [InlineData("Production")]
    public async Task DenyingFilter_Wins_ExportedBytesAreNotServed(string env)
    {
        await using var app = await Start(env,
            a => Pages(a, b => b.AddEndpointFilter((c, n) => ValueTask.FromResult<object?>(Results.StatusCode(403)))),
            a => Pages(a, b => b));
        var client = app.GetTestClient();
        foreach (var url in new[] { "/secret", "/secret/index.html", "/posts/first", "/data.json" })
        {
            var (resp, body) = await Get(client, url);
            Assert.Equal(HttpStatusCode.Forbidden, resp.StatusCode);
            Assert.DoesNotContain("Welcome home", body);
            Assert.DoesNotContain("<!DOCTYPE", body);
            Assert.Null(resp.Headers.ETag);
        }

        await app.StopAsync(TestContext.Current.CancellationToken);
    }

    [Theory]
    [InlineData("Development")]
    [InlineData("Production")]
    public async Task FilterFactory_Variant_Wins_Too(string env)
    {
        await using var app = await Start(env,
            a => Pages(a,
                b => b.AddEndpointFilterFactory((ctx, next) =>
                    inv => ValueTask.FromResult<object?>(Results.Unauthorized()))),
            a => Pages(a, b => b));
        var (resp, body) = await Get(app.GetTestClient(), "/secret");
        Assert.Equal(HttpStatusCode.Unauthorized, resp.StatusCode);
        Assert.DoesNotContain("Welcome home", body);
        await app.StopAsync(TestContext.Current.CancellationToken);
    }

    [Theory]
    [InlineData("Development")]
    [InlineData("Production")]
    public async Task AllowingFilter_RunsOncePerRequest_AndPageIsServed(string env)
    {
        await using var app = await Start(env, a => Pages(a, b => b.AddEndpointFilter(async (c, n) =>
        {
            Interlocked.Increment(ref _calls);
            return await n(c);
        })));
        var client = app.GetTestClient();
        _calls = 0;

        var (resp, body) = await Get(client, "/secret");
        Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
        Assert.Contains("Welcome home", body);
        Assert.Equal(env == "Production", resp.Headers.ETag is not null); // exported file vs live render
        Assert.Equal(1, _calls);

        var head = await Get(client, "/secret", HttpMethod.Head);
        Assert.Equal(HttpStatusCode.OK, head.Response.StatusCode);
        Assert.Empty(head.Body);
        Assert.Equal(2, _calls); // filters run for HEAD as well
        await app.StopAsync(TestContext.Current.CancellationToken);
    }

    [Theory]
    [InlineData("Development")]
    [InlineData("Production")]
    public async Task GroupLevelFilters_ApplyToBevelEndpoints(string env)
    {
        void Map(WebApplication a, bool deny)
        {
            var group = a.MapGroup("/tenant");
            if (deny) group.AddEndpointFilter((c, n) => ValueTask.FromResult<object?>(Results.StatusCode(403)));
            else
                group.AddEndpointFilter(async (c, n) =>
                {
                    Interlocked.Increment(ref _calls);
                    return await n(c);
                });
            group.MapStatic<TestHomePage>("/secret");
        }

        await using var denied = await Start(env, a => Map(a, true), a => Map(a, false));
        var (resp, body) = await Get(denied.GetTestClient(), "/tenant/secret");
        Assert.Equal(HttpStatusCode.Forbidden, resp.StatusCode);
        Assert.DoesNotContain("Welcome home", body);
        await denied.StopAsync(TestContext.Current.CancellationToken);
    }

    [Theory]
    [InlineData("Development")]
    [InlineData("Production")]
    public async Task GroupLevelFilter_ThatAllows_RunsAndPageIsServed(string env)
    {
        await using var app = await Start(env, a =>
        {
            var group = a.MapGroup("/tenant");
            group.AddEndpointFilter(async (c, n) =>
            {
                Interlocked.Increment(ref _calls);
                return await n(c);
            });
            group.MapStatic<TestHomePage>("/secret");
        });
        _calls = 0;
        var (resp, body) = await Get(app.GetTestClient(), "/tenant/secret");
        Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
        Assert.Contains("Welcome home", body);
        Assert.Equal(1, _calls);
        await app.StopAsync(TestContext.Current.CancellationToken);
    }

    // ---- re-execution together with filters -------------------------------------------------

    private void NotFoundSetup(WebApplication app, Func<RouteHandlerBuilder, RouteHandlerBuilder> on404)
    {
        app.UseStatusCodePagesWithReExecute("/404.html");
        on404(app.MapStatic<TestNotFoundPage>("/404.html"));
        app.MapStatic<TestHomePage>("/");
    }

    [Theory]
    [InlineData("Development")]
    [InlineData("Production")]
    public async Task Reexecution_WithAnAllowingFilterOnThe404Page_StillWritesStyledBody(string env)
    {
        await using var app = await Start(env, a => NotFoundSetup(a, b => b.AddEndpointFilter(async (c, n) =>
        {
            Interlocked.Increment(ref _calls);
            return await n(c);
        })));
        _calls = 0;
        var (resp, body) = await Get(app.GetTestClient(), "/nope");
        Assert.Equal(HttpStatusCode.NotFound, resp.StatusCode);
        Assert.Contains("NOT-FOUND-MARKER", body);
        Assert.Equal(1, _calls); // the filter ran during re-execution
        await app.StopAsync(TestContext.Current.CancellationToken);
    }

    [Theory]
    [InlineData("Development")]
    [InlineData("Production")]
    public async Task Reexecution_FilterThatShortCircuits_ItsResultWins(string env)
    {
        await using var app = await Start(env,
            a => NotFoundSetup(a,
                b => b.AddEndpointFilter((c, n) =>
                    ValueTask.FromResult<object?>(Results.Text("custom-from-filter", "text/plain", Encoding.UTF8,
                        418)))),
            a => NotFoundSetup(a, b => b));
        var (resp, body) = await Get(app.GetTestClient(), "/nope");
        Assert.Contains("custom-from-filter", body);
        Assert.DoesNotContain("NOT-FOUND-MARKER", body);
        Assert.Equal(418, (int)resp.StatusCode); // the filter's status is not overwritten with the stashed 404
        await app.StopAsync(TestContext.Current.CancellationToken);
    }

    private static ValueTask<object?> Deny(EndpointFilterInvocationContext c, EndpointFilterDelegate n)
    {
        return ValueTask.FromResult<object?>(Results.StatusCode(403));
    }

    private static void Deny(Placement placement, RouteHandlerBuilder builder)
    {
        switch (placement)
        {
            case Placement.AddEndpointFilter: builder.AddEndpointFilter(Deny); break;
            case Placement.FilterFactory:
                builder.AddEndpointFilterFactory((ctx, next) => inv => Deny(inv, next)); break;
            case Placement.FinallyFactory:
                builder.Finally(b => b.FilterFactories.Add((ctx, next) => inv => Deny(inv, next))); break;
        }
    }

    private static void MapPages(WebApplication app, Placement? placement)
    {
        IEndpointRouteBuilder target = app;
        var prefixed = placement is Placement.GroupAddEndpointFilter or Placement.GroupFinally;
        if (prefixed)
        {
            var group = app.MapGroup("/g");
            if (placement == Placement.GroupAddEndpointFilter) group.AddEndpointFilter(Deny);
            else
                ((IEndpointConventionBuilder)group).Finally(b =>
                    b.FilterFactories.Add((ctx, next) => inv => Deny(inv, next)));
            target = group;
        }

        void Apply(RouteHandlerBuilder b)
        {
            if (placement is not null && !prefixed) Deny(placement.Value, b);
        }

        Apply(target.MapStatic<TestHomePage>("/secret"));
        Apply(target.MapStatic<TestPostPage>("/posts/{Slug}",
            () => new[] { new TestBlogArticle("first", "First", "b") }));
        Apply(target.MapStaticPaged<TestPagedPage>("/archive/page/{PageNumber}",
            () => new[] { new TestBlogArticle("first", "First", "b"), new TestBlogArticle("second", "Second", "b") },
            1, true, "/archive"));
    }

    [Theory]
    [InlineData(Placement.AddEndpointFilter)]
    [InlineData(Placement.FilterFactory)]
    [InlineData(Placement.FinallyFactory)]
    [InlineData(Placement.GroupAddEndpointFilter)]
    [InlineData(Placement.GroupFinally)]
    public async Task DenyingFilter_InProduction_NeverReturnsExportedBytes_ForAnyPlacement(Placement placement)
    {
        var prefix = placement is Placement.GroupAddEndpointFilter or Placement.GroupFinally ? "/g" : "";
        var urls = new[]
        {
            "/secret", "/secret/index.html", "/posts/first", "/posts/first/index.html",
            "/archive", "/archive/index.html", "/archive/page/2", "/archive/page/2/index.html"
        }.Select(u => prefix + u).ToList();

        await using var development = await Start("Development", a => MapPages(a, placement));
        var expected = new Dictionary<string, HttpStatusCode>();
        foreach (var url in urls) expected[url] = (await Get(development.GetTestClient(), url)).Response.StatusCode;
        await development.StopAsync(TestContext.Current.CancellationToken);

        await using var production = await Start("Production", a => MapPages(a, placement), a => MapPages(a, null));
        foreach (var url in urls)
        {
            var (resp, body) = await Get(production.GetTestClient(), url);
            Assert.Equal(expected[url], resp.StatusCode); // exactly what live rendering does: the filter decides
            if (placement is not (Placement.FinallyFactory or Placement.GroupFinally))
            {
                Assert.Equal(HttpStatusCode.Forbidden, resp.StatusCode);
                Assert.Null(resp.Headers.ETag);
                Assert.DoesNotContain("<!DOCTYPE", body);
            }
            // Filter factories added in a Finally convention are never applied by ASP.NET Core (the handler pipeline is already built when
            // Finally runs), in Development as much as in Production, so there is nothing for exported-file serving to bypass.
        }

        await production.StopAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task AllowingFilters_InProduction_ServeTheExportedBytes_WithEtag()
    {
        string exported;
        await using (var seed = Build("Development", a => MapPages(a, null)))
        {
            await seed.ExportStaticSiteAsync(cancellationToken: TestContext.Current.CancellationToken);
        }

        exported = await File.ReadAllTextAsync(Path.Combine(Www, "posts", "first", "index.html"),
            TestContext.Current.CancellationToken);

        await using var app = Build("Production", a =>
        {
            var group = a.MapGroup("");
            group.AddEndpointFilter(async (c, n) =>
            {
                Interlocked.Increment(ref _calls);
                return await n(c);
            });
            ((IEndpointConventionBuilder)group).Finally(b => b.FilterFactories.Add((ctx, next) => async inv =>
            {
                Interlocked.Increment(ref _calls);
                return await next(inv);
            }));
            group.MapStatic<TestPostPage>("/posts/{Slug}", () => new[] { new TestBlogArticle("first", "First", "b") })
                .AddEndpointFilter(async (c, n) =>
                {
                    Interlocked.Increment(ref _calls);
                    return await n(c);
                });
        });
        await app.StartAsync(TestContext.Current.CancellationToken);
        _calls = 0;
        var (resp, body) = await Get(app.GetTestClient(), "/posts/first");
        Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
        Assert.Equal(exported, body); // byte-identical exported file
        Assert.NotNull(resp.Headers.ETag);
        Assert.True(_calls >= 2, $"filters ran {_calls} time(s)");
        await app.StopAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task CustomHandlerRoutes_AreServedFromTheExport_AfterTheirFilters_InProduction()
    {
        var counter = 0;

        void Map(WebApplication a)
        {
            a.MapStatic("/data.json", () => BevelResults.Json(new { n = Interlocked.Increment(ref counter) }))
                .AddEndpointFilter(async (c, n) =>
                {
                    Interlocked.Increment(ref _calls);
                    return await n(c);
                });
        }

        await using (var seed = Build("Development", Map))
        {
            await seed.ExportStaticSiteAsync(cancellationToken: TestContext.Current.CancellationToken);
        }

        var exported =
            await File.ReadAllTextAsync(Path.Combine(Www, "data.json"), TestContext.Current.CancellationToken);

        await using var app = Build("Production", Map);
        await app.StartAsync(TestContext.Current.CancellationToken);
        _calls = 0;
        counter = 100; // the handler's output now differs from the exported file
        var (resp, body) = await Get(app.GetTestClient(), "/data.json");
        Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
        Assert.Equal(exported, body); // the exported bytes, not the handler's current output
        Assert.DoesNotContain("101", body);
        Assert.NotNull(resp.Headers.ETag);
        Assert.Equal(100, counter); // the handler did not run
        Assert.Equal(1, _calls); // the user's filter did
        await app.StopAsync(TestContext.Current.CancellationToken);
    }
}
