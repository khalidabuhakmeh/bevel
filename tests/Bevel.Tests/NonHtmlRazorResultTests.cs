using System.Net;
using System.Text;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Bevel.Tests.Components;
using Xunit;

namespace Bevel.Tests;

public sealed class NonHtmlRazorResultTests : IDisposable
{
    private const string Txt = "text/plain; charset=utf-8";
    private const string Xml = "application/xml; charset=utf-8";
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"bevel-nonhtml-{Guid.NewGuid():N}");

    public NonHtmlRazorResultTests()
    {
        Directory.CreateDirectory(Path.Combine(_root, "wwwroot"));
    }

    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, true);
    }

    private WebApplication Build(bool live, int? parallelism = null, string? outName = null)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
            { ContentRootPath = _root, WebRootPath = Path.Combine(_root, "wwwroot"), EnvironmentName = "Development" });
        if (live) builder.WebHost.UseTestServer();
        builder.Services.AddBevel(o =>
        {
            o.ExportOnStart = false;
            o.IsDevelopment = true;
            o.DefaultLayout = typeof(TestLayout);
            o.RewriteHtmlLinks = true;
            o.PathBase = "/docs";
            o.SiteUrl = "https://example.com";
            o.OutputPath = Path.Combine(_root, outName ?? "out");
            o.ExportParallelism = parallelism;
        });
        var app = builder.Build();
        app.MapStatic("/llms.txt", () => BevelResults.Razor<LlmsTxt>(null, Txt));
        app.MapStatic("/feed.xml", () => BevelResults.Razor<FeedXml>(null, Xml));
        app.MapStatic("/explicit.txt", () => BevelResults.Razor<ExplicitLayoutTxt>(null, Txt));
        app.MapStatic("/html", () => BevelResults.Razor<TestHomePage>());
        app.MapSitemap();
        return app;
    }

    [Fact]
    public async Task Live_ServesExactContentTypeWithoutHtmlTreatment()
    {
        await using var app = Build(true);
        await app.StartAsync(TestContext.Current.CancellationToken);
        var c = app.GetTestClient();
        var ct = TestContext.Current.CancellationToken;

        var txt = await c.GetAsync("/llms.txt", ct);
        Assert.Equal(Txt, txt.Content.Headers.ContentType!.ToString());
        var body = await txt.Content.ReadAsStringAsync(ct);
        Assert.StartsWith("# Site", body);
        Assert.Contains("<a href=\"/docs\">Docs</a>", body);
        Assert.Contains("type=LlmsTxt", body);
        Assert.Contains("route=/llms.txt", body);
        Assert.DoesNotContain("<html", body);
        Assert.DoesNotContain("<!DOCTYPE", body, StringComparison.OrdinalIgnoreCase);

        var xml = await c.GetAsync("/feed.xml", ct);
        Assert.Equal(Xml, xml.Content.Headers.ContentType!.ToString());
        var xbody = await xml.Content.ReadAsStringAsync(ct);
        Assert.StartsWith("<?xml", xbody);
        Assert.Contains("href=\"/a\"", xbody);
        Assert.DoesNotContain("<html", xbody);
    }

    [Fact]
    public async Task Live_ExplicitLayoutIsHonored()
    {
        await using var app = Build(true);
        await app.StartAsync(TestContext.Current.CancellationToken);
        var body = await app.GetTestClient().GetStringAsync("/explicit.txt", TestContext.Current.CancellationToken);
        Assert.StartsWith("EXPLICIT-LAYOUT|", body);
        Assert.DoesNotContain("<html", body);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(4)]
    public async Task Export_WritesUtf8FilesWithoutBom_NotInSitemap(int parallelism)
    {
        await using var app = Build(false, parallelism, $"out{parallelism}");
        await app.ExportStaticSiteAsync(cancellationToken: TestContext.Current.CancellationToken);
        var dir = Path.Combine(_root, $"out{parallelism}");
        var txt = await File.ReadAllBytesAsync(Path.Combine(dir, "llms.txt"), TestContext.Current.CancellationToken);
        var xml = await File.ReadAllBytesAsync(Path.Combine(dir, "feed.xml"), TestContext.Current.CancellationToken);
        Assert.NotEqual(0xEF, txt[0]);
        Assert.NotEqual(0xEF, xml[0]);
        var text = Encoding.UTF8.GetString(txt);
        Assert.StartsWith("# Site", text);
        Assert.Contains("route=/llms.txt", text);
        Assert.Contains("type=LlmsTxt", text);
        Assert.Contains("<a href=\"/docs\">", text);
        Assert.DoesNotContain("<html", text);
        Assert.StartsWith("<?xml", Encoding.UTF8.GetString(xml));
        var manifest = await File.ReadAllTextAsync(Path.Combine(dir, ".bevel-output.json"),
            TestContext.Current.CancellationToken);
        Assert.Contains("text/plain", manifest);
        Assert.Contains("application/xml", manifest);
        var sitemap = await File.ReadAllTextAsync(Path.Combine(dir, "sitemap.xml"), TestContext.Current.CancellationToken);
        Assert.DoesNotContain("llms.txt", sitemap);
        Assert.DoesNotContain("feed.xml", sitemap);
    }

    [Fact]
    public async Task Export_Parallelism1And4_Identical()
    {
        await using var a = Build(false, 1, "o1");
        await using var b = Build(false, 4, "o4");
        var ct = TestContext.Current.CancellationToken;
        await a.ExportStaticSiteAsync(cancellationToken: ct);
        await b.ExportStaticSiteAsync(cancellationToken: ct);
        foreach (var f in new[] { "llms.txt", "feed.xml", "explicit.txt" })
            Assert.Equal(File.ReadAllBytes(Path.Combine(_root, "o1", f)), File.ReadAllBytes(Path.Combine(_root, "o4", f)));
    }

    [Fact]
    public async Task HtmlOverloads_StillRenderDefaultLayoutAndDoctype()
    {
        await using var app = Build(true);
        await app.StartAsync(TestContext.Current.CancellationToken);
        var r = await app.GetTestClient().GetAsync("/html", TestContext.Current.CancellationToken);
        Assert.StartsWith("text/html", r.Content.Headers.ContentType!.ToString());
        Assert.StartsWith("<!DOCTYPE html>", await r.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    public void InvalidContentType_Throws(string? ct)
    {
        Assert.ThrowsAny<ArgumentException>(() => BevelResults.Razor<LlmsTxt>(null, ct!));
        Assert.ThrowsAny<ArgumentException>(() => BevelResults.Razor(typeof(LlmsTxt), (object?)null, ct!));
        Assert.ThrowsAny<ArgumentException>(() =>
            BevelResults.Razor<LlmsTxt>(new Dictionary<string, object?>(), ct!));
        Assert.ThrowsAny<ArgumentException>(() =>
            BevelResults.Razor(typeof(LlmsTxt), (IDictionary<string, object?>?)null, ct!));
    }
}
