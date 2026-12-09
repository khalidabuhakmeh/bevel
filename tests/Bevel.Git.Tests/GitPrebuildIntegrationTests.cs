using System.Collections;
using Bevel.Prebuild;
using Bevel.Tests;

namespace Bevel.Git.Tests;

/// <summary>Bevel.Git through the real prebuild host: compile Data/, ALC load, DI, process, snapshot, inputs file.</summary>
public sealed class GitPrebuildIntegrationTests : IDisposable
{
    private const string T1 = "2020-01-01T00:00:00+00:00";
    private const string T2 = "2021-02-03T04:05:06+00:00";
    private const string T3 = "2022-03-04T05:06:07+00:00";

    private readonly TestRepo _repo;
    private string Site => _repo.Path_("site");
    private string LogFile => _repo.Path_("git-calls.log");
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public GitPrebuildIntegrationTests()
    {
        TestRepo.RequireGit();
        if (OperatingSystem.IsWindows()) Assert.Skip("uses a POSIX shell wrapper to count git runs");
        _repo = new TestRepo();
    }

    public void Dispose()
    {
        _repo?.Dispose();
    }

    private const string Models = """
        using Bevel.Git;
        namespace Gi;

        [DataSource("Posts", "Content/posts")]
        [Process<GitMetadata<Post>>]
        public sealed record Post(
            string Slug,
            string SourcePath,
            [GitCreated] DateTimeOffset? Published,
            [GitLastModified] DateTimeOffset? Modified,
            [GitContributors] IReadOnlyList<GitContributor>? Who);

        [DataSource("Items", "Content/items/*.json")]
        [Process<GitMetadata<Item>>]
        public sealed record Item(
            string Name,
            string SourcePath,
            [GitCreated] DateTimeOffset? Created,
            [GitCommit] string? Sha,
            [GitContributors] IReadOnlyList<GitContributor>? Who);
        """;

    private string Startup(string options) => $$"""
        using Microsoft.Extensions.Configuration;
        using Microsoft.Extensions.DependencyInjection;
        using Bevel.Git;
        namespace Gi;
        public sealed class Startup : IBevelDataStartup
        {
            public void ConfigureServices(IServiceCollection s, IConfiguration c) =>
                s.AddBevelGit(o => { o.GitExecutable = "{{_repo.Path_("git-wrap.sh")}}"; {{options}} });
        }
        """;

    private string _firstSha = "";

