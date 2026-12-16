using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Bevel.Tests.Components;
using Xunit;

namespace Bevel.Tests;

public sealed class PageContextTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"bevel-pagectx-{Guid.NewGuid():N}");

    public PageContextTests()
    {
        Directory.CreateDirectory(Path.Combine(_root, "wwwroot"));
    }

    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, true);
    }

    private sealed class Store
    {
        public IReadOnlyList<TestBlogArticle> Items { get; } =
            Enumerable.Range(0, 50).Select(i => new TestBlogArticle($"post-{i:D2}", $"T{i}", "b")).ToList();
    }

    private WebApplication Build(bool live, int? parallelism = null, string? siteUrl = null)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
            { ContentRootPath = _root, WebRootPath = Path.Combine(_root, "wwwroot"), EnvironmentName = "Development" });
        if (live) builder.WebHost.UseTestServer();
        builder.Services.AddSingleton<Store>();
        builder.Services.AddBevel(o =>
        {
            o.ExportOnStart = false;
            o.IsDevelopment = true;
            o.OutputPath = Path.Combine(_root, "out");
            o.ExportParallelism = parallelism;
            o.SiteUrl = siteUrl;
        });
        var app = builder.Build();
        app.UseStatusCodePagesWithReExecute("/404.html");
        app.MapStatic<ProbePlainPage>("/about");
        app.MapStatic<ProbeItemPage>("/posts/{Slug}", (Store s) => s.Items);
        app.MapStaticPaged<ProbePagedPage>("/page/{PageNumber}", (Store s) => s.Items, 20, true);
        app.MapStatic("/custom", () => BevelResults.Razor<ProbeCustomPage>());
        app.MapStatic<ProbeNotFoundPage>("/404.html");
        return app;
    }

    private static async Task<(HttpStatusCode, string)> Get(HttpClient c, string url)
    {
        var r = await c.GetAsync(url, TestContext.Current.CancellationToken);
        return (r.StatusCode, await r.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Live_SinglePage_LayoutSeesRouteAndTypeOnFirstRender()
    {
        await using var app = Build(true);
        await app.StartAsync(TestContext.Current.CancellationToken);
        var (_, body) = await Get(app.GetTestClient(), "/about");
        Assert.Contains("data-route=\"/about\"", body);
        Assert.Contains("data-type=\"ProbePlainPage\"", body);
        Assert.Contains("data-home=\"False\"", body);
    }

    [Fact]
    public async Task Live_Item_Paged_AndRoot()
    {
        await using var app = Build(true);
        await app.StartAsync(TestContext.Current.CancellationToken);
        var c = app.GetTestClient();
        var (_, item) = await Get(c, "/posts/post-07");
        Assert.Contains("data-slug=\"post-07\"", item);
        Assert.Contains("data-posts=\"True\"", item);
        var (_, page2) = await Get(c, "/page/2");
        Assert.Contains("data-pagenum=\"2\"", page2);
        var (_, root) = await Get(c, "/");
        Assert.Contains("data-route=\"/\"", root);
        Assert.Contains("data-pagenum=\"1\"", root);
        Assert.Contains("data-home=\"True\"", root);
    }

    [Fact]
    public async Task Live_CustomDelegate_GetsPageType()
    {
        await using var app = Build(true);
        await app.StartAsync(TestContext.Current.CancellationToken);
        var (_, body) = await Get(app.GetTestClient(), "/custom");
        Assert.Contains("data-route=\"/custom\"", body);
        Assert.Contains("data-type=\"ProbeCustomPage\"", body);
        Assert.Contains("data-slug=\"none\"", body);
    }

    [Fact]
    public async Task Live_Reexecution_404_UsesErrorPageContext()
    {
        await using var app = Build(true);
        await app.StartAsync(TestContext.Current.CancellationToken);
        var (status, body) = await Get(app.GetTestClient(), "/posts/nope");
        Assert.Equal(HttpStatusCode.NotFound, status);
        Assert.Contains("PROBE-404", body);
        Assert.Contains("data-route=\"/404.html\"", body);
        Assert.Contains("data-type=\"ProbeNotFoundPage\"", body);
        Assert.Contains("data-slug=\"none\"", body);
    }

    [Fact]
    public async Task Export_ParallelItems_EachPageSeesItsOwnContext()
    {
        await using var app = Build(false, 4);
        await app.ExportStaticSiteAsync(cancellationToken: TestContext.Current.CancellationToken);
        for (var i = 0; i < 50; i++)
        {
            var slug = $"post-{i:D2}";
            var html = await File.ReadAllTextAsync(Path.Combine(_root, "out", "posts", slug, "index.html"),
                TestContext.Current.CancellationToken);
            Assert.Contains($"data-route=\"/posts/{slug}\"", html);
            Assert.Contains($"data-slug=\"{slug}\"", html);
        }

        var root = await File.ReadAllTextAsync(Path.Combine(_root, "out", "index.html"),
            TestContext.Current.CancellationToken);
        Assert.Contains("data-pagenum=\"1\"", root);
        Assert.Contains("data-route=\"/\"", root);
        var custom = await File.ReadAllTextAsync(Path.Combine(_root, "out", "custom", "index.html"),
            TestContext.Current.CancellationToken);
        Assert.Contains("data-type=\"ProbeCustomPage\"", custom);
    }

    [Fact]
    public async Task AbsoluteUrl_NullWithoutSiteUrl_AndComputedWithIt()
    {
        await using var app = Build(true, siteUrl: "https://example.com");
        await app.StartAsync(TestContext.Current.CancellationToken);
        await using var scope = app.Services.CreateAsyncScope();
        var ctx = scope.ServiceProvider.GetRequiredService<BevelPageContext>();
        Assert.Null(ctx.AbsoluteUrl);
        ctx.Set("/about/", null, typeof(ProbePlainPage));
        Assert.Equal("/about", ctx.Route);
        Assert.Equal("https://example.com/about", ctx.AbsoluteUrl);
        ctx.Set("/other", "x", typeof(ProbeCustomPage)); // first set wins
        Assert.Equal("/about", ctx.Route);
        Assert.Equal(typeof(ProbePlainPage), ctx.PageType);
    }
}
