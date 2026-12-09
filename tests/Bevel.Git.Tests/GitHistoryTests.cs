using Microsoft.Extensions.Options;

namespace Bevel.Git.Tests;

public sealed class GitHistoryTests : IDisposable
{
    private const string T1 = "2020-01-01T00:00:00+00:00";
    private const string T2 = "2021-02-03T04:05:06+00:00";
    private const string T3 = "2022-03-04T05:06:07+00:00";

    private readonly List<IDisposable> _cleanup = [];

    public void Dispose()
    {
        foreach (var d in _cleanup) d.Dispose();
    }

    private TestRepo NewRepo(bool init = true)
    {
        TestRepo.RequireGit();
        var r = new TestRepo(init);
        _cleanup.Add(r);
        return r;
    }

    private static (GitHistory Git, BevelLoadContext Ctx) Make(string content, Action<BevelGitOptions>? configure = null)
    {
        var o = new BevelGitOptions();
        configure?.Invoke(o);
        var ctx = new BevelLoadContext(content);
        return (new GitHistory(ctx, Options.Create(o)), ctx);
    }

    private static void Set(BevelLoadContext ctx, string dir)
    {
        ctx.SetCurrentDataset(new BevelDatasetInfo("d", dir, dir));
    }

    private TestRepo Basic()
    {
        var r = NewRepo();
        r.Write("site/Data/a.md", "1");
        r.Write("README.md", "r");
        r.Commit("one", T1);
        r.Write("site/Data/a.md", "2");
        r.Commit("two", T2, "Bob", "bob@example.com");
        return r;
    }

    [Fact]
    public void Find_Dates_ForRepoContentAndAbsoluteForms()
    {
        var r = Basic();
        var (git, _) = Make(Path.Combine(r.Root, "site"));
        var created = DateTimeOffset.Parse(T1);
        var modified = DateTimeOffset.Parse(T2);
        foreach (var p in new[] { "@/site/Data/a.md", "Data/a.md", r.Path_("site/Data/a.md") })
        {
            var f = git.Find(p);
            Assert.NotNull(f);
            Assert.Equal(created, f.Created);
            Assert.Equal(modified, f.LastModified);
            Assert.Equal(r.Git("rev-parse", "HEAD").Trim(), f.LastCommitSha);
            Assert.Empty(f.Contributors);
        }

        Assert.True(git.IsAvailable);
    }

    [Fact]
    public void Find_Unknown_ReturnsNull()
    {
        var r = Basic();
        File.WriteAllText(r.Path_("site/new.md"), "x"); // untracked
        var (git, _) = Make(Path.Combine(r.Root, "site"));
        Assert.Null(git.Find("new.md"));
        Assert.Null(git.Find("missing.md"));
        Assert.Null(git.Find(""));
        Assert.Null(git.Find(Path.Combine(Path.GetTempPath(), "outside-repo.md")));
    }

    [Fact]
    public void NoContributorsRequest_NoAuthorFieldsInLog()
    {
        var r = Basic();
        var (git, _) = Make(r.Root);
        git.Find("@/site/Data/a.md");
        var run = Assert.Single(git.LogRuns);
        var joined = string.Join(' ', run);
        Assert.DoesNotContain("%aN", joined);
        Assert.DoesNotContain("%aE", joined);
        Assert.DoesNotContain("trailers", joined);
    }

