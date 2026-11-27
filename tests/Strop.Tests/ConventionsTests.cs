using System.Net;
using System.Security.Claims;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Strop.Tests.Components;
using Xunit;

namespace Strop.Tests;

public sealed class TestAuthHandler(
    IOptionsMonitor<AuthenticationSchemeOptions> options,
    ILoggerFactory logger,
    UrlEncoder encoder)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        if (!Request.Headers.ContainsKey("X-Test-User")) return Task.FromResult(AuthenticateResult.NoResult());
        var identity = new ClaimsIdentity([new Claim("name", "t")], "Test");
        return Task.FromResult(AuthenticateResult.Success(
            new AuthenticationTicket(new ClaimsPrincipal(identity), "Test")));
    }
}

public sealed record TestTag(string Name);

public sealed class CollectingLoggerProvider : ILoggerProvider
{
    private readonly List<(LogLevel Level, string Message)> _entries = [];

    /// <summary>
    /// A snapshot of the log entries so far. Hosts log from background threads while tests read, so reads copy
    /// under the same lock the writers use instead of enumerating the live list.
    /// </summary>
    public IReadOnlyList<(LogLevel Level, string Message)> Entries
    {
        get
        {
            lock (_entries)
            {
                return [.. _entries];
            }
        }
    }

    public ILogger CreateLogger(string categoryName)
    {
        return new L(this);
    }

    public void Dispose()
    {
    }

    private sealed class L(CollectingLoggerProvider owner) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull
        {
            return null;
        }

        public bool IsEnabled(LogLevel logLevel)
        {
            return true;
        }

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            lock (owner._entries)
            {
                owner._entries.Add((logLevel, formatter(state, exception)));
            }
        }
    }
}

