using System.Net;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Bevel.Pagefind;
using Bevel.SampleBlog;
using Xunit;

namespace Bevel.Tests;

public sealed class SampleBlogTests : IClassFixture<WebApplicationFactory<SampleBlogApp>>
{
    private readonly WebApplicationFactory<SampleBlogApp> _factory;

    public SampleBlogTests(WebApplicationFactory<SampleBlogApp> factory)
    {
        _factory = factory;
    }

    // The sample's data is built at compile time, so the test cannot pick the environment. A Debug build runs build-time
    // code as Development (drafts kept); Release runs as Production (drafts removed). ASPNETCORE_ENVIRONMENT or
    // DOTNET_ENVIRONMENT, when set for the build, win over that (the test assumes they were also set for the test run).
    private static bool BuiltAsDevelopment()
    {
        var env = Environment.GetEnvironmentVariable("ASPNETCORE_ENVIRONMENT");
        if (string.IsNullOrWhiteSpace(env)) env = Environment.GetEnvironmentVariable("DOTNET_ENVIRONMENT");
        if (!string.IsNullOrWhiteSpace(env)) return env.Equals("Development", StringComparison.OrdinalIgnoreCase);
        return typeof(SampleBlogApp).Assembly
            .GetCustomAttributes(typeof(System.Reflection.AssemblyConfigurationAttribute), false)
            .Cast<System.Reflection.AssemblyConfigurationAttribute>()
            .Any(a => a.Configuration == "Debug");
    }

    [Fact]
    public async Task SampleBlog_Stats_ListDatasetsRemovalsAndReleases()
    {
        using var client = _factory.CreateClient();
        var stats = await _factory.Services.GetRequiredService<BevelStatsProvider>()
            .GetAsync(TestContext.Current.CancellationToken);
        var byName = stats.Datasets.ToDictionary(static d => d.Name);
        Assert.Equal(14, byName["Releases"].Items);
        Assert.Equal("loader", byName["Releases"].Kind);
        Assert.Equal("markdown", byName["Posts"].Kind);
        Assert.Equal("group", byName["Posts.Tags"].Kind);
        Assert.Equal(BuiltAsDevelopment() ? "Development" : "Production", stats.Environment);
        if (BuiltAsDevelopment())
            Assert.DoesNotContain("DropDrafts", byName["Posts"].Removed.Keys);
        else
            Assert.True(byName["Posts"].Removed["DropDrafts"] >= 1);
        Assert.True(stats.Routes.Pages > 0);
    }

    [Fact]
    public async Task SampleBlog_ServesPostImages_ButNotTheMarkdownSource()
    {
        using var client = _factory.CreateClient();
        var ct = TestContext.Current.CancellationToken;
        var svg = await client.GetAsync("/posts/why-razor-components-shine/how-it-works.svg", ct);
        svg.EnsureSuccessStatusCode();
        Assert.Equal("image/svg+xml", svg.Content.Headers.ContentType?.MediaType);
        Assert.Equal(HttpStatusCode.NotFound,
            (await client.GetAsync("/posts/why-razor-components-shine/index.md", ct)).StatusCode);

        var html = await (await client.GetAsync("/posts/why-razor-components-shine", ct)).Content.ReadAsStringAsync(ct);
        Assert.Contains("src=\"/posts/why-razor-components-shine/how-it-works.svg\"", html);
    }

