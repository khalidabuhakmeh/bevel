using System.Net;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Bevel.Tests.Components;
using Xunit;

namespace Bevel.Tests;

/// <summary>Live Bevel endpoints must beat stale exported files sitting in wwwroot.</summary>
public sealed class PrecedenceTests : IDisposable
{
    public enum Pipeline
    {
        Implicit,
        StaticBeforeRouting,
        StaticAfterRouting
    }

    private readonly string _root = Path.Combine(Path.GetTempPath(), $"bevel-prec-{Guid.NewGuid():N}");

    public PrecedenceTests()
    {
        Directory.CreateDirectory(Www);
    }

    private string Www => Path.Combine(_root, "wwwroot");

    private static string[] DirectoryUrls =>
    [
        "/", "/index.html", "/about", "/about/", "/about/index.html", "/posts/first", "/posts/first/index.html",
        "/rss.xml"
    ];

    private static string[] FlatUrls =>
    [
        "/", "/index.html", "/about", "/about.html", "/posts/first", "/posts/first.html", "/rss.xml"
    ];

    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, true);
    }

    private void WriteStaleFiles(BevelOutputStyle style)
    {
        var files = style == BevelOutputStyle.DirectoryIndex
            ? new[] { "index.html", "about/index.html", "posts/first/index.html", "rss.xml" }
            : ["index.html", "about.html", "posts/first.html", "rss.xml"];
        foreach (var rel in files)
        {
            var path = Path.Combine(Www, rel.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, "STALE-EXPORTED-FILE");
        }

        File.WriteAllText(Path.Combine(Www, "bevel-test.css"), "css-ok");
    }

    [Fact]
    public async Task StaticFiles_AreNotShadowedBy_TwoSegmentParameterRoute()
    {
        Directory.CreateDirectory(Path.Combine(Www, "css"));
        File.WriteAllText(Path.Combine(Www, "css", "bevel-prec.css"), "css-ok");
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
            { ContentRootPath = _root, WebRootPath = Www, EnvironmentName = "Development" });
        builder.WebHost.UseTestServer();
        builder.Services.AddSingleton<TestArticleStore>();
        builder.Services.AddBevel(o =>
        {
            o.ExportOnStart = false;
            o.IsDevelopment = true;
        });
        await using var app = builder.Build();
        app.UseRouting(); // static files AFTER routing: only the matcher policy lets the file through
        app.UseStaticFiles();
        app.MapStatic("/{section}/{slug}", (string section, string slug) => BevelResults.Html("page"));
        await app.StartAsync(TestContext.Current.CancellationToken);

        var res = await app.GetTestClient().GetAsync("/css/bevel-prec.css", TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        Assert.Equal("css-ok", await res.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        Assert.Equal("text/css", res.Content.Headers.ContentType?.MediaType);
        await app.StopAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task Bevel_DoesNotBypass_AppAuthorizationOnStaticFiles_AndPagesStillMatch()
    {
        Directory.CreateDirectory(Path.Combine(Www, "secret"));
        File.WriteAllText(Path.Combine(Www, "secret", "x.txt"), "TOP-SECRET");
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
            { ContentRootPath = _root, WebRootPath = Www, EnvironmentName = "Development" });
        builder.WebHost.UseTestServer();
        builder.Services.AddBevel(o =>
        {
            o.ExportOnStart = false;
            o.IsDevelopment = true;
        });
        await using var app = builder.Build();
        app.Use(async (ctx, next) =>
        {
            if (ctx.Request.Path.StartsWithSegments("/secret"))
            {
                ctx.Response.StatusCode = 401;
                return;
            }

            await next();
        });
        app.UseRouting(); // static files AFTER routing: only the matcher policy lets the file through
        app.UseStaticFiles();
        app.MapStatic("/{section}/{slug}", (string section, string slug) => BevelResults.Html("page"));
        await app.StartAsync(TestContext.Current.CancellationToken);
        var client = app.GetTestClient();

        var secret = await client.GetAsync("/secret/x.txt", TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.Unauthorized, secret.StatusCode);
        Assert.DoesNotContain("TOP-SECRET",
            await secret.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));

        var page = await client.GetAsync("/docs/intro", TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, page.StatusCode);
        Assert.Equal("page", await page.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        await app.StopAsync(TestContext.Current.CancellationToken);
    }

    public enum Guard
    {
        Authorization,
        FallbackPolicy,
        EndpointFilter,
        GroupFilter,
        None
    }

    private async Task<WebApplication> BuildGuarded(Guard guard, bool staticFirst)
    {
        Directory.CreateDirectory(Path.Combine(Www, "secret"));
        Directory.CreateDirectory(Path.Combine(Www, "css"));
        File.WriteAllText(Path.Combine(Www, "secret", "x.txt"), "TOP-SECRET");
        File.WriteAllText(Path.Combine(Www, "css", "bevel-guard.css"), "body{}");
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
            { ContentRootPath = _root, WebRootPath = Www, EnvironmentName = "Development" });
        builder.WebHost.UseTestServer();
        builder.Services.AddBevel(o =>
        {
            o.ExportOnStart = false;
            o.IsDevelopment = true;
        });
        builder.Services.AddAuthentication("t").AddCookie("t");
        builder.Services.AddAuthorization(o =>
        {
            if (guard == Guard.FallbackPolicy)
                o.FallbackPolicy = new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build();
        });
        var app = builder.Build();
        if (staticFirst) app.UseStaticFiles();
        app.UseRouting();
        app.UseAuthentication();
        app.UseAuthorization();
        if (!staticFirst) app.UseStaticFiles();

        Task<IResult> Page(string section, string slug) => Task.FromResult(BevelResults.Html("page"));

        EndpointFilterDelegate Deny(EndpointFilterFactoryContext _, EndpointFilterDelegate next) =>
            _ => ValueTask.FromResult<object?>(Results.StatusCode(403));

        if (guard == Guard.GroupFilter)
        {
            var group = app.MapGroup("");
            group.AddEndpointFilterFactory(Deny);
            group.MapStatic("/{section}/{slug}", Page);
        }
        else
        {
            var route = app.MapStatic("/{section}/{slug}", Page);
            if (guard == Guard.Authorization) route.RequireAuthorization();
            if (guard == Guard.EndpointFilter) route.AddEndpointFilterFactory(Deny);
        }

        await app.StartAsync(TestContext.Current.CancellationToken);
        return app;
    }

    [Theory]
    [InlineData(Guard.Authorization, true)]
    [InlineData(Guard.Authorization, false)]
    [InlineData(Guard.FallbackPolicy, true)]
    [InlineData(Guard.FallbackPolicy, false)]
    [InlineData(Guard.EndpointFilter, true)]
    [InlineData(Guard.EndpointFilter, false)]
    [InlineData(Guard.GroupFilter, true)]
    [InlineData(Guard.GroupFilter, false)]
    public async Task GuardedBevelRoute_AlwaysBeats_ExistingWebRootFile(Guard guard, bool staticFirst)
    {
        await using var app = await BuildGuarded(guard, staticFirst);
        var client = app.GetTestClient();
        var ct = TestContext.Current.CancellationToken;

        var existing = await client.GetAsync("/secret/x.txt", ct);
        var missing = await client.GetAsync("/secret/missing.txt", ct);
        Assert.DoesNotContain("TOP-SECRET", await existing.Content.ReadAsStringAsync(ct));
        Assert.NotEqual(HttpStatusCode.OK, existing.StatusCode);
        Assert.Equal(missing.StatusCode, existing.StatusCode); // no existence oracle
        Assert.True(existing.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Redirect
            or HttpStatusCode.Forbidden, existing.StatusCode.ToString());
        await app.StopAsync(ct);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task UnguardedBevelRoute_YieldsToExistingFile_AndServesPageOtherwise(bool staticFirst)
    {
        await using var app = await BuildGuarded(Guard.None, staticFirst);
        var client = app.GetTestClient();
        var ct = TestContext.Current.CancellationToken;

        var css = await client.GetAsync("/css/bevel-guard.css", ct);
        Assert.Equal(HttpStatusCode.OK, css.StatusCode);
        Assert.Equal("text/css", css.Content.Headers.ContentType?.MediaType);
        Assert.Equal("body{}", await css.Content.ReadAsStringAsync(ct));

        var page = await client.GetAsync("/css/missing", ct);
        Assert.Equal(HttpStatusCode.OK, page.StatusCode);
        Assert.Equal("page", await page.Content.ReadAsStringAsync(ct));
        await app.StopAsync(ct);
    }

    private WebApplication Build(Pipeline pipeline, BevelOutputStyle style, string env = "Development",
        Action<WebApplication>? extra = null)
    {
        WriteStaleFiles(style);
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
            { ContentRootPath = _root, WebRootPath = Www, EnvironmentName = env });
        builder.WebHost.UseTestServer();
        builder.Services.AddSingleton<TestArticleStore>();
        builder.Services.AddBevel(o =>
        {
            o.ExportOnStart = false;
            o.IsDevelopment = true;
            o.OutputStyle = style;
        });
        var app = builder.Build();

        switch (pipeline)
        {
            case Pipeline.Implicit:
                app.UseDefaultFiles();
                app.UseStaticFiles();
                break;
            case Pipeline.StaticBeforeRouting:
                app.UseDefaultFiles();
                app.UseStaticFiles();
                app.UseRouting();
                break;
            case Pipeline.StaticAfterRouting:
                app.UseRouting();
                app.UseDefaultFiles();
                app.UseStaticFiles();
                break;
        }

        extra?.Invoke(app);
        app.MapStatic<TestHomePage>("/");
        app.MapStatic<TestHomePage>("/about");
        app.MapStatic<TestPostPage>("/posts/{Slug}", (TestArticleStore s) => s.Articles);
        app.MapStatic("/rss.xml", () => BevelResults.Xml("<rss>LIVE</rss>"));
        return app;
    }

    private static async Task AssertLive(WebApplication app, IEnumerable<string> urls)
    {
        await app.StartAsync(TestContext.Current.CancellationToken);
        var client = app.GetTestClient();
        foreach (var url in urls)
        {
            var resp = await client.GetAsync(url, TestContext.Current.CancellationToken);
            var body = await resp.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
            Assert.True(resp.StatusCode == HttpStatusCode.OK, $"{url} -> {(int)resp.StatusCode}");
            Assert.DoesNotContain("STALE", body);
        }

        var css = await client.GetStringAsync("/bevel-test.css", TestContext.Current.CancellationToken);
        Assert.Equal("css-ok", css); // ordinary static files keep working
        await app.StopAsync(TestContext.Current.CancellationToken);
    }

    [Theory]
    [InlineData(Pipeline.Implicit)]
    [InlineData(Pipeline.StaticBeforeRouting)]
    [InlineData(Pipeline.StaticAfterRouting)]
    public async Task DirectoryIndex_EndpointsBeatStaleFiles(Pipeline pipeline)
    {
        await using var app = Build(pipeline, BevelOutputStyle.DirectoryIndex);
        await AssertLive(app, DirectoryUrls);
    }

    [Theory]
    [InlineData(Pipeline.Implicit)]
    [InlineData(Pipeline.StaticBeforeRouting)]
    [InlineData(Pipeline.StaticAfterRouting)]
    public async Task FlatHtml_EndpointsBeatStaleFiles(Pipeline pipeline)
    {
        await using var app = Build(pipeline, BevelOutputStyle.FlatHtml);
        await AssertLive(app, FlatUrls);
    }

    [Theory]
    [InlineData(Pipeline.Implicit)]
    [InlineData(Pipeline.StaticBeforeRouting)]
    public async Task Production_Default_EndpointsStillWin(Pipeline pipeline)
    {
        await using var app = Build(pipeline, BevelOutputStyle.DirectoryIndex, "Production");
        await AssertLive(app, DirectoryUrls);
    }

    [Fact]
    public async Task ManifestFile_IsNotServed()
    {
        File.WriteAllText(Path.Combine(Www, ".bevel-output.json"), "{}");
        await using var app = Build(Pipeline.Implicit, BevelOutputStyle.DirectoryIndex);
        await app.StartAsync(TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.NotFound,
            (await app.GetTestClient().GetAsync("/.bevel-output.json", TestContext.Current.CancellationToken))
            .StatusCode);
        await app.StopAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    ///     MapStaticAssets maps every file as a literal endpoint. Simulate it with literal endpoints at the exported file
    ///     URLs:
    ///     Bevel must win without an AmbiguousMatchException.
    /// </summary>
    [Theory]
    [InlineData(BevelOutputStyle.DirectoryIndex)]
    [InlineData(BevelOutputStyle.FlatHtml)]
    public async Task EndpointBasedStaticAssets_DoNotConflict_AndBevelWins(BevelOutputStyle style)
    {
        await using var app = Build(Pipeline.Implicit, style, extra: a =>
        {
            foreach (var url in new[]
                     {
                         "/index.html", "/about/index.html", "/posts/first/index.html", "/about.html",
                         "/posts/first.html", "/rss.xml", "/bevel-test.css"
                     }) a.MapGet(url, () => url == "/bevel-test.css" ? "css-ok" : "STALE-ASSET-ENDPOINT");
        });
        await AssertLive(app, style == BevelOutputStyle.DirectoryIndex
            ? ["/", "/index.html", "/about/index.html", "/posts/first/index.html", "/rss.xml"]
            : ["/", "/index.html", "/about.html", "/posts/first.html", "/rss.xml"]);
    }
}
