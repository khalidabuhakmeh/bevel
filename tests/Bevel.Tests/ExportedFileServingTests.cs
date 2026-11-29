using System.Net;
using System.Security.Cryptography;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Bevel.Tests.Components;
using Xunit;

namespace Bevel.Tests;

/// <summary>
///     Default (IsDevelopment off): endpoints answer with the manifest-verified exported file (conventions still
///     apply).
/// </summary>
public sealed class ExportedFileServingTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"bevel-serve-{Guid.NewGuid():N}");
    private string _title = "v1";

    public ExportedFileServingTests()
    {
        Directory.CreateDirectory(Www);
    }

    private string Www => Path.Combine(_root, "wwwroot");

    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, true);
    }

    private WebApplication Build(
        bool? development = null, string env = "Production", BevelOutputStyle style = BevelOutputStyle.DirectoryIndex,
        Action<WebApplication>? map = null, CollectingLoggerProvider? logs = null, bool fallback = false,
        string? outputPath = null, bool exportOnStart = false)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
            { ContentRootPath = _root, WebRootPath = Www, EnvironmentName = env });
        builder.WebHost.UseTestServer();
        if (logs is not null) builder.Logging.AddProvider(logs);
        builder.Services.AddSingleton<TestArticleStore>();
        builder.Services.AddAuthentication("Test")
            .AddScheme<AuthenticationSchemeOptions, TestAuthHandler>("Test", _ => { });
        builder.Services.AddAuthorization(o =>
        {
            if (fallback) o.FallbackPolicy = new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build();
        });
        builder.Services.AddBevel(o =>
        {
            o.ExportOnStart = exportOnStart ? true : false;
            o.OutputStyle = style;
            o.IsDevelopment = development;
            o.OutputPath = outputPath;
        });
        var app = builder.Build();
        app.UseAuthentication();
        app.UseAuthorization();
        (map ?? DefaultMap)(app);
        return app;
    }

    private void DefaultMap(WebApplication app)
    {
        app.MapStatic<TestHomePage>("/");
        app.MapStatic<TestPostPage>("/posts/{Slug}", () => new[] { new TestBlogArticle("first", _title, "b") });
        app.MapStatic("/gone", () => BevelResults.Html("<p>gone</p>", 404));
    }

    private async Task<string> ExportAndRead(WebApplication app, string rel)
    {
        await app.ExportStaticSiteAsync(cancellationToken: TestContext.Current.CancellationToken);
        return await File.ReadAllTextAsync(Path.Combine(Www, rel.Replace('/', Path.DirectorySeparatorChar)),
            TestContext.Current.CancellationToken);
    }

    private static async Task<(HttpResponseMessage Response, string Body)> Get(HttpClient client, string url,
        params (string, string)[] headers)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, url);
        foreach (var (k, v) in headers) request.Headers.TryAddWithoutValidation(k, v);
        var response = await client.SendAsync(request, TestContext.Current.CancellationToken);
        return (response, await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
    }

    private static string Sha(string path)
    {
        return Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))).ToLowerInvariant();
    }

    [Theory]
    [InlineData("Development", null)] // unset follows the environment
    [InlineData("Development", true)]
    [InlineData("Production", true)] // explicit override honoured in every environment
    public async Task LiveRendering_EvenWithExportedFilesPresent(string env, bool? development)
    {
        await using var app = Build(development, env);
        await ExportAndRead(app, "posts/first/index.html");
        _title = "v2";
        await app.StartAsync(TestContext.Current.CancellationToken);
        var (resp, body) = await Get(app.GetTestClient(), "/posts/first");
        Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
        Assert.Contains("v2", body);
        Assert.Null(resp.Headers.ETag);
        await app.StopAsync(TestContext.Current.CancellationToken);
    }

    [Theory]
    [InlineData("Production", null)] // unset + non-Development environment: production-first
    [InlineData("Staging", null)]
    [InlineData("Production", false)]
    [InlineData("Development", false)] // explicit false honoured even in Development
    public async Task ServesExportedBytes_WithEtag_LastModified_304_AndHead(string env, bool? development)
    {
        await using var app = Build(development, env);
        var exported = await ExportAndRead(app, "posts/first/index.html");
        var path = Path.Combine(Www, "posts", "first", "index.html");
        _title = "v2"; // a live render would now differ from the exported file
        await app.StartAsync(TestContext.Current.CancellationToken);
        var client = app.GetTestClient();

        var (resp, body) = await Get(client, "/posts/first");
        Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
        Assert.Equal(exported, body);
        Assert.Contains("v1", body);
        Assert.Equal("text/html", resp.Content.Headers.ContentType?.MediaType);
        Assert.Equal($"\"{Sha(path)}\"", resp.Headers.ETag?.ToString());
        Assert.NotNull(resp.Content.Headers.LastModified);

        var etag = resp.Headers.ETag!.ToString();
        var notModified = await Get(client, "/posts/first", ("If-None-Match", etag));
        Assert.Equal(HttpStatusCode.NotModified, notModified.Response.StatusCode);
        Assert.Empty(notModified.Body);
        var byDate = await Get(client, "/posts/first",
            ("If-Modified-Since", DateTimeOffset.UtcNow.AddMinutes(1).ToString("r")));
        Assert.Equal(HttpStatusCode.NotModified, byDate.Response.StatusCode);
        var mismatch = await Get(client, "/posts/first", ("If-None-Match", "\"other\""));
        Assert.Equal(HttpStatusCode.OK, mismatch.Response.StatusCode);

        var head = await client.SendAsync(new HttpRequestMessage(HttpMethod.Head, "/posts/first"),
            TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, head.StatusCode);
        Assert.Equal(etag, head.Headers.ETag?.ToString());
        Assert.Equal(new FileInfo(path).Length, head.Content.Headers.ContentLength);
        Assert.Empty(await head.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        await app.StopAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task ExportedStatusCode_IsPreserved()
    {
        await using var app = Build();
        await ExportAndRead(app, "gone/index.html");
        await app.StartAsync(TestContext.Current.CancellationToken);
        var (resp, body) = await Get(app.GetTestClient(), "/gone");
        Assert.Equal(HttpStatusCode.NotFound, resp.StatusCode);
        Assert.Equal("<p>gone</p>", body);
        await app.StopAsync(TestContext.Current.CancellationToken);
    }

    // ---- conventions still apply -----------------------------------------------------------

    [Fact]
    public async Task RequireAuthorization_StillEnforced_ForTheExportedFile()
    {
        await using var app = Build(map: a =>
            a.MapStatic<TestPostPage>("/posts/{Slug}", () => new[] { new TestBlogArticle("first", _title, "b") })
                .RequireAuthorization().AllowStaticExport());
        var exported = await ExportAndRead(app, "posts/first/index.html");
        await app.StartAsync(TestContext.Current.CancellationToken);
        var client = app.GetTestClient();

        Assert.Equal(HttpStatusCode.Unauthorized, (await Get(client, "/posts/first")).Response.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Get(client, "/posts/first/index.html")).Response.StatusCode);
        var (resp, body) = await Get(client, "/posts/first", ("X-Test-User", "1"));
        Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
        Assert.Equal(exported, body);
        await app.StopAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task FallbackPolicy_StillEnforced_ForTheExportedFile()
    {
        await using var app = Build(fallback: true, map: a =>
            a.MapStatic<TestPostPage>("/posts/{Slug}", () => new[] { new TestBlogArticle("first", _title, "b") })
                .AllowStaticExport());
        var exported = await ExportAndRead(app, "posts/first/index.html");
        await app.StartAsync(TestContext.Current.CancellationToken);
        var client = app.GetTestClient();

        Assert.Equal(HttpStatusCode.Unauthorized, (await Get(client, "/posts/first")).Response.StatusCode);
        Assert.Equal(exported, (await Get(client, "/posts/first", ("X-Test-User", "1"))).Body);
        await app.StopAsync(TestContext.Current.CancellationToken);
    }

    // ---- fallbacks -------------------------------------------------------------------------

    [Fact]
    public async Task HashMismatch_Renders_AndWarnsOncePerRoute()
    {
        var logs = new CollectingLoggerProvider();
        await using var app = Build(logs: logs);
        await ExportAndRead(app, "posts/first/index.html");
        File.AppendAllText(Path.Combine(Www, "posts", "first", "index.html"), "<!-- tampered -->");
        _title = "v2";
        await app.StartAsync(TestContext.Current.CancellationToken);
        var client = app.GetTestClient();

        for (var i = 0; i < 3; i++)
        {
            var (resp, body) = await Get(client, "/posts/first");
            Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
            Assert.Contains("v2", body);
            Assert.DoesNotContain("tampered", body);
        }

        var warnings = logs.Entries
            .Where(e => e.Level == LogLevel.Warning && e.Message.Contains("Serving /posts/first live")).ToList();
        Assert.Single(warnings);
        Assert.Contains("--bevel-build", warnings[0].Message);
        await app.StopAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task MissingFile_And_MissingManifest_Render_WithWarning()
    {
        var logs = new CollectingLoggerProvider();
        await using var app = Build(logs: logs);
        await app.StartAsync(TestContext.Current.CancellationToken); // nothing exported yet
        var (resp, body) = await Get(app.GetTestClient(), "/posts/first");
        Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
        Assert.Contains("v1", body);
        Assert.Contains(logs.Entries,
            e => e.Level == LogLevel.Warning && e.Message.Contains("there is no export manifest"));
        await app.StopAsync(TestContext.Current.CancellationToken);

        await using var app2 = Build(logs: logs);
        await ExportAndRead(app2, "posts/first/index.html");
        File.Delete(Path.Combine(Www, "posts", "first", "index.html"));
        await app2.StartAsync(TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, (await Get(app2.GetTestClient(), "/posts/first")).Response.StatusCode);
        Assert.Contains(logs.Entries,
            e => e.Level == LogLevel.Warning && e.Message.Contains("exported file is missing"));
        await app2.StopAsync(TestContext.Current.CancellationToken);
    }

    // ---- routes: groups, aliases, styles ---------------------------------------------------

    [Fact]
    public async Task GroupPrefix_AndDirectoryIndexAliases_ServedFromFiles()
    {
        await using var app = Build(map: a =>
        {
            var blog = a.MapGroup("/blog");
            blog.MapStatic<TestHomePage>("/");
            blog.MapStatic<TestPostPage>("/posts/{Slug}", () => new[] { new TestBlogArticle("first", _title, "b") });
        });
        var exported = await ExportAndRead(app, "blog/posts/first/index.html");
        var home = await File.ReadAllTextAsync(Path.Combine(Www, "blog", "index.html"),
            TestContext.Current.CancellationToken);
        _title = "v2";
        await app.StartAsync(TestContext.Current.CancellationToken);
        var client = app.GetTestClient();

        Assert.Equal(exported, (await Get(client, "/blog/posts/first")).Body);
        Assert.Equal(exported, (await Get(client, "/blog/posts/first/index.html")).Body);
        Assert.Equal(home, (await Get(client, "/blog")).Body);
        Assert.Equal(home, (await Get(client, "/blog/index.html")).Body);
        await app.StopAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task FlatHtml_AliasesServedFromFiles()
    {
        await using var app = Build(style: BevelOutputStyle.FlatHtml);
        var exported = await ExportAndRead(app, "posts/first.html");
        var home = await File.ReadAllTextAsync(Path.Combine(Www, "index.html"), TestContext.Current.CancellationToken);
        _title = "v2";
        await app.StartAsync(TestContext.Current.CancellationToken);
        var client = app.GetTestClient();

        Assert.Equal(exported, (await Get(client, "/posts/first")).Body);
        Assert.Equal(exported, (await Get(client, "/posts/first.html")).Body);
        Assert.Equal(home, (await Get(client, "/")).Body);
        Assert.Equal(home, (await Get(client, "/index.html")).Body);
        await app.StopAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task UnknownSlug_StillRenders404()
    {
        await using var app = Build();
        await ExportAndRead(app, "posts/first/index.html");
        await app.StartAsync(TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.NotFound, (await Get(app.GetTestClient(), "/posts/nope")).Response.StatusCode);
        await app.StopAsync(TestContext.Current.CancellationToken);
    }

    // ---- scope of the flag -----------------------------------------------------------------

    [Fact]
    public async Task ExportMode_Renders_RegardlessOfTheOption()
    {
        await using var seed = Build();
        await ExportAndRead(seed, "posts/first/index.html");
        foreach (var development in new bool?[] { null, false, true })
        {
            await using var exportApp = Build(development, exportOnStart: true);
            var context = new DefaultHttpContext();
            context.Request.Method = "GET";
            context.Request.Path = "/posts/first";
            var registration = exportApp.Services.GetRequiredService<BevelEndpointRegistry>().Registrations[1];
            Assert.Null(await exportApp.Services.GetRequiredService<BevelExportedFileServer>()
                .TryServeAsync(context, registration)); // files exist, export mode still renders
        }
    }

    [Theory]
    [InlineData("Development", null, true, "Bevel: development mode — rendering pages live (Development environment).")]
    [InlineData("Production", true, true, "Bevel: development mode — rendering pages live (IsDevelopment = true).")]
    [InlineData("Production", null, false,
        "Bevel: serving exported files from wwwroot (Production environment). Set options.IsDevelopment = true to render pages live.")]
    [InlineData("Staging", null, false,
        "Bevel: serving exported files from wwwroot (Staging environment). Set options.IsDevelopment = true to render pages live.")]
    [InlineData("Development", false, false,
        "Bevel: serving exported files from wwwroot (IsDevelopment = false). Set options.IsDevelopment = true to render pages live.")]
    public async Task StartupLog_StatesEffectiveModeAndWhy(string env, bool? development, bool expectedDevelopment,
        string line)
    {
        var logs = new CollectingLoggerProvider();
        await using var app = Build(development, env, logs: logs);
        Assert.Equal(expectedDevelopment,
            app.Services.GetRequiredService<BevelExportedFileServer>().EffectiveIsDevelopment);
        await app.StartAsync(TestContext.Current.CancellationToken);
        Assert.Contains(logs.Entries, e => e.Message == line);
        await app.StopAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task CustomOutputDirectory_IsNotServed_AndSaysSo()
    {
        var logs = new CollectingLoggerProvider();
        var custom = Path.Combine(_root, "out");
        await using var app = Build(logs: logs, outputPath: custom);
        await app.ExportStaticSiteAsync(cancellationToken: TestContext.Current.CancellationToken);
        _title = "v2";
        await app.StartAsync(TestContext.Current.CancellationToken);

        Assert.Contains(logs.Entries, e => e.Message.Contains("not the web root"));
        var (resp, body) = await Get(app.GetTestClient(), "/posts/first");
        Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
        Assert.Contains("v2", body);
        await app.StopAsync(TestContext.Current.CancellationToken);
    }

    // ---- served bytes are the verified bytes ------------------------------------------------

    [Fact]
    public async Task SameLengthSameMtimeReplacement_IsNeverServed()
    {
        await using var app = Build();
        var exported = await ExportAndRead(app, "posts/first/index.html");
        var path = Path.Combine(Www, "posts", "first", "index.html");
        var mtime = File.GetLastWriteTimeUtc(path);
        await app.StartAsync(TestContext.Current.CancellationToken);
        var client = app.GetTestClient();
        Assert.Equal(exported, (await Get(client, "/posts/first")).Body); // verified (and cached)

        var tampered = exported.Replace("v1", "XX");
        Assert.Equal(exported.Length, tampered.Length);
        File.WriteAllText(path, tampered);
        File.SetLastWriteTimeUtc(path, mtime); // same length, same modification time

        var (resp, body) = await Get(client, "/posts/first");
        Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
        Assert.NotEqual(tampered, body);
        Assert.Equal(exported, body); // cache keeps serving the bytes that were verified against the manifest
        await app.StopAsync(TestContext.Current.CancellationToken);

        // A fresh process has no cache: the replacement fails verification and the page renders live instead.
        var logs = new CollectingLoggerProvider();
        _title = "v2";
        await using var restarted = Build(logs: logs);
        await restarted.StartAsync(TestContext.Current.CancellationToken);
        var live = await Get(restarted.GetTestClient(), "/posts/first");
        Assert.NotEqual(tampered, live.Body);
        Assert.Contains("v2", live.Body);
        Assert.Contains(logs.Entries,
            e => e.Level == LogLevel.Warning && e.Message.Contains("no longer matches the export manifest"));
        await restarted.StopAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task ManifestChange_InvalidatesTheCache()
    {
        await using var app = Build();
        var v1 = await ExportAndRead(app, "posts/first/index.html");
        await app.StartAsync(TestContext.Current.CancellationToken);
        var client = app.GetTestClient();
        Assert.Equal(v1, (await Get(client, "/posts/first")).Body);

        _title = "v2";
        var v2 = await ExportAndRead(app, "posts/first/index.html"); // rewrites the file and the manifest
        Assert.NotEqual(v1, v2);
        Assert.Equal(v2, (await Get(client, "/posts/first")).Body);
        await app.StopAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task LargeFiles_AreNeverCached_AndAreVerifiedOnEveryRequest()
    {
        var big = new string('x', BevelExportedFileServer.MaxCachedFileBytes + 1000);
        await using var app = Build(map: a => a.MapStatic("/big", () => BevelResults.Html(big)));
        var exported = await ExportAndRead(app, "big/index.html");
        await app.StartAsync(TestContext.Current.CancellationToken);
        var client = app.GetTestClient();
        Assert.Equal(exported, (await Get(client, "/big")).Body);

        var path = Path.Combine(Www, "big", "index.html");
        var mtime = File.GetLastWriteTimeUtc(path);
        File.WriteAllText(path, exported.Replace("xxxxx", "yyyyy"));
        File.SetLastWriteTimeUtc(path, mtime);
        var (resp, body) = await Get(client, "/big"); // not cached: re-verified, fails, renders live
        Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
        Assert.Equal(exported, body); // the live render equals the original export, never the tampered file
        Assert.DoesNotContain("yyyyy", body);
        await app.StopAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task ParallelRequests_AllGetTheVerifiedBytes()
    {
        await using var app = Build();
        var exported = await ExportAndRead(app, "posts/first/index.html");
        await app.StartAsync(TestContext.Current.CancellationToken);
        var client = app.GetTestClient();

        var results = await Task.WhenAll(Enumerable.Range(0, 64).Select(async i =>
        {
            var (resp, body) = i % 8 == 0
                ? await Get(client, "/posts/first/index.html")
                : await Get(client, "/posts/first");
            return (resp.StatusCode, body, resp.Headers.ETag?.ToString());
        }));
        Assert.All(results, r =>
        {
            Assert.Equal(HttpStatusCode.OK, r.StatusCode);
            Assert.Equal(exported, r.body);
            Assert.NotNull(r.Item3);
        });
        await app.StopAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task ExportElsewhere_DoesNotCopyPreviousWebRootOutputAsAssets()
    {
        await using var app = Build();
        await app.ExportStaticSiteAsync(cancellationToken: TestContext.Current.CancellationToken);
        await File.WriteAllTextAsync(Path.Combine(Www, "site.css"), "body{}", TestContext.Current.CancellationToken);
        var other = Path.Combine(_root, "other");

        await app.Services.GetRequiredService<BevelStaticExporter>()
            .ExportAsync(other, TestContext.Current.CancellationToken);

        Assert.True(File.Exists(Path.Combine(other, "site.css"))); // a real asset is still copied
        Assert.True(File.Exists(Path.Combine(other, "posts", "first", "index.html"))); // freshly rendered
        Assert.False(File.Exists(Path.Combine(other, ".bevel-output.lock")));
        // The earlier web-root export is not an asset source: a page that is no longer mapped must not reappear.
        var stale = Path.Combine(Www, "gone-page", "index.html");
        Directory.CreateDirectory(Path.GetDirectoryName(stale)!);
        var manifest = Path.Combine(Www, ".bevel-output.json");
        var json = await File.ReadAllTextAsync(manifest, TestContext.Current.CancellationToken);
        await File.WriteAllTextAsync(stale, "<p>stale</p>", TestContext.Current.CancellationToken);
        await File.WriteAllTextAsync(manifest, json.Replace("\"files\": {", "\"files\": {\"gone-page/index.html\":\"" +
                                                                            Sha(stale) + "\","),
            TestContext.Current.CancellationToken);
        var other2 = Path.Combine(_root, "other2");
        await app.Services.GetRequiredService<BevelStaticExporter>()
            .ExportAsync(other2, TestContext.Current.CancellationToken);
        Assert.False(File.Exists(Path.Combine(other2, "gone-page", "index.html")));
    }
}
