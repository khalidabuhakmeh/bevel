using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Bevel.Tests.Components;
using Xunit;

namespace Bevel.Tests;

public sealed class PathBaseTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"bevel-pathbase-{Guid.NewGuid():N}");

    public PathBaseTests()
    {
        Directory.CreateDirectory(Path.Combine(_root, "wwwroot"));
    }

    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, true);
    }

    private WebApplication Build(string? pathBase, BevelOutputStyle style = BevelOutputStyle.DirectoryIndex,
        bool? development = true, bool usePathBase = false, string? requestBase = null)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
            { ContentRootPath = _root, WebRootPath = Path.Combine(_root, "wwwroot") });
        builder.WebHost.UseTestServer();
        builder.Services.AddSingleton<TestArticleStore>();
        builder.Services.AddBevel(o =>
        {
            o.ExportOnStart = false;
            o.IsDevelopment = development;
            o.OutputStyle = style;
            if (pathBase is not null) o.PathBase = pathBase;
        });
        var app = builder.Build();
        if (usePathBase) app.UsePathBase(requestBase ?? "/repo");
        app.MapStatic<TestHomePage>("/");
        app.MapStatic<TestLinkerPage>("/linker");
        app.MapStatic<TestPostPage>("/posts/{Slug}", (TestArticleStore s) => s.Articles);
        return app;
    }

    [Theory]
    [InlineData(null, "")]
    [InlineData("", "")]
    [InlineData("/", "")]
    [InlineData("repo", "/repo")]
    [InlineData("/repo/", "/repo")]
    [InlineData("/a/b/", "/a/b")]
    public void Normalizes(string? input, string expected)
    {
        Assert.Equal(expected, new BevelOptions { PathBase = input! }.PathBase);
    }

    [Theory]
    [InlineData("/re?po")]
    [InlineData("/re#po")]
    [InlineData("/{x}")]
    [InlineData("/a//b")]
    public void Rejects(string input)
    {
        Assert.Throws<ArgumentException>(() => new BevelOptions { PathBase = input });
    }

    [Fact]
    public async Task Links_GetPrefix_PerOutputStyle()
    {
        await using var app = Build("/repo");
        using var scope = app.Services.CreateScope();
        var links = scope.ServiceProvider.GetRequiredService<ISiteLinks>();
        Assert.Equal("/repo/posts/first", links.To<TestPostPage>(new { Slug = "first" }));
        Assert.Equal("/repo/", links.To<TestHomePage>());
        Assert.Equal("/repo/css/site.css", links.Asset("/css/site.css"));
        Assert.Equal("https://x.test/a.css", links.Asset("https://x.test/a.css"));
        Assert.Equal("//cdn.test/a.css", links.Asset("//cdn.test/a.css"));
        Assert.Equal("rel.css", links.Asset("rel.css"));
    }

    [Fact]
    public async Task FlatStyle_GetsPrefixAndHtml()
    {
        await using var app = Build("/repo", BevelOutputStyle.FlatHtml);
        using var scope = app.Services.CreateScope();
        var links = scope.ServiceProvider.GetRequiredService<ISiteLinks>();
        Assert.Equal("/repo/posts/first.html", links.To<TestPostPage>(new { Slug = "first" }));
    }

    [Fact]
    public async Task EmptyBase_LeavesLinksUnchanged()
    {
        await using var app = Build(null);
        using var scope = app.Services.CreateScope();
        var links = scope.ServiceProvider.GetRequiredService<ISiteLinks>();
        Assert.Equal("/posts/first", links.To<TestPostPage>(new { Slug = "first" }));
        Assert.Equal("/", links.To<TestHomePage>());
        Assert.Equal("/css/site.css", links.Asset("/css/site.css"));
    }

    [Fact]
    public async Task Export_NoExtraDirectory_LinksPrefixed_ValidationStillWorks()
    {
        await using var app = Build("/repo");
        var result = await app.ExportStaticSiteAsync(cancellationToken: TestContext.Current.CancellationToken);
        Assert.Contains(result.Files, f => f.Route == "/posts/first");
        var wwwroot = Path.Combine(_root, "wwwroot");
        Assert.True(File.Exists(Path.Combine(wwwroot, "posts", "first", "index.html")));
        Assert.False(Directory.Exists(Path.Combine(wwwroot, "repo")));
        var html = await File.ReadAllTextAsync(Path.Combine(wwwroot, "linker", "index.html"),
            TestContext.Current.CancellationToken);
        Assert.Contains("href=\"/repo/posts/second\"", html);
    }

    [Fact]
    public async Task ConfiguredBase_WinsOverRequestBase_NoDoublePrefix()
    {
        await using var app = Build("/repo", usePathBase: true);
        app.MapGet("/probe", (ISiteLinks l) => l.Asset("/x.css"));
        await app.StartAsync(TestContext.Current.CancellationToken);
        var body = await app.GetTestClient().GetStringAsync("/repo/probe", TestContext.Current.CancellationToken);
        Assert.Equal("/repo/x.css", body);
        await app.StopAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task EmptyOption_UsesRequestPathBase_Live()
    {
        await using var app = Build(null, usePathBase: true, requestBase: "/live");
        app.MapGet("/probe", (ISiteLinks l) => l.Asset("/x.css"));
        await app.StartAsync(TestContext.Current.CancellationToken);
        var body = await app.GetTestClient().GetStringAsync("/live/probe", TestContext.Current.CancellationToken);
        Assert.Equal("/live/x.css", body);
        await app.StopAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task ServedExportedFiles_WorkUnderUsePathBase()
    {
        // Export, then serve the exported files (not development) behind UsePathBase("/repo").
        await using (var exporter = Build("/repo"))
        {
            await exporter.ExportStaticSiteAsync(cancellationToken: TestContext.Current.CancellationToken);
        }

        await using var app = Build("/repo", development: false, usePathBase: true);
        await app.StartAsync(TestContext.Current.CancellationToken);
        var client = app.GetTestClient();
        var res = await client.GetAsync("/repo/posts/first", TestContext.Current.CancellationToken);
        Assert.Equal(System.Net.HttpStatusCode.OK, res.StatusCode);
        Assert.Contains("first", await res.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        Assert.NotNull(res.Headers.ETag); // served from the exported file, not rendered live
        await app.StopAsync(TestContext.Current.CancellationToken);
    }
}
