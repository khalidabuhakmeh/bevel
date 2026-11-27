using System.Net;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Strop.Tests;

public sealed class SampleBlogTests : IClassFixture<WebApplicationFactory<Strop.SampleBlog.SampleBlogApp>>
{
    private readonly WebApplicationFactory<Strop.SampleBlog.SampleBlogApp> _factory;

    public SampleBlogTests(WebApplicationFactory<Strop.SampleBlog.SampleBlogApp> factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task SampleBlog_ServesPrebuiltStaticPagesFeedsAndHybridSearchApi()
    {
        using var client = _factory.CreateClient();
        var ct = TestContext.Current.CancellationToken;

        var home = await client.GetAsync("/", ct);
        home.EnsureSuccessStatusCode();
        var homeHtml = await home.Content.ReadAsStringAsync(ct);
        Assert.Contains("The Strop Dispatch", homeHtml);
        Assert.Contains("Getting Started with Strop and ASP.NET Core", homeHtml);
        Assert.DoesNotContain("Unpublished Roadmap Notes", homeHtml);

        var post = await client.GetAsync("/posts/why-razor-components-shine", ct);
        post.EnsureSuccessStatusCode();
        var postHtml = await post.Content.ReadAsStringAsync(ct);
        Assert.Contains("Ada Sterling", postHtml);
        Assert.Contains("On this page", postHtml);

        var tag = await client.GetAsync("/tags/razor", ct);
        tag.EnsureSuccessStatusCode();
        var tagHtml = await tag.Content.ReadAsStringAsync(ct);
        Assert.Contains("#razor", tagHtml);
        Assert.Contains("Why Razor Components Shine Without HttpContext", tagHtml);
        Assert.Contains("2 posts with this tag.", tagHtml);

        var category = await client.GetAsync("/categories/architecture", ct);
        category.EnsureSuccessStatusCode();
        var categoryHtml = await category.Content.ReadAsStringAsync(ct);
        Assert.Contains("Architecture", categoryHtml);
        Assert.Contains("2 posts filed under this category.", categoryHtml);
        Assert.Contains("Hybrid ASP.NET Core Apps", categoryHtml);
        Assert.Contains("href=\"/tags/razor\"", homeHtml);
        Assert.Contains("href=\"/categories/guides\"", homeHtml);
        Assert.Contains("Browse by category", homeHtml);
        Assert.Contains("href=\"/categories/architecture\"", postHtml);
        Assert.Contains("href=\"/archive/2026-11\"", postHtml);
        Assert.Contains("href=\"/archive/2026-11\"", homeHtml);

        var archive = await client.GetAsync("/archive/2026-11", ct);
        archive.EnsureSuccessStatusCode();
        var archiveHtml = await archive.Content.ReadAsStringAsync(ct);
        Assert.Contains("November 2026", archiveHtml);
        Assert.Contains("4 posts published in November 2026.", archiveHtml);
        Assert.Contains("Getting Started with Strop and ASP.NET Core", archiveHtml);
        Assert.DoesNotContain("Unpublished Roadmap Notes", archiveHtml);

        var about = await client.GetAsync("/about", ct);
        about.EnsureSuccessStatusCode();
        var aboutHtml = await about.Content.ReadAsStringAsync(ct);
        Assert.Contains("Contributors", aboutHtml);

        var rss = await client.GetAsync("/rss.xml", ct);
        rss.EnsureSuccessStatusCode();
        var rssXml = await rss.Content.ReadAsStringAsync(ct);
        Assert.Contains("<?xml", rssXml);
        Assert.Contains("<rss version=\"2.0\">", rssXml);

        var sitemap = await client.GetAsync("/sitemap.xml", ct);
        sitemap.EnsureSuccessStatusCode();
        var sitemapXml = await sitemap.Content.ReadAsStringAsync(ct);
        Assert.Contains("/posts/getting-started-with-strop", sitemapXml);

        var apiSearch = await client.GetAsync("/api/search?q=razor", ct);
        apiSearch.EnsureSuccessStatusCode();
        var searchJson = await apiSearch.Content.ReadAsStringAsync(ct);
        Assert.Contains("why-razor-components-shine", searchJson);

        var missing = await client.GetAsync("/posts/nonexistent", ct);
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        Assert.Contains("Oops, nothing here.", await missing.Content.ReadAsStringAsync(ct)); // styled 404 page, live-rendered, status preserved
    }

    [Fact]
    public async Task SampleBlog_InProduction_ServesTheExportedFiles_ThroughTheEndpoints()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = _factory.WithWebHostBuilder(b => b.UseEnvironment("Production"));
        using var client = factory.CreateClient();

        // The sample exports into its wwwroot (git-ignored output); make sure an export exists, then request a page.
        await factory.Services.GetRequiredService<Strop.StropStaticExporter>().ExportAsync(cancellationToken: ct);
        var webRoot = factory.Services.GetRequiredService<Microsoft.AspNetCore.Hosting.IWebHostEnvironment>().WebRootPath;
        var file = Path.Combine(webRoot, "posts", "why-razor-components-shine", "index.html");

        var response = await client.GetAsync("/posts/why-razor-components-shine", ct);
        response.EnsureSuccessStatusCode();
        Assert.NotNull(response.Headers.ETag);
        Assert.Equal(await File.ReadAllTextAsync(file, ct), await response.Content.ReadAsStringAsync(ct));
        var missing = await client.GetAsync("/posts/nonexistent", ct);
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        var missingBody = await missing.Content.ReadAsStringAsync(ct);
        Assert.Contains("Oops, nothing here.", missingBody); // the exported 404 page, with the 404 status preserved
        Assert.Null(missing.Headers.ETag);
        var unknownUrl = await client.GetAsync("/nope", ct);
        Assert.Equal(HttpStatusCode.NotFound, unknownUrl.StatusCode);
        Assert.Contains("Oops, nothing here.", await unknownUrl.Content.ReadAsStringAsync(ct));
    }
}
