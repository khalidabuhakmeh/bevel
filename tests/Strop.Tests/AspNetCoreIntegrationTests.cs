using System.Net;
using Strop.Tests.Components;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Strop.Tests;

public sealed record TestBlogArticle(string Slug, string Title, string Body);

public sealed class TestArticleStore
{
    public IReadOnlyList<TestBlogArticle> Articles { get; } =
    [
        new("first", "First Article", "Body of first article"),
        new("second", "Second Article", "Body of second article"),
        new("third", "Third Article", "Body of third article")
    ];
}

public sealed class AspNetCoreIntegrationTests : IDisposable
{
    private readonly string _tempRoot;

    public AspNetCoreIntegrationTests()
    {
        _tempRoot = Path.Combine(Path.GetTempPath(), $"strop-aspnetcore-tests-{Guid.NewGuid():N}");
        Directory.CreateDirectory(Path.Combine(_tempRoot, "wwwroot"));
        File.WriteAllText(Path.Combine(_tempRoot, "wwwroot", "site.css"), "body { color: #111; }");
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempRoot))
        {
            Directory.Delete(_tempRoot, recursive: true);
        }
    }

    [Fact]
    public async Task LiveAspNetCoreAndStaticExport_RenderIdenticalHtmlXmlAndDynamicApis()
    {
        var exportDir = Path.Combine(_tempRoot, "dist");
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            ContentRootPath = _tempRoot,
            WebRootPath = Path.Combine(_tempRoot, "wwwroot")
        });
        builder.WebHost.UseTestServer();

        builder.Services.AddSingleton<TestArticleStore>();
        builder.Services.AddStrop(o => { o.OutputPath = exportDir; o.IsDevelopment = true; });

        await using var app = builder.Build();

        app.MapStatic<TestHomePage>("/");
        app.MapStatic<TestPostPage>("/posts/{Slug}", (TestArticleStore store) => store.Articles);
        app.MapStaticPaged<TestPagedPage>(
            "/archive/page/{PageNumber}",
            (TestArticleStore store) => store.Articles,
            pageSize: 2);
        app.MapStatic("/rss.xml", (TestArticleStore store) =>
            StropResults.Xml($"<rss><count>{store.Articles.Count}</count></rss>"));

        // Dynamic ASP.NET Core endpoint co-existing cleanly with Strop static endpoints
        app.MapGet("/api/ping", () => Results.Ok(new { ok = true }));

        await app.StartAsync(TestContext.Current.CancellationToken);
        var client = app.GetTestClient();

        // 1. Live Home (with Layout + SectionContent + DOCTYPE)
        var homeResp = await client.GetAsync("/", TestContext.Current.CancellationToken);
        homeResp.EnsureSuccessStatusCode();
        var homeHtml = await homeResp.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.StartsWith("<!DOCTYPE html>", homeHtml);
        Assert.Contains("<title>Home</title>", homeHtml);
        Assert.Contains("<h1>Home</h1>", homeHtml);

        // 2. Live Post (with convention binding for Post + Slug)
        var postResp = await client.GetAsync("/posts/second", TestContext.Current.CancellationToken);
        postResp.EnsureSuccessStatusCode();
        var postHtml = await postResp.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.Contains("data-slug=\"second\"", postHtml);
        Assert.Contains("<h1>Second Article</h1>", postHtml);

        // 3. Unknown slug returns 404 in live mode
        var missingResp = await client.GetAsync("/posts/does-not-exist", TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.NotFound, missingResp.StatusCode);

        // 4. Live Paged endpoint
        var page2Resp = await client.GetAsync("/archive/page/2", TestContext.Current.CancellationToken);
        page2Resp.EnsureSuccessStatusCode();
        var page2Html = await page2Resp.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.Contains("Page 2 of 2", page2Html);
        Assert.Contains("Third Article", page2Html);

        // 5. Live RSS XML endpoint
        var rssResp = await client.GetAsync("/rss.xml", TestContext.Current.CancellationToken);
        rssResp.EnsureSuccessStatusCode();
        Assert.Equal("application/xml", rssResp.Content.Headers.ContentType?.MediaType);
        Assert.Equal("<rss><count>3</count></rss>", await rssResp.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));

        // 6. Dynamic API endpoint
        var pingResp = await client.GetAsync("/api/ping", TestContext.Current.CancellationToken);
        pingResp.EnsureSuccessStatusCode();
        Assert.Contains("true", await pingResp.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));

        // 7. Export all static pages + static assets to dist/
        var export = await app.ExportStaticSiteAsync(cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(7, export.Files.Count); // /, 3 posts, 2 paged, rss.xml
        Assert.Equal(1, export.AssetsCopied); // wwwroot/site.css

        Assert.True(File.Exists(Path.Combine(exportDir, "index.html")));
        Assert.True(File.Exists(Path.Combine(exportDir, "posts", "first", "index.html")));
        Assert.True(File.Exists(Path.Combine(exportDir, "posts", "second", "index.html")));
        Assert.True(File.Exists(Path.Combine(exportDir, "posts", "third", "index.html")));
        Assert.True(File.Exists(Path.Combine(exportDir, "archive", "page", "1", "index.html")));
        Assert.True(File.Exists(Path.Combine(exportDir, "archive", "page", "2", "index.html")));
        Assert.True(File.Exists(Path.Combine(exportDir, "rss.xml")));
        Assert.True(File.Exists(Path.Combine(exportDir, "site.css")));

        var exportedPostHtml = await File.ReadAllTextAsync(
            Path.Combine(exportDir, "posts", "second", "index.html"),
            TestContext.Current.CancellationToken);
        Assert.Equal(postHtml, exportedPostHtml);
    }

    [Fact]
    public async Task StaticExport_ThrowsOnDuplicateOutputFileCollision()
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            ContentRootPath = _tempRoot
        });
        builder.Services.AddStrop(o => o.OutputPath = Path.Combine(_tempRoot, "out"));

        await using var app = builder.Build();
        app.MapStatic<TestHomePage>("/about");
        app.MapStatic<TestHomePage>("/about/");

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            app.ExportStaticSiteAsync(cancellationToken: TestContext.Current.CancellationToken));
    }
}