    [Fact]
    public async Task SampleBlog_ServesPrebuiltStaticPagesFeedsAndHybridSearchApi()
    {
        using var client = _factory.CreateClient();
        var ct = TestContext.Current.CancellationToken;

        var home = await client.GetAsync("/", ct);
        home.EnsureSuccessStatusCode();
        var homeHtml = await home.Content.ReadAsStringAsync(ct);
        Assert.Contains("The Bevel Dispatch", homeHtml);
        Assert.Contains("Getting Started with Bevel and ASP.NET Core", homeHtml);
        if (!BuiltAsDevelopment()) Assert.DoesNotContain("Unpublished Roadmap Notes", homeHtml);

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
        Assert.Contains(
            BuiltAsDevelopment() ? "5 posts published in November 2026." : "4 posts published in November 2026.",
            archiveHtml);
        Assert.Contains("Getting Started with Bevel and ASP.NET Core", archiveHtml);
        Assert.Equal(BuiltAsDevelopment(), archiveHtml.Contains("Unpublished Roadmap Notes"));

        var about = await client.GetAsync("/about", ct);
        about.EnsureSuccessStatusCode();
        var aboutHtml = await about.Content.ReadAsStringAsync(ct);
        Assert.Contains("Contributors", aboutHtml);

        var rss = await client.GetAsync("/rss.xml", ct);
        rss.EnsureSuccessStatusCode();
        var rssXml = await rss.Content.ReadAsStringAsync(ct);
        Assert.Contains("<?xml", rssXml);
        Assert.Contains("<rss version=\"2.0\"", rssXml);
        Assert.Equal("application/rss+xml", rss.Content.Headers.ContentType?.MediaType);
        Assert.Contains("<atom:link href=\"https://bevel-dispatch.example.dev/rss.xml\" rel=\"self\"", rssXml);
        Assert.Contains("<guid isPermaLink=\"true\">https://bevel-dispatch.example.dev/posts/getting-started-with-bevel</guid>",
            rssXml);

        var sitemap = await client.GetAsync("/sitemap.xml", ct);
        sitemap.EnsureSuccessStatusCode();
        var sitemapXml = await sitemap.Content.ReadAsStringAsync(ct);
        Assert.Contains("/posts/getting-started-with-bevel", sitemapXml);

        var apiSearch = await client.GetAsync("/api/search?q=razor", ct);
        apiSearch.EnsureSuccessStatusCode();
        var searchJson = await apiSearch.Content.ReadAsStringAsync(ct);
        Assert.Contains("why-razor-components-shine", searchJson);

        var missing = await client.GetAsync("/posts/nonexistent", ct);
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        Assert.Contains("Oops, nothing here.",
            await missing.Content.ReadAsStringAsync(ct)); // styled 404 page, live-rendered, status preserved
    }

    [Fact]
    public async Task SampleBlog_HomeIsPaged_AndSitemapListsOnlyExportedPages()
    {
        using var client = _factory.CreateClient();
        var ct = TestContext.Current.CancellationToken;

        var first = await client.GetStringAsync("/", ct);
        Assert.Contains("Page 1 of 2", first);
        Assert.Contains("href=\"/page/2\"", first);
        Assert.Contains("Getting Started with Bevel and ASP.NET Core", first);
        Assert.DoesNotContain("Custom Prebuild Importers", first);

        var second = await client.GetStringAsync("/page/2", ct);
        Assert.Contains("Page 2 of 2", second);
        Assert.Contains("rel=\"prev\" href=\"/\"", second);
        Assert.Contains("Custom Prebuild Importers", second);

        var sitemap = await client.GetStringAsync("/sitemap.xml", ct);
        Assert.Contains("/page/2</loc>", sitemap);
        Assert.Contains("/tags/razor</loc>", sitemap);
        Assert.DoesNotContain("404", sitemap);
        Assert.DoesNotContain("rss.xml", sitemap);
        Assert.DoesNotContain("search-index.json", sitemap);
    }

    [Fact]
    public async Task SampleBlog_ReleasesTable_Contributors_AndExcerpt()
    {
        using var client = _factory.CreateClient();
        var ct = TestContext.Current.CancellationToken;

        var releases = await client.GetStringAsync("/releases", ct);
        Assert.Equal(14, Regex.Matches(releases, "<tbody>.*?</tbody>", RegexOptions.Singleline)
            .Sum(t => Regex.Matches(t.Value, "<tr>").Count));
        Assert.Contains("<caption>", releases);
        Assert.Contains("scope=\"row\"", releases);
        Assert.Contains(".NET 10.0", releases);
        Assert.Contains("github.com/dotnet/core", releases);
        Assert.Contains("href=\"/releases\"", releases); // header nav link
        Assert.Contains("/releases</loc>", await client.GetStringAsync("/sitemap.xml", ct));

        // Contributors (a list [Reference]) show in the byline.
        var post = await client.GetStringAsync("/posts/hybrid-aspnet-core-apps", ct);
        Assert.Contains("with Ada Sterling", post);

        // The member-level processor fills Excerpt: plain text, no Markdown markup.
        var search = await client.GetStringAsync("/search-index.json", ct);
        Assert.Contains("\"excerpt\":\"", search);
        Assert.DoesNotContain("\"excerpt\":\"\"", search);
        Assert.DoesNotContain("`",
            System.Text.Json.JsonDocument.Parse(search).RootElement[0].GetProperty("excerpt").GetString());
    }

