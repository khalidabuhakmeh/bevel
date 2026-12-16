using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Bevel.Tests.Components;
using Xunit;

namespace Bevel.Tests;

public sealed class FakeOutputTransform(string name, int order, List<string> log, string? type = null)
    : IBevelOutputTransform
{
    public int Order => order;

    public bool CanTransform(string contentType, HttpContext context) =>
        type is null || contentType.StartsWith(type, StringComparison.OrdinalIgnoreCase);

    public string Transform(string text, string contentType, HttpContext context)
    {
        log.Add(name);
        return text + $"<!--{name}-->";
    }
}

public sealed class FakeAssetTransform(string marker = "/*min*/", bool fail = false) : IBevelAssetTransform
{
    public bool CanTransform(string relativePath) => relativePath.EndsWith(".css", StringComparison.OrdinalIgnoreCase);

    public async ValueTask TransformAsync(Stream source, Stream destination, string relativePath,
        CancellationToken cancellationToken)
    {
        if (fail) throw new InvalidOperationException("boom");
        using var reader = new StreamReader(source, Encoding.UTF8, leaveOpen: true);
        var text = await reader.ReadToEndAsync(cancellationToken);
        var bytes = Encoding.UTF8.GetBytes(marker + text);
        await destination.WriteAsync(bytes, cancellationToken);
    }
}

