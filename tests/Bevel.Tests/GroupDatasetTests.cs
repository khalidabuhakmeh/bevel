using System.Collections;
using Bevel.Prebuild;
using Xunit;

namespace Bevel.Tests;

/// <summary>[Group]: grouping semantics, generated types, hydration identity and diagnostics.</summary>
public sealed class GroupDatasetTests : IDisposable
{
    private const string Models = """
                                  namespace Snap;

                                  [DataSource("Posts", "Content/posts.json")]
                                  public sealed record Post(
                                      string Slug,
                                      string Title,
                                      [GroupBy("Tags")] string[] Tags,
                                      [GroupBy("Categories")] string? Category);
                                  """;

    // Slugs are the keys. "Razor"/"razor"/" RAZOR " share one group (first spelling wins), blanks are skipped.
    private const string PostsJson = """
                                     [
                                       {"slug":"one","title":"One","tags":["Razor","  ","static",""],"category":"Guides"},
                                       {"slug":"two","title":"Two","tags":["razor"," STATIC ","Razor","Dotnet"],"category":" guides "},
                                       {"slug":"three","title":"Three","tags":["RAZOR"],"category":null},
                                       {"slug":"four","title":"Four","tags":[],"category":"Internals"}
                                     ]
                                     """;

    // ---- bool, dates and custom groupers ----

    private const string RichTemplate = """
                                        namespace Snap;

                                        public enum Level { Easy, Hard }

                                        [DataSource("Posts", "Content/posts.json")]
                                        public sealed record Post(
                                            string Slug,
                                            string Title,
                                            /*Words*/ int Words,
                                            /*Level*/ Level Level,
                                            /*Featured*/ bool? Featured,
                                            /*Date*/ DateOnly? Date,
                                            /*Created*/ DateTime Created,
                                            /*At*/ DateTimeOffset At,
                                            /*Tags*/ string[] Tags);

                                        /*Extra*/
                                        """;

    private const string RichJson = """
                                    [
                                      {"slug":"a","title":"A","words":100,"level":"Easy","featured":true,"date":"2026-11-25","created":"2026-11-25T23:30:00","at":"2026-11-25T23:30:00+05:00","tags":["x1","skip"]},
                                      {"slug":"b","title":"B","words":700,"level":"Hard","featured":false,"date":"2026-11-02","created":"2026-10-31T10:00:00","at":"2025-01-01T23:30:00-08:00","tags":["x2"]},
                                      {"slug":"c","title":"C","words":1500,"level":"Easy","featured":null,"date":null,"created":"2025-12-31T00:00:00","at":"2025-06-15T12:00:00+00:00","tags":["y1"]}
                                    ]
                                    """;

    private const string BucketGrouper = """
                                         public sealed class BucketGrouper : IGrouper<int, int>
                                         {
                                             public IEnumerable<GroupKey<int>> GetGroups(int words)
                                             {
                                                 var bucket = words < 300 ? 0 : words < 1000 ? 1 : 2;
                                                 yield return new(bucket, bucket switch { 0 => "Quick", 1 => "Medium", _ => "Long" });
                                             }
                                         }
                                         """;

    private const string WordsJson = """[{"slug":"a","title":"A","words":1},{"slug":"b","title":"B","words":2}]""";

    // ---- where an attribute may be declared ----

    private const string TwoCtorTemplate = """
                                           namespace Snap;

                                           [DataSource("Posts", "Content/posts.json")]
                                           public sealed class Post
                                           {
                                               public Post() { }

                                               [System.Text.Json.Serialization.JsonConstructor]
                                               public Post(string slug, string title, /*A*/ string[] tags) { Slug = slug; Title = title; Tags = tags; }

                                               public Post(string slug, /*B*/ string[] tags) { Slug = slug; Tags = tags; }

                                               public string Slug { get; init; } = "";
                                               public string Title { get; init; } = "";
                                               public string[] Tags { get; init; } = [];
                                           }
                                           """;

    private const string RefTemplate = """
                                       namespace Snap;

                                       [DataSource("Authors", "Content/authors.json")]
                                       public sealed record Author(string Id, string Name);

                                       [DataSource("Posts", "Content/posts.json")]
                                       public sealed class Post
                                       {
                                           public Post() { }

                                           [System.Text.Json.Serialization.JsonConstructor]
                                           public Post(string slug, /*A*/ Author author) { Slug = slug; Author = author; }

                                           public Post(/*B*/ Author author) { Author = author; }

                                           public string Slug { get; init; } = "";
                                           /*P*/ public Author Author { get; init; } = null!;
                                       }
                                       """;

    private readonly string _dir = Path.Combine(Path.GetTempPath(), $"bevel-group-tests-{Guid.NewGuid():N}");

