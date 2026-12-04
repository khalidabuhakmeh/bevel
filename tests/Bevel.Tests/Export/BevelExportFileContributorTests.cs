using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Bevel.Tests;

[Collection(ExitCodeCollection.Name)]
public sealed class BevelExportFileContributorTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"bevel-contrib-{Guid.NewGuid():N}");

    public BevelExportFileContributorTests()
    {
        Directory.CreateDirectory(Path.Combine(_root, "wwwroot"));
        Directory.CreateDirectory(Path.Combine(_root, "cache"));
    }

    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, true);
    }

    private string Dist => Path.Combine(_root, "dist");

    private string Source(string name, string content)
    {
        var path = Path.Combine(_root, "cache", name);
        File.WriteAllText(path, content);
        return path;
    }

    private sealed class Files(params (string Path, string Source)[] items)
    {
        public List<(string Path, string Source)> Items { get; } = [.. items];
    }

    private sealed class Contributor(Files files) : IBevelExportFileContributor
    {
        public ValueTask ContributeAsync(BevelExportContributionContext context, CancellationToken ct)
        {
            foreach (var (p, s) in files.Items) context.Add(p, s, "image/webp");
            return ValueTask.CompletedTask;
        }
    }

    private WebApplication Build(Files files, Action<BevelOptions>? configure = null, bool second = false)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { ContentRootPath = _root });
        builder.Services.AddBevel(o =>
        {
            o.ExportOnStart = false;
            o.OutputPath = Dist;
            configure?.Invoke(o);
        });
        builder.Services.AddSingleton(files);
        builder.Services.AddBevelExportFileContributor<Contributor>();
        var app = builder.Build();
        app.MapStatic("/", () => BevelResults.Html("<h1>Home</h1>"));
        return app;
    }

    private Task Export(WebApplication app) =>
        app.ExportStaticSiteAsync(cancellationToken: TestContext.Current.CancellationToken);

    [Fact]
    public async Task ContributedFile_IsWritten_AndOwnedByManifest()
    {
        var files = new Files(("img/a.webp", Source("a", "AAA")));
        await using var app = Build(files);
        await Export(app);

        Assert.Equal("AAA", File.ReadAllText(Path.Combine(Dist, "img", "a.webp")));
        var manifest = File.ReadAllText(Path.Combine(Dist, ".bevel-output.json"));
        Assert.Contains("img/a.webp", manifest);
        Assert.Contains("image/webp", manifest);
        JsonDocument.Parse(manifest).Dispose();
    }

    [Fact]
    public async Task NoLongerContributed_IsDeleted()
    {
        var files = new Files(("img/a.webp", Source("a", "AAA")));
        await using (var app = Build(files)) await Export(app);
        Assert.True(File.Exists(Path.Combine(Dist, "img", "a.webp")));

        files.Items.Clear();
        await using (var app = Build(files)) await Export(app);
        Assert.False(File.Exists(Path.Combine(Dist, "img", "a.webp")));
        Assert.DoesNotContain("img/a.webp", File.ReadAllText(Path.Combine(Dist, ".bevel-output.json")));
    }

    [Fact]
    public async Task ChangedSource_ReplacesUnmodifiedFile()
    {
        var files = new Files(("a.webp", Source("a", "v1")));
        await using (var app = Build(files)) await Export(app);
        File.WriteAllText(files.Items[0].Source, "v2");
        await using (var app = Build(files)) await Export(app);
        Assert.Equal("v2", File.ReadAllText(Path.Combine(Dist, "a.webp")));
    }

    [Fact]
    public async Task HandEditedContributedFile_RefusesExport()
    {
        var files = new Files(("a.webp", Source("a", "v1")));
        await using (var app = Build(files)) await Export(app);
        File.WriteAllText(Path.Combine(Dist, "a.webp"), "mine");
        File.WriteAllText(files.Items[0].Source, "v2");

        await using var app2 = Build(files);
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => Export(app2));
        Assert.Contains("a.webp", ex.Message);
        Assert.Equal("mine", File.ReadAllText(Path.Combine(Dist, "a.webp")));
    }

    [Fact]
    public async Task HandEditedStaleContributedFile_RefusesDeletion()
    {
        var files = new Files(("a.webp", Source("a", "v1")));
        await using (var app = Build(files)) await Export(app);
        File.WriteAllText(Path.Combine(Dist, "a.webp"), "mine");
        files.Items.Clear();

        await using var app2 = Build(files);
        await Assert.ThrowsAsync<InvalidOperationException>(() => Export(app2));
        Assert.Equal("mine", File.ReadAllText(Path.Combine(Dist, "a.webp")));
    }

    [Fact]
    public async Task CollisionWithRoute_FailsBeforeAnyWrite_NamingBothOwners()
    {
        var files = new Files(("index.html", Source("a", "x")));
        await using var app = Build(files);
        var ex = await Assert.ThrowsAsync<BevelExportCollisionException>(() => Export(app));
        Assert.Equal("index.html", ex.Path);
        Assert.Contains("route '/'", ex.Message);
        Assert.Contains("Contributor", ex.Message);
        Assert.False(File.Exists(Path.Combine(Dist, "index.html")));
    }

    [Fact]
    public async Task CollisionWithAsset_Fails()
    {
        File.WriteAllText(Path.Combine(_root, "wwwroot", "logo.png"), "png");
        var files = new Files(("logo.png", Source("a", "x")));
        await using var app = Build(files);
        var ex = await Assert.ThrowsAsync<BevelExportCollisionException>(() => Export(app));
        Assert.Contains("asset", ex.FirstOwner);
        Assert.False(Directory.Exists(Dist) && File.Exists(Path.Combine(Dist, "logo.png")));
    }

    [Fact]
    public async Task CollisionBetweenContributedFiles_Fails()
    {
        var files = new Files(("a.webp", Source("a", "1")), ("a.webp", Source("b", "2")));
        await using var app = Build(files);
        var ex = await Assert.ThrowsAsync<BevelExportCollisionException>(() => Export(app));
        Assert.Contains("contributor", ex.FirstOwner);
        Assert.Contains("contributor", ex.SecondOwner);
    }

    [Theory]
    [InlineData("../escape.webp")]
    [InlineData("/abs.webp")]
    [InlineData("a//b.webp")]
    [InlineData(".bevel-output.json")]
    public async Task InvalidPath_Fails(string path)
    {
        var files = new Files((path, Source("a", "x")));
        await using var app = Build(files);
        await Assert.ThrowsAsync<InvalidOperationException>(() => Export(app));
        Assert.False(File.Exists(Path.Combine(_root, "escape.webp")));
    }

    [Fact]
    public async Task MissingSource_Fails()
    {
        var files = new Files(("a.webp", Path.Combine(_root, "cache", "nope")));
        await using var app = Build(files);
        await Assert.ThrowsAsync<InvalidOperationException>(() => Export(app));
    }
}
