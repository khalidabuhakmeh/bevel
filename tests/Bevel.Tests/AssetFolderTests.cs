using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Bevel.Tests.Components;
using Xunit;

namespace Bevel.Tests;

public sealed class AssetFolderTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"bevel-assets-{Guid.NewGuid():N}");

    public AssetFolderTests()
    {
        Directory.CreateDirectory(Path.Combine(_root, "wwwroot"));
        Write("Data/Posts/hello/index.md", "# secret");
        Write("Data/Posts/hello/pic.png", "PNG");
        Write("Data/Posts/hello/deep/diagram.SVG", "<svg/>");
        Write("Data/Posts/Program.cs", "class X{}");
        Write("Data/Posts/.hidden.png", "no");
    }

    private string Www => Path.Combine(_root, "wwwroot");

    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, true);
    }

    private void Write(string rel, string text)
    {
        var p = Path.Combine(_root, rel.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(p)!);
        File.WriteAllText(p, text);
    }

    private WebApplication Build(Action<BevelOptions>? configure = null, bool pathBase = false, bool testServer = true,
        string? output = null, Action<WebApplication>? map = null)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
            { ContentRootPath = _root, WebRootPath = Www });
        if (testServer) builder.WebHost.UseTestServer();
        builder.Services.AddSingleton<TestArticleStore>();
        builder.Services.AddBevel(o =>
        {
            o.ExportOnStart = false;
            o.OutputPath = output;
            o.AssetFolders.Add(new("Data/Posts", "/posts", "*.png", "*.svg"));
            configure?.Invoke(o);
        });
        var app = builder.Build();
        if (pathBase) app.UsePathBase("/repo");
        (map ?? (a => a.MapStatic<TestHomePage>("/")))(app);
        return app;
    }

    // ---- validation ------------------------------------------------------------------------

    [Theory]
    [InlineData("Data/Missing", "/posts", "*.png", "does not exist")]
    [InlineData("Data/Posts", "posts", "*.png", "must start with '/'")]
    [InlineData("Data/Posts", "/a//b", "*.png", "empty segments")]
    [InlineData("Data/Posts", "/a/../b", "*.png", "'..'")]
    [InlineData("Data/Posts", "/posts", "", "at least one")]
    [InlineData("Data/Posts", "/posts", "../*.png", "'..'")]
    [InlineData("wwwroot", "/posts", "*.png", "overlaps the web root")]
    [InlineData(".", "/posts", "*.png", "overlaps the web root")]
    public void Validation_Rejects(string source, string request, string pattern, string message)
    {
        var folder = pattern.Length == 0 ? new BevelAssetFolder(source, request) : new(source, request, pattern);
        var options = new BevelOptions();
        options.AssetFolders.Add(folder);
        var ex = Assert.Throws<InvalidOperationException>(() =>
            BevelAssetFolders.Resolve(options, _root, [Www]));
        Assert.Contains(message, ex.Message);
    }

    [Fact]
    public async Task Validation_FailsAtStartup()
    {
        await using var app = Build(o => o.AssetFolders.Add(new("Nope", "/x", "*.png")));
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            app.StartAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public void Validation_NormalizesTrailingSlash()
    {
        var options = new BevelOptions();
        options.AssetFolders.Add(new("Data/Posts", "/posts/", "*.png"));
        Assert.Equal("/posts", BevelAssetFolders.Resolve(options, _root, [Www])[0].RequestPath);
    }

    // ---- live serving ----------------------------------------------------------------------

    [Fact]
    public async Task Live_ServesMatchingFiles_AndHidesTheRest()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var app = Build();
        await app.StartAsync(ct);
        using var client = app.GetTestClient();

        var png = await client.GetAsync("/posts/hello/pic.png", ct);
        Assert.Equal(System.Net.HttpStatusCode.OK, png.StatusCode);
        Assert.Equal("PNG", await png.Content.ReadAsStringAsync(ct));
        Assert.Equal("image/png", png.Content.Headers.ContentType?.MediaType);

        var svg = await client.GetAsync("/posts/hello/deep/diagram.SVG", ct); // nested, case-insensitive pattern
        Assert.Equal(System.Net.HttpStatusCode.OK, svg.StatusCode);
        Assert.Equal("image/svg+xml", svg.Content.Headers.ContentType?.MediaType);

        foreach (var url in new[]
                 {
                     "/posts/hello/index.md", "/posts/Program.cs", "/posts/.hidden.png", "/posts/hello/",
                     "/posts/hello/missing.png", "/posts/hello/%2e%2e/Program.cs"
                 })
            Assert.Equal(System.Net.HttpStatusCode.NotFound, (await client.GetAsync(url, ct)).StatusCode);
    }

    [Fact]
    public async Task Live_RespectsPathBase_InProduction()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var app = Build(o => o.IsDevelopment = false, pathBase: true);
        await app.StartAsync(ct);
        using var client = app.GetTestClient();
        Assert.Equal(System.Net.HttpStatusCode.OK, (await client.GetAsync("/repo/posts/hello/pic.png", ct)).StatusCode);
        Assert.Equal(System.Net.HttpStatusCode.NotFound,
            (await client.GetAsync("/repo/posts/hello/index.md", ct)).StatusCode);
    }

    // ---- symbolic links ---------------------------------------------------------------------

    /// <summary>Creates a link to a secret outside the source (a file and a directory); false when the platform refuses.</summary>
    private bool TryLinkOutside()
    {
        Write("outside/secret.png", "SECRET");
        Write("outside/dir/inner.png", "SECRET2");
        try
        {
            File.CreateSymbolicLink(Path.Combine(_root, "Data", "Posts", "hello", "linked.png"),
                Path.Combine(_root, "outside", "secret.png"));
            Directory.CreateSymbolicLink(Path.Combine(_root, "Data", "Posts", "linkdir"),
                Path.Combine(_root, "outside", "dir"));
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or PlatformNotSupportedException)
        {
            return false;
        }
    }

    [Fact]
    public async Task Live_DoesNotServeSymlinkedFilesOrDirectories()
    {
        if (!TryLinkOutside()) return;
        var ct = TestContext.Current.CancellationToken;
        await using var app = Build();
        await app.StartAsync(ct);
        using var client = app.GetTestClient();
        Assert.Equal(System.Net.HttpStatusCode.OK, (await client.GetAsync("/posts/hello/pic.png", ct)).StatusCode);
        foreach (var url in new[] { "/posts/hello/linked.png", "/posts/linkdir/inner.png" })
            Assert.Equal(System.Net.HttpStatusCode.NotFound, (await client.GetAsync(url, ct)).StatusCode);
    }

    [Fact]
    public async Task Export_DoesNotCopySymlinkedFilesOrDirectories()
    {
        if (!TryLinkOutside()) return;
        var ct = TestContext.Current.CancellationToken;
        var output = Path.Combine(_root, "out");
        await using var app = Build(output: output, testServer: false);
        var result = await app.ExportStaticSiteAsync(cancellationToken: ct);
        Assert.Equal(2, result.AssetsCopied);
        Assert.True(File.Exists(Path.Combine(output, "posts", "hello", "pic.png")));
        Assert.False(File.Exists(Path.Combine(output, "posts", "hello", "linked.png")));
        Assert.False(Directory.Exists(Path.Combine(output, "posts", "linkdir")));
        Assert.DoesNotContain(BevelOutputManifest.Load(output).Keys, k => k.Contains("linked") || k.Contains("inner"));
    }

    // ---- export ----------------------------------------------------------------------------

    [Fact]
    public async Task Export_CopiesMatchesOnly_ListsThemInManifest_CountsThem()
    {
        var ct = TestContext.Current.CancellationToken;
        var output = Path.Combine(_root, "out");
        await using var app = Build(output: output, testServer: false);
        var result = await app.ExportStaticSiteAsync(cancellationToken: ct);

        Assert.Equal("PNG", File.ReadAllText(Path.Combine(output, "posts", "hello", "pic.png")));
        Assert.True(File.Exists(Path.Combine(output, "posts", "hello", "deep", "diagram.SVG")));
        Assert.False(File.Exists(Path.Combine(output, "posts", "hello", "index.md")));
        Assert.False(File.Exists(Path.Combine(output, "posts", "Program.cs")));
        Assert.False(File.Exists(Path.Combine(output, "posts", ".hidden.png")));
        Assert.Equal(2, result.AssetsCopied);
        Assert.Single(result.Files);

        var manifest = BevelOutputManifest.Load(output);
        Assert.Contains("posts/hello/pic.png", manifest.Keys);
        Assert.Contains("posts/hello/deep/diagram.SVG", manifest.Keys);
        Assert.Equal(3, manifest.Count);

        // A removed source file is cleaned from the output on the next export.
        File.Delete(Path.Combine(_root, "Data", "Posts", "hello", "pic.png"));
        var second = await app.ExportStaticSiteAsync(cancellationToken: ct);
        Assert.False(File.Exists(Path.Combine(output, "posts", "hello", "pic.png")));
        Assert.Equal(1, second.AssetsCopied);
        Assert.DoesNotContain("posts/hello/pic.png", BevelOutputManifest.Load(output).Keys);
        var stats = (await app.GetBevelStatsAsync(ct)).Export!;
        Assert.Equal(1, stats.Deleted);
    }

    [Fact]
    public async Task Export_AssetCollidingWithPageOutput_FailsNamingBoth()
    {
        var ct = TestContext.Current.CancellationToken;
        Write("Data/Posts/about/index.html.png", "x");
        await using var app = Build(
            o => o.AssetFolders.Add(new("Data/Posts", "/", "*.png")),
            output: Path.Combine(_root, "out"), testServer: false,
            map: a => a.MapStatic<TestHomePage>("/posts/hello/pic.png"));
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            app.ExportStaticSiteAsync(cancellationToken: ct));
        Assert.Contains("posts/hello/pic.png", ex.Message);
        Assert.Contains("route '/posts/hello/pic.png'", ex.Message);
        Assert.Contains("asset '", ex.Message);
        Assert.False(Directory.Exists(Path.Combine(_root, "out", "posts")));
    }

    [Fact]
    public async Task Export_TwoAssetsSameOutput_Fails()
    {
        var ct = TestContext.Current.CancellationToken;
        Write("More/hello/pic.png", "other");
        await using var app = Build(o => o.AssetFolders.Add(new("More", "/posts", "*.png")),
            output: Path.Combine(_root, "out"), testServer: false);
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            app.ExportStaticSiteAsync(cancellationToken: ct));
        Assert.Contains("posts/hello/pic.png", ex.Message);
        Assert.Contains("both asset", ex.Message);
    }

    [Fact]
    public async Task Export_CaseOnlyCollision_FollowsFileSystemSensitivity()
    {
        var ct = TestContext.Current.CancellationToken;
        Write("More/Hello/pic.png",
            "other"); // /posts/Hello/pic.png vs /posts/hello/pic.png (only on case-sensitive disks)
        if (Directory.GetDirectories(Path.Combine(_root, "More")).Length == 0) return;
        var output = Path.Combine(_root, "out");
        await using var app = Build(o => o.AssetFolders.Add(new("More", "/posts", "*.png")), output: output,
            testServer: false);
        var exporter = app.Services.GetRequiredService<BevelStaticExporter>();

        exporter.IsCaseSensitiveDirectory = _ => false;
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => exporter.ExportAsync(output, ct));
        Assert.Contains("differ only by case", ex.Message);
        Assert.Contains("asset", ex.Message);

        exporter.IsCaseSensitiveDirectory = _ => true; // both can coexist: warns, writes
        if (BevelOutputSafety.ProbeCaseSensitive(_root))
            Assert.Equal(3, (await exporter.ExportAsync(output, ct)).AssetsCopied);
    }

    [Fact]
    public async Task Export_AssetCollidingWithWwwrootFile_Fails()
    {
        var ct = TestContext.Current.CancellationToken;
        Write("wwwroot/posts/hello/pic.png", "mine");
        await using var app = Build(output: Path.Combine(_root, "out"), testServer: false);
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            app.ExportStaticSiteAsync(cancellationToken: ct));
        Assert.Contains("posts/hello/pic.png", ex.Message);
    }

    [Fact]
    public async Task Export_IntoWebRoot_AssetsAreManifestOwned_NotReCopiedAsUserFiles()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var app = Build(testServer: false);
        await app.ExportStaticSiteAsync(cancellationToken: ct);
        Assert.True(File.Exists(Path.Combine(Www, "posts", "hello", "pic.png")));
        File.Delete(Path.Combine(_root, "Data", "Posts", "hello", "pic.png"));
        var second = await app.ExportStaticSiteAsync(cancellationToken: ct);
        Assert.False(File.Exists(Path.Combine(Www, "posts", "hello", "pic.png")));
        Assert.Equal(1, second.AssetsCopied);
    }
}
