using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Bevel.Tests;

public sealed class ExcludeAssetsTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"bevel-exclude-{Guid.NewGuid():N}");

    public ExcludeAssetsTests()
    {
        Write("wwwroot/site.css", "a");
        Write("wwwroot/js/app.js", "b");
        Write("wwwroot/js/app.js.map", "c");
        Write("wwwroot/js/grammar-tests.html", "d");
        Write("wwwroot/dev/x.txt", "e");
        Write("wwwroot/dev/deep/y.txt", "f");
        Write("media/pic.png", "p");
        Write("media/draft/skip.png", "q");
    }

    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, true);
    }

    private void Write(string rel, string text)
    {
        var path = Path.Combine(_root, rel);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
    }

    private async Task<string> ExportAsync(Action<BevelOptions>? configure)
    {
        var dist = Path.Combine(_root, "dist");
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { ContentRootPath = _root });
        builder.Services.AddBevel(o =>
        {
            o.ExportOnStart = false;
            o.OutputPath = dist;
            o.AssetFolders.Add(new BevelAssetFolder("media", "/img", "*.png"));
            configure?.Invoke(o);
        });
        await using var app = builder.Build();
        app.MapStatic("/", () => BevelResults.Text("home"));
        await app.ExportStaticSiteAsync(cancellationToken: TestContext.Current.CancellationToken);
        return dist;
    }

    private string Manifest(string dist) => File.ReadAllText(Path.Combine(dist, ".bevel-output.json"));

    [Fact]
    public async Task Default_ExcludesNothing()
    {
        var dist = await ExportAsync(null);
        foreach (var f in new[]
                     { "site.css", "js/app.js.map", "js/grammar-tests.html", "dev/deep/y.txt", "img/draft/skip.png" })
            Assert.True(File.Exists(Path.Combine(dist, f)), f);
    }

    [Fact]
    public async Task SingleFile_AndAnyDepthPattern_AreSkipped_AndNotInManifest()
    {
        var dist = await ExportAsync(o =>
        {
            o.ExcludeAssets.Add("js/grammar-tests.html");
            o.ExcludeAssets.Add("*.MAP");
        });
        Assert.False(File.Exists(Path.Combine(dist, "js/grammar-tests.html")));
        Assert.False(File.Exists(Path.Combine(dist, "js/app.js.map")));
        Assert.True(File.Exists(Path.Combine(dist, "js/app.js")));
        var manifest = Manifest(dist);
        Assert.DoesNotContain("grammar-tests", manifest);
        Assert.DoesNotContain(".map", manifest);
        Assert.Contains("js/app.js", manifest);
    }

    [Fact]
    public async Task FolderGlob_ExcludesNestedFiles()
    {
        var dist = await ExportAsync(o => o.ExcludeAssets.Add("dev/**"));
        Assert.False(File.Exists(Path.Combine(dist, "dev/x.txt")));
        Assert.False(File.Exists(Path.Combine(dist, "dev/deep/y.txt")));
        Assert.True(File.Exists(Path.Combine(dist, "site.css")));
        Assert.DoesNotContain("dev/", Manifest(dist));
    }

    [Fact]
    public async Task AssetFolder_MatchesOnRequestPath()
    {
        var dist = await ExportAsync(o => o.ExcludeAssets.Add("img/draft/**"));
        Assert.False(File.Exists(Path.Combine(dist, "img/draft/skip.png")));
        Assert.True(File.Exists(Path.Combine(dist, "img/pic.png")));
        Assert.DoesNotContain("skip.png", Manifest(dist));
    }

    [Fact]
    public async Task ExcludedFileFromEarlierExport_IsRemovedAsStale()
    {
        var dist = await ExportAsync(null);
        Assert.True(File.Exists(Path.Combine(dist, "js/grammar-tests.html")));
        await ExportAsync(o => o.ExcludeAssets.Add("js/grammar-tests.html"));
        Assert.False(File.Exists(Path.Combine(dist, "js/grammar-tests.html")));
    }

    [Fact]
    public async Task InvalidPattern_Throws()
    {
        await Assert.ThrowsAsync<InvalidOperationException>(() => ExportAsync(o => o.ExcludeAssets.Add("../x")));
    }
}
