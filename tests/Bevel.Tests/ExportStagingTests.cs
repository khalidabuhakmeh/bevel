using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Bevel.Tests;

public sealed class ExportStagingTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"bevel-stage-{Guid.NewGuid():N}");

    public ExportStagingTests()
    {
        Directory.CreateDirectory(Path.Combine(_root, "wwwroot"));
    }

    private string Out => Path.Combine(_root, "site", "out");

    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, true);
    }

    private WebApplication Build(Action<WebApplication> map, string? output = null)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
            { ContentRootPath = _root, WebRootPath = Path.Combine(_root, "wwwroot") });
        builder.Services.AddBevel(o =>
        {
            o.ExportOnStart = false;
            o.OutputPath = output ?? Out;
        });
        var app = builder.Build();
        map(app);
        return app;
    }

    private static IResult Page(string text) => Results.Text(text, "text/html");

    private static Dictionary<string, string> Snapshot(string dir)
    {
        return Directory.GetFiles(dir, "*", SearchOption.AllDirectories)
            .ToDictionary(f => Path.GetRelativePath(dir, f), File.ReadAllText);
    }

    private IEnumerable<string> StagingDirs() =>
        Directory.GetDirectories(_root, ".bevel-staging-*", SearchOption.AllDirectories);

    [Fact]
    public async Task FailureMidExport_LeavesPreviousOutputIdentical_AndNoStagingDir()
    {
        var fail = false;
        await using var app = Build(a =>
        {
            a.MapStatic("/", () => Page("home"));
            a.MapStatic("/a", () => Page(fail ? "changed" : "a"));
            a.MapStatic("/boom", () => fail ? throw new InvalidOperationException("boom") : Page("b"));
        });
        await app.ExportStaticSiteAsync(cancellationToken: TestContext.Current.CancellationToken);
        var before = Snapshot(Out);

        fail = true;
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            app.ExportStaticSiteAsync(cancellationToken: TestContext.Current.CancellationToken));

        Assert.Equal(before, Snapshot(Out));
        Assert.Empty(StagingDirs());
    }

    [Fact]
    public async Task Cancellation_LeavesPreviousOutputIdentical_AndNoStagingDir()
    {
        using var cts = new CancellationTokenSource();
        var cancel = false;
        await using var app = Build(a =>
        {
            a.MapStatic("/", () => Page(cancel ? "changed" : "home"));
            a.MapStatic("/a", () =>
            {
                if (cancel) cts.Cancel();
                return Page("a");
            });
            a.MapStatic("/b", () => Page("b"));
        });
        await app.ExportStaticSiteAsync(cancellationToken: TestContext.Current.CancellationToken);
        var before = Snapshot(Out);

        cancel = true;
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            app.ExportStaticSiteAsync(cancellationToken: cts.Token));

        Assert.Equal(before, Snapshot(Out));
        Assert.Empty(StagingDirs());
    }

    [Fact]
    public async Task FirstExportFailure_DoesNotCreateOutputOrParents()
    {
        await using var app = Build(a =>
        {
            a.MapStatic("/", () => Page("home"));
            a.MapStatic("/boom", IResult () => throw new InvalidOperationException("boom"));
        });
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            app.ExportStaticSiteAsync(cancellationToken: TestContext.Current.CancellationToken));
        Assert.False(Directory.Exists(Path.Combine(_root, "site")));
        Assert.Empty(StagingDirs());
    }

    [Fact]
    public async Task UnchangedFiles_KeepTimestamps_AndAreCounted()
    {
        var version = "1";
        await using var app = Build(a =>
        {
            a.MapStatic("/", () => Page("home"));
            a.MapStatic("/a", () => Page("a" + version));
        });
        await app.ExportStaticSiteAsync(cancellationToken: TestContext.Current.CancellationToken);
        var home = Path.Combine(Out, "index.html");
        File.SetLastWriteTimeUtc(home, new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc));

        version = "2";
        await app.ExportStaticSiteAsync(cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc), File.GetLastWriteTimeUtc(home));
        var stats = (await app.GetBevelStatsAsync(TestContext.Current.CancellationToken)).Export!;
        Assert.Equal((1, 1, 0), (stats.Written, stats.Unchanged, stats.Deleted));
    }

    [Fact]
    public async Task StagingDirectory_IsNextToOutput_NotInOutputOrWebRoot_AndSeenDuringRender()
    {
        string? seen = null;
        await using var app = Build(a => a.MapStatic("/", () =>
        {
            seen = StagingDirs().SingleOrDefault();
            return Page("home");
        }), Path.Combine(_root, "wwwroot"));
        await app.ExportStaticSiteAsync(cancellationToken: TestContext.Current.CancellationToken);

        Assert.NotNull(seen);
        // Exporting into the web root: staging sits beside it (in the content root), not inside it.
        Assert.Equal(_root, Path.GetDirectoryName(seen));
        Assert.False(BevelOutputSafety.IsSameOrUnder(Path.Combine(_root, "wwwroot"), seen!));
        Assert.Empty(StagingDirs());
    }

    [Fact]
    public async Task StagingDirectory_ForNestedOutput_IsSiblingOfOutput()
    {
        string? seen = null;
        Directory.CreateDirectory(Path.GetDirectoryName(Out)!);
        await using var app = Build(a => a.MapStatic("/", () =>
        {
            seen = StagingDirs().SingleOrDefault();
            return Page("home");
        }));
        await app.ExportStaticSiteAsync(cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(Path.GetDirectoryName(Out), Path.GetDirectoryName(seen));
        Assert.False(BevelOutputSafety.IsSameOrUnder(Out, seen!));
    }

    [Fact]
    public async Task Leftovers_AreCleaned_OnlyWithMarker()
    {
        Directory.CreateDirectory(Path.Combine(_root, "site"));
        var ours = Path.Combine(_root, "site", ".bevel-staging-crashed");
        var foreign = Path.Combine(_root, "site", ".bevel-staging-foreign");
        Directory.CreateDirectory(ours);
        File.WriteAllText(Path.Combine(ours, BevelExportStaging.MarkerFileName), DeadOwner());
        File.WriteAllText(Path.Combine(ours, "1.tmp"), "x");
        Directory.CreateDirectory(foreign);
        File.WriteAllText(Path.Combine(foreign, "keep.txt"), "x");

        await using var app = Build(a => a.MapStatic("/", () => Page("home")));
        await app.ExportStaticSiteAsync(cancellationToken: TestContext.Current.CancellationToken);

        Assert.False(Directory.Exists(ours));
        Assert.True(File.Exists(Path.Combine(foreign, "keep.txt")));
    }

    [Fact]
    public void Leftovers_HeldByLiveExport_AreNotCleaned()
    {
        Directory.CreateDirectory(Path.Combine(_root, "site"));
        using var live = BevelExportStaging.Create(Out, []);
        using var other = BevelExportStaging.Create(Out, []);
        Assert.True(Directory.Exists(live.Path));
        Assert.True(Directory.Exists(other.Path));
    }

    private static string DeadOwner()
    {
        // A PID that is not running: find one by probing.
        for (var pid = 4_000_000; ; pid--)
        {
            try
            {
                using var p = System.Diagnostics.Process.GetProcessById(pid);
            }
            catch (ArgumentException)
            {
                return BevelExportStaging.MarkerContent(pid, 1, "dead");
            }
        }
    }

    private static string AliveOwner(long? ticks = null)
    {
        using var me = System.Diagnostics.Process.GetCurrentProcess();
        return BevelExportStaging.MarkerContent(Environment.ProcessId,
            ticks ?? me.StartTime.ToUniversalTime().Ticks, "other");
    }

    private string Fabricate(string name, string content)
    {
        var dir = Path.Combine(_root, "site", name);
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, BevelExportStaging.MarkerFileName), content);
        return dir;
    }

    [Fact]
    public void Leftover_OfDeadProcess_IsCleaned_ButLiveOwnerAndPidReuseRules_Hold()
    {
        Directory.CreateDirectory(Path.Combine(_root, "site"));
        var dead = Fabricate(".bevel-staging-dead", DeadOwner());
        var alive = Fabricate(".bevel-staging-alive", AliveOwner());
        var reused = Fabricate(".bevel-staging-reused", AliveOwner(1));
        var garbage = Fabricate(".bevel-staging-garbage", "nonsense");
        var empty = Fabricate(".bevel-staging-empty", "");

        using var s = BevelExportStaging.Create(Out, []);

        Assert.False(Directory.Exists(dead));
        Assert.True(Directory.Exists(alive));
        Assert.False(Directory.Exists(reused));
        Assert.True(Directory.Exists(garbage));
        Assert.True(Directory.Exists(empty));
    }

    [Fact]
    public async Task ConcurrentCreate_AndCleanup_NeverDeletesLiveDirectory()
    {
        Directory.CreateDirectory(Path.Combine(_root, "site"));
        for (var i = 0; i < 50; i++)
        {
            var tasks = Enumerable.Range(0, 8).Select(_ => Task.Run(() =>
            {
                using var s = BevelExportStaging.Create(Out, []);
                for (var k = 0; k < 5; k++)
                {
                    File.WriteAllText(s.NextFilePath(), "x");
                    Thread.Yield();
                }

                Assert.True(Directory.Exists(s.Path));
                using var t = BevelExportStaging.Create(Out, []);
                Assert.True(Directory.Exists(s.Path));
                File.WriteAllText(s.NextFilePath(), "y");
            })).ToArray();
            await Task.WhenAll(tasks);
        }

        Assert.Empty(StagingDirs());
    }
}