    [Fact]
    public void Contributors_OrderedWithCoAuthorAndMailmap_NoExtraRuns()
    {
        var r = NewRepo();
        r.Write("a.md", "1");
        r.Commit("one", T1, "Ann", "ann@example.com");
        r.Write("a.md", "2");
        r.Commit("two", T2, "A. Smith", "ann.old@example.com");
        r.Write("a.md", "3");
        r.Commit("three\n\nCo-authored-by: Cy <cy@example.com>\nCo-authored-by: bogus", T3, "Bob", "bob@example.com");
        r.Write(".mailmap", "Ann Smith <ann@example.com> <ann.old@example.com>\n");
        r.Commit("mailmap", "2022-04-01T00:00:00+00:00", "Dee", "dee@example.com");

        var (git, _) = Make(r.Root);
        git.Request(GitFields.Contributors);
        var f = git.Find("a.md");
        Assert.NotNull(f);
        Assert.Equal(1, git.LogRunCount);
        Assert.Equal(
            [new GitContributor("Ann Smith", "ann@example.com", 2), new GitContributor("Bob", "bob@example.com", 1),
                new GitContributor("Cy", "cy@example.com", 1)],
            f.Contributors);
        var joined = string.Join(' ', git.LogRuns[0]);
        Assert.Contains("%aN", joined);
        Assert.Contains("trailers", joined);
    }

    [Fact]
    public void LateContributorsRequest_RerunsFolderOnce()
    {
        var r = Basic();
        var (git, _) = Make(r.Root);
        Assert.Empty(git.Find("@/site/Data/a.md")!.Contributors);
        Assert.Equal(1, git.LogRunCount);
        var f = git.Find("@/site/Data/a.md", GitFields.Contributors)!;
        Assert.Equal(2, git.LogRunCount);
        Assert.Equal(["Ann", "Bob"], f.Contributors.Select(c => c.Name).Order().ToArray());
        git.Find("@/site/Data/a.md", GitFields.Contributors);
        git.Find("@/site/Data/a.md");
        Assert.Equal(2, git.LogRunCount);
    }

    [Fact]
    public void Inputs_IncludeHeadLogsAndPackedRefs()
    {
        var r = Basic();
        var (git, ctx) = Make(r.Root);
        git.Find("README.md");
        Assert.Contains(ctx.InputFiles, f => f.EndsWith(Path.Combine(".git", "HEAD")));
        Assert.Contains(ctx.InputFiles, f => f.EndsWith(Path.Combine(".git", "logs", "HEAD")));
    }

    [Fact]
    public void Worktree_ResolvesGitDirAndCommonDir()
    {
        var r = Basic();
        var wt = Path.Combine(r.Root + "-wt");
        r.Git("worktree", "add", "-q", "-b", "wtb", wt);
        _cleanup.Add(new Cleanup(() => Directory.Delete(wt, true)));
        var (git, ctx) = Make(wt);
        var f = git.Find("README.md");
        Assert.NotNull(f);
        var realRoot = r.Git("rev-parse", "--show-toplevel").Trim(); // git prints real paths (macOS /private/var)
        var worktreeGitDir = Path.Combine(realRoot, ".git", "worktrees");
        Assert.Contains(ctx.InputFiles, p => p.StartsWith(worktreeGitDir) && p.EndsWith("HEAD") && !p.EndsWith(Path.Combine("logs", "HEAD")));
        Assert.Contains(ctx.InputFiles, p => p.StartsWith(worktreeGitDir) && p.EndsWith(Path.Combine("logs", "HEAD")));
        Assert.Contains(ctx.InputFiles, p => p == Path.Combine(realRoot, ".git", "packed-refs"));
    }

    private sealed class Cleanup(Action a) : IDisposable
    {
        public void Dispose()
        {
            try { a(); }
            catch (Exception) { /* best effort */ }
        }
    }

    [Fact]
    public void ShallowClone_ReportsBevel138_UnlessSilenced()
    {
        var r = Basic();
        var clone = Path.Combine(r.Root + "-clone");
        TestRepo.Run(Path.GetTempPath(), null, "clone", "-q", "--depth", "1", "file://" + r.Root, clone);
        _cleanup.Add(new Cleanup(() => Directory.Delete(clone, true)));
        var (git, ctx) = Make(clone);
        Assert.NotNull(git.Find("README.md"));
        git.Find("site/Data/a.md");
        var w = Assert.Single(ctx.ReportedDiagnostics);
        Assert.Equal("BEVEL138", w.Code);

        var (git2, ctx2) = Make(clone, o => o.WarnOnShallowClone = false);
        Assert.NotNull(git2.Find("README.md"));
        Assert.Empty(ctx2.ReportedDiagnostics);
    }

