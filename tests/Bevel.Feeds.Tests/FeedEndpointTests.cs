using System.Net;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace Bevel.Feeds.Tests;

public sealed class FeedEndpointTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"bevel-feeds-tests-{Guid.NewGuid():N}");

    public FeedEndpointTests()
    {
        Directory.CreateDirectory(Path.Combine(_root, "wwwroot"));
    }

    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, true);
    }

    private static BevelFeed Feed(ISiteLinks links) => new("Blog", new[]
    {
        new BevelFeedItem(links.Asset("/posts/a"), "A")
        {
            Published = new DateTimeOffset(2024, 1, 2, 3, 4, 5, TimeSpan.Zero),
            ContentHtml = "<p>hi</p>"
        }
    })
    {
        Description = "d"
    };

    private async Task<WebApplication> StartAsync(string? siteUrl, string pathBase, string outputDir)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            ContentRootPath = _root,
            WebRootPath = Path.Combine(_root, "wwwroot")
        });
        builder.WebHost.UseTestServer();
        builder.Services.AddBevel(o =>
        {
            o.OutputPath = outputDir;
            o.IsDevelopment = true;
            if (siteUrl is not null) o.SiteUrl = siteUrl;
            o.PathBase = pathBase;
        });
        var app = builder.Build();
        app.MapRssFeed("/rss.xml", sp => Feed(sp.GetRequiredService<ISiteLinks>()));
        app.MapAtomFeed("/atom.xml", sp => Feed(sp.GetRequiredService<ISiteLinks>()));
        app.MapJsonFeed("/feed.json", sp => Feed(sp.GetRequiredService<ISiteLinks>()));
        app.MapStatic("/", () => BevelResults.Html("<html><body>home</body></html>"));
        app.MapSitemap();
        await app.StartAsync(TestContext.Current.CancellationToken);
        return app;
    }

    private static string Hash(string path) => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path)));

    [Fact]
    public async Task LiveAndExport_ServeIdenticalAbsoluteFeeds_WithSiteUrlAndPathBase()
    {
        var ct = TestContext.Current.CancellationToken;
        var dist = Path.Combine(_root, "dist");
        await using var app = await StartAsync("https://example.com", "/repo", dist);
        var client = app.GetTestClient();

        var expected = new (string Path, string Type, string Needle)[]
        {
            ("/rss.xml", "application/rss+xml", "<guid isPermaLink=\"true\">https://example.com/repo/posts/a</guid>"),
            ("/atom.xml", "application/atom+xml", "<id>https://example.com/repo/atom.xml</id>"),
            ("/feed.json", "application/feed+json", "\"feed_url\": \"https://example.com/repo/feed.json\"")
        };

        var live = new Dictionary<string, byte[]>();
        foreach (var (path, type, needle) in expected)
        {
            var resp = await client.GetAsync(path, ct);
            Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
            Assert.Equal(type, resp.Content.Headers.ContentType?.MediaType);
            Assert.Equal("utf-8", resp.Content.Headers.ContentType?.CharSet);
            var bytes = await resp.Content.ReadAsByteArrayAsync(ct);
            var text = Encoding.UTF8.GetString(bytes);
            Assert.Contains(needle, text);
            Assert.DoesNotContain("https://example.com/repo/repo/", text);
            live[path] = bytes;
        }

        await app.ExportStaticSiteAsync(cancellationToken: ct);
        foreach (var (path, _, _) in expected)
        {
            var bytes = await File.ReadAllBytesAsync(Path.Combine(dist, path.TrimStart('/')), ct);
            Assert.NotEqual(new byte[] { 0xEF, 0xBB, 0xBF }, bytes.Take(3).ToArray());
            Assert.Equal(live[path], bytes);
        }

        var sitemap = await File.ReadAllTextAsync(Path.Combine(dist, "sitemap.xml"), ct);
        Assert.Contains("https://example.com/repo/", sitemap);
        Assert.DoesNotContain("rss.xml", sitemap);
        Assert.DoesNotContain("atom.xml", sitemap);
        Assert.DoesNotContain("feed.json", sitemap);

        var dist2 = Path.Combine(_root, "dist2");
        await app.ExportStaticSiteAsync(dist2, ct);
        foreach (var (path, _, _) in expected)
        {
            var name = path.TrimStart('/');
            Assert.Equal(Hash(Path.Combine(dist, name)), Hash(Path.Combine(dist2, name)));
        }
    }

    [Fact]
    public async Task Export_WithoutSiteUrl_FailsNamingTheFeedRoute()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var app = await StartAsync(null, "", Path.Combine(_root, "dist"));
        var ex = await Assert.ThrowsAnyAsync<Exception>(() => app.ExportStaticSiteAsync(cancellationToken: ct));
        Assert.Contains("'/rss.xml'", ex.ToString());
    }

    [Fact]
    public void Map_ValidatesArguments()
    {
        var builder = WebApplication.CreateBuilder();
        var app = builder.Build();
        Assert.Throws<ArgumentNullException>(() => app.MapRssFeed("/a.xml", null!));
        Assert.Throws<ArgumentException>(() => app.MapAtomFeed(" ", _ => new BevelFeed("t", [])));
        Assert.Throws<ArgumentNullException>(() =>
            BevelFeedEndpointExtensions.MapJsonFeed(null!, "/f.json", _ => new BevelFeed("t", [])));
    }
}
