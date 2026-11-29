using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Bevel.Tests.Components;
using Xunit;

namespace Bevel.Tests;

public sealed class PagedAndLinksTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"bevel-paged-{Guid.NewGuid():N}");

    public PagedAndLinksTests()
    {
        Directory.CreateDirectory(_root);
    }

    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, true);
    }

    private WebApplication Build(string? configuredPathBase = null, string? requestPathBase = null,
        BevelOutputStyle style = BevelOutputStyle.DirectoryIndex)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { ContentRootPath = _root });
        builder.WebHost.UseTestServer();
        builder.Services.AddSingleton<TestArticleStore>();
        builder.Services.AddBevel(o =>
        {
            o.ExportOnStart = false;
            o.IsDevelopment = true;
            o.OutputPath = Path.Combine(_root, "dist");
            o.OutputStyle = style;
            if (configuredPathBase is not null) o.PathBase = configuredPathBase;
        });
        var app = builder.Build();
        if (requestPathBase is not null) app.UsePathBase(requestPathBase);
        return app;
    }

    private static void MapPaged(WebApplication app, bool root = true)
    {
        app.MapStaticPaged<TestPagedPage>("/archive/page/{PageNumber}", (TestArticleStore s) => s.Articles,
            2, root, "/archive");
    }

    // ---- 5. paged page 1 canonical at root -------------------------------------------------

    [Fact]
    public async Task Export_WritesPage1OnlyAtRoot()
    {
        await using var app = Build();
        MapPaged(app);
        var result = await app.ExportStaticSiteAsync(cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(["/archive", "/archive/page/2"], result.Files.Select(f => f.Route));
        Assert.False(File.Exists(Path.Combine(_root, "dist", "archive", "page", "1", "index.html")));
    }

    [Fact]
    public async Task Links_ForPage1_PointAtRoot_Page2Unchanged()
    {
        await using var app = Build();
        MapPaged(app);
        using var scope = app.Services.CreateScope();
        var links = scope.ServiceProvider.GetRequiredService<ISiteLinks>();
        var articles = new TestArticleStore().Articles;
        var page1 = new BevelPagedResult<TestBlogArticle>(articles.Take(2).ToList(), 1, 2, 3, 2);
        var page2 = new BevelPagedResult<TestBlogArticle>(articles.Skip(2).ToList(), 2, 2, 3, 2);
        Assert.Equal("/archive", links.To(page1));
        Assert.Equal("/archive/page/2", links.To(page2));
        Assert.Equal("/archive", links.To<TestPagedPage>(new { PageNumber = 1 }));
        Assert.Equal("/archive/page/2", links.To<TestPagedPage>(new { PageNumber = 2 }));
    }

    [Fact]
    public async Task Live_Page1_RedirectsPermanentlyToRoot_Page2Renders()
    {
        await using var app = Build();
        MapPaged(app);
        await app.StartAsync(TestContext.Current.CancellationToken);
        var client = app.GetTestClient();

        var root = await client.GetAsync("/archive", TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, root.StatusCode);
        Assert.Contains("Page 1 of 2", await root.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));

        var one = await client.GetAsync("/archive/page/1", TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.MovedPermanently, one.StatusCode);
        Assert.Equal("/archive", one.Headers.Location?.OriginalString);

        var two = await client.GetAsync("/archive/page/2", TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, two.StatusCode);
        Assert.Contains("Page 2 of 2", await two.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        await app.StopAsync(TestContext.Current.CancellationToken);
    }

    [Theory]
    [InlineData("/repo", null, "/archive/page/1", "/repo/archive")] // configured PathBase only
    [InlineData(null, "/live", "/live/archive/page/1", "/live/archive")] // request PathBase
    [InlineData("/repo", "/other", "/other/archive/page/1", "/repo/archive")] // configured wins
    public async Task Live_Page1Redirect_RespectsPathBase(string? configured, string? request, string url,
        string expected)
    {
        await using var app = Build(configured, request);
        MapPaged(app);
        await app.StartAsync(TestContext.Current.CancellationToken);
        var res = await app.GetTestClient().GetAsync(url, TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.MovedPermanently, res.StatusCode);
        Assert.Equal(expected, res.Headers.Location?.OriginalString);
        await app.StopAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task Live_Page1Redirect_FlatStyleShapesTarget()
    {
        await using var app = Build("/repo", style: BevelOutputStyle.FlatHtml);
        MapPaged(app);
        await app.StartAsync(TestContext.Current.CancellationToken);
        var res = await app.GetTestClient().GetAsync("/archive/page/1", TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.MovedPermanently, res.StatusCode);
        Assert.Equal("/repo/archive.html", res.Headers.Location?.OriginalString);
        await app.StopAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task WithoutFirstPageAtRoot_Page1KeepsItsOwnRoute()
    {
        await using var app = Build();
        MapPaged(app, false);
        using var scope = app.Services.CreateScope();
        var links = scope.ServiceProvider.GetRequiredService<ISiteLinks>();
        Assert.Equal("/archive/page/1", links.To<TestPagedPage>(new { PageNumber = 1 }));
        await app.StartAsync(TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK,
            (await app.GetTestClient().GetAsync("/archive/page/1", TestContext.Current.CancellationToken)).StatusCode);
        await app.StopAsync(TestContext.Current.CancellationToken);
    }

    // ---- 6. no sync-over-async in links ----------------------------------------------------

    private static void MapLinkerWithSlowItems(WebApplication app)
    {
        app.MapStatic<TestLinkerPage>("/linker");
        app.MapStatic<TestPostPage>("/posts/{Slug}", async (TestArticleStore s) =>
        {
            await Task.Delay(30);
            await Task.Yield();
            return s.Articles;
        });
    }

    [Fact]
    public async Task Export_PageLinkingToAsyncMapping_Completes()
    {
        await using var app = Build();
        MapLinkerWithSlowItems(app);
        var result = await app.ExportStaticSiteAsync(cancellationToken: TestContext.Current.CancellationToken)
            .WaitAsync(TimeSpan.FromSeconds(20), TestContext.Current.CancellationToken);
        var html = File.ReadAllText(Path.Combine(_root, "dist", "linker", "index.html"));
        Assert.True(html.Contains("href=\"/posts/second\""), html);
        Assert.Equal(4, result.Files.Count);
    }

    [Fact]
    public async Task Export_LinkToMissingPage_StillFails_WithoutBlocking()
    {
        await using var app = Build();
        app.MapStatic<TestLinkerPage>("/linker");
        app.MapStatic<TestPostPage>("/posts/{Slug}", async () =>
        {
            await Task.Delay(10);
            return new[] { new TestBlogArticle("only", "Only", "b") };
        });
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            app.ExportStaticSiteAsync(cancellationToken: TestContext.Current.CancellationToken)
                .WaitAsync(TimeSpan.FromSeconds(20), TestContext.Current.CancellationToken));
        Assert.Contains("/posts/second", ex.Message);
    }

    [Fact]
    public async Task Live_PageLinkingToAsyncMapping_Completes()
    {
        await using var app = Build();
        MapLinkerWithSlowItems(app);
        await app.StartAsync(TestContext.Current.CancellationToken);
        var resp = await app.GetTestClient().GetAsync("/linker", TestContext.Current.CancellationToken)
            .WaitAsync(TimeSpan.FromSeconds(20), TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
        Assert.Contains("href=\"/posts/second\"",
            await resp.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        await app.StopAsync(TestContext.Current.CancellationToken);
    }

    // ---- 7. per-item mappings need a route token -------------------------------------------

    [Fact]
    public async Task PerItemMapping_WithoutToken_Throws()
    {
        await using var app = Build();
        var ex = Assert.Throws<InvalidOperationException>(() =>
            app.MapStatic<TestPostPage>("/posts", (TestArticleStore s) => s.Articles));
        Assert.Contains("'/posts' maps many items but has no route token", ex.Message);
        Assert.Contains("'/posts/{Slug}'", ex.Message);

        var paged = Assert.Throws<InvalidOperationException>(() =>
            app.MapStaticPaged<TestPagedPage>("/archive", (TestArticleStore s) => s.Articles));
        Assert.Contains("no route token", paged.Message);
        Assert.Contains("{PageNumber}", paged.Message);
    }
}
