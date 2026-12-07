using Bevel.Prebuild;
using Xunit;

namespace Bevel.Tests;

public sealed class PrebuildIncrementalTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), $"bevel-incr-{Guid.NewGuid():N}");
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        if (Directory.Exists(_dir)) Directory.Delete(_dir, true);
    }

    private async Task WriteAsync(string rel, string text)
    {
        var p = Path.Combine(_dir, rel);
        Directory.CreateDirectory(Path.GetDirectoryName(p)!);
        await File.WriteAllTextAsync(p, text, Ct);
    }

    private PrebuildOptions Options(string source, bool force = false, string? environment = null)
    {
        return new PrebuildOptions
        {
            ProjectDirectory = _dir,
            OutputDirectory = Path.Combine(_dir, "obj", "Bevel"),
            RootNamespace = "Inc",
            SourceFiles = [Path.Combine(_dir, source)],
            InputsFile = Path.Combine(_dir, "obj", "Bevel", "bevel-inputs.txt"),
            Force = force,
            EnvironmentName = environment
        };
    }

    private const string Code = """
                                namespace Inc;
                                [DataSource("Posts", "./posts/*.json")]
                                public sealed record Post(string Title);
                                """;

    [Fact]
    public async Task WritesInputsFile_WithFilesAndWildcardDirectories()
    {
        await WriteAsync("Data/Post.cs", Code);
        await WriteAsync("Data/posts/b.json", """{"title":"B"}""");
        await WriteAsync("Data/posts/a.json", """{"title":"A"}""");

        var opts = Options("Data/Post.cs");
        await PrebuildEngine.RunAsync(opts, Ct);

        var lines = await File.ReadAllLinesAsync(opts.InputsFile!, Ct);
        var dir = Path.Combine(_dir, "Data", "posts");
        Assert.Contains(Path.Combine(dir, "a.json"), lines);
        Assert.Contains(Path.Combine(dir, "b.json"), lines);
        Assert.Contains(dir + Path.DirectorySeparatorChar, lines);
        Assert.All(lines, l => Assert.True(Path.IsPathRooted(l)));
        Assert.Equal(lines.Distinct().Count(), lines.Length);
        Assert.Equal(lines.Order(StringComparer.Ordinal), lines);
        Assert.Empty(Directory.GetFiles(Path.GetDirectoryName(opts.InputsFile!)!, "*.tmp"));
    }

    [Fact]
    public async Task GeneratedCode_RecordsResolvedBuildEnvironment()
    {
        await WriteAsync("Data/Post.cs", Code);
        await WriteAsync("Data/posts/a.json", """{"title":"A"}""");

        var opts = Options("Data/Post.cs", environment: "Staging");
        var result = await PrebuildEngine.RunAsync(opts, Ct);

        var expected = BevelBuildHost.ResolveEnvironmentName("Staging");
        var code = await SnapshotCompileHarness.ReadGeneratedAsync(result.GeneratedFilePath, Ct);
        Assert.Contains($"Environment = \"{expected}\"", code);
    }

    [Fact]
    public void ResolveEnvironmentName_UsesFallbackOnlyWhenEnvironmentVariablesAreUnset()
    {
        var env = Environment.GetEnvironmentVariable("ASPNETCORE_ENVIRONMENT")
                  ?? Environment.GetEnvironmentVariable("DOTNET_ENVIRONMENT");
        Assert.Equal(string.IsNullOrWhiteSpace(env) ? "Staging" : env,
            BevelBuildHost.ResolveEnvironmentName("Staging"));
        if (string.IsNullOrWhiteSpace(env))
            Assert.Equal("Production", BevelBuildHost.ResolveEnvironmentName(null));
    }

    [Fact]
    public async Task RecursiveWildcardRoot_OutsideData_IsRecordedWithRecursiveMarker()
    {
        await WriteAsync("Data/Post.cs", Code.Replace("./posts/*.json", "../content/**/*.json"));
        await WriteAsync("content/a.json", """{"title":"A"}""");
        await WriteAsync("content/deep/b.json", """{"title":"B"}""");

        var opts = Options("Data/Post.cs");
        await PrebuildEngine.RunAsync(opts, Ct);

        var lines = await File.ReadAllLinesAsync(opts.InputsFile!, Ct);
        var root = Path.Combine(_dir, "content") + Path.DirectorySeparatorChar;
        Assert.Contains(root + "#recursive", lines);
        Assert.Contains(Path.Combine(_dir, "content", "deep") + Path.DirectorySeparatorChar, lines);
        Assert.Contains(Path.Combine(_dir, "content", "deep", "b.json"), lines);
    }

    [Fact]
    public async Task MissingFileInMissingDirectory_RecordsTopmostMissingAncestor()
    {
        Directory.CreateDirectory(Path.Combine(_dir, "exists"));
        var ctx = new BevelLoadContext(_dir);
        Assert.False(ctx.FileExists("exists/new/sub/file.cs"));

        var missing = Path.Combine(_dir, "exists", "new");
        Assert.Contains(missing, ctx.MissingInputs);

        var manifest = Path.Combine(_dir, "obj", "inputs.txt");
        await PrebuildEngine.WriteInputsFileAsync(manifest, ctx, Ct);
        Assert.Contains(missing + "#missing", await File.ReadAllLinesAsync(manifest, Ct));

        // Once the ancestor exists it is no longer recorded as missing.
        Directory.CreateDirectory(missing);
        await PrebuildEngine.WriteInputsFileAsync(manifest, ctx, Ct);
        Assert.DoesNotContain(missing + "#missing", await File.ReadAllLinesAsync(manifest, Ct));
    }

    [Fact]
    public async Task UnchangedContent_KeepsGeneratedFileTimestamp()
    {
        await WriteAsync("Data/Post.cs", Code);
        await WriteAsync("Data/posts/a.json", """{"title":"A"}""");
        var opts = Options("Data/Post.cs");
        var first = await PrebuildEngine.RunAsync(opts, Ct);
        Assert.True(first.Regenerated);

        var old = DateTime.UtcNow.AddHours(-1);
        File.SetLastWriteTimeUtc(first.GeneratedFilePath, old);
        var second = await PrebuildEngine.RunAsync(opts, Ct);

        Assert.False(second.Regenerated);
        Assert.Equal(old, File.GetLastWriteTimeUtc(first.GeneratedFilePath)); // the MSBuild stamp records the run, not this file
    }

    [Fact]
    public async Task FailedRun_RemovesStaleInputsFile()
    {
        await WriteAsync("Data/Post.cs", Code);
        await WriteAsync("Data/posts/a.json", """{"title":"A"}""");
        var opts = Options("Data/Post.cs");
        await PrebuildEngine.RunAsync(opts, Ct);
        Assert.True(File.Exists(opts.InputsFile));

        await WriteAsync("Data/Post.cs", "namespace Inc; this is not C#");
        await Assert.ThrowsAnyAsync<Exception>(() => PrebuildEngine.RunAsync(opts, Ct));

        Assert.False(File.Exists(opts.InputsFile));
    }
}