    [Fact]
    public void DefaultScope_OneRunPerFolder_WithPathspec_AndNoRerunInLoadedFolder()
    {
        var r = NewRepo();
        r.Write("one/a.md", "1");
        r.Write("two/b.md", "2");
        r.Write("two/sub/c.md", "3");
        r.Write("README.md", "r");
        r.Commit("c", T1);
        var (git, ctx) = Make(r.Root);

        Set(ctx, r.Path_("one"));
        Assert.NotNull(git.Find("a.md"));
        Set(ctx, r.Path_("two"));
        Assert.NotNull(git.Find("b.md"));
        Assert.NotNull(git.Find("sub/c.md"));
        Assert.NotNull(git.Find("b.md"));
        Assert.Equal(2, git.LogRunCount);
        Assert.Contains(":(literal)one", git.LogRuns[0]);
        Assert.Contains(":(literal)two", git.LogRuns[1]);
        Assert.Equal("--", git.LogRuns[0][^2]);

        // Outside the loaded folders: found by extending the scope, never null.
        Assert.NotNull(git.Find("@/README.md"));
        Assert.Equal(3, git.LogRunCount);
        Assert.Contains(":(literal)README.md", git.LogRuns[2]);
    }

    [Fact]
    public void Paths_PreSeededIntoFirstRun()
    {
        var r = NewRepo();
        r.Write("one/a.md", "1");
        r.Write("two/b.md", "2");
        r.Commit("c", T1);
        var (git, _) = Make(r.Root, o => o.Paths.Add("@/two"));
        Assert.NotNull(git.Find("@/one/a.md"));
        Assert.NotNull(git.Find("@/two/b.md"));
        Assert.Equal(1, git.LogRunCount);
    }

    [Fact]
    public void RepositoryScope_OneRunNoPathspec()
    {
        var r = NewRepo();
        r.Write("one/a.md", "1");
        r.Write("two/b.md", "2");
        r.Commit("c", T1);
        var (git, _) = Make(r.Root, o => o.PathScope = GitPathScope.Repository);
        Assert.NotNull(git.Find("@/one/a.md"));
        Assert.NotNull(git.Find("@/two/b.md"));
        Assert.Equal(1, git.LogRunCount);
        Assert.Equal("--", git.LogRuns[0][^1]);
    }

    [Fact]
    public void MaxScopeRuns_SwitchesToSingleRepoWideRun()
    {
        var r = NewRepo();
        for (var i = 0; i < 6; i++) r.Write($"d{i}/f.md", "x");
        r.Commit("c", T1);
        var (git, _) = Make(r.Root, o => o.MaxScopeRuns = 2);
        for (var i = 0; i < 6; i++) Assert.NotNull(git.Find($"@/d{i}/f.md"));
        Assert.Equal(3, git.LogRunCount);
        Assert.Equal("--", git.LogRuns[2][^1]);
    }

    [Fact]
    public void LateContributorsRefresh_DoesNotConsumeScopeCap()
    {
        var r = NewRepo();
        for (var i = 0; i < 3; i++) r.Write($"d{i}/f.md", "x");
        r.Commit("c", T1);
        var (git, _) = Make(r.Root, o => o.MaxScopeRuns = 2);
        Assert.NotNull(git.Find("@/d0/f.md"));
        Assert.NotNull(git.Find("@/d1/f.md"));
        Assert.Equal(2, git.LogRunCount);
        git.Request(GitFields.Contributors);
        Assert.NotNull(git.Find("@/d0/f.md", GitFields.Contributors)); // refresh, not a new folder
        Assert.Equal(3, git.LogRunCount);
        Assert.NotEqual("--", git.LogRuns[2][^1]);
        Assert.NotNull(git.Find("@/d2/f.md")); // third distinct folder -> repo-wide
        Assert.Equal(4, git.LogRunCount);
        Assert.Equal("--", git.LogRuns[3][^1]);
    }

