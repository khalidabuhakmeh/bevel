using System.Net;
using System.Security.Cryptography;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Xunit;

namespace Bevel.Tests;

/// <summary>Routes made with <c>MapStatic(pattern, handler)</c> are served from the export like pages.</summary>
public sealed class ServedHandlerRouteTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"bevel-handler-{Guid.NewGuid():N}");
    private int _rss;
    private int _json;
    private int _filter;
    private string _version = "v1";

    public ServedHandlerRouteTests()
    {
        Directory.CreateDirectory(Www);
    }

    private string Www => Path.Combine(_root, "wwwroot");

    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, true);
    }

    private WebApplication Build(string env, CollectingLoggerProvider? logs = null)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
            { ContentRootPath = _root, WebRootPath = Www, EnvironmentName = env });
        builder.WebHost.UseTestServer();
        if (logs is not null) builder.Logging.AddProvider(logs);
        builder.Services.AddSingleton<TestArticleStore>();
        builder.Services.AddAuthentication("Test")
            .AddScheme<AuthenticationSchemeOptions, TestAuthHandler>("Test", _ => { });
        builder.Services.AddAuthorization();
        builder.Services.AddBevel(o => o.ExportOnStart = false);
        var app = builder.Build();
        app.UseAuthentication();
        app.UseAuthorization();
        app.MapStatic("/rss.xml", (TestArticleStore store, CancellationToken ct) =>
        {
            Interlocked.Increment(ref _rss);
            return BevelResults.Xml($"<rss><v>{_version}</v><n>{store.GetType().Name}</n></rss>");
        });
        app.MapStatic("/search-index.json", () =>
        {
            Interlocked.Increment(ref _json);
            return BevelResults.Json(new { version = _version });
        });
        app.MapStatic("/private.xml", () => BevelResults.Xml($"<p>{_version}</p>"))
            .RequireAuthorization().AllowStaticExport();
        app.MapStatic("/filtered.xml", () => BevelResults.Xml($"<f>{_version}</f>"))
            .AddEndpointFilter((c, n) =>
            {
                Interlocked.Increment(ref _filter);
                return n(c);
            });
        app.MapStatic("/echo.txt", ([Microsoft.AspNetCore.Mvc.FromServices] TestArticleStore store,
            CancellationToken ct) => BevelResults.Text($"{store.GetType().Name}:{ct.CanBeCanceled}"));
        app.MapStatic("/ctx.txt", async (HttpContext http, HttpRequest req, HttpResponse res, CancellationToken ct) =>
        {
            res.ContentType = "text/plain; charset=utf-8";
            await res.WriteAsync($"direct:{req.Method}:{http.Request.Path}:{_version}", ct);
        });
        app.MapStatic("/vt.txt", (HttpResponse res) => WriteVt(res));
        app.MapStatic("/live.xml", () => BevelResults.Xml($"<l>{_version}</l>")).ExcludeFromStaticExport();
        return app;
    }

    private ValueTask WriteVt(HttpResponse res)
    {
        res.ContentType = "text/plain; charset=utf-8";
        return new ValueTask(res.WriteAsync($"vt:{_version}"));
    }

    private static async Task<(HttpResponseMessage R, string B)> Get(HttpClient c, string url,
        params (string, string)[] headers)
    {
        var req = new HttpRequestMessage(HttpMethod.Get, url);
        foreach (var (k, v) in headers) req.Headers.TryAddWithoutValidation(k, v);
        var r = await c.SendAsync(req, TestContext.Current.CancellationToken);
        return (r, await r.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
    }

    private async Task ExportAsync(WebApplication app)
    {
        await app.ExportStaticSiteAsync(cancellationToken: TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task Production_ServesExportedBytes_WithoutInvokingTheHandler()
    {
        await using var app = Build("Production");
        await ExportAsync(app);
        var rssPath = Path.Combine(Www, "rss.xml");
        var exported = await File.ReadAllTextAsync(rssPath, TestContext.Current.CancellationToken);
        _rss = _json = 0;
        _version = "v2"; // a live run would now differ
        await app.StartAsync(TestContext.Current.CancellationToken);
        var client = app.GetTestClient();

        var (r, b) = await Get(client, "/rss.xml");
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        Assert.Equal(exported, b);
        Assert.Contains("v1", b);
        Assert.StartsWith("application/xml", r.Content.Headers.ContentType?.ToString());
        var etag = $"\"{Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(rssPath))).ToLowerInvariant()}\"";
        Assert.Equal(etag, r.Headers.ETag?.ToString());

        var (j, jb) = await Get(client, "/search-index.json");
        Assert.Contains("v1", jb);
        Assert.StartsWith("application/json", j.Content.Headers.ContentType?.ToString());

        var nm = await Get(client, "/rss.xml", ("If-None-Match", etag));
        Assert.Equal(HttpStatusCode.NotModified, nm.R.StatusCode);
        var head = await client.SendAsync(new HttpRequestMessage(HttpMethod.Head, "/rss.xml"),
            TestContext.Current.CancellationToken);
        Assert.Equal(etag, head.Headers.ETag?.ToString());

        Assert.Equal(0, _rss);
        Assert.Equal(0, _json);
        await app.StopAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task HttpContextHandler_DirectResponseWrite_IsExportedAndServedFromExport()
    {
        await using var app = Build("Production");
        await ExportAsync(app);
        Assert.Equal("direct:GET:/ctx.txt:v1",
            await File.ReadAllTextAsync(Path.Combine(Www, "ctx.txt"), TestContext.Current.CancellationToken));
        _version = "v2";
        await app.StartAsync(TestContext.Current.CancellationToken);
        var (r, b) = await Get(app.GetTestClient(), "/ctx.txt");
        Assert.Equal("direct:GET:/ctx.txt:v1", b);
        Assert.StartsWith("text/plain", r.Content.Headers.ContentType?.ToString());
        Assert.NotNull(r.Headers.ETag);
        await app.StopAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task ValueTaskHandler_DirectResponseWrite_IsExportedAndServedFromExport()
    {
        await using var app = Build("Production");
        await ExportAsync(app);
        Assert.Equal("vt:v1",
            await File.ReadAllTextAsync(Path.Combine(Www, "vt.txt"), TestContext.Current.CancellationToken));
        _version = "v2";
        await app.StartAsync(TestContext.Current.CancellationToken);
        var (_, b) = await Get(app.GetTestClient(), "/vt.txt");
        Assert.Equal("vt:v1", b);
        await app.StopAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task PendingJournal_FallsBackLive_WithWarning()
    {
        var logs = new CollectingLoggerProvider();
        await using var app = Build("Production", logs);
        await ExportAsync(app);
        File.WriteAllText(Path.Combine(Www, BevelOutputManifest.PendingFileName), "{}");
        _version = "v2";
        await app.StartAsync(TestContext.Current.CancellationToken);
        Assert.Contains("v2", (await Get(app.GetTestClient(), "/rss.xml")).B);
        Assert.Contains(logs.Entries, e => e.Level == LogLevel.Warning && e.Message.Contains("pending journal"));
        await app.StopAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task Development_RunsTheHandler()
    {
        await using var app = Build("Development");
        await ExportAsync(app);
        _rss = 0;
        _version = "v2";
        await app.StartAsync(TestContext.Current.CancellationToken);
        var (r, b) = await Get(app.GetTestClient(), "/rss.xml");
        Assert.Contains("v2", b);
        Assert.Equal(1, _rss);
        Assert.Null(r.Headers.ETag);
        await app.StopAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task MissingManifest_ModifiedFile_FallBackLive_WithOneWarning()
    {
        var logs = new CollectingLoggerProvider();
        await using var app = Build("Production", logs);
        await app.StartAsync(TestContext.Current.CancellationToken); // nothing exported
        for (var i = 0; i < 2; i++) Assert.Contains("v1", (await Get(app.GetTestClient(), "/rss.xml")).B);
        Assert.Equal(2, _rss);
        Assert.Single(logs.Entries, e => e.Level == LogLevel.Warning && e.Message.Contains("Serving /rss.xml live"));
        await app.StopAsync(TestContext.Current.CancellationToken);

        var logs2 = new CollectingLoggerProvider();
        await using var app2 = Build("Production", logs2);
        await ExportAsync(app2);
        File.AppendAllText(Path.Combine(Www, "rss.xml"), "<!-- tampered -->");
        _rss = 0;
        _version = "v2";
        await app2.StartAsync(TestContext.Current.CancellationToken);
        for (var i = 0; i < 3; i++)
        {
            var (_, b) = await Get(app2.GetTestClient(), "/rss.xml");
            Assert.Contains("v2", b);
            Assert.DoesNotContain("tampered", b);
        }

        Assert.Equal(3, _rss);
        Assert.Single(logs2.Entries, e => e.Level == LogLevel.Warning && e.Message.Contains("Serving /rss.xml live"));
        await app2.StopAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task ExcludedHandlerRoute_StaysLive_WithoutWarning()
    {
        var logs = new CollectingLoggerProvider();
        await using var app = Build("Production", logs);
        await ExportAsync(app);
        Assert.False(File.Exists(Path.Combine(Www, "live.xml")));
        _version = "v2";
        await app.StartAsync(TestContext.Current.CancellationToken);
        Assert.Contains("v2", (await Get(app.GetTestClient(), "/live.xml")).B);
        Assert.DoesNotContain(logs.Entries, e => e.Level == LogLevel.Warning && e.Message.Contains("/live.xml"));
        await app.StopAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task AuthorizationAndFilters_RunBeforeTheExportedFileIsServed()
    {
        await using var app = Build("Production");
        await ExportAsync(app);
        await app.StartAsync(TestContext.Current.CancellationToken);
        var client = app.GetTestClient();

        Assert.True(File.Exists(Path.Combine(Www, "private.xml")));
        Assert.Equal(HttpStatusCode.Unauthorized, (await Get(client, "/private.xml")).R.StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Get(client, "/private.xml", ("X-Test-User", "1"))).R.StatusCode);

        _filter = 0;
        var (r, b) = await Get(client, "/filtered.xml");
        Assert.Equal(1, _filter);
        Assert.Contains("v1", b);
        Assert.NotNull(r.Headers.ETag); // served from the export, after the user's filter
        await app.StopAsync(TestContext.Current.CancellationToken);
    }

    [Theory]
    [InlineData("Development")]
    [InlineData("Production")]
    public async Task HandlerParameterBinding_Untouched_InLiveAndFallback(string env)
    {
        await using var app = Build(env); // Production without an export: falls back to the live handler
        await app.StartAsync(TestContext.Current.CancellationToken);
        var (r, b) = await Get(app.GetTestClient(), "/echo.txt");
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        Assert.Equal("TestArticleStore:True", b);
        await app.StopAsync(TestContext.Current.CancellationToken);
    }
}
