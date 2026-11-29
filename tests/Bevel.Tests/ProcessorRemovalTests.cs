using System.Collections;
using Bevel.Prebuild;
using Xunit;

namespace Bevel.Tests;

/// <summary>IProcessor&lt;TItem&gt; removal (ProcessResult.Remove), references to removed items, post-processing nulls.</summary>
public sealed class ProcessorRemovalTests : IDisposable
{
    private const string Posts = """
                                 [{"slug":"a","title":"A","draft":false,"authorId":"ada"},
                                  {"slug":"my-draft","title":"D","draft":true,"authorId":"ada"},
                                  {"slug":"b","title":"B","draft":false,"authorId":"ada"}]
                                 """;

    private readonly string _dir = Path.Combine(Path.GetTempPath(), $"bevel-remove-{Guid.NewGuid():N}");
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public ProcessorRemovalTests()
    {
        Directory.CreateDirectory(Path.Combine(_dir, "Content"));
        Directory.CreateDirectory(Path.Combine(_dir, "Data"));
    }

    public void Dispose()
    {
        if (Directory.Exists(_dir)) Directory.Delete(_dir, true);
    }

    private async Task<(PrebuildResult R, string Code, string File)> BuildAsync(string models,
        Dictionary<string, string>? content = null)
    {
        var file = Path.Combine(_dir, "Data", "Models.cs");
        await File.WriteAllTextAsync(file, models, Ct);
        foreach (var (rel, text) in content ?? new Dictionary<string, string> { ["posts.json"] = Posts })
            await File.WriteAllTextAsync(Path.Combine(_dir, "Content", rel), text, Ct);
        var r = await PrebuildEngine.RunAsync(new PrebuildOptions
        {
            ProjectDirectory = _dir, OutputDirectory = Path.Combine(_dir, "obj"), RootNamespace = "Snap",
            SourceFiles = [file]
        }, Ct);
        return (r, await SnapshotCompileHarness.ReadGeneratedAsync(r.GeneratedFilePath, Ct), file);
    }

    private async Task<BevelDiagnostic> FailAsync(string models, Dictionary<string, string>? content = null)
    {
        var ex = await Assert.ThrowsAsync<BevelDataGraphException>(() => BuildAsync(models, content));
        return Assert.Single(ex.Diagnostics);
    }

    private async Task<object> LoadAsync(string models, Dictionary<string, string>? content = null)
    {
        var (_, code, file) = await BuildAsync(models, content);
        var asm = SnapshotCompileHarness.CompileAndLoad(await File.ReadAllTextAsync(file, Ct), code);
        return Activator.CreateInstance(asm.GetType("Snap.SiteData")!)!;
    }

    private static object? Get(object o, string n) => o.GetType().GetProperty(n)!.GetValue(o);

    private static List<object> Items(object data, string name)
    {
        var owner = data.GetType().GetProperty(name) is not null
            ? data
            : data.GetType().GetProperties().Select(p => p.GetValue(data))
                .First(v => v?.GetType().GetProperty(name) is not null)!;
        return ((IEnumerable)Get(owner, name)!).Cast<object>().ToList();
    }

    private const string Model = """
                                 namespace Snap;

                                 [DataSource("Posts", "Content/posts.json", OrderBy = "Slug")]
                                 [Process<DropDrafts>(Order = -1)]
                                 [Process<Mark>]
                                 public sealed record Post(
                                     [Unique] string Slug, [GroupBy("ByTitle")] string Title,
                                     bool Draft = false, string Trail = "");

                                 // The exact shape from the design: a conditional between the marker and the item.
                                 public sealed class DropDrafts : IProcessor<Post>
                                 {
                                     public ProcessResult<Post> Process(Post post) => post.Draft ? ProcessResult.Remove : post;
                                 }

                                 public sealed class Mark : IProcessor<Post>
                                 {
                                     public ProcessResult<Post> Process(Post post) => post with { Trail = post.Trail + "m" };
                                 }
                                 """;

    [Fact]
    public async Task Removal_DropsItems_ConditionalShapeCompiles_LaterProcessorsDoNotRun()
    {
        var data = await LoadAsync(Model);
        var posts = Items(data, "Posts");
        Assert.Equal(["a", "b"], posts.Select(p => (string)Get(p, "Slug")!).ToArray());
        Assert.All(posts, p => Assert.Equal("m", Get(p, "Trail")));
    }