public sealed class ConventionsTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"strop-conv-{Guid.NewGuid():N}");

    public ConventionsTests()
    {
        Directory.CreateDirectory(_root);
    }

    // ---- export: fail closed ---------------------------------------------------------------

    private string Dist => Path.Combine(_root, "dist");

    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, true);
    }

    private WebApplication Build(StropOutputStyle style, CollectingLoggerProvider? logs = null,
        Action<AuthorizationOptions>? authorization = null)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { ContentRootPath = _root });
        builder.WebHost.UseTestServer();
        if (logs is not null) builder.Logging.AddProvider(logs);
        builder.Services.AddSingleton<TestArticleStore>();
        builder.Services.AddAuthentication("Test")
            .AddScheme<AuthenticationSchemeOptions, TestAuthHandler>("Test", _ => { });
        builder.Services.AddAuthorization(o => authorization?.Invoke(o));
        builder.Services.AddStrop(o =>
        {
            o.ExportOnStart = false;
            o.IsDevelopment = true;
            o.OutputStyle = style;
            o.OutputPath = Path.Combine(_root, "dist");
        });
        var app = builder.Build();
        app.UseAuthentication();
        app.UseAuthorization();
        return app;
    }

    private static void MapAll(WebApplication app, Func<RouteHandlerBuilder, RouteHandlerBuilder> conventions)
    {
        conventions(app.MapStatic<TestHomePage>("/secret"));
        conventions(app.MapStatic<TestPostPage>("/posts/{Slug}", (TestArticleStore s) => s.Articles));
        conventions(app.MapStatic("/data.json", () => StropResults.Json(new { ok = true })));
        conventions(app.MapStaticPaged<TestPagedPage>(
            "/archive/page/{PageNumber}", (TestArticleStore s) => s.Articles, 2, true, "/archive"));
    }

    [Theory]
    [InlineData(StropOutputStyle.DirectoryIndex, "/secret")]
    [InlineData(StropOutputStyle.DirectoryIndex, "/posts/first")]
    [InlineData(StropOutputStyle.DirectoryIndex, "/data.json")]
    [InlineData(StropOutputStyle.DirectoryIndex, "/archive/page/2")]
    [InlineData(StropOutputStyle.DirectoryIndex, "/archive")]
    [InlineData(StropOutputStyle.DirectoryIndex, "/secret/index.html")]
    [InlineData(StropOutputStyle.DirectoryIndex, "/posts/first/index.html")]
    [InlineData(StropOutputStyle.DirectoryIndex, "/archive/page/2/index.html")]
    [InlineData(StropOutputStyle.DirectoryIndex, "/archive/index.html")]
    [InlineData(StropOutputStyle.FlatHtml, "/secret")]
    [InlineData(StropOutputStyle.FlatHtml, "/secret.html")]
    [InlineData(StropOutputStyle.FlatHtml, "/posts/first")]
    [InlineData(StropOutputStyle.FlatHtml, "/posts/first.html")]
    [InlineData(StropOutputStyle.FlatHtml, "/archive/page/2")]
    [InlineData(StropOutputStyle.FlatHtml, "/archive/page/2.html")]
    [InlineData(StropOutputStyle.FlatHtml, "/archive")]
    [InlineData(StropOutputStyle.FlatHtml, "/archive.html")]
    public async Task RequireAuthorization_ProtectsEveryEndpointOfEveryForm(StropOutputStyle style, string url)
    {
        await using var app = Build(style);
        MapAll(app, b => b.RequireAuthorization());
        await app.StartAsync(TestContext.Current.CancellationToken);
        var client = app.GetTestClient();

        var anonymous = await client.GetAsync(url, TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);

        var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.Add("X-Test-User", "1");
        var authed = await client.SendAsync(request, TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, authed.StatusCode);
        await app.StopAsync(TestContext.Current.CancellationToken);
    }

    [Theory]
    [InlineData(StropOutputStyle.DirectoryIndex)]
    [InlineData(StropOutputStyle.FlatHtml)]
    public async Task WithMetadata_ReachesEveryMappedEndpoint(StropOutputStyle style)
    {
        await using var app = Build(style);
        MapAll(app, b => b.WithMetadata(new TestTag("x")));
        var all = ((IEndpointRouteBuilder)app).DataSources.SelectMany(d => d.Endpoints).OfType<RouteEndpoint>()
            .ToList();
        var tagged = all.Where(e => e.Metadata.GetMetadata<TestTag>() is not null).Select(e => e.RoutePattern.RawText)
            .ToHashSet();

        var expected = new HashSet<string?>
            { "/secret", "/posts/{Slug}", "/data.json", "/archive/page/{PageNumber}", "/archive" };
        if (style == StropOutputStyle.DirectoryIndex)
            expected.UnionWith([
                "/secret/index.html", "/posts/{Slug}/index.html", "/archive/page/{PageNumber}/index.html",
                "/archive/index.html"
            ]);
        if (style == StropOutputStyle.FlatHtml)
            expected.UnionWith([
                "/secret.html", "/posts/{Slug}.html", "/archive/page/{PageNumber}.html", "/archive.html"
            ]);
        Assert.Equal(expected, tagged);
        Assert.Equal(all.Count, tagged.Count); // nothing mapped outside the returned builders
    }

    [Fact]
    public async Task WithName_AppliesToSingleMapping()
    {
        await using var app = Build(StropOutputStyle.DirectoryIndex);
        app.MapStatic<TestHomePage>("/secret").WithName("secret-page");
        var endpoints = ((IEndpointRouteBuilder)app).DataSources.SelectMany(d => d.Endpoints).ToList();
        var named = Assert.Single(endpoints,
            e => e.Metadata.GetMetadata<IEndpointNameMetadata>() is not null); // aliases carry no name
        Assert.Equal("secret-page", named.Metadata.GetMetadata<IEndpointNameMetadata>()?.EndpointName);
    }

    [Fact]
    public async Task WithName_OnFlatHtmlMapping_DoesNotDuplicateNamesOnAlias()
    {
        await using var app = Build(StropOutputStyle.FlatHtml);
        app.MapStatic<TestHomePage>("/secret").WithName("secret-page");
        app.MapStaticPaged<TestPagedPage>("/archive/page/{PageNumber}", (TestArticleStore s) => s.Articles,
            2, true, "/archive").WithName("archive");
        await app.StartAsync(TestContext.Current.CancellationToken); // duplicate endpoint names would throw here
        var resp = await app.GetTestClient().GetAsync("/secret.html", TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
        await app.StopAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task CacheOutput_And_Cors_Smoke()
    {
        await using var app = Build(StropOutputStyle.FlatHtml);
        app.MapStatic<TestHomePage>("/secret").CacheOutput().DisableAntiforgery();
        await app.StartAsync(TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK,
            (await app.GetTestClient().GetAsync("/secret.html", TestContext.Current.CancellationToken)).StatusCode);
        await app.StopAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task Export_ProtectedRoute_FailsClosed_ListingEveryRoute_AndWritesNothing()
    {
        await using var app = Build(StropOutputStyle.FlatHtml);
        app.MapStatic<TestPostPage>("/admin/{Slug}", (TestArticleStore s) => s.Articles).RequireAuthorization();
        app.MapStatic<TestHomePage>("/open");
        app.MapStatic("/rss.xml", () => StropResults.Xml("<rss/>")).RequireAuthorization("Policy");

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            app.ExportStaticSiteAsync(cancellationToken: TestContext.Current.CancellationToken));
        Assert.Contains("/admin/{Slug}", ex.Message);
        Assert.Contains("/rss.xml", ex.Message);
        Assert.DoesNotContain("/open", ex.Message);
        Assert.Contains("ExcludeFromStaticExport()", ex.Message);
        Assert.Contains("AllowStaticExport()", ex.Message);
        Assert.False(Directory.Exists(Dist));
    }

    [Fact]
    public async Task ExcludeFromStaticExport_SkipsRoute_ButItIsStillServedLive()
    {
        await using var app = Build(StropOutputStyle.DirectoryIndex);
        app.MapStatic<TestPostPage>("/admin/{Slug}", (TestArticleStore s) => s.Articles).RequireAuthorization()
            .ExcludeFromStaticExport();
        app.MapStatic<TestHomePage>("/open");
        app.MapStatic<TestHomePage>("/hidden").ExcludeFromStaticExport(); // unprotected routes can opt out too

        var result = await app.ExportStaticSiteAsync(cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(["/open"], result.Files.Select(f => f.Route));
        Assert.False(Directory.Exists(Path.Combine(Dist, "admin")));
        Assert.Equal(["/open"], await app.Services.GetRequiredService<StropEndpointRegistry>()
            .GetAllRoutesAsync(app.Services, TestContext.Current.CancellationToken)); // sitemap-style listing agrees

        await app.StartAsync(TestContext.Current.CancellationToken);
        var client = app.GetTestClient();
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await client.GetAsync("/admin/first", TestContext.Current.CancellationToken)).StatusCode);
        Assert.Equal(HttpStatusCode.OK,
            (await client.GetAsync("/hidden", TestContext.Current.CancellationToken)).StatusCode);
        await app.StopAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task AllowStaticExport_ExportsProtectedRoute_AndWarnsByName()
    {
        var logs = new CollectingLoggerProvider();
        await using var app = Build(StropOutputStyle.FlatHtml, logs);
        app.MapStatic<TestPostPage>("/admin/{Slug}", (TestArticleStore s) => s.Articles).RequireAuthorization()
            .AllowStaticExport();
        app.MapStatic<TestHomePage>("/open");

        var result = await app.ExportStaticSiteAsync(cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(4, result.Files.Count);
        Assert.True(File.Exists(Path.Combine(Dist, "admin", "first.html")));
        var warning = Assert.Single(logs.Entries,
            e => e.Level == LogLevel.Warning && e.Message.Contains("Exporting /admin/{Slug}"));
        Assert.Contains("AllowStaticExport()", warning.Message);
    }

    [Fact]
    public async Task AllowAnonymousRoute_Exports_WithoutWarning()
    {
        var logs = new CollectingLoggerProvider();
        await using var app = Build(StropOutputStyle.DirectoryIndex, logs);
        app.MapStatic<TestHomePage>("/anon").RequireAuthorization().AllowAnonymous();
        var result = await app.ExportStaticSiteAsync(cancellationToken: TestContext.Current.CancellationToken);
        Assert.Single(result.Files);
        Assert.DoesNotContain(logs.Entries, e => e.Level == LogLevel.Warning);
    }

    [Fact]
    public async Task GroupLevelConventions_Apply()
    {
        await using var app = Build(StropOutputStyle.DirectoryIndex);
        var hidden = app.MapGroup("").RequireAuthorization().ExcludeFromStaticExport();
        hidden.MapStatic<TestHomePage>("/hidden");
        var blocked = app.MapGroup("").RequireAuthorization();
        blocked.MapStatic<TestHomePage>("/blocked");

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            app.ExportStaticSiteAsync(cancellationToken: TestContext.Current.CancellationToken));
        Assert.Contains("/blocked", ex.Message);
        Assert.DoesNotContain("/hidden", ex.Message);
    }

    [Fact]
    public async Task GroupLevel_ExcludeAndAllow_Export()
    {
        await using var app = Build(StropOutputStyle.DirectoryIndex);
        app.MapGroup("").RequireAuthorization().ExcludeFromStaticExport().MapStatic<TestHomePage>("/hidden");
        app.MapGroup("").RequireAuthorization().AllowStaticExport().MapStatic<TestHomePage>("/allowed");
        var result = await app.ExportStaticSiteAsync(cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(["/allowed"], result.Files.Select(f => f.Route));
    }

    [Fact]
    public async Task Link_ToExcludedRoute_FailsTheExport()
    {
        await using var app = Build(StropOutputStyle.DirectoryIndex);
        app.MapStatic<TestLinkerPage>("/linker");
        app.MapStatic<TestPostPage>("/posts/{Slug}", (TestArticleStore s) => s.Articles).ExcludeFromStaticExport();
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            app.ExportStaticSiteAsync(cancellationToken: TestContext.Current.CancellationToken));
        Assert.Contains("ExcludeFromStaticExport()", ex.Message);
        Assert.Contains("broken link", ex.Message);
        Assert.False(Directory.Exists(Dist));
    }

    // ---- fallback policy -------------------------------------------------------------------

    private static void Fallback(AuthorizationOptions o)
    {
        o.FallbackPolicy = new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build();
    }

    [Fact]
    public async Task FallbackPolicy_MakesEveryRouteProtected_ExportRefused()
    {
        await using var app = Build(StropOutputStyle.DirectoryIndex, authorization: Fallback);
        app.MapStatic<TestHomePage>("/about");
        app.MapStatic<TestPostPage>("/posts/{Slug}", (TestArticleStore s) => s.Articles);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            app.ExportStaticSiteAsync(cancellationToken: TestContext.Current.CancellationToken));
        Assert.Contains("FallbackPolicy", ex.Message);
        Assert.Contains("/about", ex.Message);
        Assert.Contains("/posts/{Slug}", ex.Message);
        Assert.False(Directory.Exists(Dist));
    }

    [Fact]
    public async Task FallbackPolicy_AllowAnonymous_Exports_Exclude_Skips_Allow_ExportsWithWarning()
    {
        var logs = new CollectingLoggerProvider();
        await using var app = Build(StropOutputStyle.DirectoryIndex, logs, Fallback);
        app.MapStatic<TestHomePage>("/public").AllowAnonymous();
        app.MapStatic<TestHomePage>("/hidden").ExcludeFromStaticExport();
        app.MapStatic<TestHomePage>("/forced").AllowStaticExport();

        var result = await app.ExportStaticSiteAsync(cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(["/public", "/forced"], result.Files.Select(f => f.Route));
        Assert.Single(logs.Entries, e => e.Level == LogLevel.Warning && e.Message.Contains("Exporting /forced"));
        Assert.DoesNotContain(logs.Entries, e => e.Level == LogLevel.Warning && e.Message.Contains("/public"));
    }

    [Fact]
    public async Task PolicyObjectAndNamedPolicy_AreProtected()
    {
        await using var app = Build(StropOutputStyle.DirectoryIndex);
        app.MapStatic<TestHomePage>("/a")
            .RequireAuthorization(new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build());
        app.MapStatic<TestHomePage>("/b").RequireAuthorization("Editors");
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            app.ExportStaticSiteAsync(cancellationToken: TestContext.Current.CancellationToken));
        Assert.Contains("/a", ex.Message);
        Assert.Contains("/b", ex.Message);
    }

    [Fact]
    public async Task NoAuthorizationServices_NoFalsePositives()
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { ContentRootPath = _root });
        builder.Services.AddStrop(o =>
        {
            o.ExportOnStart = false;
            o.OutputPath = Dist;
        });
        await using var app = builder.Build();
        app.MapStatic<TestHomePage>("/about");
        var result = await app.ExportStaticSiteAsync(cancellationToken: TestContext.Current.CancellationToken);
        Assert.Single(result.Files);
    }
}