    public GroupDatasetTests()
    {
        Directory.CreateDirectory(Path.Combine(_dir, "Content"));
        Directory.CreateDirectory(Path.Combine(_dir, "Data"));
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    // ---- disposal ----

    private string LogPath => Path.Combine(_dir, "dispose.log");

    public void Dispose()
    {
        if (Directory.Exists(_dir)) Directory.Delete(_dir, true);
    }

    private async Task<(PrebuildResult Result, string Code, string File)> BuildAsync(string models,
        string posts = PostsJson, string? extraLoader = null, string rootNamespace = "Snap")
    {
        var file = Path.Combine(_dir, "Data", "Models.cs");
        await File.WriteAllTextAsync(file, models, Ct);
        var files = new List<string> { file };
        if (extraLoader is not null)
        {
            var loader = Path.Combine(_dir, "Data", "Loader.cs");
            await File.WriteAllTextAsync(loader, extraLoader, Ct);
            files.Add(loader);
        }

        await File.WriteAllTextAsync(Path.Combine(_dir, "Content", "posts.json"), posts, Ct);
        var result = await PrebuildEngine.RunAsync(new PrebuildOptions
        {
            ProjectDirectory = _dir,
            OutputDirectory = Path.Combine(_dir, "obj"),
            RootNamespace = rootNamespace,
            SourceFiles = files
        }, Ct);
        return (result, await SnapshotCompileHarness.ReadGeneratedAsync(result.GeneratedFilePath, Ct), file);
    }

    private async Task<BevelDiagnostic> FailAsync(string models, string posts = PostsJson, string? extraLoader = null,
        string rootNamespace = "Snap")
    {
        var ex = await Assert.ThrowsAsync<BevelDataGraphException>(() =>
            BuildAsync(models, posts, extraLoader, rootNamespace));
        return Assert.Single(ex.Diagnostics);
    }

    private async Task<object> LoadAsync(string models, string posts = PostsJson, string? extraLoader = null)
    {
        var (_, code, file) = await BuildAsync(models, posts, extraLoader);
        var data = await File.ReadAllTextAsync(file, Ct);
        var loader = extraLoader ?? "";
        var asm = SnapshotCompileHarness.CompileAndLoad(
            data + Environment.NewLine + loader.Replace("namespace Snap;", ""), code);
        return Activator.CreateInstance(asm.GetType("Snap.SiteData")!)!;
    }

    private static object? Get(object o, string name)
    {
        return o.GetType().GetProperty(name)!.GetValue(o);
    }

    // Group datasets live on their parent collection (data.Posts.Tags): look the name up on the data first, then on its datasets.
    private static List<object> Items(object data, string name)
    {
        var owner = data.GetType().GetProperty(name) is not null
            ? data
            : data.GetType().GetProperties().Select(p => p.GetValue(data))
                .First(v => v?.GetType().GetProperty(name) is not null)!;
        return ((IEnumerable)Get(owner, name)!).Cast<object>().ToList();
    }

    private static string Str(object o, string name)
    {
        return (string)Get(o, name)!;
    }

    private static string[] Keys(object g)
    {
        return ((IEnumerable<string>)Get(g, "Keys")!).ToArray();
    }

    [Fact]
    public async Task Grouping_IsCaseInsensitive_TrimsSkipsEmpty_FirstSpellingWins_KeysInParentOrder()
    {
        var data = await LoadAsync(Models);
        var tags = Items(data, "Tags");

        // Default order: Count desc, Text. razor (3), static (2), Dotnet (1).
        Assert.Equal(["Razor", "static", "Dotnet"], tags.Select(t => Str(t, "Text")).ToArray());
        Assert.Equal(["razor", "static", "dotnet"], tags.Select(t => Str(t, "Slug")).ToArray());
        Assert.Equal(["one", "two", "three"], Keys(tags[0]));
        Assert.Equal(["one", "two"], Keys(tags[1]));
        Assert.Equal([3, 2, 1], tags.Select(t => (int)Get(t, "Count")!).ToArray());
        Assert.Equal("Group`2", tags[0].GetType().BaseType!.Name);
        Assert.Equal("Tag", tags[0].GetType().Name);
    }

    [Fact]
    public async Task SingleValuedMember_GroupsByValue_AndSkipsNull()
    {
        var data = await LoadAsync(Models);
        var categories = Items(data, "Categories");

        Assert.Equal(["Guides", "Internals"], categories.Select(c => Str(c, "Text")).ToArray());
        Assert.Equal(["one", "two"], Keys(categories[0]));
        Assert.Equal("Category", categories[0].GetType().Name);
    }

    [Fact]
    public async Task Items_AreTheSameInstancesAsTheParentDataset()
    {
        var data = await LoadAsync(Models);
        var posts = Items(data, "Posts");
        foreach (var group in Items(data, "Tags").Concat(Items(data, "Categories")))
        {
            var items = Items(group, "Items");
            Assert.Equal(Keys(group).Length, items.Count);
            for (var i = 0; i < items.Count; i++)
                Assert.Same(posts.Single(p => Str(p, "Slug") == Keys(group)[i]), items[i]);
        }
    }

    [Fact]
    public async Task Snapshot_StoresKeysOnly()
    {
        var (_, code, _) = await BuildAsync(Models);
        Assert.Contains("\"Keys\":[\"one\",\"two\",\"three\"]", code);
        Assert.DoesNotContain("\"Items\"", code);
        Assert.Contains("public static partial class PostGroups", code);
        Assert.Contains("public sealed partial record Tag : global::Bevel.Group<global::Snap.Post, string>;", code);
        Assert.Contains("global::Snap.PostsCollection Posts { get; }", code);
        Assert.Contains("public global::System.Collections.Generic.IReadOnlyList<global::Snap.PostGroups.Tag> Tags =>",
            code);
        Assert.DoesNotContain("> Tags { get; }", code); // groups are not on the data interface
    }

    [Fact]
    public async Task CustomOrderBy_AndDefaultTieBreak()
    {
        var data = await LoadAsync("""
                                   namespace Snap;

                                   [DataSource("Posts", "Content/posts.json")]
                                   public sealed record Post(string Slug, string Title, [GroupBy("Tags", OrderBy = "Text desc")] string[] Tags, string? Category);
                                   """);
        Assert.Equal(["static", "Razor", "Dotnet"], Items(data, "Tags").Select(t => Str(t, "Text")).ToArray());
    }

    [Fact]
    public async Task PropertyForms_ListAndEnumerable_AndCustomKeyAndTypeName()
    {
        var data = await LoadAsync("""
                                   namespace Snap;

                                   [DataSource("Posts", "Content/posts.json")]
                                   public sealed class Post
                                   {
                                       public string Slug { get; set; } = "";
                                       public string Title { get; set; } = "";
                                       public int Number => Title.Length;
                                       [GroupBy("Labels", TypeName = "Label", Key = "Title")] public List<string> Tags { get; set; } = [];
                                       [GroupBy("Sections")] public IEnumerable<string>? Sections { get; set; }
                                   }
                                   """);
        var labels = Items(data, "Labels");
        Assert.Equal("Label", labels[0].GetType().Name);
        Assert.Equal(["One", "Two", "Three"], Keys(labels[0]));
        Assert.Empty(Items(data, "Sections"));
    }

    [Theory]
    [InlineData("Tags", "Tag")]
    [InlineData("Categories", "Category")]
    [InlineData("Classes", "Class")]
    [InlineData("Boxes", "Box")]
    [InlineData("Authors", "Author")]
    [InlineData("Status", "Status")]
    [InlineData("Topic", "Topic")]
    [InlineData("Analysis", "Analysis")]
    [InlineData("Statuses", "Statuses")]
    [InlineData("Archive", "Archive")]
    [InlineData("ReadingTimes", "ReadingTime")]
    [InlineData("my-tags", "Mytag")]
    public void DefaultTypeName_Singularizes(string dataset, string expected)
    {
        Assert.Equal(expected, GroupByAttributeBase.DefaultTypeName(dataset));
    }

    [Fact]
    public async Task CodeLoader_ConsumesGroupDataset_ViaBaseType_AndDependencyIsAutomatic()
    {
        const string loader = """
                              namespace Snap;

                              [DependsOn("Posts.Tags")]
                              public sealed class TagStatsLoader : IBevelDataLoader<IReadOnlyList<string>>
                              {
                                  public string Name => "TagStats";
                                  public Task<IReadOnlyList<string>> LoadAsync(BevelLoadContext context, CancellationToken ct = default)
                                  {
                                      var tags = context.Get<IReadOnlyList<Group<Post>>>("Posts.Tags");
                                      return Task.FromResult<IReadOnlyList<string>>(tags.Select(t => $"{t.Text}={t.Count}:{t.Items[0].Title}").ToList());
                                  }
                              }
                              """;
        var data = await LoadAsync(Models, extraLoader: loader);
        Assert.Equal(["Razor=3:One", "static=2:One", "Dotnet=1:Two"], Items(data, "TagStats").Cast<string>().ToArray());
    }

    [Fact]
    public async Task GroupsFromACodeLoaderItemType_AreSupported()
    {
        const string loader = """
                              namespace Snap;

                              public sealed record Entry(string Id, [GroupBy("Years", TypeName = "Year")] string Year);

                              public sealed class EntriesLoader : IBevelDataLoader<IReadOnlyList<Entry>>
                              {
                                  public string Name => "Entries";
                                  public Task<IReadOnlyList<Entry>> LoadAsync(BevelLoadContext context, CancellationToken ct = default)
                                      => Task.FromResult<IReadOnlyList<Entry>>([new("a", "2025"), new("b", "2026"), new("c", "2025")]);
                              }
                              """;
        var data = await LoadAsync(Models, extraLoader: loader);
        var years = Items(data, "Years");
        Assert.Equal("Year", years[0].GetType().Name);
        Assert.Equal(["a", "c"], Keys(years[0]));
        Assert.Same(Items(data, "Entries")[0], Items(years[0], "Items")[0]);
    }

    [Fact]
    public async Task Hydration_DoesNotUseReflectionBasedSerialization()
    {
        var (_, code, file) = await BuildAsync(Models);
        const string main = """
                            namespace Snap;
                            public static class Entry
                            {
                                public static int Main()
                                {
                                    if (System.Text.Json.JsonSerializer.IsReflectionEnabledByDefault) { System.Console.WriteLine("reflection still enabled"); return 2; }
                                    var d = new SiteData();
                                    var ok = d.Posts.Tags.Count == 3 && d.Posts.Tags[0].Text == "Razor" && d.Posts.Tags[0].Count == 3
                                        && ReferenceEquals(d.Posts.Tags[0].Items[0], d.Posts[0])
                                        && ReferenceEquals(d.Posts.Tags[0].Items[2], d.Posts[2])
                                        && ReferenceEquals(d.Posts.Categories[0].Items[1], d.Posts[1])
                                        && d.Posts.Tags[1].Keys.SequenceEqual(new[] { "one", "two" });
                                    System.Console.WriteLine(ok ? "OK" : "MISMATCH");
                                    return ok ? 0 : 1;
                                }
                            }
                            """;
        var (exit, output) = SnapshotCompileHarness.RunWithoutReflection(
            await File.ReadAllTextAsync(file, Ct), code, main, Path.Combine(_dir, "run"));
        Assert.True(exit == 0, output);
        Assert.Contains("OK", output);
    }

    // ---- diagnostics ----

    private static void AssertLocated(BevelDiagnostic d, string id)
    {
        Assert.Equal(id, d.Id);
        Assert.True(d.IsError);
        Assert.Contains("Models.cs(", d.ToString());
        Assert.Contains($"): error {id}:", d.ToString());
    }

    [Fact]
    public async Task UnsupportedMemberType_Bevel060()
    {
        var d = await FailAsync("""
                                namespace Snap;

                                [DataSource("Posts", "Content/posts.json")]
                                public sealed record Post(string Slug, string Title, [GroupBy("Tags")] int Tags);
                                """);
        AssertLocated(d, "BEVEL060");
        Assert.Contains("Post.Tags", d.Message);
    }

    [Fact]
    public async Task GroupNameDuplicatedWithinParent_Bevel061()
    {
        var d = await FailAsync("""
                                namespace Snap;

                                [DataSource("Posts", "Content/posts.json")]
                                public sealed record Post(string Slug, string Title, [GroupBy("Tags")] string[] Tags, [GroupBy("tags")] string? Category);
                                """);
        AssertLocated(d, "BEVEL061");
        Assert.Contains("'Posts'", d.Message);
    }

    [Theory]
    [InlineData("Count")]
    [InlineData("Item")]
    [InlineData("GetEnumerator")]
    [InlineData("Equals")]
    [InlineData("GetHashCode")]
    [InlineData("GetType")]
    [InlineData("ToString")]
    [InlineData("PostsCollection")]
    public async Task GroupNameCollidingWithCollectionMembers_Bevel075(string name)
    {
        var d = await FailAsync($$"""
                                  namespace Snap;

                                  [DataSource("Posts", "Content/posts.json")]
                                  public sealed record Post(string Slug, string Title, [GroupBy("{{name}}")] string[] Tags);
                                  """);
        AssertLocated(d, "BEVEL075");
        Assert.Contains($"'{name}'", d.Message);
    }

    [Fact]
    public async Task TwoParents_EachHaveTheirOwnTags_AndContainers()
    {
        const string models = """
                              namespace Snap;

                              [DataSource("Posts", "Content/posts.json")]
                              public sealed record Post(string Slug, string Title, [GroupBy("Tags")] string[] Tags);

                              [DataSource("Videos", "Content/videos.json")]
                              public sealed record Video(string Id, [GroupBy("Tags")] string[] Tags);
                              """;
        await File.WriteAllTextAsync(Path.Combine(_dir, "Content", "videos.json"),
            """[{"id":"v1","tags":["Razor","video"]},{"id":"v2","tags":["razor"]}]""", Ct);
        var data = await LoadAsync(models, """[{"slug":"p1","title":"P1","tags":["razor"]}]""");
        var postTags = Items(Get(data, "Posts")!, "Tags");
        var videoTags = Items(Get(data, "Videos")!, "Tags");
        Assert.Equal("PostGroups+Tag", postTags[0].GetType().FullName!.Replace("Snap.", ""));
        Assert.Equal("VideoGroups+Tag", videoTags[0].GetType().FullName!.Replace("Snap.", ""));
        Assert.Equal(["v1", "v2"], Keys(videoTags[0]));
        Assert.Same(((IEnumerable)Get(data, "Videos")!).Cast<object>().First(), Items(videoTags[0], "Items")[0]);
    }

    [Fact]
    public async Task Collection_BehavesAsAReadOnlyList_AndExposesGroups()
    {
        var (_, code, file) = await BuildAsync(Models);
        const string main = """
                            namespace Snap;
                            public static class Entry
                            {
                                public static int Main()
                                {
                                    ISiteData data = new SiteData();
                                    IReadOnlyList<Post> posts = data.Posts;
                                    var ok = posts.Count == 4 && data.Posts.Count == 4 && posts[0].Slug == "one" && posts.Select(p => p.Slug).SequenceEqual(new[] { "one", "two", "three", "four" })
                                        && data.Posts.Where(p => p.Slug != "one").Count() == 3
                                        && data.Posts.Tags.Count == 3 && data.Posts.Categories.Count == 2
                                        && ReferenceEquals(data.Posts.Tags, data.Posts.Tags)
                                        && ReferenceEquals(data.Posts.Tags[0].Items[0], data.Posts[0])
                                        && ReferenceEquals(data.Posts, data.Posts);
                                    var n = 0; foreach (var p in data.Posts) n++;
                                    ok = ok && n == 4;
                                    System.Console.WriteLine(ok ? "OK" : "MISMATCH");
                                    return ok ? 0 : 1;
                                }
                            }
                            """;
        var (exit, output) = SnapshotCompileHarness.RunWithoutReflection(
            await File.ReadAllTextAsync(file, Ct), code, main, Path.Combine(_dir, "run3"));
        Assert.True(exit == 0, output);
        Assert.Contains("OK", output);
    }

    [Fact]
    public async Task GraphNaming_UsesParentDotGroup_AndLoadersGetByThatName()
    {
        const string loader = """
                              namespace Snap;

                              [DependsOn("Posts.Categories")]
                              public sealed class CatLoader : IBevelDataLoader<IReadOnlyList<string>>
                              {
                                  public string Name => "CategoryCount";
                                  public Task<IReadOnlyList<string>> LoadAsync(BevelLoadContext context, CancellationToken ct = default)
                                      => Task.FromResult<IReadOnlyList<string>>([context.Get<IReadOnlyList<Group<Post>>>("Posts.Categories").Count.ToString()]);
                              }
                              """;
        var data = await LoadAsync(Models, extraLoader: loader);
        Assert.Equal(["2"], Items(data, "CategoryCount").Cast<string>().ToArray());
    }

    [Fact]
    public async Task UnknownGroupDependency_SuggestsParentDotGroup()
    {
        const string loader = """
                              namespace Snap;

                              [DependsOn("Tags")]
                              public sealed class L : IBevelDataLoader<int>
                              {
                                  public string Name => "N";
                                  public Task<int> LoadAsync(BevelLoadContext context, CancellationToken ct = default) => Task.FromResult(1);
                              }
                              """;
        var d = await FailAsync(Models, extraLoader: loader);
        Assert.Equal("BEVEL010", d.Id);
        Assert.Contains("Did you mean 'Posts.Tags'?", d.Message);
    }

    [Fact]
    public async Task ParentAmbiguous_Bevel062_AndSourceResolvesIt()
    {
        const string ambiguous = """
                                 namespace Snap;

                                 [DataSource("Posts", "Content/posts.json")]
                                 [DataSource("Archive", "Content/posts.json")]
                                 public sealed record Post(string Slug, string Title, [GroupBy("Tags")] string[] Tags);
                                 """;
        var d = await FailAsync(ambiguous);
        AssertLocated(d, "BEVEL062");
        Assert.Contains("Source", d.Message);

        var data = await LoadAsync(
            ambiguous.Replace("[GroupBy(\"Tags\")]", "[GroupBy(\"Tags\", Source = \"Archive\")]"));
        Assert.Equal(3, Items(data, "Tags").Count);

        var unknown =
            await FailAsync(ambiguous.Replace("[GroupBy(\"Tags\")]", "[GroupBy(\"Tags\", Source = \"Nope\")]"));
        AssertLocated(unknown, "BEVEL062");
        Assert.Contains("'Nope'", unknown.Message);
    }

    [Fact]
    public async Task KeyMemberMissing_Bevel063()
    {
        var noDefault = await FailAsync("""
                                        namespace Snap;

                                        [DataSource("Posts", "Content/posts.json")]
                                        public sealed record Post(string Title, [GroupBy("Tags")] string[] Tags);
                                        """);
        AssertLocated(noDefault, "BEVEL063");
        Assert.Contains("'Slug' or 'Id'", noDefault.Message);

        var explicitKey = await FailAsync("""
                                          namespace Snap;

                                          [DataSource("Posts", "Content/posts.json")]
                                          public sealed record Post(string Slug, string Title, [GroupBy("Tags", Key = "Nope")] string[] Tags);
                                          """);
        AssertLocated(explicitKey, "BEVEL063");
        Assert.Contains("'Nope'", explicitKey.Message);
    }

    [Fact]
    public async Task IdIsTheFallbackKey()
    {
        var data = await LoadAsync("""
                                   namespace Snap;

                                   [DataSource("Posts", "Content/posts.json")]
                                   public sealed record Post(string Id, string Title, [GroupBy("Tags")] string[] Tags);
                                   """,
            """[{"id":"x","title":"X","tags":["a"]},{"id":"y","title":"Y","tags":["A","b"]}]""");
        Assert.Equal(["x", "y"], Keys(Items(data, "Tags")[0]));
    }

    [Fact]
    public async Task DuplicateKeys_Bevel064()
    {
        var d = await FailAsync(Models, """
                                        [{"slug":"one","title":"A","tags":["a"],"category":"x"},{"slug":"ONE","title":"B","tags":["a"],"category":"x"}]
                                        """);
        AssertLocated(d, "BEVEL064");
        Assert.Contains("duplicate", d.Message);
        Assert.Contains("'ONE'", d.Message);
    }

    [Fact]
    public async Task TypeNameProblems_Bevel065_AndContainerCollisions_Bevel054()
    {
        const string invalid = """
                               namespace Snap;

                               [DataSource("Posts", "Content/posts.json")]
                               public sealed record Post(string Slug, string Title, [GroupBy("Tags", TypeName = "class")] string[] Tags);
                               """;
        AssertLocated(await FailAsync(invalid), "BEVEL065");

        // Same name as the container.
        var container = await FailAsync(invalid.Replace("\"class\"", "\"PostGroups\""));
        AssertLocated(container, "BEVEL065");
        Assert.Contains("container", container.Message);

        // Two groups of one item type with the same nested name.
        var twice = await FailAsync("""
                                    namespace Snap;

                                    [DataSource("Posts", "Content/posts.json")]
                                    public sealed record Post(string Slug, string Title, [GroupBy("Tags", TypeName = "Bucket")] string[] Tags, [GroupBy("Categories", TypeName = "Bucket")] string? Category);
                                    """);
        AssertLocated(twice, "BEVEL065");
        Assert.Contains("already the generated type", twice.Message);

        // The container is namespace-level: a user type with its name clashes.
        var user = await FailAsync("""
                                   namespace Snap;

                                   public sealed class PostGroups;

                                   [DataSource("Posts", "Content/posts.json")]
                                   public sealed record Post(string Slug, string Title, [GroupBy("Tags")] string[] Tags);
                                   """);
        AssertLocated(user, "BEVEL054");
        Assert.Contains("PostGroups", user.Message);

        // So does the collection type.
        var collection = await FailAsync("""
                                         namespace Snap;

                                         public sealed class PostsCollection;

                                         [DataSource("Posts", "Content/posts.json")]
                                         public sealed record Post(string Slug, string Title, [GroupBy("Tags")] string[] Tags);
                                         """);
        AssertLocated(collection, "BEVEL054");
        Assert.Contains("PostsCollection", collection.Message);
    }

    [Fact]
    public async Task NestedNamesMayRepeatAcrossContainers()
    {
        // Both parents use the nested name "Tag" (their own container each): allowed.
        var (_, code, _) = await BuildAsync("""
                                            namespace Snap;

                                            [DataSource("Posts", "Content/posts.json")]
                                            public sealed record Post(string Slug, string Title, [GroupBy("Tags")] string[] Tags);

                                            [DataSource("Videos", "Content/posts.json")]
                                            public sealed record Video(string Slug, string Title, [GroupBy("Tags")] string[] Tags);
                                            """);
        Assert.Contains("class PostGroups", code);
        Assert.Contains("class VideoGroups", code);
    }

    [Fact]
    public async Task InvalidOrderBy_Bevel066()
    {
        var d = await FailAsync("""
                                namespace Snap;

                                [DataSource("Posts", "Content/posts.json")]
                                public sealed record Post(string Slug, string Title, [GroupBy("Tags", OrderBy = "Nope")] string[] Tags);
                                """);
        AssertLocated(d, "BEVEL066");
        Assert.Contains("Nope", d.Message);
    }

    private static string Rich(string member, string attribute, string extra = "")
    {
        return RichTemplate.Replace($"/*{member}*/", attribute).Replace("/*Extra*/", extra);
    }

    [Fact]
    public async Task Bool_GroupsTrueAndFalse_SkipsNull_ValueDescByDefault()
    {
        var data = await LoadAsync(Rich("Featured", "[GroupByFlag(\"Featureds\")]"), RichJson);
        var groups = Items(data, "Featureds");

        Assert.Equal(["Yes", "No"], groups.Select(g => Str(g, "Text")).ToArray());
        Assert.Equal(["yes", "no"], groups.Select(g => Str(g, "Slug")).ToArray());
        Assert.Equal([true, false], groups.Select(g => (bool)Get(g, "Value")!).ToArray());
        Assert.Equal(["a"], Keys(groups[0]));
        Assert.Equal(["b"], Keys(groups[1]));
        Assert.Equal(typeof(bool), groups[0].GetType().GetProperty("Value")!.PropertyType);
        Assert.Equal("Featured", groups[0].GetType().Name);
    }

    [Fact]
    public async Task Bool_CustomTexts_AndOrderAscending()
    {
        var data = await LoadAsync(
            Rich("Featured", "[GroupByFlag(\"Featureds\", \"Featured post\", \"Regular\", OrderBy = \"Value\")]"),
            RichJson);
        var groups = Items(data, "Featureds");
        Assert.Equal(["Regular", "Featured post"], groups.Select(g => Str(g, "Text")).ToArray());
        Assert.Equal(["regular", "featured-post"], groups.Select(g => Str(g, "Slug")).ToArray());
    }

    [Theory]
    [InlineData("Year", "2026", "2026", "2026-01-01")]
    [InlineData("Month", "November 2026", "2026-11", "2026-11-01")]
    public async Task Dates_PeriodTextSlugAndValue(string period, string text, string slug, string value)
    {
        var data = await LoadAsync(Rich("Date", $"[GroupByDate(\"Months\", GroupPeriod.{period})]"), RichJson);
        var groups = Items(data, "Months");
        var g = Assert.Single(groups);
        Assert.Equal(text, Str(g, "Text"));
        Assert.Equal(slug, Str(g, "Slug"));
        Assert.Equal(DateOnly.Parse(value), (DateOnly)Get(g, "Value")!);
        Assert.Equal(["a", "b"], Keys(g)); // null date (c) is skipped
        Assert.Equal(typeof(DateOnly), g.GetType().GetProperty("Value")!.PropertyType);
    }

    [Fact]
    public async Task Dates_Day_NewestFirst_AndDefaultPeriodIsMonth()
    {
        var day = Items(await LoadAsync(Rich("Date", "[GroupByDate(\"Days\", GroupPeriod.Day)]"), RichJson), "Days");
        Assert.Equal(["November 25, 2026", "November 2, 2026"], day.Select(g => Str(g, "Text")).ToArray());
        Assert.Equal(["2026-11-25", "2026-11-02"], day.Select(g => Str(g, "Slug")).ToArray());

        var month = Items(await LoadAsync(Rich("Date", "[GroupByDate(\"Months\", GroupPeriod.Month)]"), RichJson),
            "Months");
        Assert.Equal("2026-11", Str(Assert.Single(month), "Slug"));
    }

    [Fact]
    public async Task DateTime_UsesTheDateComponent_NewestFirst()
    {
        var groups = Items(await LoadAsync(Rich("Created", "[GroupByDate(\"Created\", GroupPeriod.Month)]"), RichJson),
            "Created");
        Assert.Equal(["November 2026", "October 2026", "December 2025"], groups.Select(g => Str(g, "Text")).ToArray());
        Assert.Equal([new DateOnly(2026, 11, 1), new DateOnly(2026, 10, 1), new DateOnly(2025, 12, 1)],
            groups.Select(g => (DateOnly)Get(g, "Value")!).ToArray());
    }

    [Fact]
    public async Task DateTimeOffset_UsesItsOwnDate_WithoutTimeZoneConversion()
    {
        // 2025-01-01T23:30-08:00 is 2025-01-02 in UTC; the date as written (Jan 1) is used.
        var groups = Items(await LoadAsync(Rich("At", "[GroupByDate(\"Days\", GroupPeriod.Day)]"), RichJson), "Days");
        Assert.Equal(["2026-11-25", "2025-06-15", "2025-01-01"], groups.Select(g => Str(g, "Slug")).ToArray());
    }

    [Fact]
    public async Task Dates_FormatOverridesTextOnly()
    {
        var g = Assert.Single(Items(
            await LoadAsync(Rich("Date", "[GroupByDate(\"Months\", GroupPeriod.Month, Format = \"yyyy/MM\")]"),
                RichJson), "Months"));
        Assert.Equal("2026/11", Str(g, "Text"));
        Assert.Equal("2026-11", Str(g, "Slug"));
    }

    [Fact]
    public async Task Dates_NonNullableDateOnlyAndYearSlug()
    {
        var years = Items(await LoadAsync(Rich("Created", "[GroupByDate(\"Years\", GroupPeriod.Year)]"), RichJson),
            "Years");
        Assert.Equal(["2026", "2025"],
            years.Select(g => Str(g, "Slug")).ToArray()); // 2026-11-25, 2026-10-31 → 2026; 2025-12-31 → 2025
        Assert.Equal(["a", "b"], Keys(years[0]));
    }

    [Fact]
    public async Task CustomGrouper_IntBuckets_TypedValue_ValueAscendingByDefault()
    {
        var data = await LoadAsync(Rich("Words", "[GroupBy<BucketGrouper>(\"Buckets\")]", BucketGrouper), RichJson);
        var groups = Items(data, "Buckets");
        Assert.Equal(["Quick", "Medium", "Long"], groups.Select(g => Str(g, "Text")).ToArray());
        Assert.Equal([0, 1, 2], groups.Select(g => (int)Get(g, "Value")!).ToArray());
        Assert.Equal(["quick", "medium", "long"], groups.Select(g => Str(g, "Slug")).ToArray());
        Assert.Equal("Bucket", groups[0].GetType().Name);
        Assert.Equal(typeof(int), groups[0].GetType().GetProperty("Value")!.PropertyType);
        var posts = Items(data, "Posts");
        Assert.Same(posts[0], Items(groups[0], "Items")[0]);
    }

    [Fact]
    public async Task CustomGrouper_Enum_ValueIsTheEnum()
    {
        const string grouper = """
                               public sealed class LevelGrouper : IGrouper<Level, Level>
                               {
                                   public IEnumerable<GroupKey<Level>> GetGroups(Level level) { yield return new(level, level.ToString()); }
                               }
                               """;
        var groups = Items(await LoadAsync(Rich("Level", "[GroupBy<LevelGrouper>(\"Levels\")]", grouper), RichJson),
            "Levels");
        Assert.Equal(["Easy", "Hard"], groups.Select(g => Str(g, "Text")).ToArray());
        Assert.Equal("Level", groups[0].GetType().GetProperty("Value")!.PropertyType.Name);
        Assert.Equal(["a", "c"], Keys(groups[0]));
    }

    [Fact]
    public async Task CustomGrouper_MultiKey_ZeroKeySkip_AndCollectionElements()
    {
        const string grouper = """
                               public sealed class TagGrouper : IGrouper<string, string>
                               {
                                   public IEnumerable<GroupKey<string>> GetGroups(string tag)
                                   {
                                       if (tag == "skip") yield break;
                                       yield return new(tag, tag);
                                       yield return new("initial-" + tag[0], "Starts with " + tag[0], "initial-" + tag[0]);
                                   }
                               }
                               """;
        var groups = Items(await LoadAsync(Rich("Tags", "[GroupBy<TagGrouper>(\"Tags\")]", grouper), RichJson), "Tags");
        // Value ascending (case-insensitive): initial-x, initial-y, x1, x2, y1
        Assert.Equal(["initial-x", "initial-y", "x1", "x2", "y1"], groups.Select(g => Str(g, "Slug")).ToArray());
        Assert.Equal(["a", "b"], Keys(groups[0])); // merged by slug, first Text kept
        Assert.Equal("Starts with x", Str(groups[0], "Text"));
        Assert.Equal(["a"], Keys(groups[2])); // "skip" produced no group, "a" still in x1
        Assert.DoesNotContain(groups, g => Str(g, "Slug") == "skip");
    }

    [Fact]
    public async Task CustomGrouper_NonComparableValue_DefaultsToCountDescThenText()
    {
        const string grouper = """
                               public sealed record Range(int Low);
                               public sealed class RangeGrouper : IGrouper<int, Range>
                               {
                                   public IEnumerable<GroupKey<Range>> GetGroups(int words)
                                   {
                                       var low = words / 1000 * 1000;
                                       yield return new(new Range(low), low == 0 ? "Under 1000" : "1000+");
                                   }
                               }
                               """;
        var model = Rich("Words", "[GroupBy<RangeGrouper>(\"Ranges\")]", grouper)
            .Replace("namespace Snap;", "namespace Snap;");
        var posts =
            """[{"slug":"a","title":"A","words":10},{"slug":"b","title":"B","words":20},{"slug":"c","title":"C","words":2000}]""";
        var groups =
            Items(
                await LoadAsync(model,
                    posts.Replace("\"words\"",
                        "\"level\":\"Easy\",\"created\":\"2026-01-01T00:00:00\",\"at\":\"2026-01-01T00:00:00+00:00\",\"tags\":[],\"words\"")),
                "Ranges");
        Assert.Equal(["Under 1000", "1000+"], groups.Select(g => Str(g, "Text")).ToArray());
        Assert.Equal("Range", groups[0].GetType().GetProperty("Value")!.PropertyType.Name);
    }

    [Fact]
    public async Task CustomGrouper_IsCreatedFromBuildTimeDi_WithOptionsFromAppSettings()
    {
        await File.WriteAllTextAsync(Path.Combine(_dir, "appsettings.json"), """{"Buckets":{"Threshold":500}}""", Ct);
        const string extra = """
                             public sealed class BucketOptions { public int Threshold { get; set; } }
                             public sealed class Startup : IBevelDataStartup
                             {
                                 public void ConfigureServices(Microsoft.Extensions.DependencyInjection.IServiceCollection s, Microsoft.Extensions.Configuration.IConfiguration c)
                                     => Microsoft.Extensions.DependencyInjection.OptionsConfigurationServiceCollectionExtensions.Configure<BucketOptions>(s, c.GetSection("Buckets"));
                             }
                             public sealed class ThresholdGrouper(Microsoft.Extensions.Options.IOptions<BucketOptions> options) : IGrouper<int, bool>
                             {
                                 public IEnumerable<GroupKey<bool>> GetGroups(int words)
                                 {
                                     var big = words >= options.Value.Threshold;
                                     yield return new(big, big ? "Long" : "Short");
                                 }
                             }
                             """;
        var groups = Items(await LoadAsync(Rich("Words", "[GroupBy<ThresholdGrouper>(\"Sizes\")]", extra), RichJson),
            "Sizes");
        Assert.Equal(["Short", "Long"],
            groups.Select(g => Str(g, "Text"))
                .ToArray()); // bool is IComparable → default OrderBy "Value" (false first)
    }

    [Fact]
    public async Task Hydration_WithCustomGrouper_DoesNotUseReflection()
    {
        var (_, code, file) =
            await BuildAsync(Rich("Words", "[GroupBy<BucketGrouper>(\"Buckets\")]", BucketGrouper), RichJson);
        const string main = """
                            namespace Snap;
                            public static class Entry
                            {
                                public static int Main()
                                {
                                    if (System.Text.Json.JsonSerializer.IsReflectionEnabledByDefault) { System.Console.WriteLine("reflection still enabled"); return 2; }
                                    var d = new SiteData();
                                    var ok = d.Posts.Buckets.Count == 3 && d.Posts.Buckets[0].Value == 0 && d.Posts.Buckets[2].Text == "Long"
                                        && ReferenceEquals(d.Posts.Buckets[1].Items[0], d.Posts[1])
                                        && d.Posts.Buckets[0].Count == 1;
                                    System.Console.WriteLine(ok ? "OK" : "MISMATCH");
                                    return ok ? 0 : 1;
                                }
                            }
                            """;
        var (exit, output) = SnapshotCompileHarness.RunWithoutReflection(
            await File.ReadAllTextAsync(file, Ct), code, main, Path.Combine(_dir, "run"));
        Assert.True(exit == 0, output);
        Assert.Contains("OK", output);
    }

    [Fact]
    public async Task Hydration_WithBoolAndDateGroups_DoesNotUseReflection()
    {
        var model = Rich("Featured", "[GroupByFlag(\"Featureds\")]")
            .Replace("/*Date*/", "[GroupByDate(\"Months\", GroupPeriod.Month)]");
        var (_, code, file) = await BuildAsync(model, RichJson);
        const string main = """
                            namespace Snap;
                            public static class Entry
                            {
                                public static int Main()
                                {
                                    if (System.Text.Json.JsonSerializer.IsReflectionEnabledByDefault) { System.Console.WriteLine("reflection still enabled"); return 2; }
                                    var d = new SiteData();
                                    var ok = d.Posts.Featureds[0].Value && !d.Posts.Featureds[1].Value && d.Posts.Months[0].Value == new System.DateOnly(2026, 11, 1)
                                        && ReferenceEquals(d.Posts.Months[0].Items[1], d.Posts[1]) && d.Posts.Months[0].Text == "November 2026";
                                    System.Console.WriteLine(ok ? "OK" : "MISMATCH");
                                    return ok ? 0 : 1;
                                }
                            }
                            """;
        var (exit, output) = SnapshotCompileHarness.RunWithoutReflection(
            await File.ReadAllTextAsync(file, Ct), code, main, Path.Combine(_dir, "run2"));
        Assert.True(exit == 0, output);
        Assert.Contains("OK", output);
    }

    [Fact]
    public async Task RegexGroupAndOurGroup_DoNotCollide()
    {
        const string model = """
                             using System.Text.RegularExpressions;
                             namespace Snap;

                             [DataSource("Posts", "Content/posts.json")]
                             public sealed record Post(string Slug, string Title, [GroupBy("Tags")] string[] Tags);

                             public static class Helpers
                             {
                                 public static Group<Post, string>? First(IEnumerable<Group<Post, string>> groups) => groups.FirstOrDefault();
                                 public static Group<Post>? FirstBase(IEnumerable<Group<Post>> groups) => groups.FirstOrDefault();
                                 public static Group Match(string s) => Regex.Match(s, "a").Groups[0];
                             }
                             """;
        var (_, code, file) = await BuildAsync(model);
        SnapshotCompileHarness.CompileAndLoad(await File.ReadAllTextAsync(file, Ct), code);
    }

    // ---- custom grouper diagnostics ----

    [Fact]
    public async Task GrouperNotImplementingInterface_Bevel068()
    {
        var d = await FailAsync(Rich("Words", "[GroupBy<Plain>(\"Buckets\")]", "public sealed class Plain { }"),
            RichJson);
        AssertLocated(d, "BEVEL068");
        Assert.Contains("IGrouper", d.Message);
    }

    [Fact]
    public async Task GrouperValueTypeIncompatible_Bevel069()
    {
        var d = await FailAsync(Rich("Words", "[GroupBy<DateGrouper2>(\"Buckets\")]",
                "public sealed class DateGrouper2 : IGrouper<DateOnly, int> { public IEnumerable<GroupKey<int>> GetGroups(DateOnly d) { yield break; } }"),
            RichJson);
        AssertLocated(d, "BEVEL069");
        Assert.Contains("DateOnly", d.Message);
    }

    [Fact]
    public async Task EmptyText_Bevel070()
    {
        var d = await FailAsync(Rich("Words", "[GroupBy<EmptyGrouper>(\"Buckets\")]",
                "public sealed class EmptyGrouper : IGrouper<int, int> { public IEnumerable<GroupKey<int>> GetGroups(int w) { yield return new(w, \" \"); } }"),
            RichJson);
        AssertLocated(d, "BEVEL070");
    }

    [Fact]
    public async Task SlugCollisionAcrossValues_Bevel071()
    {
        var d = await FailAsync(Rich("Words", "[GroupBy<ClashGrouper>(\"Buckets\")]",
                "public sealed class ClashGrouper : IGrouper<int, int> { public IEnumerable<GroupKey<int>> GetGroups(int w) { yield return new(w, \"Same\"); } }"),
            RichJson);
        AssertLocated(d, "BEVEL071");
        Assert.Contains("'same'", d.Message);
    }

    [Fact]
    public async Task CustomSlugsDifferingOnlyByCase_AreOneRoute_Bevel071()
    {
        // Routes match slugs case-insensitively, so "Foo" and "foo" would make one of the two pages unreachable.
        var d = await FailAsync(Rich("Words", "[GroupBy<CaseGrouper>(\"Buckets\")]",
                "public sealed class CaseGrouper : IGrouper<int, int> { public IEnumerable<GroupKey<int>> GetGroups(int w) { yield return new(1, \"One\", \"Foo\"); yield return new(2, \"Two\", \"foo\"); } }"),
            RichJson);
        AssertLocated(d, "BEVEL071");
        Assert.Contains("case-insensitively", d.Message);
    }

    [Fact]
    public async Task GrouperDependencyMissing_Bevel072_NamesGrouperAndParameter()
    {
        var d = await FailAsync(Rich("Words", "[GroupBy<NeedyGrouper>(\"Buckets\")]",
                "public interface IMissing { }\npublic sealed class NeedyGrouper(IMissing missing) : IGrouper<int, int> { public IEnumerable<GroupKey<int>> GetGroups(int w) { yield break; } }"),
            RichJson);
        AssertLocated(d, "BEVEL072");
        Assert.Contains("NeedyGrouper", d.Message);
        Assert.Contains("'missing'", d.Message);
        Assert.Contains("IBevelDataStartup", d.Message);
    }

    [Fact]
    public async Task GrouperTypeOutsideData_Bevel074()
    {
        var ex = await Assert.ThrowsAsync<PrebuildCompilationException>(() =>
            BuildAsync(Rich("Words", "[GroupBy<NotInData>(\"Buckets\")]"), RichJson));
        Assert.Contains(ex.Errors, static e => e.Contains("BEVEL074") && e.Contains("Data/"));
    }

    [Fact]
    public async Task WrongAttributeForPropertyType_Bevel060_NamesTheRightAttribute()
    {
        var dateOnText = await FailAsync(Rich("Tags", "[GroupByDate(\"Tags\", GroupPeriod.Year)]"), RichJson);
        AssertLocated(dateOnText, "BEVEL060");
        Assert.Contains("[GroupByDate] requires a date property", dateOnText.Message);
        Assert.Contains("[GroupBy(\"Name\")]", dateOnText.Message);

        var textOnDate = await FailAsync(Rich("Date", "[GroupBy(\"Months\")]"), RichJson);
        AssertLocated(textOnDate, "BEVEL060");
        Assert.Contains("[GroupByDate(", textOnDate.Message);

        var textOnBool = await FailAsync(Rich("Featured", "[GroupBy(\"F\")]"), RichJson);
        AssertLocated(textOnBool, "BEVEL060");
        Assert.Contains("[GroupByFlag(", textOnBool.Message);

        var flagOnInt = await FailAsync(Rich("Words", "[GroupByFlag(\"W\")]"), RichJson);
        AssertLocated(flagOnInt, "BEVEL060");
        Assert.Contains("GroupBy<TGrouper>", flagOnInt.Message);
    }

    [Fact]
    public async Task InvalidOptionValues_Bevel067()
    {
        var badFormat = await FailAsync(Rich("Date", "[GroupByDate(\"Months\", GroupPeriod.Month, Format = \"%\")]"),
            RichJson);
        AssertLocated(badFormat, "BEVEL067");

        var sameSlug = await FailAsync(Rich("Featured", "[GroupByFlag(\"F\", \"Ok\", \"ok\")]"), RichJson);
        AssertLocated(sameSlug, "BEVEL067");
    }

    [Fact]
    public async Task SeveralGroupingAttributesOnOneMember_Bevel076()
    {
        var d = await FailAsync(Rich("Tags", "[GroupBy(\"Tags\")] [GroupBy<BucketGrouper>(\"Other\")]", BucketGrouper),
            RichJson);
        AssertLocated(d, "BEVEL076");
        Assert.Contains("only one grouping, reference or processor attribute", d.Message);
    }

    [Fact]
    public async Task UnsupportedTypeMessage_ListsSupportedTypes()
    {
        var d = await FailAsync(Rich("Words", "[GroupBy(\"Words\")]"), RichJson);
        AssertLocated(d, "BEVEL060");
        Assert.Contains("text property", d.Message);
        Assert.Contains("GroupBy<TGrouper>", d.Message);
    }

    [Fact]
    public async Task ValidationAlsoAppliesToDateAndBoolGroups()
    {
        var d = await FailAsync(
            Rich("Date", "[GroupByDate(\"Months\", GroupPeriod.Month)]").Replace("/*Tags*/", "[GroupBy(\"months\")]"),
            RichJson);
        AssertLocated(d, "BEVEL061");
        var key = await FailAsync(Rich("Featured", "[GroupByFlag(\"F\", Key = \"Nope\")]"), RichJson);
        AssertLocated(key, "BEVEL063");
    }

    // ---- constructor discovery ----

    [Fact]
    public async Task PositionalRecordWithParameterlessConstructor_StillGroups()
    {
        var data = await LoadAsync("""
                                   namespace Snap;

                                   [DataSource("Posts", "Content/posts.json")]
                                   public sealed record Post(string Slug, string Title, [GroupBy("Tags")] string[] Tags)
                                   {
                                       public Post() : this("", "", []) { }
                                   }
                                   """);
        Assert.Equal(3, Items(data, "Tags").Count);
    }

    [Fact]
    public async Task ParameterizedConstructorBesideAParameterlessOne_StillGroups()
    {
        var data = await LoadAsync("""
                                   namespace Snap;

                                   [DataSource("Posts", "Content/posts.json")]
                                   public sealed class Post
                                   {
                                       public Post() { }

                                       [System.Text.Json.Serialization.JsonConstructor]
                                       public Post(string slug, string title, [GroupBy("Tags")] string[] tags, [GroupBy("Categories")] string? category)
                                       {
                                           Slug = slug; Title = title; Tags = tags; Category = category;
                                       }

                                       public string Slug { get; init; } = "";
                                       public string Title { get; init; } = "";
                                       public string[] Tags { get; init; } = [];
                                       public string? Category { get; init; }
                                   }
                                   """);
        Assert.Equal(3, Items(data, "Tags").Count);
        Assert.Equal(2, Items(data, "Categories").Count);
    }

    [Fact]
    public async Task AttributeOnParameterAndPropertyOfTheSameMember_Bevel076()
    {
        var d = await FailAsync("""
                                namespace Snap;

                                [DataSource("Posts", "Content/posts.json")]
                                public sealed record Post(string Slug, string Title, [GroupBy("Tags")] [property: GroupBy("Other")] string[] Tags)
                                {
                                    public Post() : this("", "", []) { }
                                }
                                """);
        AssertLocated(d, "BEVEL076");
    }

    [Fact]
    public async Task BevelReference_OnPositionalRecordWithParameterlessConstructor_StillResolves()
    {
        await File.WriteAllTextAsync(Path.Combine(_dir, "Content", "authors.json"), """[{"id":"ada","name":"Ada"}]""",
            Ct);
        var data = await LoadAsync("""
                                   namespace Snap;

                                   [DataSource("Authors", "Content/authors.json")]
                                   public sealed record Author(string Id, string Name);

                                   [DataSource("Posts", "Content/posts.json")]
                                   public sealed record Post(string Slug, string Title, [Reference("Authors")] Author Author)
                                   {
                                       public Post() : this("", "", null!) { }
                                   }
                                   """, """[{"slug":"a","title":"A","authorId":"ada"}]""");
        Assert.Same(Items(data, "Authors")[0], Get(Items(data, "Posts")[0], "Author"));
    }

    // ---- slugs ----

    [Theory]
    [InlineData("C#", "c-sharp")]
    [InlineData("C++", "c-plus-plus")]
    [InlineData("F#", "f-sharp")]
    [InlineData("R&D", "r-and-d")]
    [InlineData("ASP.NET Core", "asp-net-core")]
    [InlineData("Node.js", "node-js")]
    [InlineData("Caf\u00e9 Ol\u00e9", "cafe-ole")]
    [InlineData("  Hello,   World!  ", "hello-world")]
    [InlineData("???", "item")]
    public void Slugify_SpellsOutSymbols(string input, string expected)
    {
        Assert.Equal(expected, BevelSlug.Slugify(input));
    }

    [Fact]
    public async Task DistinctSymbolSpellings_StayDistinctGroups()
    {
        var data = await LoadAsync(Models,
            """[{"slug":"a","title":"A","tags":["C#","C++"]},{"slug":"b","title":"B","tags":["c#"]}]""");
        var tags = Items(data, "Tags");
        Assert.Equal(["c-sharp", "c-plus-plus"], tags.Select(t => Str(t, "Slug")).ToArray());
        Assert.Equal(["a", "b"], Keys(tags[0]));
    }

    [Fact]
    public async Task SpellingsDifferingOnlyByCaseOrSpace_MergeSilently()
    {
        var (result, _, _) = await BuildAsync(Models,
            """[{"slug":"a","title":"A","tags":["Razor"]},{"slug":"b","title":"B","tags":["razor "," RAZOR"]},{"slug":"c","title":"C","tags":["Node  js"]},{"slug":"d","title":"D","tags":["node js"]}]""");
        Assert.DoesNotContain(result.Diagnostics, static d => d.Contains("BEVEL077"));
    }

    [Fact]
    public async Task SpellingsCollidingOnSlug_MergeWithWarning_Bevel077()
    {
        var (result, code, file) = await BuildAsync(Models,
            """[{"slug":"a","title":"A","tags":["Node.js"]},{"slug":"b","title":"B","tags":["Node js","node-js"]}]""");
        var warning = Assert.Single(result.Diagnostics, static d => d.Contains("BEVEL077"));
        Assert.Contains("Models.cs(", warning);
        Assert.Contains(": warning BEVEL077:", warning);
        Assert.Contains("'Node.js', 'Node js', 'node-js'", warning);
        Assert.Contains("merged into one group named 'Node.js'", warning);
        Assert.Contains("\"Slug\":\"node-js\",\"Keys\":[\"a\",\"b\"]", code);

        // The warning points at the attribute.
        var line = int.Parse(warning.Split('(')[1].Split(',')[0]);
        Assert.Contains("[GroupBy(\"Tags\")]", (await File.ReadAllLinesAsync(file, Ct))[line - 1]);
    }

    private const string UniqueModels = """
                                        namespace Snap;

                                        [DataSource("Posts", "Content/posts.json")]
                                        public sealed record Post(
                                            [Unique] string Slug,
                                            string Title);
                                        """;

    [Fact]
    public async Task Unique_CaseOnlyDifference_IsMsBuildWarning_Bevel089_AtAttribute()
    {
        var (result, _, file) = await BuildAsync(UniqueModels,
            """[{"slug":"Intro","title":"A"},{"slug":"intro","title":"B"}]""");
        var warning = Assert.Single(result.Diagnostics, static d => d.Contains("BEVEL089"));
        Assert.Contains("Models.cs(", warning);
        Assert.Contains(": warning BEVEL089:", warning);
        Assert.Contains("'Slug' values 'Intro' ('item #1') and 'intro' ('item #2') differ only by case", warning);
        var line = int.Parse(warning.Split('(')[1].Split(',')[0]);
        Assert.Contains("[Unique]", (await File.ReadAllLinesAsync(file, Ct))[line - 1]);
    }

    private string[] LogLines()
    {
        return File.Exists(LogPath) ? File.ReadAllLines(LogPath) : [];
    }

    private string DisposableModel(string grouperDeclaration, bool fail = false)
    {
        return $$"""
                 namespace Snap;

                 [DataSource("Posts", "Content/posts.json")]
                 public sealed record Post(string Slug, string Title, [GroupBy<ProbeGrouper>("Words")] int Words);

                 public sealed class ProbeGrouper : IGrouper<int, int>, {{grouperDeclaration}}
                 {
                     public IEnumerable<GroupKey<int>> GetGroups(int words)
                     {
                         {{(fail ? "throw new InvalidOperationException(\"boom\");" : "")}}
                         yield return new(words, "W" + words);
                     }
                     {{(grouperDeclaration.Contains("IAsyncDisposable") ? "public System.Threading.Tasks.ValueTask DisposeAsync() { System.IO.File.AppendAllText(@\"" + LogPath + "\", \"async\\n\"); return default; }" : "")}}
                     {{(grouperDeclaration.Contains("IDisposable") ? "public void Dispose() { System.IO.File.AppendAllText(@\"" + LogPath + "\", \"sync\\n\"); }" : "")}}
                 }
                 """;
    }

    [Fact]
    public async Task DisposableGrouper_IsDisposedOnce_OnSuccess()
    {
        await BuildAsync(DisposableModel("IDisposable"), WordsJson);
        Assert.Equal(["sync"], LogLines());
    }

    [Fact]
    public async Task DisposableGrouper_IsDisposedOnce_WhenGroupingThrows()
    {
        var d = await FailAsync(DisposableModel("IDisposable", true), WordsJson);
        Assert.Equal("BEVEL072", d.Id);
        Assert.Equal(["sync"], LogLines());
    }

    [Fact]
    public async Task AsyncDisposableGrouper_IsDisposedOnce_OnSuccessAndFailure()
    {
        await BuildAsync(DisposableModel("IAsyncDisposable"), WordsJson);
        Assert.Equal(["async"], LogLines());
        File.Delete(LogPath);

        await FailAsync(DisposableModel("IAsyncDisposable", true), WordsJson);
        Assert.Equal(["async"], LogLines());
    }

    [Fact]
    public async Task GrouperWithBothInterfaces_PrefersAsyncDispose()
    {
        await BuildAsync(DisposableModel("IAsyncDisposable, IDisposable"), WordsJson);
        Assert.Equal(["async"], LogLines());
    }

    private string DisposableLoader(bool fail, string kind)
    {
        return $$"""
                 namespace Snap;

                 public sealed record Item(string Slug);

                 public sealed class ProbeLoader : IBevelDataLoader<IReadOnlyList<string>>, {{kind}}
                 {
                     public string Name => "Probe";
                     public Task<IReadOnlyList<string>> LoadAsync(BevelLoadContext context, CancellationToken ct = default)
                     {
                         {{(fail ? "throw new InvalidOperationException(\"boom\");" : "")}}
                         return Task.FromResult<IReadOnlyList<string>>(["x"]);
                     }
                     {{(kind == "IAsyncDisposable" ? "public System.Threading.Tasks.ValueTask DisposeAsync() { System.IO.File.AppendAllText(@\"" + LogPath + "\", \"async\\n\"); return default; }" : "public void Dispose() { System.IO.File.AppendAllText(@\"" + LogPath + "\", \"sync\\n\"); }")}}
                 }
                 """;
    }

    [Theory]
    [InlineData("IDisposable", "sync")]
    [InlineData("IAsyncDisposable", "async")]
    public async Task Loader_IsDisposedOnce_OnSuccess(string kind, string expected)
    {
        await BuildAsync(DisposableLoader(false, kind));
        Assert.Equal([expected], LogLines());
    }

    [Theory]
    [InlineData("IDisposable", "sync")]
    [InlineData("IAsyncDisposable", "async")]
    public async Task Loader_IsDisposedOnce_WhenLoadingThrows(string kind, string expected)
    {
        await Assert.ThrowsAnyAsync<Exception>(() => BuildAsync(DisposableLoader(true, kind)));
        Assert.Equal([expected], LogLines());
    }

    [Fact]
    public async Task IdenticalAttributeOnParameterAndProperty_Bevel076()
    {
        var d = await FailAsync("""
                                namespace Snap;

                                [DataSource("Posts", "Content/posts.json")]
                                public sealed record Post(string Slug, string Title, [GroupBy("Tags")] [property: GroupBy("Tags")] string[] Tags);
                                """);
        AssertLocated(d, "BEVEL076");
        Assert.Contains("on the property and", d.Message);
        Assert.Contains("not both", d.Message);
    }

    [Fact]
    public async Task ConflictingOptionsAcrossConstructors_Bevel076_NamesBothDeclarations()
    {
        var d = await FailAsync(TwoCtorTemplate.Replace("/*A*/", "[GroupBy(\"Tags\")]")
            .Replace("/*B*/", "[GroupBy(\"Tags\", TypeName = \"Other\")]"));
        AssertLocated(d, "BEVEL076");
        Assert.Contains("TypeName = Other", d.Message);
        Assert.Contains("Post(String, String, String[])", d.Message);
        Assert.Contains("Post(String, String[])", d.Message);

        var differentKind =
            await FailAsync(TwoCtorTemplate.Replace("/*A*/", "[GroupBy(\"Tags\")]")
                .Replace("/*B*/", "[GroupBy<BucketGrouper>(\"Tags\")]") + "\n" + BucketGrouper);
        Assert.Equal("BEVEL076", differentKind.Id);
    }

    [Fact]
    public async Task IdenticalAttributesAcrossConstructors_CountOnce()
    {
        var data = await LoadAsync(TwoCtorTemplate.Replace("/*A*/", "[GroupBy(\"Tags\", OrderBy = \"Text\")]")
            .Replace("/*B*/", "[GroupBy(\"Tags\", OrderBy = \"Text\")]"));
        Assert.Equal(3, Items(data, "Tags").Count);
    }

    private async Task SeedAuthorsAsync()
    {
        await File.WriteAllTextAsync(Path.Combine(_dir, "Content", "authors.json"), """[{"id":"ada","name":"Ada"}]""",
            Ct);
    }

    [Fact]
    public async Task References_IdenticalAcrossConstructors_Resolve()
    {
        await SeedAuthorsAsync();
        var data = await LoadAsync(
            RefTemplate.Replace("/*A*/", "[Reference(\"Authors\")]")
                .Replace("/*B*/", "[Reference(\"Authors\")]").Replace("/*P*/", ""),
            """[{"slug":"a","authorId":"ada"}]""");
        Assert.Same(Items(data, "Authors")[0], Get(Items(data, "Posts")[0], "Author"));
    }

    [Fact]
    public async Task References_ConflictingAcrossConstructors_Bevel078()
    {
        await SeedAuthorsAsync();
        var d = await FailAsync(
            RefTemplate.Replace("/*A*/", "[Reference(\"Authors\")]")
                .Replace("/*B*/", "[Reference(\"Authors\", Required = false)]").Replace("/*P*/", ""),
            """[{"slug":"a","authorId":"ada"}]""");
        AssertLocated(d, "BEVEL078");
        Assert.Contains("[Reference]", d.Message);
        Assert.Contains("Required = False", d.Message);
    }

    [Fact]
    public async Task References_ParameterAndPropertyBoth_Bevel078()
    {
        await SeedAuthorsAsync();
        var d = await FailAsync(
            RefTemplate.Replace("/*A*/", "[Reference(\"Authors\")]").Replace("/*B*/", "")
                .Replace("/*P*/", "[Reference(\"Authors\")]"),
            """[{"slug":"a","authorId":"ada"}]""");
        AssertLocated(d, "BEVEL078");
        Assert.Contains("not both", d.Message);
    }
}
