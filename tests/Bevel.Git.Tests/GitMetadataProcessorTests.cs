namespace Bevel.Git.Tests;

public sealed class GitMetadataProcessorTests
{
    private static readonly DateTimeOffset C = DateTimeOffset.Parse("2020-01-01T00:00:00+00:00");
    private static readonly DateTimeOffset M = DateTimeOffset.Parse("2021-02-03T04:05:06+00:00");
    private static readonly DateTimeOffset Mine = DateTimeOffset.Parse("1999-09-09T00:00:00+00:00");
    private static readonly GitContributor[] Who = [new("Ann", "ann@x.org", 3), new("Bob", "", 1)];

    private sealed class Fake(GitFileInfo? info) : IGitHistory
    {
        public List<GitFields> Requests { get; } = [];
        public int Finds { get; private set; }
        public bool IsAvailable => true;

        public GitFileInfo? Find(string path, GitFields fields = GitFields.Dates)
        {
            Finds++;
            return info;
        }

        public void Request(GitFields fields) => Requests.Add(fields);
    }

    private static GitFileInfo Info(string? sha = "abc123", params GitContributor[] who) =>
        new(C, M, sha, who);

    private static BevelLoadContext Ctx() => new(Path.GetTempPath());

    private static GitMetadata<T> Make<T>(IGitHistory git, BevelLoadContext? ctx = null) => new(git, ctx ?? Ctx());

    private static T Run<T>(GitMetadata<T> p, T item) => p.Process(item).Item;

    // ---- types ----
    public sealed record Rec(
        string SourcePath,
        [property: GitCreated] DateTimeOffset? Created = null,
        [property: GitLastModified] DateTimeOffset? Modified = null,
        [property: GitCommit] string? Sha = null,
        [property: GitContributors] IReadOnlyList<GitContributor>? Who = null);

    public sealed record PositionalRec(string SourcePath, [GitCreated] DateTimeOffset? Created, [GitLastModified(Overwrite = true)] DateTimeOffset? Modified);

    public sealed class Cls
    {
        public string SourcePath { get; set; } = "a.md";
        [GitCreated] public DateTimeOffset? Created { get; set; }
        [GitLastModified] public DateTimeOffset? Modified { get; set; }
        [GitContributors] public string[]? Names { get; set; }
    }

    public sealed record Unmarked(string SourcePath, DateTimeOffset? Created, DateTimeOffset? Modified, string? LastCommitSha,
        IReadOnlyList<GitContributor>? Contributors);

    public sealed record NothingMarked(string SourcePath, DateTimeOffset? Created);

    public sealed record NoSource([property: GitCreated] DateTimeOffset? Created);

    public sealed record BadType(string SourcePath, [property: GitContributors] List<int>? Who);

    public sealed record DatesOnly(string SourcePath, [property: GitCreated] DateTimeOffset? Created);

    [Fact]
    public void FillsNullMembers_Record()
    {
        var git = new Fake(Info("abc", Who));
        var r = Run(Make<Rec>(git), new Rec("a.md"));
        Assert.Equal(C, r.Created);
        Assert.Equal(M, r.Modified);
        Assert.Equal("abc", r.Sha);
        Assert.Equal(Who, r.Who);
    }

    [Fact]
    public void PositionalParameterMarkers_Work()
    {
        var git = new Fake(Info());
        var r = Run(Make<PositionalRec>(git), new PositionalRec("a.md", null, Mine));
        Assert.Equal(C, r.Created);
        Assert.Equal(M, r.Modified); // Overwrite
    }

    [Fact]
    public void FrontMatterWins_ByDefault_FillsPerField()
    {
        var git = new Fake(Info());
        var r = Run(Make<Rec>(git), new Rec("a.md", Modified: Mine, Who: [new("Me", "me@x", 9)]));
        Assert.Equal(C, r.Created);
        Assert.Equal(Mine, r.Modified);
        Assert.Single(r.Who!);
    }

    [Fact]
    public void Class_IsMutatedInPlace()
    {
        var git = new Fake(Info("s", Who));
        var item = new Cls();
        var r = Run(Make<Cls>(git), item);
        Assert.Same(item, r);
        Assert.Equal(C, r.Created);
        Assert.Equal(["Ann", "Bob"], r.Names!);
    }

    [Fact]
    public void UnmarkedMembers_AreNeverTouched()
    {
        var git = new Fake(Info("s", Who));
        var ctx = Ctx();
        var p = Make<Unmarked>(git, ctx);
        var item = new Unmarked("a.md", null, null, null, null);
        Assert.Same(item, Run(p, item));
        Assert.Contains(ctx.ReportedDiagnostics, d => d.Code == "BEVEL140");
    }