    [Fact]
    public async Task SampleBlog_InProduction_ServesTheExportedFiles_ThroughTheEndpoints()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = _factory.WithWebHostBuilder(b => b
            .UseEnvironment("Production")
            .ConfigureServices(s => s.PostConfigure<BevelPagefindOptions>(o => o.Enabled = false)));
        using var client = factory.CreateClient();

        // The sample exports into its wwwroot (git-ignored output); make sure an export exists, then request a page.
        await factory.Services.GetRequiredService<BevelStaticExporter>().ExportAsync(cancellationToken: ct);
        var webRoot = factory.Services.GetRequiredService<IWebHostEnvironment>().WebRootPath;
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
        foreach (var (url, type) in new[]
                     { ("/rss.xml", "xml"), ("/sitemap.xml", "xml"), ("/search-index.json", "json") })
        {
            var generated = await client.GetAsync(url, ct);
            generated.EnsureSuccessStatusCode();
            Assert.NotNull(generated.Headers.ETag); // served from the export, not by running the handler
            Assert.Contains(type, generated.Content.Headers.ContentType?.MediaType);
            Assert.Equal(await File.ReadAllTextAsync(Path.Combine(webRoot, url.TrimStart('/')), ct),
                await generated.Content.ReadAsStringAsync(ct));
        }