    private void Seed()
    {
        File.WriteAllText(_repo.Path_("git-wrap.sh"), $"#!/bin/sh\necho \"$@\" >> \"{LogFile}\"\nexec git \"$@\"\n");
        if (!OperatingSystem.IsWindows())
            File.SetUnixFileMode(_repo.Path_("git-wrap.sh"), UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        _repo.Write("site/Content/posts/a.md", "---\ntitle: A\n---\nhello\n");
        _repo.Write("site/Content/items/x.json", """{"name":"x"}""");
        _repo.Write("site/Content/items/y.json", """{"name":"y","who":[{"name":"Zed","email":"","commits":2}]}""");
        _firstSha = _repo.Commit("one", T1, "Ann", "ann@example.com");
        _repo.Write("site/Content/posts/a.md", "---\ntitle: A\n---\nhello again\n");
        _repo.Commit("two", T2, "Bob", "bob@example.com");
    }

    private async Task<(PrebuildResult Result, string Inputs)> BuildAsync(string options = "", bool force = false)
    {
        Directory.CreateDirectory(Path.Combine(Site, "Data"));
        var files = new[] { ("Models.cs", Models), ("Startup.cs", Startup(options)) }.Select(f =>
        {
            var p = Path.Combine(Site, "Data", f.Item1);
            File.WriteAllText(p, f.Item2);
            return p;
        }).ToArray();
        var refs = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!)
            .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries).ToList();
        Assert.Contains(refs, r => Path.GetFileName(r) == "Bevel.Git.dll");
        var inputs = Path.Combine(Site, "obj", "Bevel", "bevel-inputs.txt");
        var result = await PrebuildEngine.RunAsync(new PrebuildOptions
        {
            ProjectDirectory = Site,
            OutputDirectory = Path.Combine(Site, "obj", "Bevel"),
            RootNamespace = "Gi",
            SourceFiles = files,
            ReferencePaths = refs,
            InputsFile = inputs,
            Force = force
        }, Ct);
        return (result, inputs);
    }

    private async Task<object> LoadAsync(PrebuildResult result)
    {
        var code = await SnapshotCompileHarness.ReadGeneratedAsync(result.GeneratedFilePath, Ct);
        var asm = SnapshotCompileHarness.CompileAndLoad(Models, code);
        return Activator.CreateInstance(asm.GetType("Gi.SiteData")!)!;
    }

    private static List<object> Items(object data, string name) =>
        ((IEnumerable)data.GetType().GetProperty(name)!.GetValue(data)!).Cast<object>().ToList();

    private static object? Get(object o, string name) => o.GetType().GetProperty(name)!.GetValue(o);

    private int GitLogRuns() =>
        File.Exists(LogFile)
            ? File.ReadAllLines(LogFile).Count(l => l.Split(' ').Contains("log"))
            : 0;

    [Fact]
    public async Task MarkdownAndFileGlob_GetDatesAndContributors_ViaAttributeOnly()
    {
        Seed();
        var (result, _) = await BuildAsync();
        var data = await LoadAsync(result);

        var post = Assert.Single(Items(data, "Posts"));
        Assert.Equal(DateTimeOffset.Parse(T1), (DateTimeOffset)Get(post, "Published")!);
        Assert.Equal(DateTimeOffset.Parse(T2), (DateTimeOffset)Get(post, "Modified")!);
        var who = ((IEnumerable)Get(post, "Who")!).Cast<GitContributor>().ToList();
        Assert.Equal(["Ann", "Bob"], who.Select(static w => w.Name).Order().ToArray());

        var items = Items(data, "Items").ToDictionary(i => (string)Get(i, "SourcePath")!);
        var x = items["x.json"];
        Assert.Equal(DateTimeOffset.Parse(T1), (DateTimeOffset)Get(x, "Created")!);
        Assert.Equal(_firstSha, (string)Get(x, "Sha")!); // newest commit touching x.json is the first one
        Assert.Equal("Ann", ((IEnumerable)Get(x, "Who")!).Cast<GitContributor>().Single().Name);
    }

    [Fact]
    public async Task Snapshot_RoundTrips_ContributorsIncludingEmptyEmail()
    {
        Seed();
        var (result, _) = await BuildAsync();
        var data = await LoadAsync(result);
        var y = Items(data, "Items").Single(i => (string)Get(i, "SourcePath")! == "y.json");
        // front matter (the file's own list) wins over git; the entry with an empty email survives the snapshot
        var who = ((IEnumerable)Get(y, "Who")!).Cast<GitContributor>().ToList();
        Assert.Equal([new GitContributor("Zed", "", 2)], who);
    }

    [Fact]
    public async Task SiteData_HasNoGitDataset_And_InputsIncludeGitHead()
    {
        Seed();
        var (result, inputs) = await BuildAsync();
        var data = await LoadAsync(result);
        var props = data.GetType().GetProperties().Select(static p => p.Name).ToList();
        Assert.DoesNotContain(props, static n => n.Contains("Git", StringComparison.OrdinalIgnoreCase));
        Assert.Contains("Posts", props);
        Assert.Contains("Items", props);

        var lines = await File.ReadAllLinesAsync(inputs, Ct);
        var gitDir = Path.Combine(_repo.Root, ".git");
        Assert.Contains(Path.Combine(gitDir, "HEAD"), lines);
        Assert.Contains(Path.Combine(gitDir, "logs", "HEAD"), lines);
    }

    [Fact]
    public async Task NewCommit_MakesTrackedInputsNewerThanTheBuild()
    {
        Seed();
        var (result, inputs) = await BuildAsync();
        var tracked = (await File.ReadAllLinesAsync(inputs, Ct))
            .Where(static l => Path.GetFileName(l) == "HEAD" || l.EndsWith(Path.Combine("logs", "HEAD"), StringComparison.Ordinal))
            .ToList();
        Assert.Equal(2, tracked.Count);

        // The targets rerun prebuild when a tracked input is newer than the last build; a commit touches both files.
        var built = tracked.ToDictionary(static f => f, static f => File.GetLastWriteTimeUtc(f));
        Assert.All(built, kv => Assert.True(kv.Value <= File.GetLastWriteTimeUtc(result.GeneratedFilePath) + TimeSpan.FromSeconds(5)));
        await Task.Delay(1100, Ct);
        var stamp = DateTime.UtcNow; // stands in for the build stamp written after the first build
        await Task.Delay(1100, Ct);
        _repo.Commit("empty", T3, allowEmpty: true);
        // .git/HEAD only holds "ref: refs/heads/main" and is not rewritten by a commit; logs/HEAD (the reflog) is.
        var reflog = tracked.Single(static f => f.EndsWith(Path.Combine("logs", "HEAD"), StringComparison.Ordinal));
        Assert.True(File.GetLastWriteTimeUtc(reflog) > stamp, "logs/HEAD was not touched by the commit");
    }

    [Fact]
    public async Task GitLog_RunsOncePerDatasetFolder_AndOnceForRepositoryScope()
    {
        Seed();
        await BuildAsync();
        Assert.Equal(2, GitLogRuns()); // Content/posts and Content/items

        File.Delete(LogFile);
        await BuildAsync("o.PathScope = PathScopeRepo;".Replace("PathScopeRepo", "GitPathScope.Repository"), force: true);
        Assert.Equal(1, GitLogRuns());
    }

    [Fact]
    public async Task MissingAddBevelGit_FailsWithActionableMessage()
    {
        Seed();
        Directory.CreateDirectory(Path.Combine(Site, "Data"));
        var models = Path.Combine(Site, "Data", "Models.cs");
        File.WriteAllText(models, Models);
        var refs = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!)
            .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries).ToList();
        var ex = await Record.ExceptionAsync(() => PrebuildEngine.RunAsync(new PrebuildOptions
        {
            ProjectDirectory = Site,
            OutputDirectory = Path.Combine(Site, "obj", "Bevel"),
            RootNamespace = "Gi",
            SourceFiles = [models],
            ReferencePaths = refs
        }, Ct));
        Assert.NotNull(ex);
        Assert.Contains("AddBevelGit()", ex.ToString());
    }
}
