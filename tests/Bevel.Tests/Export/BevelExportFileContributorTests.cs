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

    [Theory]
    [InlineData(".bevel-output.pending.json")]
    [InlineData(".bevel-output.lock")]
    [InlineData(".BEVEL-OUTPUT.JSON")]
    [InlineData(".bevel-output.lock/x")]
    public async Task ReservedMetadataPaths_Fail(string path)
    {
        var files = new Files((path, Source("a", "x")));
        await using var app = Build(files);
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => Export(app));
        Assert.Contains("reserved", ex.Message);
    }

    [Fact]
    public async Task FileVsDirectoryBetweenContributedFiles_Fails_InEitherOrder()
    {
        foreach (var order in new[] { new[] { "a", "a/b" }, new[] { "a/b", "a" } })
        {
            var files = new Files((order[0], Source("a", "1")), (order[1], Source("b", "2")));
            await using var app = Build(files);
            var ex = await Assert.ThrowsAsync<BevelExportCollisionException>(() => Export(app));
            Assert.Contains("directory", ex.Message);
            Assert.False(Directory.Exists(Dist) && File.Exists(Path.Combine(Dist, "a")));
        }
    }

    [Fact]
    public async Task ChildUnderRouteOutputFile_Fails_NamingRoute()
    {
        var files = new Files(("index.html/x.webp", Source("a", "x")));
        await using var app = Build(files);
        var ex = await Assert.ThrowsAsync<BevelExportCollisionException>(() => Export(app));
        Assert.Equal("index.html", ex.Path);
        Assert.Contains("route '/'", ex.Message);
        Assert.False(Directory.Exists(Dist) && File.Exists(Path.Combine(Dist, "index.html")));
    }

    [Fact]
    public async Task SourceChangedAfterSnapshot_CommitsHashedBytes()
    {
        var src = Source("a", "v1");
        var files = new Files(("a.webp", src));
        await using var app = Build(files);
        var exporter = app.Services.GetRequiredService<BevelStaticExporter>();
        exporter.FailurePoint = (step, _) =>
        {
            if (step == "contributions-snapshotted") File.WriteAllText(src, "v2-changed");
        };
        await exporter.ExportAsync(cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal("v1", File.ReadAllText(Path.Combine(Dist, "a.webp")));
        var manifest = File.ReadAllText(Path.Combine(Dist, ".bevel-output.json"));
        Assert.Contains(Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData("v1"u8)), manifest);
    }

    private WebApplication BuildPlain(Action<BevelOptions>? configure = null, params string[] routes)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { ContentRootPath = _root });
        builder.Services.AddBevel(o =>
        {
            o.ExportOnStart = false;
            o.OutputPath = Dist;
            configure?.Invoke(o);
        });
        var app = builder.Build();
        foreach (var r in routes) app.MapStatic(r, () => BevelResults.Html("x"));
        return app;
    }

    [Fact]
    public async Task RouteFileVsRouteDirectory_Fails_WithoutContributors_BeforeAnyWrite()
    {
        await using var app = BuildPlain(null, "/a.txt", "/a.txt/b.txt");
        var ex = await Assert.ThrowsAsync<BevelExportCollisionException>(() => Export(app));
        Assert.Equal("a.txt", ex.Path);
        Assert.False(Directory.Exists(Dist));
    }

    [Fact]
    public async Task AssetFileVsRouteDirectory_Fails_WithoutContributors()
    {
        File.WriteAllText(Path.Combine(_root, "wwwroot", "logo.png"), "png");
        await using var app = BuildPlain(null, "/logo.png/x.txt");
        var ex = await Assert.ThrowsAsync<BevelExportCollisionException>(() => Export(app));
        Assert.Contains("asset", ex.FirstOwner);
        Assert.False(File.Exists(Path.Combine(Dist, ".bevel-output.pending.json")));
    }

    [Fact]
    public async Task CaseOnlyFileVsDirectory_Fails_OnCaseInsensitiveVolume()
    {
        var files = new Files(("A", Source("a", "1")), ("a/b", Source("b", "2")));
        await using var app = Build(files);
        var exporter = app.Services.GetRequiredService<BevelStaticExporter>();
        exporter.IsCaseSensitiveDirectory = _ => false;
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            exporter.ExportAsync(cancellationToken: TestContext.Current.CancellationToken));
        Assert.Contains("case", ex.Message);
        Assert.False(File.Exists(Path.Combine(Dist, ".bevel-output.json")));
    }

    private bool TryLink(string link, string target)
    {
        try
        {
            Directory.CreateSymbolicLink(link, target);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or PlatformNotSupportedException)
        {
            return false; // e.g. Windows without symlink privilege
        }
    }

    [Fact]
    public async Task OutputBelowLinkedAncestor_IntoWebRoot_IsRefused_NothingWritten()
    {
        var link = Path.Combine(_root, "link");
        if (!TryLink(link, Path.Combine(_root, "wwwroot"))) return;
        await using var app = BuildPlain(o => o.OutputPath = Path.Combine(link, "dist"), "/");
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => Export(app));
        Assert.Contains("symbolic link", ex.Message);
        Assert.Empty(Directory.GetFileSystemEntries(Path.Combine(_root, "wwwroot")));
    }

    [Fact]
    public async Task OutputBelowLinkedAncestor_ElsewhereSafe_Works()
    {
        var other = Path.Combine(_root, "elsewhere");
        Directory.CreateDirectory(other);
        var link = Path.Combine(_root, "link");
        if (!TryLink(link, other)) return;
        await using var app = BuildPlain(o => o.OutputPath = Path.Combine(link, "dist"), "/");
        await Export(app);
        Assert.True(File.Exists(Path.Combine(other, "dist", "index.html")));
    }

    [Theory]
    [InlineData("/.bevel-output.lock")]
    [InlineData("/.BEVEL-OUTPUT.PENDING.JSON")]
    public async Task ReservedNameRoute_Fails(string route)
    {
        await using var app = BuildPlain(null, route);
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => Export(app));
        Assert.Contains("reserved", ex.Message);
    }

    [Fact]
    public async Task ReservedNameInAssetFolder_Fails_AndInWebRoot_IsSkipped()
    {
        var folder = Path.Combine(_root, "af");
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "a.png"), "x");
        await using var app = BuildPlain(
            o => o.AssetFolders.Add(new BevelAssetFolder(folder, "/.Bevel-Output.Lock", "*.png")), "/");
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => Export(app));
        Assert.Contains("reserved", ex.Message);

        File.WriteAllText(Path.Combine(_root, "wwwroot", ".BEVEL-OUTPUT.LOCK"), "x");
        await using var app2 = BuildPlain(null, "/");
        await Export(app2);
        Assert.True(File.Exists(Path.Combine(Dist, "index.html")));
        Assert.False(File.Exists(Path.Combine(Dist, ".BEVEL-OUTPUT.LOCK")) &&
                     File.ReadAllText(Path.Combine(Dist, ".BEVEL-OUTPUT.LOCK")) == "x");
    }

    [Fact]
    public async Task StaticAssetCaseCollidingWithRoute_Fails_OnCaseInsensitiveVolume()
    {
        File.WriteAllText(Path.Combine(_root, "wwwroot", "About.txt"), "asset");
        await using var app = BuildPlain(null, "/about.txt");
        var exporter = app.Services.GetRequiredService<BevelStaticExporter>();
        exporter.IsCaseSensitiveDirectory = _ => false;
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            exporter.ExportAsync(cancellationToken: TestContext.Current.CancellationToken));
        Assert.Contains("case", ex.Message);
        Assert.Contains("About.txt", ex.Message);
        Assert.False(File.Exists(Path.Combine(Dist, ".bevel-output.json")));
    }

    [Fact]
    public async Task OutputLinkRetargetedDuringExport_IsDetected_BeforeAnyWrite()
    {
        var safe = Path.Combine(_root, "safe");
        Directory.CreateDirectory(safe);
        var link = Path.Combine(_root, "link");
        if (!TryLink(link, safe)) return;
        await using var app = BuildPlain(o => o.OutputPath = Path.Combine(link, "dist"), "/");
        var exporter = app.Services.GetRequiredService<BevelStaticExporter>();
        exporter.FailurePoint = (step, _) =>
        {
            if (step != "contributions-snapshotted") return;
            Directory.Delete(link);
            Directory.CreateSymbolicLink(link, Path.Combine(_root, "wwwroot"));
        };
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            exporter.ExportAsync(cancellationToken: TestContext.Current.CancellationToken));
        Assert.Contains("now resolves", ex.Message);
        Assert.Empty(Directory.GetFileSystemEntries(Path.Combine(_root, "wwwroot")));
    }

    [Fact]
    public async Task MissingSource_Fails()
    {
        var files = new Files(("a.webp", Path.Combine(_root, "cache", "nope")));
        await using var app = Build(files);
        await Assert.ThrowsAsync<InvalidOperationException>(() => Export(app));
    }

    // ---- onCollision callback ----

    private sealed class Translated(string tag, BevelExportCollisionException inner) : Exception(tag, inner);

    private sealed class CbPlan
    {
        public List<(string Path, string Source, Func<BevelExportCollisionException, Exception?>? Callback)> A { get; } = [];
        public List<(string Path, string Source, Func<BevelExportCollisionException, Exception?>? Callback)> B { get; } = [];
        public List<string> Calls { get; } = [];
    }

    private sealed class CbA(CbPlan plan) : IBevelExportFileContributor
    {
        public ValueTask ContributeAsync(BevelExportContributionContext context, CancellationToken ct)
        {
            foreach (var (p, s, cb) in plan.A) context.Add(p, s, "image/webp", cb);
            return ValueTask.CompletedTask;
        }
    }

    private sealed class CbB(CbPlan plan) : IBevelExportFileContributor
    {
        public ValueTask ContributeAsync(BevelExportContributionContext context, CancellationToken ct)
        {
            foreach (var (p, s, cb) in plan.B) context.Add(p, s, "image/webp", cb);
            return ValueTask.CompletedTask;
        }
    }

    private WebApplication BuildCb(CbPlan plan, bool bFirst = false)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { ContentRootPath = _root });
        builder.Services.AddBevel(o => { o.ExportOnStart = false; o.OutputPath = Dist; });
        builder.Services.AddSingleton(plan);
        if (bFirst)
        {
            builder.Services.AddBevelExportFileContributor<CbB>();
            builder.Services.AddBevelExportFileContributor<CbA>();
        }
        else
        {
            builder.Services.AddBevelExportFileContributor<CbA>();
            builder.Services.AddBevelExportFileContributor<CbB>();
        }

        var app = builder.Build();
        app.MapStatic("/", () => BevelResults.Html("<h1>Home</h1>"));
        return app;
    }

    private Func<BevelExportCollisionException, Exception?> Tag(CbPlan plan, string tag) => ex =>
    {
        plan.Calls.Add(tag);
        return new Translated(tag, ex);
    };

    private void AssertNothingWritten() => Assert.False(Directory.Exists(Dist) && Directory.GetFileSystemEntries(Dist).Length > 0);

    [Fact]
    public async Task Callback_TranslatesCollisionWithRoute_KeepingCoreExceptionInside()
    {
        var plan = new CbPlan();
        plan.A.Add(("index.html", Source("a", "x"), Tag(plan, "A")));
        await using var app = BuildCb(plan);
        var ex = await Assert.ThrowsAsync<Translated>(() => Export(app));
        var inner = Assert.IsType<BevelExportCollisionException>(ex.InnerException);
        Assert.Equal("index.html", inner.Path);
        Assert.Contains("route '/'", inner.FirstOwner);
        AssertNothingWritten();
    }

    [Fact]
    public async Task Callback_TranslatesCollisionWithAsset()
    {
        File.WriteAllText(Path.Combine(_root, "wwwroot", "logo.png"), "png");
        var plan = new CbPlan();
        plan.A.Add(("logo.png", Source("a", "x"), Tag(plan, "A")));
        await using var app = BuildCb(plan);
        var ex = await Assert.ThrowsAsync<Translated>(() => Export(app));
        Assert.Contains("asset", Assert.IsType<BevelExportCollisionException>(ex.InnerException).FirstOwner);
        AssertNothingWritten();
    }

    [Fact]
    public async Task Callback_TranslatesFileVersusDirectoryCollision()
    {
        var plan = new CbPlan();
        plan.A.Add(("x", Source("a", "x"), Tag(plan, "A")));
        plan.B.Add(("x/y.webp", Source("b", "y"), null));
        await using var app = BuildCb(plan);
        Assert.Equal("A", (await Assert.ThrowsAsync<Translated>(() => Export(app))).Message); // earlier file's callback: the later has none
        plan.Calls.Clear();

        var reversed = new CbPlan();
        reversed.A.Add(("x/y.webp", Source("c", "y"), null));
        reversed.B.Add(("x", Source("d", "x"), Tag(reversed, "B")));
        await using var app2 = BuildCb(reversed);
        Assert.Equal("B", (await Assert.ThrowsAsync<Translated>(() => Export(app2))).Message);
        AssertNothingWritten();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TwoCallbacks_TheLaterAddedFilesCallbackWins_InBothRegistrationOrders(bool bFirst)
    {
        var plan = new CbPlan();
        plan.A.Add(("a.webp", Source("a", "1"), Tag(plan, "A")));
        plan.B.Add(("a.webp", Source("b", "2"), Tag(plan, "B")));
        await using var app = BuildCb(plan, bFirst);
        var ex = await Assert.ThrowsAsync<Translated>(() => Export(app));
        Assert.Equal(bFirst ? "A" : "B", ex.Message); // the contributor registered second is the later one
        Assert.Equal([ex.Message], plan.Calls); // the earlier callback is not called
        AssertNothingWritten();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task OnlyEarlierHasCallback_ItIsUsed_InBothRegistrationOrders(bool bFirst)
    {
        var plan = new CbPlan();
        // The contributor registered first is the earlier one; give the callback to it only.
        (bFirst ? plan.B : plan.A).Add(("a.webp", Source("a", "1"), Tag(plan, "early")));
        (bFirst ? plan.A : plan.B).Add(("a.webp", Source("b", "2"), null));
        await using var app = BuildCb(plan, bFirst);
        Assert.Equal("early", (await Assert.ThrowsAsync<Translated>(() => Export(app))).Message);
    }

    [Fact]
    public async Task OnlyLaterHasCallback_ItIsUsed()
    {
        var plan = new CbPlan();
        plan.A.Add(("a.webp", Source("a", "1"), null));
        plan.B.Add(("a.webp", Source("b", "2"), Tag(plan, "late")));
        await using var app = BuildCb(plan);
        Assert.Equal("late", (await Assert.ThrowsAsync<Translated>(() => Export(app))).Message);
    }

    [Fact]
    public async Task CallbackReturningNull_SurfacesCoreException()
    {
        var plan = new CbPlan();
        plan.A.Add(("index.html", Source("a", "x"), _ => null));
        await using var app = BuildCb(plan);
        var ex = await Assert.ThrowsAsync<BevelExportCollisionException>(() => Export(app));
        Assert.Equal("index.html", ex.Path);
        AssertNothingWritten();
    }

    [Fact]
    public async Task CallbackThrowing_SurfacesCoreException()
    {
        var plan = new CbPlan();
        plan.A.Add(("index.html", Source("a", "x"), _ => throw new InvalidOperationException("callback bug")));
        await using var app = BuildCb(plan);
        var ex = await Assert.ThrowsAsync<BevelExportCollisionException>(() => Export(app));
        Assert.Contains("route '/'", ex.FirstOwner);
        AssertNothingWritten();
    }

    [Fact]
    public async Task CallbackNotCalledWithoutCollision()
    {
        var plan = new CbPlan();
        plan.A.Add(("a.webp", Source("a", "1"), Tag(plan, "A")));
        plan.B.Add(("b.webp", Source("b", "2"), Tag(plan, "B")));
        await using var app = BuildCb(plan);
        await Export(app);
        Assert.Empty(plan.Calls);
        Assert.True(File.Exists(Path.Combine(Dist, "a.webp")));
    }

    [Fact]
    public async Task ImpliedDirectory_CallbackBelongsToTheFileThatClaimedIt_NotALaterFileUnderIt()
    {
        var plan = new CbPlan();
        plan.A.Add(("a/z", Source("src-z", "z"), null)); // claims directory 'a' first, no callback
        plan.A.Add(("a/i.webp", Source("src-i", "i"), Tag(plan, "images"))); // also under 'a', has a callback
        plan.A.Add(("a", Source("a", "a"), null)); // collides with the directory
        await using var app = BuildCb(plan);
        var ex = await Assert.ThrowsAsync<BevelExportCollisionException>(() => Export(app));
        Assert.Contains("src-z", ex.FirstOwner);
        Assert.Empty(plan.Calls);
        AssertNothingWritten();
    }

    [Fact]
    public async Task ImpliedDirectory_FirstClaimerWithCallback_IsTranslated()
    {
        var plan = new CbPlan();
        plan.A.Add(("a/i.webp", Source("src-i", "i"), Tag(plan, "images")));
        plan.A.Add(("a/z", Source("src-z", "z"), null));
        plan.A.Add(("a", Source("a", "a"), null));
        await using var app = BuildCb(plan);
        var ex = await Assert.ThrowsAsync<Translated>(() => Export(app));
        Assert.Contains("src-i", Assert.IsType<BevelExportCollisionException>(ex.InnerException).FirstOwner);
        Assert.Equal(["images"], plan.Calls);
    }

    [Fact]
    public async Task AncestorFile_CallbackBelongsToTheFileAtThatPath()
    {
        var plan = new CbPlan();
        plan.A.Add(("a", Source("a", "a"), null)); // the file that is an ancestor of the later one
        plan.A.Add(("b", Source("b", "b"), Tag(plan, "unrelated")));
        plan.A.Add(("a/c", Source("c", "c"), null));
        await using var app = BuildCb(plan);
        var ex = await Assert.ThrowsAsync<BevelExportCollisionException>(() => Export(app));
        Assert.Contains("'a'", ex.Message);
        Assert.Empty(plan.Calls);
    }
}
