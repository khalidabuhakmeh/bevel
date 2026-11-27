using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Strop.Tests.Components;
using Xunit;

namespace Strop.Tests;

/// <summary>Live Strop endpoints must beat stale exported files sitting in wwwroot.</summary>
public sealed class PrecedenceTests : IDisposable
{
    public enum Pipeline
    {
        Implicit,
        StaticBeforeRouting,
        StaticAfterRouting
    }

    private readonly string _root = Path.Combine(Path.GetTempPath(), $"strop-prec-{Guid.NewGuid():N}");

    public PrecedenceTests()
    {
        Directory.CreateDirectory(Www);
    }

    private string Www => Path.Combine(_root, "wwwroot");

    private static string[] DirectoryUrls =>
    [
        "/", "/index.html", "/about", "/about/", "/about/index.html", "/posts/first", "/posts/first/index.html",
        "/rss.xml"
    ];

    private static string[] FlatUrls =>
    [
        "/", "/index.html", "/about", "/about.html", "/posts/first", "/posts/first.html", "/rss.xml"
    ];

    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, true);
    }

    private void WriteStaleFiles(StropOutputStyle style)
    {
        var files = style == StropOutputStyle.DirectoryIndex
            ? new[] { "index.html", "about/index.html", "posts/first/index.html", "rss.xml" }
            : ["index.html", "about.html", "posts/first.html", "rss.xml"];
        foreach (var rel in files)
        {
            var path = Path.Combine(Www, rel.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, "STALE-EXPORTED-FILE");
        }

        File.WriteAllText(Path.Combine(Www, "strop-test.css"), "css-ok");
    }

    private WebApplication Build(Pipeline pipeline, StropOutputStyle style, string env = "Development",
        Action<WebApplication>? extra = null)
    {
        WriteStaleFiles(style);
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
            { ContentRootPath = _root, WebRootPath = Www, EnvironmentName = env });
        builder.WebHost.UseTestServer();
        builder.Services.AddSingleton<TestArticleStore>();
        builder.Services.AddStrop(o =>
        {
            o.ExportOnStart = false;
            o.IsDevelopment = true;
            o.OutputStyle = style;
        });
        var app = builder.Build();

        switch (pipeline)
        {
            case Pipeline.Implicit:
                app.UseDefaultFiles();
                app.UseStaticFiles();
                break;
            case Pipeline.StaticBeforeRouting:
                app.UseDefaultFiles();
                app.UseStaticFiles();
                app.UseRouting();
                break;
            case Pipeline.StaticAfterRouting:
                app.UseRouting();
                app.UseDefaultFiles();
                app.UseStaticFiles();
                break;
        }

        extra?.Invoke(app);
        app.MapStatic<TestHomePage>("/");
        app.MapStatic<TestHomePage>("/about");
        app.MapStatic<TestPostPage>("/posts/{Slug}", (TestArticleStore s) => s.Articles);
        app.MapStatic("/rss.xml", () => StropResults.Xml("<rss>LIVE</rss>"));
        return app;
    }

    private static async Task AssertLive(WebApplication app, IEnumerable<string> urls)
    {
        await app.StartAsync(TestContext.Current.CancellationToken);
        var client = app.GetTestClient();
        foreach (var url in urls)
        {
            var resp = await client.GetAsync(url, TestContext.Current.CancellationToken);
            var body = await resp.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
            Assert.True(resp.StatusCode == HttpStatusCode.OK, $"{url} -> {(int)resp.StatusCode}");
            Assert.DoesNotContain("STALE", body);
        }

        var css = await client.GetStringAsync("/strop-test.css", TestContext.Current.CancellationToken);
        Assert.Equal("css-ok", css); // ordinary static files keep working
        await app.StopAsync(TestContext.Current.CancellationToken);
    }

    [Theory]
    [InlineData(Pipeline.Implicit)]
    [InlineData(Pipeline.StaticBeforeRouting)]
    [InlineData(Pipeline.StaticAfterRouting)]
    public async Task DirectoryIndex_EndpointsBeatStaleFiles(Pipeline pipeline)
    {
        await using var app = Build(pipeline, StropOutputStyle.DirectoryIndex);
        await AssertLive(app, DirectoryUrls);
    }

    [Theory]
    [InlineData(Pipeline.Implicit)]
    [InlineData(Pipeline.StaticBeforeRouting)]
    [InlineData(Pipeline.StaticAfterRouting)]
    public async Task FlatHtml_EndpointsBeatStaleFiles(Pipeline pipeline)
    {
        await using var app = Build(pipeline, StropOutputStyle.FlatHtml);
        await AssertLive(app, FlatUrls);
    }

    [Theory]
    [InlineData(Pipeline.Implicit)]
    [InlineData(Pipeline.StaticBeforeRouting)]
    public async Task Production_Default_EndpointsStillWin(Pipeline pipeline)
    {
        await using var app = Build(pipeline, StropOutputStyle.DirectoryIndex, "Production");
        await AssertLive(app, DirectoryUrls);
    }

    [Fact]
    public async Task ManifestFile_IsNotServed()
    {
        File.WriteAllText(Path.Combine(Www, ".strop-output.json"), "{}");
        await using var app = Build(Pipeline.Implicit, StropOutputStyle.DirectoryIndex);
        await app.StartAsync(TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.NotFound,
            (await app.GetTestClient().GetAsync("/.strop-output.json", TestContext.Current.CancellationToken))
            .StatusCode);
        await app.StopAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    ///     MapStaticAssets maps every file as a literal endpoint. Simulate it with literal endpoints at the exported file
    ///     URLs:
    ///     Strop must win without an AmbiguousMatchException.
    /// </summary>
    [Theory]
    [InlineData(StropOutputStyle.DirectoryIndex)]
    [InlineData(StropOutputStyle.FlatHtml)]
    public async Task EndpointBasedStaticAssets_DoNotConflict_AndStropWins(StropOutputStyle style)
    {
        await using var app = Build(Pipeline.Implicit, style, extra: a =>
        {
            foreach (var url in new[]
                     {
                         "/index.html", "/about/index.html", "/posts/first/index.html", "/about.html",
                         "/posts/first.html", "/rss.xml", "/strop-test.css"
                     }) a.MapGet(url, () => url == "/strop-test.css" ? "css-ok" : "STALE-ASSET-ENDPOINT");
        });
        await AssertLive(app, style == StropOutputStyle.DirectoryIndex
            ? ["/", "/index.html", "/about/index.html", "/posts/first/index.html", "/rss.xml"]
            : ["/", "/index.html", "/about.html", "/posts/first.html", "/rss.xml"]);
    }
}
