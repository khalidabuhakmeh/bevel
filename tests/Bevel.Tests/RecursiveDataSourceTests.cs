using Xunit;

namespace Bevel.Tests;

public sealed class RecursiveDataSourceTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), $"bevel-rec-{Guid.NewGuid():N}");
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        if (Directory.Exists(_dir)) Directory.Delete(_dir, true);
    }

    private void Write(string rel, string text = "---\ntitle: T\n---\nBody.\n")
    {
        var p = Path.Combine(_dir, rel);
        Directory.CreateDirectory(Path.GetDirectoryName(p)!);
        File.WriteAllText(p, text);
    }

    private async Task<(List<Doc> Items, BevelLoadContext Ctx)> LoadAsync(string path)
    {
        var loader = new BevelDataSourceLoader(typeof(Doc), new DataSourceAttribute("Docs", path));
        var ctx = new BevelLoadContext(_dir, null, null, null);
        var list = (List<Doc>)(await loader.LoadAsync(ctx, Ct))!;
        return (list, ctx);
    }

    [Fact]
    public async Task Nested_FilesFound_InStableOrdinalOrder_WithRelativeSourcePath()
    {
        Write("Docs/b.md");
        Write("Docs/a/z.md");
        Write("Docs/a/b/c.md");
        Write("Docs/top.md");
        Write("Docs/skip.txt", "x");
        var (items, _) = await LoadAsync("Docs/**/*.md");
        Assert.Equal(["a/b/c.md", "a/z.md", "b.md", "top.md"], items.Select(i => i.SourcePath));
    }

    [Fact]
    public async Task IndexMd_InFolder_UsesFolderSlug_RootIndexKeepsIndex()
    {
        Write("Docs/guides/intro/index.md");
        Write("Docs/index.md");
        Write("Docs/other.md");
        var (items, _) = await LoadAsync("Docs/**/*.md");
        Assert.Equal("intro", items.Single(i => i.SourcePath == "guides/intro/index.md").Slug);
        Assert.Equal("index", items.Single(i => i.SourcePath == "index.md").Slug);
        Assert.Equal("other", items.Single(i => i.SourcePath == "other.md").Slug);
    }

    [Fact]
    public async Task FrontMatterSlug_OverridesFolderSlug()
    {
        Write("Docs/a/index.md", "---\ntitle: T\nslug: custom\n---\nBody.\n");
        var (items, _) = await LoadAsync("Docs/**/*.md");
        Assert.Equal("custom", Assert.Single(items).Slug);
    }

    private async Task<(List<T> Items, BevelDataSourceLoader Loader)> LoadAsync<T>(string path)
    {
        var loader = new BevelDataSourceLoader(typeof(T), new DataSourceAttribute("Docs", path));
        var list = (List<T>)(await loader.LoadAsync(new BevelLoadContext(_dir, null, null, null), Ct))!;
        return (list, loader);
    }

    [Fact]
    public async Task NoUnique_NoCollisionCheck()
    {
        Write("Docs/a/index.md");
        Write("Docs/a.md");
        var (items, _) = await LoadAsync("Docs/**/*.md");
        Assert.Equal(2, items.Count);
    }

    [Fact]
    public async Task Unique_Duplicate_RaisesBevel079()
    {
        Write("Docs/a/index.md");
        Write("Docs/a.md");
        var ex = await Assert.ThrowsAsync<GroupException>(() => LoadAsync<UDoc>("Docs/**/*.md"));
        Assert.Equal("BEVEL079", ex.Id);
        Assert.Equal("Dataset 'Docs': 'Slug' value 'a' is used by 'a.md' and 'a/index.md'.",
            ex.Message.Split(" Help: ")[0]);
    }

    [Fact]
    public async Task Unique_Exact_CaseOnlyDifference_WarnsBevel089()
    {
        Write("Docs/a.md", "---\nslug: Intro\n---\n");
        Write("Docs/b.md", "---\nslug: intro\n---\n");
        var (items, loader) = await LoadAsync<UDoc>("Docs/*.md");
        Assert.Equal(2, items.Count);
        var w = Assert.Single(loader.UniqueWarnings);
        Assert.Equal("Slug", w.Member);
        Assert.StartsWith(
            "Dataset 'Docs': 'Slug' values 'Intro' ('a.md') and 'intro' ('b.md') differ only by case. They are unique, but",
            w.Message);
        Assert.EndsWith("Use [Unique(IgnoreCase = true)] to make this an error.", w.Message);
    }

    [Fact]
    public async Task Unique_IgnoreCase_CaseOnlyDifference_Errors()
    {
        Write("Docs/a.md", "---\nslug: Intro\n---\n");
        Write("Docs/b.md", "---\nslug: intro\n---\n");
        var ex = await Assert.ThrowsAsync<GroupException>(() => LoadAsync<UDocCI>("Docs/*.md"));
        Assert.Equal("BEVEL079", ex.Id);
        Assert.Equal("Dataset 'Docs': 'Slug' value 'intro' is used by 'a.md' and 'b.md'.",
            ex.Message.Split(" Help: ")[0]);
    }

    [Fact]
    public async Task Unique_OnJsonList_NonStringMember_AndNulls()
    {
        Write("n.json", "[{\"id\":1,\"name\":null},{\"id\":2,\"name\":null}]");
        var (items, _) = await LoadAsync<Num>("n.json");
        Assert.Equal(2, items.Count);
        Write("d.json", "[{\"id\":1},{\"id\":1}]");
        var ex = await Assert.ThrowsAsync<GroupException>(() => LoadAsync<Num>("d.json"));
        Assert.Equal("Dataset 'Docs': 'Id' value '1' is used by 'item #1' and 'item #2'.",
            ex.Message.Split(" Help: ")[0]);
    }

    [Fact]
    public async Task Unique_IgnoreCase_OnNonString_Errors()
    {
        Write("n.json", "[{\"id\":1}]");
        var ex = await Assert.ThrowsAsync<GroupException>(() => LoadAsync<BadCase>("n.json"));
        Assert.Equal("BEVEL091", ex.Id);
    }

    [Fact]
    public async Task Unique_OnSingleObjectDataset_Errors()
    {
        Write("o.json", "{\"id\":1}");
        var ex = await Assert.ThrowsAsync<GroupException>(() => LoadAsync<Num>("o.json"));
        Assert.Equal("BEVEL090", ex.Id);
    }

    [Fact]
    public async Task Unique_DeclaredOnPropertyAndParameter_IsConflict()
    {
        Write("n.json", "[{\"id\":1}]");
        var ex = await Assert.ThrowsAsync<GroupException>(() => LoadAsync<Both>("n.json"));
        Assert.Equal("BEVEL078", ex.Id);
    }

    [Fact]
    public async Task Subdirectories_AreRegisteredAsInputDirectories()
    {
        Write("Docs/a/b/c.md");
        var (_, ctx) = await LoadAsync("Docs/**/*.md");
        var dirs = ctx.InputDirectories.Select(Path.GetFullPath).ToList();
        Assert.Contains(Path.GetFullPath(Path.Combine(_dir, "Docs")), dirs);
        Assert.Contains(Path.GetFullPath(Path.Combine(_dir, "Docs", "a", "b")), dirs);
        Assert.Contains(Path.GetFullPath(Path.Combine(_dir, "Docs", "a", "b", "c.md")), ctx.InputFiles);
    }

    [Fact]
    public async Task SingleSegmentWildcard_Unchanged()
    {
        Write("Docs/b.md");
        Write("Docs/A.md");
        Write("Docs/sub/index.md");
        var (items, _) = await LoadAsync("Docs/*.md");
        Assert.Equal(["A.md", "b.md"], items.Select(i => i.SourcePath));
    }

    [Fact]
    public async Task WildcardInMiddleSegment_Rejected()
    {
        Write("Docs/a/x.md");
        var ex = await Assert.ThrowsAsync<BevelDataSourceException>(() => LoadAsync("Docs/*/x.md"));
        Assert.Contains("wildcards are only allowed", ex.Message);
    }

    public sealed record Doc(string Title, string Slug, string SourcePath);

    public sealed record NoSlug(string Title);

    public sealed record UDoc(string? Title, [property: Unique] string Slug, string SourcePath);

    public sealed record UDocCI(string? Title, [property: Unique(IgnoreCase = true)] string Slug, string SourcePath);

    public sealed record Num([property: Unique] int Id, [property: Unique] string? Name);

    public sealed record BadCase([property: Unique(IgnoreCase = true)] int Id);

    public sealed record Both([Unique] int Id)
    {
        [Unique] public int Id { get; init; } = Id;
    }
}