public sealed class TransformSeamTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"bevel-xform-{Guid.NewGuid():N}");

    public TransformSeamTests()
    {
        Directory.CreateDirectory(Path.Combine(_root, "wwwroot"));
        File.WriteAllText(Path.Combine(_root, "wwwroot", "site.css"), "body{}");
        File.WriteAllText(Path.Combine(_root, "wwwroot", "a.txt"), "plain");
    }

    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, true);
    }

    private WebApplication Build(Action<IServiceCollection>? services = null, Action<WebApplication>? map = null,
        int? parallelism = null, string? pathBase = null, bool rewrite = false)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
            { ContentRootPath = _root, WebRootPath = Path.Combine(_root, "wwwroot") });
        builder.WebHost.UseTestServer();
        services?.Invoke(builder.Services);
        builder.Services.AddBevel(o =>
        {
            o.ExportOnStart = false;
            o.OutputPath = Path.Combine(_root, "out");
            o.ExportParallelism = parallelism;
            o.RewriteHtmlLinks = rewrite;
            if (pathBase is not null) o.PathBase = pathBase;
        });
        var app = builder.Build();
        map?.Invoke(app);
        return app;
    }

    private static void MapContent(WebApplication app)
    {
        app.MapStatic("/html", () => BevelResults.Html("<a href=\"/x\">x</a>"));
        app.MapStatic("/css", () => BevelResults.Text("a{}", "text/css; charset=utf-8"));
        app.MapStatic<TestHomePage>("/page");
    }

    private string Out(string rel) => Path.Combine(_root, "out", rel);

    private static string Sha(string path) => Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(path)));

    private string ManifestHash(string rel)
    {
        using var doc = JsonDocument.Parse(File.ReadAllText(Out(".bevel-output.json")));
        var text = doc.RootElement.ToString();
        var idx = text.IndexOf(rel, StringComparison.Ordinal);
        Assert.True(idx >= 0, "manifest lacks " + rel);
        return text; // callers check the hash is contained
    }

    // ---- IBevelOutputTransform ----

    [Fact]
    public async Task OutputTransform_AppliesToHtmlRazorAndText_WithMatchingContentLength()
    {
        var log = new List<string>();
        await using var app = Build(s => s.AddSingleton<IBevelOutputTransform>(new FakeOutputTransform("t", 0, log)),
            MapContent);
        await app.StartAsync(TestContext.Current.CancellationToken);
        var client = app.GetTestClient();
        var ct = TestContext.Current.CancellationToken;
        foreach (var url in new[] { "/html", "/css", "/page" })
        {
            var res = await client.GetAsync(url, ct);
            var body = await res.Content.ReadAsByteArrayAsync(ct);
            Assert.EndsWith("<!--t-->", Encoding.UTF8.GetString(body));
            Assert.Equal(body.Length, res.Content.Headers.ContentLength);
            var head = await client.SendAsync(new HttpRequestMessage(HttpMethod.Head, url), ct);
            Assert.Equal(body.Length, head.Content.Headers.ContentLength);
        }
    }

    [Fact]
    public async Task OutputTransform_SeesRewrittenLinks_AndRespectsCanTransform()
    {
        var seen = new List<string>();
        await using var app = Build(
            s => s.AddSingleton<IBevelOutputTransform>(new CapturingTransform(seen)), MapContent,
            pathBase: "/repo", rewrite: true);
        await app.StartAsync(TestContext.Current.CancellationToken);
        var client = app.GetTestClient();
        await client.GetStringAsync("/html", TestContext.Current.CancellationToken);
        await client.GetStringAsync("/css", TestContext.Current.CancellationToken);
        Assert.Single(seen); // CanTransform limited to text/html
        Assert.Contains("href=\"/repo/x\"", seen[0]);
    }

    private sealed class CapturingTransform(List<string> seen) : IBevelOutputTransform
    {
        public int Order => 0;
        public bool CanTransform(string contentType, HttpContext context) => contentType.StartsWith("text/html");

        public string Transform(string text, string contentType, HttpContext context)
        {
            seen.Add(text);
            return text;
        }
    }

    [Fact]
    public async Task OutputTransform_RunsInOrder_StableOnTies()
    {
        var log = new List<string>();
        await using var app = Build(s =>
        {
            s.AddSingleton<IBevelOutputTransform>(new FakeOutputTransform("late", 10, log));
            s.AddSingleton<IBevelOutputTransform>(new FakeOutputTransform("tieA", 5, log));
            s.AddSingleton<IBevelOutputTransform>(new FakeOutputTransform("tieB", 5, log));
            s.AddSingleton<IBevelOutputTransform>(new FakeOutputTransform("first", -1, log));
        }, MapContent);
        await app.StartAsync(TestContext.Current.CancellationToken);
        var html = await app.GetTestClient().GetStringAsync("/html", TestContext.Current.CancellationToken);
        Assert.Equal(["first", "tieA", "tieB", "late"], log);
        Assert.EndsWith("<!--first--><!--tieA--><!--tieB--><!--late-->", html);
    }

    [Fact]
    public async Task OutputTransform_NoneRegistered_LeavesOutputUnchanged()
    {
        await using var app = Build(map: MapContent);
        await app.StartAsync(TestContext.Current.CancellationToken);
        var html = await app.GetTestClient().GetStringAsync("/html", TestContext.Current.CancellationToken);
        Assert.Equal("<a href=\"/x\">x</a>", html);
    }

    [Fact]
    public async Task OutputTransform_AppliesDuringExport()
    {
        var log = new List<string>();
        await using var app = Build(s => s.AddSingleton<IBevelOutputTransform>(new FakeOutputTransform("t", 0, log)),
            MapContent);
        await app.ExportStaticSiteAsync(cancellationToken: TestContext.Current.CancellationToken);
        Assert.EndsWith("<!--t-->", File.ReadAllText(Out("html/index.html")));
    }

    // ---- IBevelAssetTransform ----

    [Theory]
    [InlineData(1)]
    [InlineData(8)]
    public async Task AssetTransform_WritesTransformedOutput_WithMatchingManifestHash(int parallelism)
    {
        await using var app = Build(s => s.AddSingleton<IBevelAssetTransform>(new FakeAssetTransform()), MapContent,
            parallelism);
        var result = await app.ExportStaticSiteAsync(cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal("/*min*/body{}", File.ReadAllText(Out("site.css")));
        Assert.Equal("plain", File.ReadAllText(Out("a.txt")));
        Assert.Equal(2, result.AssetsCopied);
        var manifest = ManifestHash("site.css");
        Assert.Contains(Sha(Out("site.css")), manifest);
        Assert.Contains(Sha(Out("a.txt")), manifest);
        Assert.Equal(Sha(Path.Combine(_root, "wwwroot", "a.txt")), Sha(Out("a.txt")));
    }

    [Fact]
    public async Task AssetTransform_ReExport_IsCleanAndEditsUpdateOutput()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var app = Build(s => s.AddSingleton<IBevelAssetTransform>(new FakeAssetTransform()), MapContent);
        await app.ExportStaticSiteAsync(cancellationToken: ct);
        var firstHash = Sha(Out("site.css"));

        await app.ExportStaticSiteAsync(cancellationToken: ct); // unchanged: no false conflict
        Assert.Equal(firstHash, Sha(Out("site.css")));
        Assert.Equal(0, app.Services.GetRequiredService<BevelStaticExporter>().LastExport!.Written);

        File.WriteAllText(Path.Combine(_root, "wwwroot", "site.css"), "body{color:red}");
        await app.ExportStaticSiteAsync(cancellationToken: ct);
        Assert.Equal("/*min*/body{color:red}", File.ReadAllText(Out("site.css")));
        Assert.NotEqual(firstHash, Sha(Out("site.css")));
        Assert.Contains(Sha(Out("site.css")), ManifestHash("site.css"));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(8)]
    public async Task AssetTransform_Failure_FailsExportWithoutTouchingOutput(int parallelism)
    {
        var ct = TestContext.Current.CancellationToken;
        await using (var good = Build(s => s.AddSingleton<IBevelAssetTransform>(new FakeAssetTransform()), MapContent))
            await good.ExportStaticSiteAsync(cancellationToken: ct);
        var before = File.ReadAllText(Out("site.css"));
        var manifestBefore = File.ReadAllText(Out(".bevel-output.json"));
        File.WriteAllText(Path.Combine(_root, "wwwroot", "site.css"), "changed{}");

        await using var bad = Build(s => s.AddSingleton<IBevelAssetTransform>(new FakeAssetTransform(fail: true)),
            MapContent, parallelism);
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            bad.ExportStaticSiteAsync(cancellationToken: ct));
        Assert.Contains("Asset transform failed for 'site.css'", ex.Message);
        Assert.Equal(before, File.ReadAllText(Out("site.css")));
        Assert.Equal(manifestBefore, File.ReadAllText(Out(".bevel-output.json")));
    }

    [Fact]
    public async Task AssetTransform_NoneRegistered_CopiesAssetsVerbatim()
    {
        await using var app = Build(map: MapContent);
        var result = await app.ExportStaticSiteAsync(cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal("body{}", File.ReadAllText(Out("site.css")));
        Assert.Equal(2, result.AssetsCopied);
    }

    // ---- BevelExport.IsExporting ----

    [Fact]
    public async Task IsExporting_TrueDuringExport_FalseForLiveRequest()
    {
        var observed = new List<bool>();
        await using var app = Build(map: a =>
            a.MapStatic("/probe", (HttpContext ctx) =>
            {
                observed.Add(BevelExport.IsExporting(ctx));
                return BevelResults.Html("ok");
            }));
        await app.ExportStaticSiteAsync(cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal([true], observed);

        observed.Clear();
        await app.StartAsync(TestContext.Current.CancellationToken);
        await app.GetTestClient().GetStringAsync("/probe", TestContext.Current.CancellationToken);
        Assert.Equal([false], observed);
        Assert.Throws<ArgumentNullException>(() => BevelExport.IsExporting(null!));
    }
}
