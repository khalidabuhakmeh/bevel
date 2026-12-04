using System.Reflection;
using Bevel.Prebuild;
using Bevel.SampleBlog;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Bevel.Tests.BuildInfo;

/// <summary>BEVEL125, the content-count hook of the generated data, and DI registration of <see cref="BevelBuildInfo" />.</summary>
public sealed class BuildInfoGeneratorAndDiTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), $"bevel-bi-gen-{Guid.NewGuid():N}");
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        if (Directory.Exists(_dir)) Directory.Delete(_dir, true);
    }

    private const string Models = """
                                  namespace Snap;
                                  public sealed record Item(string Name);
                                  public sealed record Config(string Title);

                                  [DataSet("Build")]
                                  public sealed class BuildLoader : IBevelDataLoader<IReadOnlyList<Item>>
                                  {
                                      public string Name => "Build";
                                      public Task<IReadOnlyList<Item>> LoadAsync(BevelLoadContext c, CancellationToken ct = default)
                                          => Task.FromResult<IReadOnlyList<Item>>([new("x")]);
                                  }
                                  """;

    private const string Counted = """
                                   namespace Snap;
                                   public sealed record Item(string Name);
                                   public sealed record Config(string Title);

                                   [DataSet("Items")]
                                   public sealed class ItemsLoader : IBevelDataLoader<IReadOnlyList<Item>>
                                   {
                                       public string Name => "Items";
                                       public Task<IReadOnlyList<Item>> LoadAsync(BevelLoadContext c, CancellationToken ct = default)
                                           => Task.FromResult<IReadOnlyList<Item>>([new("a"), new("b")]);
                                   }

                                   [DataSet("Site")]
                                   public sealed class SiteLoader : IBevelDataLoader<Config>
                                   {
                                       public string Name => "Site";
                                       public Task<Config> LoadAsync(BevelLoadContext c, CancellationToken ct = default)
                                           => Task.FromResult(new Config("t"));
                                   }
                                   """;

    private async Task<PrebuildResult> RunAsync(string models, bool buildInfo)
    {
        var file = Path.Combine(_dir, "Data", "Models.cs");
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        await File.WriteAllTextAsync(file, models, Ct);
        return await PrebuildEngine.RunAsync(new PrebuildOptions
        {
            ProjectDirectory = _dir,
            OutputDirectory = Path.Combine(_dir, "obj"),
            RootNamespace = "Snap",
            SourceFiles = [file],
            BuildInfoEnabled = buildInfo
        }, Ct);
    }

    [Fact]
    public async Task DatasetNamedBuild_FailsWithBevel125_WhenEnabled()
    {
        var ex = await Assert.ThrowsAsync<BevelDataGraphException>(() => RunAsync(Models, true));
        var d = Assert.Single(ex.Diagnostics);
        Assert.Equal("BEVEL125", d.Id);
        Assert.Matches(@"Models\.cs\(\d+,\d+\): error BEVEL125:", d.ToString());
        Assert.Contains("bevel125", d.ToString());
    }

    [Fact]
    public async Task DatasetNamedBuild_IsAccepted_WhenBuildInfoIsOff()
    {
        var result = await RunAsync(Models, false);
        Assert.Contains("Build", result.DatasetNames);
    }

    [Fact]
    public async Task GeneratedData_EmitsContentCountHook_ForCollectionsOnly()
    {
        var result = await RunAsync(Counted, true);
        var code = await SnapshotCompileHarness.ReadGeneratedAsync(result.GeneratedFilePath, Ct);
        var asm = SnapshotCompileHarness.CompileAndLoad(Counted, code);
        var data = Activator.CreateInstance(asm.GetType("Snap.SiteData")!)!;
        var hook = data.GetType().GetMethod("__BevelContentCounts", BindingFlags.Instance | BindingFlags.NonPublic)!;
        var counts = ((IEnumerable<KeyValuePair<string, int>>)hook.Invoke(data, null)!).ToDictionary(k => k.Key, k => k.Value);
        Assert.Equal(2, counts["Items"]);
        Assert.DoesNotContain("Site", counts.Keys); // single-value datasets are omitted
    }

    [Fact]
    public async Task LazyCounts_ComputeOnce_AndOnlyOnFirstAccess()
    {
        var calls = 0;
        var lazy = BevelBuildInfoContent.Lazy(() =>
        {
            Interlocked.Increment(ref calls);
            return [new KeyValuePair<string, int>("A", 1)];
        });
        Assert.Equal(0, calls);
        await Task.WhenAll(Enumerable.Range(0, 16).Select(_ => Task.Run(() => lazy["A"], Ct)));
        Assert.Equal(1, lazy["A"]);
        Assert.Single(lazy);
        Assert.Equal(1, calls);
    }

    [Fact]
    public void SampleData_Resolves_BevelBuildInfo_FromDi_AsTheSameInstanceAsDataBuild()
    {
        var services = new ServiceCollection();
        services.AddBevelDataFromAssembly(typeof(SampleBlogApp).Assembly);
        using var sp = services.BuildServiceProvider();

        var info = sp.GetRequiredService<BevelBuildInfo>();
        Assert.True(info.Enabled);
        Assert.Same(info, sp.GetRequiredService<ISiteData>().Build);
        Assert.Same(info, sp.GetRequiredService<BevelBuildInfo>());
        Assert.True(info.ContentCounts["Posts"] > 0);
        Assert.False(string.IsNullOrEmpty(info.Toolchain.RuntimeVersion));
    }

    [Fact]
    public void WithoutGeneratedData_BevelBuildInfo_IsNotRegistered()
    {
        var services = new ServiceCollection();
        services.AddBevelDataFromAssembly(typeof(BuildInfoGeneratorAndDiTests).Assembly);
        using var sp = services.BuildServiceProvider();
        Assert.Null(sp.GetService<BevelBuildInfo>());
    }

    [Fact]
    public async Task DataGeneratedWithoutBuildInfo_RegistersData_ButNotBevelBuildInfo()
    {
        // What the compiler sees when BevelBuildInfo=false: generated data and no build-info partial.
        var result = await RunAsync(Counted, false);
        var code = await SnapshotCompileHarness.ReadGeneratedAsync(result.GeneratedFilePath, Ct);
        var asm = SnapshotCompileHarness.CompileAndLoad(Counted, code);
        Assert.Null(asm.GetType("Snap.ISiteData")!.GetProperty("Build"));

        var services = new ServiceCollection();
        services.AddBevelDataFromAssembly(asm);
        using var sp = services.BuildServiceProvider();
        Assert.NotNull(sp.GetService(asm.GetType("Snap.ISiteData")!));
        Assert.Null(sp.GetService<BevelBuildInfo>());
    }
}