    [Fact]
    public void NoMarkedMembers_ReportsOnce_PerType()
    {
        var ctx = Ctx();
        var p = Make<NothingMarked>(new Fake(Info()), ctx);
        Run(p, new NothingMarked("a", null));
        Run(p, new NothingMarked("b", null));
        _ = Make<NothingMarked>(new Fake(Info()), ctx);
        var errors = ctx.ReportedDiagnostics.Where(d => d.Severity == BevelSeverity.Error).ToList();
        Assert.Single(errors);
        Assert.Equal("BEVEL140", errors[0].Code);
        Assert.Contains("no members are marked", errors[0].Message);
    }

    [Fact]
    public void MissingSourcePath_ReportsError()
    {
        var ctx = Ctx();
        var item = new NoSource(null);
        Assert.Same(item, Run(Make<NoSource>(new Fake(Info()), ctx), item));
        var e = Assert.Single(ctx.ReportedDiagnostics);
        Assert.Equal("BEVEL141", e.Code);
        Assert.Contains("SourcePath", e.Message);
    }

    [Fact]
    public void UnsupportedType_ReportsOnce()
    {
        var ctx = Ctx();
        var p = Make<BadType>(new Fake(Info()), ctx);
        Run(p, new BadType("a", null));
        Run(p, new BadType("b", null));
        var e = Assert.Single(ctx.ReportedDiagnostics);
        Assert.Contains("List<Int32>", e.Message);
        Assert.Contains("IReadOnlyList<GitContributor>", e.Message);
    }

    [Fact]
    public void Request_OnlyWhenContributorsMarked()
    {
        var a = new Fake(null);
        Make<Rec>(a);
        Assert.Equal([GitFields.Contributors], a.Requests);
        var b = new Fake(null);
        Make<DatesOnly>(b);
        Assert.Empty(b.Requests);
    }

    [Fact]
    public void MissingHistory_LeavesItemUnchanged_SameInstance()
    {
        var item = new Rec("a.md", Mine);
        Assert.Same(item, Run(Make<Rec>(new Fake(null)), item));
    }

    [Fact]
    public void NothingChanged_ReturnsSameInstance()
    {
        var git = new Fake(Info("abc", Who));
        var item = new Rec("a.md", C, M, "abc", Who);
        Assert.Same(item, Run(Make<Rec>(git), item));
    }

    [Fact]
    public void EmptySourcePath_ReturnsItemUnchanged()
    {
        var git = new Fake(Info());
        var item = new Rec("");
        Assert.Same(item, Run(Make<Rec>(git), item));
        Assert.Equal(0, git.Finds);
    }

    public sealed record Ow(string SourcePath, [property: GitCreated(Overwrite = true)] DateTimeOffset? Created,
        [property: GitLastModified(Overwrite = true)] DateTimeOffset? Modified, [property: GitCommit(Overwrite = true)] string? Sha,
        [property: GitContributors(Overwrite = true)] IReadOnlyList<GitContributor>? Who);

    [Fact]
    public void Overwrite_ReplacesFrontMatter()
    {
        var git = new Fake(Info("new", Who));
        var r = Run(Make<Ow>(git), new Ow("a", Mine, Mine, "old", [new("Me", "m", 1)]));
        Assert.Equal(C, r.Created);
        Assert.Equal(M, r.Modified);
        Assert.Equal("new", r.Sha);
        Assert.Equal(Who, r.Who);
    }

    [Fact]
    public void Overwrite_NoGitData_KeepsExisting()
    {
        var item = new Ow("a", Mine, Mine, "old", [new("Me", "m", 1)]);
        Assert.Same(item, Run(Make<Ow>(new Fake(null)), item));
    }

    [Fact]
    public void Overwrite_FileTimeFallback_ReplacesDates_KeepsShaAndContributors()
    {
        var git = new Fake(new GitFileInfo(C, M, null, []));
        var existing = new[] { new GitContributor("Me", "m", 1) };
        var r = Run(Make<Ow>(git), new Ow("a", Mine, Mine, "old", existing));
        Assert.Equal(C, r.Created);
        Assert.Equal(M, r.Modified);
        Assert.Equal("old", r.Sha);
        Assert.Equal(existing, r.Who);
    }

    [Fact]
    public void Overwrite_EmptyGitContributors_KeepsNonEmpty_NullGetsEmpty()
    {
        var git = new Fake(Info("s"));
        var kept = Run(Make<Ow>(git), new Ow("a", C, M, "s", [new("Me", "m", 1)]));
        Assert.Single(kept.Who!);
        var filled = Run(Make<Rec>(git), new Rec("a"));
        Assert.NotNull(filled.Who);
        Assert.Empty(filled.Who!);
    }