    [Fact]
    public void CoAuthorTrailer_AppliesMailmap_AndMergesWithAuthor()
    {
        var r = NewRepo();
        r.Write(".mailmap", "Ann Smith <ann@example.com> <alias@example.com>\n");
        r.Write("a.md", "1");
        r.Commit("one", T1, "Ann Real", "ann@example.com");
        r.Write("a.md", "2");
        r.Commit("two\n\nCo-authored-by: Alias <alias@example.com>", T2, "Bob", "bob@example.com");
        var (git, _) = Make(r.Root);
        git.Request(GitFields.Contributors);
        var f = git.Find("a.md");
        Assert.NotNull(f);
        Assert.Equal(
            [new GitContributor("Ann Smith", "ann@example.com", 2), new GitContributor("Bob", "bob@example.com", 1)],
            f.Contributors);
    }

    [Theory]
    [InlineData("exit 1")]
    [InlineData("echo 'garbage line one'; echo 'two'; echo 'three'")]
    [InlineData("exit 0")]
    public void CheckMailmapFailure_OmitsCoAuthors_Bevel139Once(string body)
    {
        if (OperatingSystem.IsWindows()) Assert.Skip("uses a POSIX shell wrapper");
        var r = NewRepo();
        r.Write("a.md", "1");
        r.Commit("one\n\nCo-authored-by: Cy <cy@example.com>", T1, "Ann", "ann@example.com");
        var wrap = r.Path_("git-wrap.sh");
        File.WriteAllText(wrap,
            $"#!/bin/sh\nif [ \"$1\" = check-mailmap ]; then cat >/dev/null; {body}; fi\nexec git \"$@\"\n");
        if (!OperatingSystem.IsWindows())
            File.SetUnixFileMode(wrap, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        var (git, ctx) = Make(r.Root, o => o.GitExecutable = wrap);
        git.Request(GitFields.Contributors);
        var f = git.Find("a.md");
        Assert.NotNull(f);
        Assert.Equal([new GitContributor("Ann", "ann@example.com", 1)], f.Contributors);
        Assert.Single(ctx.ReportedDiagnostics);
        Assert.Contains("co-authors were omitted", ctx.ReportedDiagnostics[0].ToString());
    }

    [Fact]
    public void FailedRun_NotRetried_Bevel139Once()
    {
        var r = Basic();
        var (git, ctx) = Make(r.Root, o => o.MaxOutputBytes = 8);
        Assert.Null(git.Find("@/site/Data/a.md"));
        Assert.Null(git.Find("@/site/Data/a.md"));
        git.Find("@/README.md");
        var logRuns = git.LogRunCount;
        git.Find("@/README.md");
        Assert.Equal(logRuns, git.LogRunCount);
        var w = Assert.Single(ctx.ReportedDiagnostics, d => d.Code == "BEVEL139");
        Assert.Equal(BevelSeverity.Warning, w.Severity);
        Assert.Equal(2, git.LogRunCount);
    }

    [Fact]
    public void NotARepo_LogsNoWarning()
    {
        TestRepo.RequireGit();
        var r = NewRepo(init: false);
        r.Write("a.md", "x");
        var (git, ctx) = Make(r.Root);
        Assert.Null(git.Find("a.md"));
        Assert.False(git.IsAvailable);
        Assert.Empty(ctx.ReportedDiagnostics);
        Assert.Contains(ctx.Diagnostics, d => d.Contains("not a git repository"));
    }

    [Fact]
    public void MissingGit_LogsNoWarning()
    {
        var dir = Path.Combine(Path.GetTempPath(), "bevel-git-nogit-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var (git, ctx) = Make(dir, o => o.GitExecutable = "bevel-no-such-git");
            Assert.Null(git.Find("a.md"));
            Assert.Empty(ctx.ReportedDiagnostics);
            Assert.Contains(ctx.Diagnostics, d => d.Contains("git not installed"));
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }

    [Fact]
    public void Disabled_RunsNoGit()
    {
        var r = Basic();
        var (git, ctx) = Make(r.Root, o => o.Enabled = false);
        Assert.Null(git.Find("@/README.md"));
        Assert.False(git.IsAvailable);
        Assert.Equal(0, git.LogRunCount);
        Assert.Empty(ctx.InputFiles);
    }

    [Fact]
    public void FileTimeFallback_UsesMtime_ForUncommittedAndNonRepo()
    {
        var r = Basic();
        File.WriteAllText(r.Path_("new.md"), "x");
        var mtime = new DateTimeOffset(File.GetLastWriteTimeUtc(r.Path_("new.md")), TimeSpan.Zero);
        var (git, _) = Make(r.Root, o => o.Fallback = GitFallback.FileTime);
        var f = git.Find("new.md")!;
        Assert.Equal(mtime, f.Created);
        Assert.Equal(mtime, f.LastModified);
        Assert.Null(f.LastCommitSha);
        Assert.Empty(f.Contributors);
        Assert.Null(git.Find("missing.md"));
    }

    [Fact]
    public void Rename_KeepsOriginalCreated_AndContributors()
    {
        var r = NewRepo();
        r.Write("d/old.md", "content that is long enough to be detected as a rename");
        r.Commit("add", T1, "Ann", "ann@example.com");
        r.Git("mv", "d/old.md", "d/new.md");
        r.Commit("rename", T2, "Bob", "bob@example.com");
        var (git, _) = Make(r.Root);
        git.Request(GitFields.Contributors);
        var f = git.Find("@/d/new.md")!;
        Assert.Equal(DateTimeOffset.Parse(T1), f.Created);
        Assert.Equal(DateTimeOffset.Parse(T2), f.LastModified);
        Assert.Equal(["Ann", "Bob"], f.Contributors.Select(c => c.Name).Order().ToArray());
        Assert.Null(git.Find("@/d/old.md"));
    }

    [Fact]
    public void RenameFromOutsideScope_RestartsCreated()
    {
        var r = NewRepo();
        r.Write("out/x.md", "content that is long enough to be detected as a rename");
        r.Commit("add", T1);
        Directory.CreateDirectory(r.Path_("in"));
        r.Git("mv", "out/x.md", "in/x.md");
        r.Commit("move", T2);
        var (git, ctx) = Make(r.Root);
        Set(ctx, r.Path_("in"));
        var f = git.Find("x.md")!;
        Assert.Equal(DateTimeOffset.Parse(T2), f.Created);
    }

    [Fact]
    public void SpecialFileNames_RoundTrip()
    {
        var r = NewRepo();
        var names = new List<string> { "café.md", "文档.md", "with space.md", "q'uote.md" };
        if (!OperatingSystem.IsWindows()) names.Add("tab\there.md");
        foreach (var n in names) r.Write("d/" + n, "x");
        r.Commit("c", T1);
        var (git, _) = Make(r.Root);
        foreach (var n in names) Assert.True(git.Find("@/d/" + n) is not null, n);
    }

    [Fact]
    public void EmptyRepo_NoWarning()
    {
        var r = NewRepo();
        r.Write("a.md", "x");
        var (git, ctx) = Make(r.Root);
        Assert.Null(git.Find("a.md"));
        Assert.Empty(ctx.ReportedDiagnostics);
    }

    [Fact]
    public void ConcurrentFinds_RunLogOnce()
    {
        var r = Basic();
        var (git, _) = Make(r.Root);
        Parallel.For(0, 32, _ => Assert.NotNull(git.Find("@/site/Data/a.md")));
        Assert.Equal(1, git.LogRunCount);
    }
}
