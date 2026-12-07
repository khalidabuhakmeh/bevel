using System.Reflection;
using System.Text.Json;
using Bevel.DevTools;
using Bevel.Prebuild;
using Bevel.Tests.Components;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Xunit;

namespace Bevel.Tests;

/// <summary>BevelStats: build-time snapshot, table rendering, routes/export sections, LogStats.</summary>
public sealed class StatsTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), $"bevel-stats-{Guid.NewGuid():N}");
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public StatsTests()
    {
        Directory.CreateDirectory(Path.Combine(_dir, "Content"));
        Directory.CreateDirectory(Path.Combine(_dir, "Data"));
        Directory.CreateDirectory(Path.Combine(_dir, "wwwroot"));
        File.WriteAllText(Path.Combine(_dir, "wwwroot", "site.css"), "x{}");
    }

    public void Dispose()
    {
        if (Directory.Exists(_dir)) Directory.Delete(_dir, true);
    }

    private const string Models = """
                                  namespace Snap;

                                  [DataSource("Posts", "Content/posts.json", OrderBy = "Slug")]
                                  [Process<DropDrafts>]
                                  public sealed record Post([Unique] string Slug, [GroupBy("ByTitle")] string Title, bool Draft = false);

                                  [DataSource("Site", "Content/site.yaml")]
                                  public sealed record SiteInfo(string Name);

                                  public sealed class DropDrafts : IProcessor<Post>
                                  {
                                      public ProcessResult<Post> Process(Post post) => post.Draft ? ProcessResult.Remove : post;
                                  }

                                  [DataSet("Numbers")]
                                  public sealed class NumbersLoader : IBevelDataLoader
                                  {
                                      public string Name => "Numbers";
                                      public Type DataType => typeof(IReadOnlyList<int>);
                                      public Task<object?> LoadAsync(BevelLoadContext context, CancellationToken cancellationToken = default)
                                      {
                                          var file = context.ResolvePath("Content/numbers.txt");
                                          context.RegisterInputFile(file);
                                          return Task.FromResult<object?>((IReadOnlyList<int>)new[] { 1, 2, 3 });
                                      }
                                  }
                                  """;

    private async Task<(BevelStatsSnapshot Snapshot, string Environment)> BuildAsync()
    {
        var file = Path.Combine(_dir, "Data", "Models.cs");
        await File.WriteAllTextAsync(file, Models, Ct);
        await File.WriteAllTextAsync(Path.Combine(_dir, "Content", "posts.json"), """
            [{"slug":"a","title":"A"},{"slug":"d1","title":"D","draft":true},{"slug":"d2","title":"E","draft":true},{"slug":"b","title":"B"}]
            """, Ct);
        await File.WriteAllTextAsync(Path.Combine(_dir, "Content", "site.yaml"), "name: Demo\n", Ct);
        await File.WriteAllTextAsync(Path.Combine(_dir, "Content", "numbers.txt"), "x", Ct);
        var r = await PrebuildEngine.RunAsync(new PrebuildOptions
        {
            ProjectDirectory = _dir, OutputDirectory = Path.Combine(_dir, "obj"), RootNamespace = "Snap",
            SourceFiles = [file], EnvironmentName = "Staging"
        }, Ct);
        var code = await SnapshotCompileHarness.ReadGeneratedAsync(r.GeneratedFilePath, Ct);
        Assert.DoesNotContain("dataStepMs", code);
        var statsCode =
            await File.ReadAllTextAsync(Path.Combine(Path.GetDirectoryName(r.GeneratedFilePath)!, "BevelStats.g.cs"),
                Ct);
        var asm = SnapshotCompileHarness.CompileAndLoad(await File.ReadAllTextAsync(file, Ct), code, statsCode);
        var attr = asm.GetCustomAttributes<BevelDataRegistrationAttribute>().Single();
        var stats = asm.GetCustomAttribute<BevelDataStatsAttribute>();
        Assert.NotNull(stats);
        return (JsonSerializer.Deserialize<BevelStatsSnapshot>(stats!.Json, BevelStatsSnapshot.Options)!,
            attr.Environment!);
    }

    [Fact]
    public async Task Prebuild_EmbedsDatasetStats()
    {
        var (s, env) = await BuildAsync();
        Assert.Equal("Staging", env);
        Assert.Equal(0, s.DataStepMs); // per-run timings are not compiled
        var byName = s.Datasets.ToDictionary(static d => d.Name);

        var posts = byName["Posts"];
        Assert.Equal(("json", 2, 1), (posts.Kind, posts.Items, posts.Files));
        Assert.Equal(2, posts.Removed["DropDrafts"]);
        Assert.Single(posts.Removed);

        var site = byName["Site"];
        Assert.Equal(("yaml", 1, 1), (site.Kind, site.Items, site.Files));
        Assert.Empty(site.Removed);

        var numbers = byName["Numbers"];
        Assert.Equal(("loader", 3, 1), (numbers.Kind, numbers.Items, numbers.Files));

        var group = byName["Posts.ByTitle"];
        Assert.Equal("group", group.Kind);
        Assert.Equal(2, group.Items);
        Assert.Equal(0, group.Files);
        Assert.Empty(s.Warnings);
        Assert.All(s.Datasets, d => Assert.Equal((TimeSpan.Zero, TimeSpan.Zero), (d.LoadTime, d.ProcessorTime)));

        // Timings live in the sidecar.
        var timings = JsonSerializer.Deserialize<BevelTimingsSnapshot>(
            await File.ReadAllTextAsync(Path.Combine(_dir, "obj", "bevel-timings.json"), Ct),
            BevelStatsSnapshot.Options)!;
        Assert.True(timings.DataStepMs >= 0);
        Assert.Equal(s.Datasets.Count, timings.Datasets.Count);
        Assert.True(timings.Datasets.Single(static d => d.Name == "Posts").ProcessorTime > TimeSpan.Zero);
    }

    [Fact]
    public async Task UnchangedRun_KeepsGeneratedAndStatsBytesAndTimestamps()
    {
        await BuildAsync();
        var generated = Path.Combine(_dir, "obj", "BevelData.g.cs");
        var stats = Path.Combine(_dir, "obj", "BevelStats.g.cs");
        var old = new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        File.SetLastWriteTimeUtc(generated, old);
        File.SetLastWriteTimeUtc(stats, old);
        var generatedText = await File.ReadAllTextAsync(generated, Ct);
        var statsText = await File.ReadAllTextAsync(stats, Ct);

        var second = await PrebuildEngine.RunAsync(new PrebuildOptions
        {
            ProjectDirectory = _dir, OutputDirectory = Path.Combine(_dir, "obj"), RootNamespace = "Snap",
            SourceFiles = [Path.Combine(_dir, "Data", "Models.cs")], EnvironmentName = "Staging"
        }, Ct);

        Assert.False(second.Regenerated);
        Assert.Equal(old, File.GetLastWriteTimeUtc(generated));
        Assert.Equal(old, File.GetLastWriteTimeUtc(stats));
        Assert.Equal(generatedText, await File.ReadAllTextAsync(generated, Ct));
        Assert.Equal(statsText, await File.ReadAllTextAsync(stats, Ct));
    }

    private static List<string> DatasetTimeCells(BevelStats stats)
    {
        var result = DataPanel.Build(stats);
        var table = result.Blocks.OfType<DevToolsTableBlock>().First(static t => t.Columns[0] == "Dataset");
        return table.Rows.Single().TakeLast(2).Select(static c => c.Text).ToList();
    }

    [Fact]
    public void DataPanel_ShowsTimes_WhenKnown_AndDashesWhenUnknown()
    {
        var datasets = new[]
        {
            new BevelDatasetStats("Posts", "markdown", 3, 3, new Dictionary<string, int>(), Ms(40), Ms(7))
        };
        var routes = new BevelRouteStats(1, 0, 1, 0);
        Assert.Equal(["40", "7"], DatasetTimeCells(new BevelStats("Production", Ms(321), datasets, [], routes, null)));
        Assert.Equal(["-", "-"], DatasetTimeCells(new BevelStats("Production", null, datasets, [], routes, null)));
    }

    [Fact]
    public async Task TimingsSidecar_IsMergedWhenPresent_AndUnknownWhenMissing()
    {
        var name = "bevel-timings-test-" + Guid.NewGuid().ToString("N");
        var sidecar = Path.Combine(AppContext.BaseDirectory, name + ".bevel-timings.json");
        var snap = new BevelStatsSnapshot(0,
            [new BevelDatasetStats("Posts", "markdown", 3, 3, new Dictionary<string, int>())], []);
        var blob = new BevelDataBuildStats(JsonSerializer.Serialize(snap, BevelStatsSnapshot.Options),
            name + ", Version=1.0.0.0, Culture=neutral, PublicKeyToken=null");
        try
        {
            await using (var without = Build(o => o.ExportOnStart = false, null, blob))
            {
                var unknown = await without.GetBevelStatsAsync(Ct);
                Assert.Null(unknown.DataStepDuration);
                Assert.Equal(TimeSpan.Zero, Assert.Single(unknown.Datasets).LoadTime);
                Assert.Equal(["-", "-"], DatasetTimeCells(unknown));
            }

            await File.WriteAllTextAsync(sidecar, JsonSerializer.Serialize(new BevelTimingsSnapshot(321,
                [new BevelDatasetTimings("Posts", Ms(40), Ms(7))]), BevelStatsSnapshot.Options), Ct);
            await using var with = Build(o => o.ExportOnStart = false, null, blob);
            var known = await with.GetBevelStatsAsync(Ct);
            Assert.Equal(Ms(321), known.DataStepDuration);
            var posts = Assert.Single(known.Datasets);
            Assert.Equal((Ms(40), Ms(7)), (posts.LoadTime, posts.ProcessorTime));
            Assert.Equal(["40", "7"], DatasetTimeCells(known));
        }
        finally
        {
            if (File.Exists(sidecar)) File.Delete(sidecar);
        }
    }

    [Fact]
    public async Task ChangedDataNamedDataStepMs_RewritesGeneratedData_ButTimingOnlyChangesDoNot()
    {
        var file = Path.Combine(_dir, "Data", "Models.cs");
        await File.WriteAllTextAsync(file, """
                                           namespace Snap;
                                           [DataSource("Rows", "Content/rows.json")]
                                           public sealed record Row(string Id, string Note, string dataStepMs);
                                           """, Ct);
        var rows = Path.Combine(_dir, "Content", "rows.json");

        PrebuildOptions Options() => new()
        {
            ProjectDirectory = _dir, OutputDirectory = Path.Combine(_dir, "obj"), RootNamespace = "Snap",
            SourceFiles = [file]
        };

        await File.WriteAllTextAsync(rows, """[{"id":"a","note":"n","dataStepMs":"12"}]""", Ct);
        var first = await PrebuildEngine.RunAsync(Options(), Ct);
        Assert.True(first.Regenerated);

        // Nothing changed except the measured timings: unchanged data is not rewritten.
        var second = await PrebuildEngine.RunAsync(Options(), Ct);
        Assert.False(second.Regenerated);

        // A value that looks like a duration changes: must be rewritten.
        await File.WriteAllTextAsync(rows, """[{"id":"a","note":"n","dataStepMs":"99"}]""", Ct);
        var third = await PrebuildEngine.RunAsync(Options(), Ct);
        Assert.True(third.Regenerated);
        Assert.Contains("99", await SnapshotCompileHarness.ReadGeneratedAsync(third.GeneratedFilePath, Ct));
    }

    private static TimeSpan Ms(double ms) => TimeSpan.FromMilliseconds(ms);

    [Fact]
    public void WriteTo_RendersAlignedTable_Golden()
    {
        var stats = new BevelStats("Production", TimeSpan.FromMilliseconds(412),
            [
                new BevelDatasetStats("Authors", "json", 2, 1, new Dictionary<string, int>(), Ms(40), Ms(0)),
                new BevelDatasetStats("Posts", "markdown", 4, 5, new Dictionary<string, int> { ["DropDrafts"] = 1 },
                    Ms(60), Ms(58)),
                new BevelDatasetStats("Posts.Tags", "group", 9, 0, new Dictionary<string, int>(), Ms(3), Ms(0)),
                new BevelDatasetStats("Metrics", "loader", 1, 0, new Dictionary<string, int>(),
                    TimeSpan.FromSeconds(12.34), Ms(0))
            ],
            [new BevelWarningStats("BEVEL089", "x"), new BevelWarningStats("BEVEL089", "y")],
            new BevelRouteStats(31, 4, 35, 0), new BevelExportStats(35, 0, 0, 1_258_291));

        const string expected = """
                                Bevel (built for Production, data step 412 ms, last data run)
                                  Dataset     Kind      Items  Files    Time  Removed
                                  Authors     json          2      1   40 ms
                                  Posts       markdown      4      5  118 ms  1 by DropDrafts
                                  Posts.Tags  group         9           3 ms
                                  Metrics     loader        1         12.3 s
                                  Warnings: 2 (BEVEL089)
                                  Routes: 31 pages, 4 files (35 exported, 0 excluded)
                                  Export: 35 written, 0 unchanged, 0 deleted (1.2 MB)
                                """;
        var previous = System.Globalization.CultureInfo.CurrentCulture;
        try
        {
            System.Globalization.CultureInfo.CurrentCulture = new System.Globalization.CultureInfo("de-DE");
            Assert.Equal(expected.ReplaceLineEndings("\n"), stats.ToString().ReplaceLineEndings("\n"));
            var w = new StringWriter();
            stats.WriteTo(w);
            Assert.Equal(stats.ToString(), w.ToString().TrimEnd('\r', '\n'));
        }
        finally
        {
            System.Globalization.CultureInfo.CurrentCulture = previous;
        }
    }

    [Fact]
    public void WriteTo_Header_SaysLastDataRun()
    {
        var stats = new BevelStats("Production", TimeSpan.FromMilliseconds(872), [], [],
            new BevelRouteStats(1, 0, 1, 0), null);
        Assert.StartsWith("Bevel (built for Production, data step 872 ms, last data run)",
            stats.ToString());
    }

    [Fact]
    public void WriteTo_WithoutExportOrData_OmitsThoseParts()
    {
        var stats = new BevelStats(null, null, [], [], new BevelRouteStats(1, 0, 1, 0), null);
        Assert.Equal("Bevel\n  Routes: 1 pages, 0 files (1 exported, 0 excluded)",
            stats.ToString().ReplaceLineEndings("\n"));
    }

    private static BevelDataBuildStats Blob(string source = "a")
    {
        var snap = new BevelStatsSnapshot(250,
            [new BevelDatasetStats("Posts", "markdown", 3, 3, new Dictionary<string, int> { ["DropDrafts"] = 2 })],
            [new BevelWarningStats("BEVEL089", "case")]);
        return new BevelDataBuildStats(JsonSerializer.Serialize(snap, BevelStatsSnapshot.Options), source);
    }

    private WebApplication Build(Action<BevelOptions> configure, CollectingLoggerProvider? logs = null,
        params BevelDataBuildStats[] blobs)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            ContentRootPath = _dir, WebRootPath = Path.Combine(_dir, "wwwroot")
        });
        if (logs is not null) builder.Logging.AddProvider(logs);
        builder.WebHost.UseTestServer();
        builder.Services.AddSingleton(new BevelDataBuildEnvironment("Production"));
        foreach (var blob in blobs.Length == 0 ? [Blob()] : blobs) builder.Services.AddSingleton(blob);
        builder.Services.AddBevel(configure);
        var app = builder.Build();
        app.MapStatic<TestHomePage>("/");
        app.MapStatic<TestHomePage>("/hidden").ExcludeFromStaticExport();
        return app;
    }

    [Fact]
    public async Task GetBevelStatsAsync_CombinesBuildSnapshotRoutesAndNoExport()
    {
        await using var app = Build(o => o.ExportOnStart = false);
        var stats = await app.GetBevelStatsAsync(TestContext.Current.CancellationToken);
        Assert.Equal("Production", stats.Environment);
        Assert.Equal(TimeSpan.FromMilliseconds(250), stats.DataStepDuration);
        var posts = Assert.Single(stats.Datasets);
        Assert.Equal("DropDrafts", Assert.Single(posts.Removed).Key);
        Assert.Equal("BEVEL089", Assert.Single(stats.Warnings).Code);
        Assert.Equal(new BevelRouteStats(2, 0, 1, 1), stats.Routes);
        Assert.Null(stats.Export);
    }

    [Fact]
    public async Task Export_PopulatesExportSection_AndCountsUnchangedAndDeleted()
    {
        await using var app = Build(o =>
        {
            o.ExportOnStart = false;
            o.OutputPath = Path.Combine(_dir, "out");
        });
        var first = await app.ExportStaticSiteAsync(cancellationToken: Ct);
        var e1 = (await app.GetBevelStatsAsync(Ct)).Export!;
        Assert.Equal(new BevelExportStats(first.Files.Count + first.AssetsCopied, 0, 0, e1.TotalBytes), e1);
        Assert.True(e1.TotalBytes > 0);

        await app.ExportStaticSiteAsync(cancellationToken: Ct);
        var e2 = (await app.GetBevelStatsAsync(Ct)).Export!;
        Assert.Equal((0, e1.Written), (e2.Written, e2.Unchanged));
        Assert.Contains("Export:", (await app.GetBevelStatsAsync(Ct)).ToString());
    }

    private static List<string> StatsLogs(CollectingLoggerProvider logs)
    {
        return logs.Entries.Where(static e => e.Message.StartsWith("Bevel (", StringComparison.Ordinal))
            .Select(static e => e.Message).ToList();
    }

    [Fact]
    public async Task LogStats_False_LogsNothing()
    {
        var logs = new CollectingLoggerProvider();
        await using var app = Build(o => o.ExportOnStart = false, logs);
        await app.StartAsync(Ct);
        await app.StopAsync(Ct);
        Assert.Empty(StatsLogs(logs));
    }

    [Fact]
    public async Task LogStats_True_LogsOneMultiLineMessageAtStartup()
    {
        var logs = new CollectingLoggerProvider();
        await using var app = Build(o =>
        {
            o.ExportOnStart = false;
            o.LogStats = true;
        }, logs);
        await app.StartAsync(Ct);
        await app.StopAsync(Ct);
        var message = Assert.Single(StatsLogs(logs));
        Assert.Contains("\n", message);
        Assert.Contains("Posts", message);
        Assert.Contains("Routes: 2 pages", message);
        Assert.DoesNotContain("Export:", message);
        Assert.Equal(LogLevel.Information, logs.Entries.Single(e => e.Message == message).Level);
    }

    [Fact]
    public async Task LogStats_True_InExportMode_LogsOnceAfterExport_WithExportLine()
    {
        var logs = new CollectingLoggerProvider();
        await using var app = Build(o =>
        {
            o.ExportOnStart = true;
            o.ExportOutputPath = Path.Combine(_dir, "dist");
            o.LogStats = true;
        }, logs);
        await app.RunAsync().WaitAsync(TimeSpan.FromSeconds(30), Ct);
        var message = Assert.Single(StatsLogs(logs));
        Assert.Contains("Export: ", message);
    }

    [Fact]
    public async Task LogStats_True_ExplicitExportStaticSiteAsync_LogsOnceWithExportLine()
    {
        var logs = new CollectingLoggerProvider();
        await using var app = Build(o =>
        {
            o.ExportOnStart = false;
            o.LogStats = true;
            o.OutputPath = Path.Combine(_dir, "out");
        }, logs);
        await app.ExportStaticSiteAsync(cancellationToken: Ct);
        Assert.Contains("Export: ", Assert.Single(StatsLogs(logs)));
    }

    [Fact]
    public async Task LogStats_False_ExplicitExport_LogsNothing()
    {
        var logs = new CollectingLoggerProvider();
        await using var app = Build(o =>
        {
            o.ExportOnStart = false;
            o.OutputPath = Path.Combine(_dir, "out");
        }, logs);
        await app.ExportStaticSiteAsync(cancellationToken: Ct);
        Assert.Empty(StatsLogs(logs));
    }

    [Fact]
    public async Task IdenticalStatsFromTwoAssemblies_AreBothMerged_AndSameAssemblyOnce()
    {
        await using var app = Build(o => o.ExportOnStart = false, null, Blob("asm1"), Blob("asm2"), Blob("asm2"));
        var stats = await app.GetBevelStatsAsync(TestContext.Current.CancellationToken);
        Assert.Equal(2, stats.Datasets.Count);
        Assert.Equal(TimeSpan.FromMilliseconds(500), stats.DataStepDuration);
    }

    [Fact]
    public async Task ConcurrentExports_ToDifferentDirectories_EachLogItsOwnCounts()
    {
        var logs = new CollectingLoggerProvider();
        await using var app = Build(o =>
        {
            o.ExportOnStart = false;
            o.LogStats = true;
        }, logs);
        var dirA = Path.Combine(_dir, "outA");
        var dirB = Path.Combine(_dir, "outB");
        await app.ExportStaticSiteAsync(dirB, Ct); // B is now up to date: a re-export writes nothing
        var before = StatsLogs(logs).Count;

        for (var i = 0; i < 5; i++)
        {
            if (Directory.Exists(dirA)) Directory.Delete(dirA, true);
            before = StatsLogs(logs).Count;
            await Task.WhenAll(
                Task.Run(() => app.ExportStaticSiteAsync(dirA, Ct), Ct),
                Task.Run(() => app.ExportStaticSiteAsync(dirB, Ct), Ct));
            var messages = StatsLogs(logs).Skip(before).ToList();
            Assert.Equal(2, messages.Count);
            Assert.Single(messages,
                static m => m.Contains(" 0 unchanged,", StringComparison.Ordinal) &&
                            !m.Contains(" 0 written,", StringComparison.Ordinal));
            Assert.Single(messages,
                static m => m.Contains(" 0 written,", StringComparison.Ordinal) &&
                            !m.Contains(" 0 unchanged,", StringComparison.Ordinal));
        }
    }
}