    // ---- Overwrite per member type ----
    public sealed record TDto(string SourcePath, [property: GitCreated(Overwrite = true)] DateTimeOffset Created);
    public sealed record TDtoKeep(string SourcePath, [property: GitCreated] DateTimeOffset Created);
    public sealed record TDt(string SourcePath, [property: GitCreated(Overwrite = true)] DateTime? Created);
    public sealed record TDtKeep(string SourcePath, [property: GitCreated] DateTime? Created);
    public sealed record TStr(string SourcePath, [property: GitCommit(Overwrite = true)] string? Sha);
    public sealed record TStrKeep(string SourcePath, [property: GitCommit] string? Sha);
    public sealed record TArr(string SourcePath, [property: GitContributors(Overwrite = true)] GitContributor[]? W);
    public sealed record TArrKeep(string SourcePath, [property: GitContributors] GitContributor[]? W);
    public sealed record TNames(string SourcePath, [property: GitContributors(Overwrite = true)] IReadOnlyList<string>? W);
    public sealed record TNamesKeep(string SourcePath, [property: GitContributors] IReadOnlyList<string>? W);
    public sealed record TStrArr(string SourcePath, [property: GitContributors(Overwrite = true)] string[]? W);
    public sealed record TStrArrKeep(string SourcePath, [property: GitContributors] string[]? W);

    [Fact]
    public void OverwriteTheory_EveryMemberType()
    {
        var git = new Fake(Info("g", Who));
        var old = Mine;
        Assert.Equal(C, Run(Make<TDto>(git), new TDto("a", old)).Created);
        Assert.Equal(old, Run(Make<TDtoKeep>(git), new TDtoKeep("a", old)).Created);
        Assert.Equal(C.UtcDateTime, Run(Make<TDt>(git), new TDt("a", old.UtcDateTime)).Created);
        Assert.Equal(old.UtcDateTime, Run(Make<TDtKeep>(git), new TDtKeep("a", old.UtcDateTime)).Created);
        Assert.Equal("g", Run(Make<TStr>(git), new TStr("a", "o")).Sha);
        Assert.Equal("o", Run(Make<TStrKeep>(git), new TStrKeep("a", "o")).Sha);
        GitContributor[] mine = [new("Me", "m", 1)];
        Assert.Equal(Who, Run(Make<TArr>(git), new TArr("a", mine)).W);
        Assert.Equal(mine, Run(Make<TArrKeep>(git), new TArrKeep("a", mine)).W);
        Assert.Equal(["Ann", "Bob"], Run(Make<TNames>(git), new TNames("a", ["Me"])).W);
        Assert.Equal(["Me"], Run(Make<TNamesKeep>(git), new TNamesKeep("a", ["Me"])).W);
        Assert.Equal(["Ann", "Bob"], Run(Make<TStrArr>(git), new TStrArr("a", ["Me"])).W!);
        Assert.Equal(["Me"], Run(Make<TStrArrKeep>(git), new TStrArrKeep("a", ["Me"])).W!);
    }

    [Fact]
    public void MissingService_ReportsActionableError_ViaServiceProvider()
    {
        var sp = Microsoft.Extensions.DependencyInjection.ServiceCollectionContainerBuilderExtensions.BuildServiceProvider(new Microsoft.Extensions.DependencyInjection.ServiceCollection());
        var ctx = Ctx();
        var p = new GitMetadata<Rec>(sp, ctx);
        var item = new Rec("a.md");
        Assert.Same(item, Run(p, item));
        Run(p, item);
        var e = Assert.Single(ctx.ReportedDiagnostics);
        Assert.Equal("BEVEL142", e.Code);
        Assert.Contains("AddBevelGit()", e.Message);
    }

    private sealed class ListOnly<T>(params T[] items) : IReadOnlyList<T>
    {
        public int Count => items.Length;
        public T this[int index] => items[index];
        public IEnumerator<T> GetEnumerator() => ((IEnumerable<T>)items).GetEnumerator();
        System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
    }

    public sealed record TListKeep(string SourcePath, [property: GitContributors] IReadOnlyList<GitContributor>? W);

    [Fact]
    public void NonEmptyReadOnlyList_NotICollection_IsKeptWithoutOverwrite()
    {
        var git = new Fake(Info("g", Who));
        var mine = new ListOnly<GitContributor>(new GitContributor("Me", "m", 1));
        Assert.Same(mine, Run(Make<TListKeep>(git), new TListKeep("a", mine)).W);
        var names = new ListOnly<string>("Me");
        Assert.Same(names, Run(Make<TNamesKeep>(git), new TNamesKeep("a", names)).W);
        Assert.Equal(Who, Run(Make<TListKeep>(git), new TListKeep("a", new ListOnly<GitContributor>())).W);
    }
}
