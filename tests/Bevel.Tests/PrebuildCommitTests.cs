using Bevel.Prebuild;
using Xunit;

namespace Bevel.Tests;

/// <summary>Consistent promotion of prebuild outputs, collision-proof resource names, cleanup without datasets.</summary>
public sealed class PrebuildCommitTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), $"bevel-commit-{Guid.NewGuid():N}");
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private string Obj => Path.Combine(_dir, "obj");
    private string Gen => Path.Combine(Obj, "BevelData.g.cs");
    private string DataDir => Path.Combine(Obj, "data");

    public PrebuildCommitTests()
    {
        Directory.CreateDirectory(Path.Combine(_dir, "Content"));
        Directory.CreateDirectory(Path.Combine(_dir, "Data"));
        File.WriteAllText(Path.Combine(_dir, "Data", "Models.cs"),
            "using Bevel;\n[DataSource(\"Posts\", \"Content/posts.json\")] public sealed record Post(string Title);\n");
    }

    public void Dispose()
    {
        if (Directory.Exists(_dir)) Directory.Delete(_dir, true);
    }

    private Task<PrebuildResult> RunAsync(Action<string>? hook = null, bool withSource = true)
    {
        return PrebuildEngine.RunAsync(new PrebuildOptions
        {
            ProjectDirectory = _dir,
            OutputDirectory = Obj,
            RootNamespace = "Snap",
            SourceFiles = withSource ? [Path.Combine(_dir, "Data", "Models.cs")] : [],
            FailurePoint = hook
        }, Ct);
    }

    private static string Posts(string title) => $"[{{\"title\":\"{title}\"}}]";

    [Fact]
    public async Task FailureWritingInputsList_LeavesNoFreshOutput()
    {
        await File.WriteAllTextAsync(Path.Combine(_dir, "Content", "posts.json"), Posts("a"), Ct);
        var inputs = Path.Combine(Obj, "bevel-inputs.txt");
        await Assert.ThrowsAsync<InvalidOperationException>(() => PrebuildEngine.RunAsync(new PrebuildOptions
        {
            ProjectDirectory = _dir,
            OutputDirectory = Obj,
            RootNamespace = "Snap",
            SourceFiles = [Path.Combine(_dir, "Data", "Models.cs")],
            InputsFile = inputs,
            FailurePoint = step =>
            {
                if (step == "inputs-written") throw new InvalidOperationException("killed");
            }
        }, Ct));
        Assert.True(File.Exists(inputs));
        Assert.False(File.Exists(Gen)); // inputs recorded before any output was published
    }

    [Fact]
    public async Task InterruptionAfterResourcePromotion_IsRepairedByNextRun()
    {
        await File.WriteAllTextAsync(Path.Combine(_dir, "Content", "posts.json"), Posts("old"), Ct);
        await RunAsync();
        Assert.Contains("old", await File.ReadAllTextAsync(Directory.GetFiles(DataDir, "*.json").Single(), Ct));

        await File.WriteAllTextAsync(Path.Combine(_dir, "Content", "posts.json"), Posts("new"), Ct);
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            RunAsync(step =>
            {
                if (step == "resources-promoted") throw new InvalidOperationException("killed");
            }));

        // Snapshots are new, the generated code is gone: MSBuild Outputs are out of date, so the prebuild reruns.
        Assert.False(File.Exists(Gen));
        Assert.Contains("new", await File.ReadAllTextAsync(Directory.GetFiles(DataDir, "*.json").Single(), Ct));

        var repaired = await RunAsync();
        Assert.True(repaired.Regenerated);
        Assert.True(File.Exists(Gen));
        Assert.Contains("new", await File.ReadAllTextAsync(Directory.GetFiles(DataDir, "*.json").Single(), Ct));
        Assert.False(Directory.Exists(Path.Combine(DataDir, ".staging")));

        // Settled: nothing changes any more.
        Assert.False((await RunAsync()).Regenerated);
    }

    [Fact]
    public void ResourceNames_AreInjectiveAndStable()
    {
        var a = PrebuildCodeGenerator.ResourceName("Ns", new LoadedDataSet("Posts.Tags", typeof(string), "x"));
        var b = PrebuildCodeGenerator.ResourceName("Ns", new LoadedDataSet("Posts_Tags", typeof(string), "x"));
        var c = PrebuildCodeGenerator.ResourceName("Ns", new LoadedDataSet("posts_tags", typeof(string), "x"));
        Assert.Equal(3, new HashSet<string>([a, b, c], StringComparer.OrdinalIgnoreCase).Count);
        Assert.Equal(a, PrebuildCodeGenerator.ResourceName("Ns", new LoadedDataSet("Posts.Tags", typeof(string), "x")));
        Assert.StartsWith("Bevel.Data.Ns.Posts_Tags.", a);
    }

    [Fact]
    public void CollidingResourceNames_ReportBevel095()
    {
        var d = Assert.Single(
            PrebuildCodeGenerator.CheckResourceNames([("A", "Bevel.Data.X.json"), ("B", "bevel.data.x.JSON")]));
        Assert.Equal("BEVEL095", d.Id);
        Assert.Contains("'A'", d.Message);
        Assert.Contains("'B'", d.Message);
    }

    [Fact]
    public async Task RemovingAllDatasets_RemovesSnapshotsAndGeneratedFiles()
    {
        await File.WriteAllTextAsync(Path.Combine(_dir, "Content", "posts.json"), Posts("x"), Ct);
        await RunAsync();
        Assert.Single(Directory.GetFiles(DataDir, "*.json"));

        var result = await RunAsync(withSource: false);
        Assert.False(result.Regenerated);
        Assert.False(File.Exists(Gen));
        Assert.False(File.Exists(Path.Combine(Obj, "BevelStats.g.cs")));
        Assert.False(Directory.Exists(DataDir));
    }
}
