using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Bevel.Tests.Components;
using Xunit;

namespace Bevel.Tests;

public sealed class ExportSafetyTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"bevel-safe-{Guid.NewGuid():N}");

    public ExportSafetyTests()
    {
        Directory.CreateDirectory(Path.Combine(_root, "wwwroot"));
        File.WriteAllText(Sentinel, "keep");
    }

    private string Sentinel => Path.Combine(_root, "sentinel.txt");

    private string Www => Path.Combine(_root, "wwwroot");

    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, true);
    }

    private WebApplication Build(string? outputPath, bool clean = true, Action<WebApplication>? map = null)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            ContentRootPath = _root,
            WebRootPath = Path.Combine(_root, "wwwroot")
        });
        builder.Services.AddSingleton<TestArticleStore>();
        builder.Services.AddBevel(o =>
        {
            o.ExportOnStart = false;
            o.OutputPath = outputPath;
            o.CleanOutputDirectory = clean;
        });
        var app = builder.Build();
        (map ?? (a => a.MapStatic<TestHomePage>("/")))(app);
        return app;
    }

    private static Task<BevelExportResult> Export(WebApplication app)
    {
        return app.ExportStaticSiteAsync(cancellationToken: TestContext.Current.CancellationToken);
    }

    // ---- data build environment -------------------------------------------------------------

    [Theory]
    [InlineData("Development", true)]
    [InlineData("development", true)]
    [InlineData("Production", false)]
    [InlineData("Staging", false)]
    public async Task Export_WarnsOnlyWhenDataWasBuiltForDevelopment(string environment, bool warns)
    {
        var logs = new CollectingLoggerProvider();
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            ContentRootPath = _root,
            WebRootPath = Www
        });
        builder.Logging.AddProvider(logs);
        builder.Services.AddSingleton<TestArticleStore>();
        builder.Services.AddSingleton(new BevelDataBuildEnvironment(environment));
        builder.Services.AddBevel(o => o.ExportOnStart = false);
        await using var app = builder.Build();
        app.MapStatic<TestHomePage>("/");

        await Export(app);

        var matches = logs.Entries.Where(e => e.Level == LogLevel.Warning
                                              && e.Message.Contains(
                                                  "Exporting data built for the 'Development' environment"))
            .ToList();
        Assert.Equal(warns ? 1 : 0, matches.Count);
        if (warns) Assert.Contains("ASPNETCORE_ENVIRONMENT=Production", matches[0].Message);
    }

    // ---- custom output directories: refusals ------------------------------------------------

    public static IEnumerable<object[]> Dangerous()
    {
        yield return ["."];
        yield return ["{root}"];
        yield return ["{parent}"];
        yield return ["{home}"];
        yield return ["{fsroot}"];
    }

    [Theory]
    [MemberData(nameof(Dangerous))]
    public async Task DangerousOutputDirectory_IsRefused_AndNothingIsTouched(string output)
    {
        var resolved = output switch
        {
            "{root}" => _root,
            "{parent}" => Path.GetDirectoryName(_root)!,
            "{home}" => Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            "{fsroot}" => Path.GetPathRoot(_root)!,
            _ => output
        };
        await using var app = Build(resolved);
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => Export(app));
        Assert.Contains("refuses to export", ex.Message);
        Assert.True(File.Exists(Sentinel));
        Assert.False(File.Exists(Path.Combine(_root, "index.html")));
        Assert.False(File.Exists(Path.Combine(_root, BevelOutputManifest.FileName)));
    }

    [Fact]
    public async Task DirectoryWithProject_IsRefused()
    {
        var proj = Path.Combine(_root, "proj");
        Directory.CreateDirectory(proj);
        File.WriteAllText(Path.Combine(proj, "x.csproj"), "<Project/>");
        await using var app = Build(proj);
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => Export(app));
        Assert.Contains("project, solution or .git", ex.Message);
        Assert.False(File.Exists(Path.Combine(proj, "index.html")));

        var git = Path.Combine(_root, "repo");
        Directory.CreateDirectory(Path.Combine(git, ".git"));
        await using var app2 = Build(git);
        await Assert.ThrowsAsync<InvalidOperationException>(() => Export(app2));
    }

    // ---- web root default + manifest -------------------------------------------------------

    [Fact]
    public async Task DefaultOutput_IsWebRoot_ManifestWritten_UserFilesUntouched()
    {
        Directory.CreateDirectory(Path.Combine(Www, "css"));
        File.WriteAllText(Path.Combine(Www, "css", "site.css"), "user css");
        await using var app = Build(null, map: a =>
        {
            a.MapStatic<TestHomePage>("/");
            a.MapStatic<TestPostPage>("/posts/{Slug}", (TestArticleStore s) => s.Articles);
        });
        var result = await Export(app);

        Assert.Equal(Www, result.OutputDirectory);
        Assert.Equal(0, result.AssetsCopied);
        Assert.True(File.Exists(Path.Combine(Www, "index.html")));
        Assert.True(File.Exists(Path.Combine(Www, "posts", "first", "index.html")));
        Assert.Equal("user css", File.ReadAllText(Path.Combine(Www, "css", "site.css")));
        var manifest = File.ReadAllText(Path.Combine(Www, BevelOutputManifest.FileName));
        Assert.Contains("posts/first/index.html", manifest);
        Assert.DoesNotContain("site.css", manifest);
    }

    [Fact]
    public async Task MissingWebRoot_IsCreated()
    {
        Directory.Delete(Www, true);
        await using var app = Build(null);
        await Export(app);
        Assert.True(File.Exists(Path.Combine(Www, "index.html")));
    }

    [Fact]
    public async Task ExportingTwice_IsIdempotent()
    {
        await using var app = Build(null);
        await Export(app);
        var manifest1 = File.ReadAllText(Path.Combine(Www, BevelOutputManifest.FileName));
        var written1 = File.GetLastWriteTimeUtc(Path.Combine(Www, "index.html"));
        await Task.Delay(30, TestContext.Current.CancellationToken);
        await Export(app);
        Assert.Equal(manifest1, File.ReadAllText(Path.Combine(Www, BevelOutputManifest.FileName)));
        Assert.Equal(written1,
            File.GetLastWriteTimeUtc(Path.Combine(Www, "index.html"))); // unchanged files are not rewritten
    }

    [Fact]
    public async Task StaleManifestFiles_AreRemoved_AndEmptyDirectories_UserFilesKept()
    {
        Directory.CreateDirectory(Path.Combine(Www, "css"));
        File.WriteAllText(Path.Combine(Www, "css", "site.css"), "user css");
        var withPosts = true;
        await using var app = Build(null, map: a =>
        {
            a.MapStatic<TestHomePage>("/");
            a.MapStatic<TestPostPage>("/posts/{Slug}",
                () => withPosts ? new TestArticleStore().Articles : new TestArticleStore().Articles.Take(1).ToList());
        });
        await Export(app);
        Assert.True(File.Exists(Path.Combine(Www, "posts", "third", "index.html")));

        withPosts = false;
        await Export(app);
        Assert.True(File.Exists(Path.Combine(Www, "posts", "first", "index.html")));
        Assert.False(Directory.Exists(Path.Combine(Www, "posts", "third")));
        Assert.False(Directory.Exists(Path.Combine(Www, "posts", "second")));
        Assert.Equal("user css", File.ReadAllText(Path.Combine(Www, "css", "site.css")));
    }

    [Fact]
    public async Task CleanFalse_KeepsStaleFiles()
    {
        var all = true;
        await using var app = Build(null, false, a =>
            a.MapStatic<TestPostPage>("/posts/{Slug}",
                () => all ? new TestArticleStore().Articles : new TestArticleStore().Articles.Take(1).ToList()));
        await Export(app);
        all = false;
        await Export(app);
        Assert.True(File.Exists(Path.Combine(Www, "posts", "third", "index.html")));
    }

    [Fact]
    public async Task UserAuthoredFile_Conflict_FailsBeforeWritingAnything()
    {
        File.WriteAllText(Path.Combine(Www, "index.html"), "my hand-written home");
        await using var app = Build(null, map: a =>
        {
            a.MapStatic<TestHomePage>("/");
            a.MapStatic<TestHomePage>("/about");
        });
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => Export(app));
        Assert.Contains("index.html", ex.Message);
        Assert.Contains("ExcludeFromStaticExport()", ex.Message);
        Assert.Equal("my hand-written home", File.ReadAllText(Path.Combine(Www, "index.html")));
        Assert.False(Directory.Exists(Path.Combine(Www, "about")));
        Assert.False(File.Exists(Path.Combine(Www, BevelOutputManifest.FileName)));
    }

    [Fact]
    public async Task ExistingIdenticalFile_IsAdopted()
    {
        await using var app = Build(null);
        await Export(app);
        File.Delete(Path.Combine(Www, BevelOutputManifest.FileName)); // e.g. output from an older version
        await Export(app);
        Assert.True(File.Exists(Path.Combine(Www, BevelOutputManifest.FileName)));
    }

    [Fact]
    public async Task ExcludeFromStaticExport_AvoidsConflict()
    {
        File.WriteAllText(Path.Combine(Www, "index.html"), "mine");
        await using var app = Build(null, map: a =>
        {
            a.MapStatic<TestHomePage>("/").ExcludeFromStaticExport();
            a.MapStatic<TestHomePage>("/about");
        });
        await Export(app);
        Assert.Equal("mine", File.ReadAllText(Path.Combine(Www, "index.html")));
        Assert.True(File.Exists(Path.Combine(Www, "about", "index.html")));
    }

    [Fact]
    public async Task CustomDirectory_NeverDeletesUnrelatedFiles_CopiesAssets_TracksThem()
    {
        File.WriteAllText(Path.Combine(Www, "site.css"), "css");
        var dir = Path.Combine(_root, "out");
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, "precious.txt"), "x");
        await using var app = Build(dir);
        var result = await Export(app);
        Assert.Equal(1, result.AssetsCopied);
        Assert.True(File.Exists(Path.Combine(dir, "precious.txt")));
        Assert.True(File.Exists(Path.Combine(dir, "site.css")));
        Assert.Contains("site.css", File.ReadAllText(Path.Combine(dir, BevelOutputManifest.FileName)));

        File.Delete(Path.Combine(Www, "site.css")); // asset removed at the source: stale copy is cleaned next export
        await Export(app);
        Assert.False(File.Exists(Path.Combine(dir, "site.css")));
        Assert.True(File.Exists(Path.Combine(dir, "precious.txt")));
    }

    [Fact]
    public async Task ManifestEntries_ThatEscapeTheDirectory_AreIgnored()
    {
        File.WriteAllText(Path.Combine(Www, BevelOutputManifest.FileName),
            "{\"version\":1,\"files\":{\"../sentinel.txt\":\"x\",\"/etc/passwd\":\"x\"}}");
        await using var app = Build(null);
        await Export(app);
        Assert.True(File.Exists(Sentinel));
    }

    [Fact]
    public async Task FailedExport_LeavesExistingOutputIntact()
    {
        await using var app0 = Build(null);
        await Export(app0);
        var before = File.ReadAllText(Path.Combine(Www, "index.html"));
        await using var app = Build(null, map: a =>
        {
            a.MapStatic<TestHomePage>("/");
            a.MapStatic("/boom", IResult () => throw new InvalidOperationException("render failed"));
        });
        await Assert.ThrowsAsync<InvalidOperationException>(() => Export(app));
        Assert.Equal(before, File.ReadAllText(Path.Combine(Www, "index.html")));
        Assert.False(File.Exists(Path.Combine(Www, "boom")));
    }

    // ---- traversal -------------------------------------------------------------------------

    [Theory]
    [InlineData("/%2e%2e/x")]
    [InlineData("/%252e%252e/x")]
    [InlineData("/a/../../x")]
    [InlineData("/a%2f..%2fb")]
    [InlineData("/a%2fb")]
    [InlineData("/\\..\\x")]
    [InlineData("/con")]
    [InlineData("/x/nul.txt")]
    [InlineData("/x/COM1")]
    [InlineData("/c:/windows")]
    [InlineData("/a%00b")]
    [InlineData("/a//b")]
    [InlineData("/x/..")]
    public void HostileRoutes_AreRejected(string route)
    {
        foreach (var style in new[] { BevelOutputStyle.DirectoryIndex, BevelOutputStyle.FlatHtml })
        {
            var ex = Assert.Throws<InvalidOperationException>(() =>
                BevelOutputPathResolver.ResolveRelativeFilePath(route, style));
            Assert.Contains("cannot be exported", ex.Message);
        }
    }

    [Theory]
    [InlineData("/posts/hello-world", "posts/hello-world/index.html")]
    [InlineData("/tags/c%23", "tags/c#/index.html")]
    [InlineData("/rss.xml", "rss.xml")]
    [InlineData("/a b/c", "a b/c/index.html")]
    public void NormalRoutes_StillResolve(string route, string expected)
    {
        Assert.Equal(expected, BevelOutputPathResolver.ResolveRelativeFilePath(route, BevelOutputStyle.DirectoryIndex));
    }

    [Fact]
    public async Task HostileHandlerRoute_FailsExport_AndWritesNothingOutside()
    {
        var outside = Path.Combine(_root, "outside.txt");
        await using var app = Build(null, map: a =>
            a.MapStatic("/%2e%2e/outside.txt", () => BevelResults_Text()));
        await Assert.ThrowsAsync<InvalidOperationException>(() => Export(app));
        Assert.False(File.Exists(outside));
        Assert.False(File.Exists(Path.Combine(Www, BevelOutputManifest.FileName)));
    }

    private static IResult BevelResults_Text()
    {
        return BevelResults.Html("x");
    }

    [Fact]
    public void SiblingPrefixDirectory_IsNotInside()
    {
        var dist = Path.Combine(_root, "dist");
        var backup = Path.Combine(_root, "dist-backup", "x.html");
        var ex = Assert.Throws<InvalidOperationException>(() => BevelOutputSafety.EnsureContained(dist, backup, "/x"));
        Assert.Contains("outside the output directory", ex.Message);
        BevelOutputSafety.EnsureContained(dist, Path.Combine(dist, "a", "x.html"), "/a");
        Assert.True(BevelOutputSafety.IsSameOrUnder(dist, Path.Combine(dist, "a")));
        Assert.False(BevelOutputSafety.IsSameOrUnder(dist, dist + "-backup"));
    }

    // ---- symlinks --------------------------------------------------------------------------

    [Fact]
    public async Task SymlinkedSubdirectory_IsRejected_AndNothingWrittenThroughIt()
    {
        var outside = Path.Combine(_root, "elsewhere");
        Directory.CreateDirectory(outside);
        Directory.CreateSymbolicLink(Path.Combine(Www, "posts"), outside);

        await using var app = Build(null, map: a =>
            a.MapStatic<TestPostPage>("/posts/{Slug}", (TestArticleStore s) => s.Articles));
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => Export(app));
        Assert.Contains("symbolic link", ex.Message);
        Assert.Empty(Directory.GetFileSystemEntries(outside));
    }

    [Fact]
    public async Task StaleCleanup_DoesNotFollowSymlinks()
    {
        var outside = Path.Combine(_root, "elsewhere");
        Directory.CreateDirectory(outside);
        File.WriteAllText(Path.Combine(outside, "precious.txt"), "x");
        Directory.CreateSymbolicLink(Path.Combine(Www, "link"), outside);
        File.WriteAllText(Path.Combine(Www, BevelOutputManifest.FileName),
            "{\"version\":1,\"files\":{\"link/precious.txt\":\"x\"}}");

        await using var app = Build(null);
        await Export(app);
        Assert.True(File.Exists(Path.Combine(outside, "precious.txt")));
    }

    [Fact]
    public async Task SymlinkedCustomOutputRoot_IsRefused()
    {
        var real = Path.Combine(_root, "real");
        Directory.CreateDirectory(real);
        var link = Path.Combine(_root, "dist");
        Directory.CreateSymbolicLink(link, real);
        await using var app = Build(link);
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => Export(app));
        Assert.Contains("symbolic link", ex.Message);
    }

    // ---- asset ownership -------------------------------------------------------------------

    [Fact]
    public async Task CustomDirectory_HandWrittenAssetConflict_FailsBeforeWriting()
    {
        File.WriteAllText(Path.Combine(Www, "site.css"), "source css");
        var dir = Path.Combine(_root, "out");
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, "site.css"), "my own css");
        await using var app = Build(dir);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => Export(app));
        Assert.Contains("site.css", ex.Message);
        Assert.Contains("static assets directory", ex.Message);
        Assert.Equal("my own css", File.ReadAllText(Path.Combine(dir, "site.css")));
        Assert.False(File.Exists(Path.Combine(dir, "index.html")));
        Assert.False(File.Exists(Path.Combine(dir, BevelOutputManifest.FileName)));
    }

    [Fact]
    public async Task CustomDirectory_IdenticalAsset_IsAdopted()
    {
        File.WriteAllText(Path.Combine(Www, "site.css"), "same");
        var dir = Path.Combine(_root, "out");
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, "site.css"), "same");
        await using var app = Build(dir);
        await Export(app);
        Assert.Contains("site.css", File.ReadAllText(Path.Combine(dir, BevelOutputManifest.FileName)));
    }

    // ---- manifest integrity ----------------------------------------------------------------

    [Fact]
    public async Task EditedExportedFile_FailsNextExport_ListingIt_ThenRestoreWorks()
    {
        await using var app = Build(null);
        await Export(app);
        var index = Path.Combine(Www, "index.html");
        var original = File.ReadAllText(index);

        File.WriteAllText(index, original + "<!-- my edit -->");
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => Export(app));
        Assert.Contains("modified since", ex.Message);
        Assert.Contains("index.html", ex.Message);
        Assert.Contains("Restore", ex.Message);
        Assert.Equal(original + "<!-- my edit -->", File.ReadAllText(index)); // untouched

        File.WriteAllText(index, original);
        await Export(app);
    }

    [Fact]
    public async Task EditedStaleFile_WouldBeDeleted_SoExportFails()
    {
        var all = true;
        await using var app = Build(null, map: a =>
            a.MapStatic<TestPostPage>("/posts/{Slug}",
                () => all ? new TestArticleStore().Articles : new TestArticleStore().Articles.Take(1).ToList()));
        await Export(app);
        var third = Path.Combine(Www, "posts", "third", "index.html");
        File.AppendAllText(third, "edit");
        all = false;
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => Export(app));
        Assert.Contains("posts/third/index.html", ex.Message);
        Assert.True(File.Exists(third));
    }

    [Fact]
    public async Task CorruptManifest_FailsWithGuidance_AndTouchesNothing()
    {
        File.WriteAllText(Path.Combine(Www, BevelOutputManifest.FileName), "{ not json");
        File.WriteAllText(Path.Combine(Www, "keep.txt"), "x");
        await using var app = Build(null);
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => Export(app));
        Assert.Contains("cannot read the export manifest", ex.Message);
        Assert.Contains("Restore", ex.Message);
        Assert.False(File.Exists(Path.Combine(Www, "index.html")));
        Assert.True(File.Exists(Path.Combine(Www, "keep.txt")));
        Assert.Equal("{ not json", File.ReadAllText(Path.Combine(Www, BevelOutputManifest.FileName)));
    }

    [Fact]
    public async Task Export_LeavesNoTempOrLockFiles()
    {
        await using var app = Build(null);
        await Export(app);
        Assert.Empty(Directory.GetFiles(Www, "*.bevel-tmp", SearchOption.AllDirectories));
        Assert.False(File.Exists(Path.Combine(Www, BevelOutputManifest.LockFileName)));
        var manifest = JsonDocument.Parse(File.ReadAllText(Path.Combine(Www, BevelOutputManifest.FileName)));
        Assert.Equal(1, manifest.RootElement.GetProperty("version").GetInt32());
    }

    [Fact]
    public async Task ConcurrentExport_FailsFast_WhileLockHeld()
    {
        await using var app = Build(null);
        using (BevelOutputManifest.AcquireLock(Www))
        {
            var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => Export(app));
            Assert.Contains("Another Bevel export", ex.Message);
            Assert.False(File.Exists(Path.Combine(Www, "index.html")));
        }

        await Export(app); // released: works
    }

    [Fact]
    public async Task StaleLockFile_FromACrashedExport_IsTakenOver()
    {
        File.WriteAllText(Path.Combine(Www, BevelOutputManifest.LockFileName), "pid 1");
        await using var app = Build(null);
        await Export(app);
        Assert.True(File.Exists(Path.Combine(Www, "index.html")));
    }

    // ---- case-only output collisions ---------------------------------------------------------

    private static void MapCaseRoutes(WebApplication a)
    {
        a.MapStatic<TestHomePage>("/Foo");
        a.MapStatic<TestHomePage>("/foo");
    }

    [Fact]
    public async Task CaseOnlyCollision_OnCaseInsensitiveFileSystem_FailsBeforeWriting()
    {
        var output = Path.Combine(_root, "out");
        await using var app = Build(output, map: MapCaseRoutes);
        app.Services.GetRequiredService<BevelStaticExporter>().IsCaseSensitiveDirectory = _ => false;
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => Export(app));
        Assert.Contains("route '/Foo' -> 'Foo/index.html' and route '/foo' -> 'foo/index.html'", ex.Message);
        Assert.Contains("case-insensitive", ex.Message);
        Assert.False(File.Exists(Path.Combine(output, "Foo", "index.html")));
        Assert.False(File.Exists(Path.Combine(output, BevelOutputManifest.FileName)));
    }

    [Fact]
    public async Task CaseOnlyCollision_OnCaseSensitiveFileSystem_WritesBoth_AndWarns()
    {
        var output = Path.Combine(_root, "out");
        await using var app = Build(output, map: MapCaseRoutes);
        app.Services.GetRequiredService<BevelStaticExporter>().IsCaseSensitiveDirectory = _ => true;
        var result = await Export(app);
        Assert.Equal(2,
            result.Files.Count(static f => f.RelativePath.EndsWith("index.html", StringComparison.Ordinal)));
        Assert.Contains(result.Files, static f => f.RelativePath == "Foo/index.html");
        Assert.Contains(result.Files, static f => f.RelativePath == "foo/index.html");
    }

    [Fact]
    public void ProbeCaseSensitive_LeavesNoFileBehind()
    {
        _ = BevelOutputSafety.ProbeCaseSensitive(_root);
        Assert.Empty(Directory.GetFiles(_root, ".bevel-case-probe-*"));
    }
}