        var unknownUrl = await client.GetAsync("/nope", ct);
        Assert.Equal(HttpStatusCode.NotFound, unknownUrl.StatusCode);
        Assert.Contains("Oops, nothing here.", await unknownUrl.Content.ReadAsStringAsync(ct));
    }

    [Fact]
    public async Task SampleBlog_InDevelopment_EmitsEditableMarkers_AndServesEditorScript()
    {
        if (!BuiltAsDevelopment()) return;
        var ct = TestContext.Current.CancellationToken;
        var sidecarName = $"{typeof(SampleBlogApp).Assembly.GetName().Name}.bevel-provenance.json";
        var sourceSidecar = Path.Combine(
            Path.GetDirectoryName(typeof(SampleBlogApp).Assembly.Location)!,
            sidecarName);
        var binDir = AppContext.BaseDirectory;
        var destSidecar = Path.Combine(binDir, sidecarName);
        var copiedSidecar = false;
        if (!File.Exists(destSidecar))
        {
            var sampleOut = Path.Combine(
                new DirectoryInfo(binDir).Parent!.Parent!.Parent!.Parent!.Parent!.FullName,
                "samples", "Bevel.SampleBlog", "bin", "Debug", "net10.0", sidecarName);
            var from = File.Exists(sourceSidecar) ? sourceSidecar : sampleOut;
            Assert.True(File.Exists(from), $"Expected Development provenance sidecar at {from}");
            File.Copy(from, destSidecar);
            copiedSidecar = true;
        }

        try
        {
            await using var factory = _factory.WithWebHostBuilder(b => b.UseEnvironment("Development"));
            using var _ = factory.CreateClient(); // ensures the host and TestServer are started
            var server = factory.Server;

            async Task<(int Status, string Body)> GetLoopbackAsync(string path)
            {
                var ctx = await server.SendAsync(c =>
                {
                    c.Connection.RemoteIpAddress = IPAddress.Loopback;
                    c.Request.Scheme = "http";
                    c.Request.Method = "GET";
                    c.Request.Host = new HostString("localhost");
                    c.Request.Path = path;
                    c.Request.Headers.Accept = "text/html";
                }, ct);
                using var reader = new StreamReader(ctx.Response.Body);
                return (ctx.Response.StatusCode, await reader.ReadToEndAsync(ct));
            }

            var home = await GetLoopbackAsync("/");
            Assert.Equal(200, home.Status);
            Assert.Contains("<!--bevel:edit:start:", home.Body);
            Assert.Contains("__bevel-editor-regions", home.Body);

            var post = await GetLoopbackAsync("/posts/getting-started-with-bevel");
            Assert.Equal(200, post.Status);
            Assert.Contains("<!--bevel:edit:start:", post.Body);
            Assert.Contains("getting-started-with-bevel.md", post.Body);

            var releases = await GetLoopbackAsync("/releases");
            Assert.Equal(200, releases.Status);
            Assert.Contains("dotnet-releases.csv", releases.Body);

            var script = await GetLoopbackAsync("/_bevel-editor/assets/editor.js");
            Assert.Equal(200, script.Status);
        }
        finally
        {
            if (copiedSidecar && File.Exists(destSidecar)) File.Delete(destSidecar);
        }
    }

    [Theory]
    [InlineData("")]
    [InlineData("/repo")]
    public async Task SampleBlog_Export_IsPathBaseClean(string pathBase)
    {
        var ct = TestContext.Current.CancellationToken;
        var output = Path.Combine(Path.GetTempPath(), $"bevel-sample-pb-{Guid.NewGuid():N}");
        try
        {
            await using var factory = _factory.WithWebHostBuilder(b =>
                b.ConfigureServices(s =>
                {
                    s.PostConfigure<BevelOptions>(o => o.PathBase = pathBase);
                    s.PostConfigure<BevelPagefindOptions>(o => o.Enabled = false);
                }));
            using var _ = factory.CreateClient(); // starts the host
            await factory.Services.GetRequiredService<BevelStaticExporter>().ExportAsync(output, ct);

            var attr = new Regex("(?:href|src)=\"(/[^\"]*)\"");
            var checkedAny = 0;
            foreach (var file in Directory.GetFiles(output, "*.html", SearchOption.AllDirectories))
            foreach (Match m in attr.Matches(await File.ReadAllTextAsync(file, ct)))
            {
                var url = m.Groups[1].Value;
                if (url.StartsWith("//", StringComparison.Ordinal)) continue;
                checkedAny++;
                if (pathBase.Length == 0) continue;
                Assert.True(url == pathBase || url.StartsWith(pathBase + "/", StringComparison.Ordinal),
                    $"{Path.GetRelativePath(output, file)}: unprefixed '{url}'");
            }

            Assert.True(checkedAny > 0);
            Assert.True(File.Exists(Path.Combine(output, "posts", "why-razor-components-shine", "how-it-works.svg")));
            Assert.False(File.Exists(Path.Combine(output, "posts", "why-razor-components-shine", "index.md")));
            Assert.Contains($"src=\"{pathBase}/posts/why-razor-components-shine/how-it-works.svg\"",
                await File.ReadAllTextAsync(
                    Path.Combine(output, "posts", "why-razor-components-shine", "index.html"), ct));
            var index = await File.ReadAllTextAsync(Path.Combine(output, "index.html"), ct);
            Assert.Contains($"class=\"brand\" href=\"{pathBase}/\"", index);
            Assert.DoesNotContain("bevel:edit:", index);
            var postHtml = await File.ReadAllTextAsync(
                Path.Combine(output, "posts", "why-razor-components-shine", "index.html"), ct);
            Assert.DoesNotContain("bevel:edit:", postHtml);
            var sitemap = await File.ReadAllTextAsync(Path.Combine(output, "sitemap.xml"), ct);
            var rss = await File.ReadAllTextAsync(Path.Combine(output, "rss.xml"), ct);
            if (pathBase.Length == 0)
            {
                Assert.DoesNotContain("/repo", sitemap + rss);
                Assert.Contains(">https://bevel-dispatch.example.dev/</loc>", sitemap);
            }
            else
            {
                Assert.Contains(">https://bevel-dispatch.example.dev/repo/</loc>", sitemap);
                Assert.DoesNotContain("example.dev/tags", sitemap);
                Assert.Contains("example.dev/repo/posts/", rss);
            }
        }
        finally
        {
            if (Directory.Exists(output)) Directory.Delete(output, true);
        }
    }
}