    [Fact]
    public async Task RemovedItem_NeverReachesLaterProcessors()
    {
        // Mark throws for the draft; removal must prevent that from running.
        var model = Model.Replace("post with { Trail = post.Trail + \"m\" }",
            "post.Draft ? throw new System.Exception(\"ran\") : post with { Trail = \"m\" }");
        var posts = Items(await LoadAsync(model), "Posts");
        Assert.Equal(2, posts.Count);
    }

    [Fact]
    public async Task Groups_AndUnique_DoNotSeeRemovedItems()
    {
        // Two items share a slug; one is removed, so [Unique] passes. Groups contain only kept items.
        const string posts = """
                             [{"slug":"a","title":"A","draft":false},{"slug":"a","title":"A2","draft":true},{"slug":"b","title":"B"}]
                             """;
        var data = await LoadAsync(Model, new Dictionary<string, string> { ["posts.json"] = posts });
        Assert.Equal(2, Items(data, "Posts").Count);
        var groups = Items(data, "ByTitle");
        Assert.Equal(2, groups.Count);
    }

    [Fact]
    public async Task SingleObjectDataset_Removal_Bevel093()
    {
        var model = Model.Replace("Content/posts.json", "Content/post.json").Replace(", OrderBy = \"Slug\"", "")
            .Replace("[Unique] ", "").Replace("[GroupBy(\"ByTitle\")] ", "");
        var d = await FailAsync(model,
            new Dictionary<string, string> { ["post.json"] = """{"slug":"x","title":"X","draft":true}""" });
        Assert.Equal("BEVEL093", d.Id);
        Assert.Contains("'DropDrafts' removed the item", d.Message);
        Assert.Contains("single Post", d.Message);
    }

    [Fact]
    public async Task ReferenceToRemovedItem_NamesTheProcessor()
    {
        const string model = """
                             namespace Snap;

                             [DataSource("Posts", "Content/posts.json")]
                             [Process<DropDrafts>]
                             public sealed record Post(string Slug, string Title, bool Draft = false);

                             public sealed class DropDrafts : IProcessor<Post>
                             {
                                 public ProcessResult<Post> Process(Post post) => post.Draft ? ProcessResult.Remove : post;
                             }

                             [DataSource("Links", "Content/links.json")]
                             public sealed record Link(string Name, [Reference("Posts", Key = "Slug")] Post Post);
                             """;
        var d = await Assert.ThrowsAnyAsync<Exception>(() => BuildAsync(model, new Dictionary<string, string>
        {
            ["posts.json"] = Posts,
            ["links.json"] = """[{"name":"l","postId":"my-draft"}]"""
        }));
        Assert.Contains("has no item with Slug 'my-draft': key 'my-draft' was removed by processor 'DropDrafts'.",
            d.Message);
    }

    [Fact]
    public async Task NullItem_InResult_StillBevel085()
    {
        var model = Model.Replace("post with { Trail = post.Trail + \"m\" }", "new ProcessResult<Post>(null!)");
        var d = await FailAsync(model);
        Assert.Equal("BEVEL085", d.Id);
        Assert.Contains("returned null", d.Message);
    }

    [Fact]
    public async Task PostProcessing_NonNullableStillNull_Bevel092()
    {
        const string model = """
                             namespace Snap;

                             [DataSource("Posts", "Content/posts.json")]
                             [Process<Fill>]
                             public sealed record Post(string Slug, string Title, string Body = null!);

                             public sealed class Fill : IProcessor<Post>
                             {
                                 public ProcessResult<Post> Process(Post post) => post;
                             }
                             """;
        var d = await FailAsync(model);
        Assert.Equal("BEVEL092", d.Id);
        Assert.Contains("'Body' is still null after processors run", d.Message);
    }

    [Fact]
    public async Task PostProcessing_FilledByProcessor_Passes()
    {
        const string model = """
                             namespace Snap;

                             [DataSource("Posts", "Content/posts.json")]
                             [Process<Fill>]
                             public sealed record Post(string Slug, string Title, string Body = null!);

                             public sealed class Fill : IProcessor<Post>
                             {
                                 public ProcessResult<Post> Process(Post post) => post with { Body = "x" };
                             }
                             """;
        Assert.Equal(3, Items(await LoadAsync(model), "Posts").Count);
    }
}
