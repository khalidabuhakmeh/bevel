using System.Net;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Strop.Tests.Components;
using Xunit;

namespace Strop.Tests;

[Route("/home")]
public sealed class RoutedPage : ComponentBase
{
    [Parameter] public TestBlogArticle Article { get; set; } = default!;
}

public sealed class GroupsTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"strop-groups-{Guid.NewGuid():N}");

    public GroupsTests()
    {
        Directory.CreateDirectory(Www);
    }

    private string Www => Path.Combine(_root, "wwwroot");

    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, true);
    }

    private WebApplication Build(bool authz = false)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
            { ContentRootPath = _root, WebRootPath = Www });
        builder.WebHost.UseTestServer();
        builder.Services.AddSingleton<TestArticleStore>();
        if (authz)
        {
            builder.Services.AddAuthentication("Test")
                .AddScheme<AuthenticationSchemeOptions, TestAuthHandler>("Test", _ => { });
            builder.Services.AddAuthorization();
        }

        builder.Services.AddStrop(o =>
        {
            o.ExportOnStart = false;
            o.IsDevelopment = true;
            o.OutputPath = Path.Combine(_root, "out");
        });
        var app = builder.Build();
        if (authz)
        {
            app.UseAuthentication();
            app.UseAuthorization();
        }

        return app;
    }

    private static void MapAll(WebApplication app, bool seedRoot)
    {
        if (seedRoot) app.MapGet("/ping", () => "pong");
        var blog = app.MapGroup("/blog");
        blog.MapStatic<TestHomePage>("/about");
        blog.MapStatic<TestPostPage>("/posts/{Slug}", (TestArticleStore s) => s.Articles);
        blog.MapStaticPaged<TestPagedPage>("/archive/page/{PageNumber}", (TestArticleStore s) => s.Articles,
            2, true, "/archive");
        blog.MapStatic("/rss.xml", () => StropResults.Xml("<rss/>"));
        blog.MapGroup("/v2").MapStatic<TestHomePage>("/deep");
    }

    private static string Out(string root, string rel)
    {
        return Path.Combine(root, "out", rel.Replace('/', Path.DirectorySeparatorChar));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)] // group-only app: the root builder comes from the host, not from a root-level mapping
    public async Task Live_UrlsIncludeGroupPrefix(bool seedRoot)
    {
        await using var app = Build();
        MapAll(app, seedRoot);
        await app.StartAsync(TestContext.Current.CancellationToken);
        var client = app.GetTestClient();

        foreach (var url in new[]
                 {
                     "/blog/about", "/blog/about/index.html", "/blog/posts/first", "/blog/posts/first/index.html",
                     "/blog/archive", "/blog/archive/page/2", "/blog/rss.xml", "/blog/v2/deep"
                 })
            Assert.Equal(HttpStatusCode.OK,
                (await client.GetAsync(url, TestContext.Current.CancellationToken)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound,
            (await client.GetAsync("/about", TestContext.Current.CancellationToken)).StatusCode);

        var one = await client.GetAsync("/blog/archive/page/1", TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.MovedPermanently, one.StatusCode);
        Assert.Equal("/blog/archive", one.Headers.Location?.OriginalString);

        // After the host started, registry-level APIs (sitemaps, links) see the full routes without any ExportStaticSiteAsync call.
        var routes = await app.Services.GetRequiredService<StropEndpointRegistry>()
            .GetAllRoutesAsync(app.Services, TestContext.Current.CancellationToken);
        Assert.Contains("/blog/posts/second", routes);
        await app.StopAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task Export_WritesGroupPrefixedPaths()
    {
        await using var app = Build();
        MapAll(app, false);
        var result = await app.ExportStaticSiteAsync(cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(
            [
                "/blog/about", "/blog/posts/first", "/blog/posts/second", "/blog/posts/third", "/blog/archive",
                "/blog/archive/page/2", "/blog/rss.xml", "/blog/v2/deep"
            ],
            result.Files.Select(f => f.Route));
        foreach (var rel in new[]
                 {
                     "blog/about/index.html", "blog/posts/first/index.html", "blog/archive/index.html",
                     "blog/archive/page/2/index.html", "blog/rss.xml", "blog/v2/deep/index.html"
                 })
            Assert.True(File.Exists(Out(_root, rel)), rel);
        Assert.False(File.Exists(Out(_root, "about/index.html")));
        Assert.False(File.Exists(Out(_root, "blog/archive/page/1/index.html")));
    }

    [Fact]
    public async Task Links_And_RouteTable_UseFullRoutes()
    {
        await using var app = Build();
        MapAll(app, true);
        app.Services.GetRequiredService<StropEndpointRegistry>().RootRouteBuilder =
            app; // normally captured by the pipeline or ExportStaticSiteAsync
        using var scope = app.Services.CreateScope();
        var links = scope.ServiceProvider.GetRequiredService<ISiteLinks>();
        var articles = new TestArticleStore().Articles;

        Assert.Throws<InvalidOperationException>(() =>
            links.To<TestHomePage>()); // two single mappings of the page: ambiguous
        Assert.Equal("/blog/posts/first", links.To(articles[0]));
        Assert.Equal("/blog/posts/second", links.To<TestPostPage>(articles[1]));
        Assert.Equal("/blog/archive", links.To<TestPagedPage>(new { PageNumber = 1 }));
        Assert.Equal("/blog/archive/page/2", links.To<TestPagedPage>(new { PageNumber = 2 }));

        var lines = await StropRouteTableLogger.FormatAsync(
            app.Services.GetRequiredService<StropEndpointRegistry>(), scope.ServiceProvider,
            TestContext.Current.CancellationToken);
        Assert.Contains("/blog/about → TestHomePage · 1 page · single page", lines);
        Assert.Contains("/blog/posts/{Slug} → TestPostPage · 3 pages · items: TestBlogArticle", lines);
        Assert.Contains(lines, l => l.StartsWith("/blog/archive/page/{PageNumber} → TestPagedPage · 2 pages"));
        Assert.Contains("/blog/rss.xml → handler · 1 page · handler", lines);
        Assert.Contains("/blog/v2/deep → TestHomePage · 1 page · single page", lines);
    }

    [Fact]
    public async Task GroupOnlyApp_BeforeHostStarts_FailsClearly_NotSilently()
    {
        await using var app = Build();
        MapAll(app, false);
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            app.Services.GetRequiredService<StropEndpointRegistry>()
                .GetAllRoutesAsync(app.Services, TestContext.Current.CancellationToken));
        Assert.Contains("endpoint builder", ex.Message);
    }

    [Fact]
    public async Task GroupPrefixWithParameters_CannotBeExported()
    {
        await using var app = Build();
        app.MapGroup("/{lang}").MapStatic<TestHomePage>("/about");
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            app.ExportStaticSiteAsync(cancellationToken: TestContext.Current.CancellationToken));
        Assert.Contains("route parameters", ex.Message);
    }

    [Fact]
    public async Task GroupLevelRequireAuthorization_FailsClosed_WithFullRoutes()
    {
        await using var app = Build(true);
        var members = app.MapGroup("/members").RequireAuthorization();
        members.MapStatic<TestHomePage>("/area");
        members.MapStatic<TestPostPage>("/posts/{Slug}", (TestArticleStore s) => s.Articles);
        app.MapGroup("/blog").MapStatic<TestHomePage>("/about");

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            app.ExportStaticSiteAsync(cancellationToken: TestContext.Current.CancellationToken));
        Assert.Contains("/members/area", ex.Message);
        Assert.Contains("/members/posts/{Slug}", ex.Message);
        Assert.DoesNotContain("/blog/about", ex.Message);
        Assert.False(Directory.Exists(Path.Combine(_root, "out")));
    }

    [Fact]
    public async Task GroupLevelExclude_SkipsGroupRoutes()
    {
        await using var app = Build(true);
        app.MapGroup("/members").RequireAuthorization().ExcludeFromStaticExport().MapStatic<TestHomePage>("/area");
        app.MapGroup("/blog").MapStatic<TestHomePage>("/about");
        var result = await app.ExportStaticSiteAsync(cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(["/blog/about"], result.Files.Select(f => f.Route));
    }

    // ---- @page guard -----------------------------------------------------------------------

    [Fact]
    public async Task PageWithRouteDirective_IsRejected_ForEveryForm()
    {
        await using var app = Build();
        var single = Assert.Throws<InvalidOperationException>(() => app.MapStatic<RoutedPage>("/x"));
        Assert.Contains("RoutedPage declares @page \"/home\"", single.Message);
        Assert.Contains("remove the @page directive", single.Message);
        Assert.Throws<InvalidOperationException>(() =>
            app.MapStatic<RoutedPage>("/x/{Slug}", (TestArticleStore s) => s.Articles));
        Assert.Throws<InvalidOperationException>(() =>
            app.MapStaticPaged<RoutedPage>("/p/{PageNumber}", (TestArticleStore s) => s.Articles));
    }
}
