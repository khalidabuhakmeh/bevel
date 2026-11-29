using System.Collections;
using System.Reflection;
using System.Text.Json.Serialization;
using Bevel.Prebuild;
using Bevel.SampleBlog;
using Xunit;

namespace Bevel.Tests;

/// <summary>
///     Generated BevelData.g.cs: source-generated JSON hydration, shared reference identity for [Reference] members,
///     and build-time round-trip validation.
/// </summary>
public sealed class SnapshotDataTests : IDisposable
{
    private const string Models = """
                                  namespace Snap;

                                  [DataSource("Authors", "Content/authors.json")]
                                  public sealed record Author(string Id, string Name);

                                  public enum Level { Draft, Final }

                                  [DataSource("Posts", "Content/posts.json")]
                                  public sealed record Post(string Title, DateOnly Date, Level Level, [Reference("Authors")] Author Author);

                                  [DataSource("Books", "Content/books.json")]
                                  public sealed record Book(string Title, [Reference("Authors", From = "authors")] IReadOnlyList<Author> Writers, [Reference("Authors", From = "editors")] Author[] Editors);
                                  """;

    private const string AuthorsJson = """[{"id":"ada","name":"Ada"},{"id":"khalid","name":"Khalid"}]""";

    private const string PostsJson = """
                                     [
                                       {"title":"One","date":"2026-01-02","level":"Final","authorId":"ada"},
                                       {"title":"Two","date":"2026-02-03","level":"Draft","authorId":"khalid"},
                                       {"title":"Three","date":"2026-03-04","level":"Final","authorId":"ada"}
                                     ]
                                     """;

    private const string BooksJson = """[{"title":"B","authors":["ada","khalid"],"editors":["khalid"]}]""";
    private readonly string _dir = Path.Combine(Path.GetTempPath(), $"bevel-snapshot-tests-{Guid.NewGuid():N}");

    public SnapshotDataTests()
    {
        Directory.CreateDirectory(Path.Combine(_dir, "Content"));
        Directory.CreateDirectory(Path.Combine(_dir, "Data"));
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        if (Directory.Exists(_dir)) Directory.Delete(_dir, true);
    }

    private async Task<(PrebuildResult Result, string Code, string ModelsFile)> BuildAsync(string models,
        params (string File, string Content)[] content)
    {
        var file = Path.Combine(_dir, "Data", "Models.cs");
        await File.WriteAllTextAsync(file, models, Ct);
        foreach (var (name, text) in content)
            await File.WriteAllTextAsync(Path.Combine(_dir, "Content", name), text, Ct);
        var result = await PrebuildEngine.RunAsync(new PrebuildOptions
        {
            ProjectDirectory = _dir,
            OutputDirectory = Path.Combine(_dir, "obj"),
            RootNamespace = "Snap",
            SourceFiles = [file]
        }, Ct);
        return (result, await SnapshotCompileHarness.ReadGeneratedAsync(result.GeneratedFilePath, Ct), file);
    }

    [Fact]
    public async Task ReferencesAreSharedInstances_AndSnapshotStoresOnlyKeys()
    {
        var (_, code, file) = await BuildAsync(Models,
            ("authors.json", AuthorsJson), ("posts.json", PostsJson), ("books.json", BooksJson));

        // No duplicated author payloads: members are keys only.
        Assert.Contains("\"Author\":\"ada\"", code);
        Assert.Contains("\"Writers\":[\"ada\",\"khalid\"]", code);
        Assert.DoesNotContain("\"Author\":{", code);
        Assert.Equal(1, Count(code, "\"Name\":\"Ada\""));

        var asm = SnapshotCompileHarness.CompileAndLoad(await File.ReadAllTextAsync(file, Ct), code);
        var data = Activator.CreateInstance(asm.GetType("Snap.SiteData")!)!;
        var authors = Items(data, "Authors");
        var posts = Items(data, "Posts");
        var ada = authors.Single(a => (string)Get(a, "Id")! == "ada");
        var khalid = authors.Single(a => (string)Get(a, "Id")! == "khalid");

        Assert.Equal(3, posts.Count);
        Assert.Same(ada, Get(posts[0], "Author"));
        Assert.Same(khalid, Get(posts[1], "Author"));
        Assert.Same(ada, Get(posts[2], "Author"));

        var book = Items(data, "Books").Single();
        var writers = ((IEnumerable)Get(book, "Writers")!).Cast<object>().ToList();
        Assert.Same(ada, writers[0]);
        Assert.Same(khalid, writers[1]);
        var editors = (Array)Get(book, "Editors")!;
        Assert.Same(khalid, editors.GetValue(0));

        // string enums and DateOnly still round-trip through the source-generated context
        Assert.Equal("Final", Get(posts[0], "Level")!.ToString());
        Assert.Equal(new DateOnly(2026, 2, 3), (DateOnly)Get(posts[1], "Date")!);

        // the context is the source-generated one
        var ctx = asm.GetType("Snap.SiteData")!.GetNestedTypes(BindingFlags.NonPublic)
            .Single(t => typeof(JsonSerializerContext).IsAssignableFrom(t));
        Assert.True(typeof(JsonSerializerContext).IsAssignableFrom(ctx));
        Assert.NotNull(ctx.GetProperty("Default"));
    }

    [Fact]
    public async Task Hydration_DoesNotUseReflectionBasedSerialization()
    {
        var (_, code, file) = await BuildAsync(Models,
            ("authors.json", AuthorsJson), ("posts.json", PostsJson), ("books.json", BooksJson));

        const string main = """
                            namespace Snap;
                            public static class Entry
                            {
                                public static int Main()
                                {
                                    if (System.Text.Json.JsonSerializer.IsReflectionEnabledByDefault) { System.Console.WriteLine("reflection still enabled"); return 2; }
                                    var d = new SiteData();
                                    var ok = ReferenceEquals(d.Posts[0].Author, d.Authors.Single(a => a.Id == "ada"))
                                        && ReferenceEquals(d.Posts[1].Author, d.Authors[1])
                                        && ReferenceEquals(d.Books[0].Writers[1], d.Authors[1])
                                        && ReferenceEquals(d.Books[0].Editors[0], d.Authors[1])
                                        && d.Posts[0].Level == Level.Final && d.Posts[1].Date == new System.DateOnly(2026, 2, 3);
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
    public async Task GeneratedFile_HasSnapshotNamesAndExplanatoryHeader()
    {
        var (_, code, _) = await BuildAsync(Models, ("authors.json", AuthorsJson), ("posts.json", PostsJson),
            ("books.json", BooksJson));
        Assert.StartsWith("// <auto-generated />", code);
        Assert.Contains("froze their results", code);
        Assert.Contains("GetManifestResourceStream", code);
        Assert.Contains("Bevel.Data.", code);
        Assert.DoesNotContain("GetJson_", code);
        Assert.Contains("JsonSerializerContext", code);
        Assert.Contains("public partial interface ISiteData", code);
    }

    [Fact]
    public async Task CustomInterfaceAndClassNames_StillWork()
    {
        var file = Path.Combine(_dir, "Data", "Models.cs");
        await File.WriteAllTextAsync(file, Models, Ct);
        await File.WriteAllTextAsync(Path.Combine(_dir, "Content", "authors.json"), AuthorsJson, Ct);
        await File.WriteAllTextAsync(Path.Combine(_dir, "Content", "posts.json"), PostsJson, Ct);
        await File.WriteAllTextAsync(Path.Combine(_dir, "Content", "books.json"), BooksJson, Ct);
        var result = await PrebuildEngine.RunAsync(new PrebuildOptions
        {
            ProjectDirectory = _dir,
            OutputDirectory = Path.Combine(_dir, "obj"),
            RootNamespace = "Snap",
            InterfaceName = "IMyData",
            ClassName = "MyData",
            SourceFiles = [file]
        }, Ct);
        var code = await SnapshotCompileHarness.ReadGeneratedAsync(result.GeneratedFilePath, Ct);
        Assert.Contains("public sealed partial class MyData : IMyData", code);
        Assert.Contains("private sealed partial class __BevelJsonContext", code);
        var asm = SnapshotCompileHarness.CompileAndLoad(await File.ReadAllTextAsync(file, Ct), code);
        Assert.NotNull(asm.GetType("Snap.MyData"));
    }

    [Fact]
    public async Task CodeLoader_EmbeddingReferencedItems_WithoutBevelReference_StaysEmbeddedCopies()
    {
        const string models = """
                              namespace Snap;
                              public sealed record Author(string Id, string Name);
                              public sealed record Post(string Title, Author Author);
                              [DataSet("Authors")]
                              public sealed class AuthorsLoader : IBevelDataLoader<IReadOnlyList<Author>>
                              {
                                  public string Name => "Authors";
                                  public Task<IReadOnlyList<Author>> LoadAsync(BevelLoadContext c, CancellationToken ct = default)
                                      => Task.FromResult<IReadOnlyList<Author>>([new("ada", "Ada")]);
                              }
                              [DependsOn("Authors")]
                              public sealed class PostsLoader : IBevelDataLoader<IReadOnlyList<Post>>
                              {
                                  public string Name => "Posts";
                                  public Task<IReadOnlyList<Post>> LoadAsync(BevelLoadContext c, CancellationToken ct = default)
                                      => Task.FromResult<IReadOnlyList<Post>>([new("P", c.Get<IReadOnlyList<Author>>("Authors")[0])]);
                              }
                              """;
        var (_, code, file) = await BuildAsync(models);
        Assert.Contains("\"Author\":{\"Id\":\"ada\",\"Name\":\"Ada\"}", code);
        var asm = SnapshotCompileHarness.CompileAndLoad(await File.ReadAllTextAsync(file, Ct), code);
        var data = Activator.CreateInstance(asm.GetType("Snap.SiteData")!)!;
        Assert.NotSame(Items(data, "Authors")[0], Get(Items(data, "Posts")[0], "Author"));
    }

    [Fact]
    public void SampleBlog_PostAuthors_AreTheSameInstancesAsDataAuthors()
    {
        var data = new SiteData();
        Assert.NotEmpty(data.Posts);
        foreach (var post in data.Posts)
            Assert.True(ReferenceEquals(post.Author, data.Authors.Single(a => a.Id == post.Author.Id)));
        Assert.True(typeof(JsonSerializerContext).IsAssignableFrom(typeof(SiteData)
            .GetNestedTypes(BindingFlags.NonPublic).Single(t => typeof(JsonSerializerContext).IsAssignableFrom(t))));
    }

    // ---- build-time round-trip validation --------------------------------------------------------------------

    private async Task<BevelDataGraphException> FailsAsync(string models)
    {
        var file = Path.Combine(_dir, "Data", "Models.cs");
        await File.WriteAllTextAsync(file, models, Ct);
        return await Assert.ThrowsAsync<BevelDataGraphException>(() => PrebuildEngine.RunAsync(new PrebuildOptions
        {
            ProjectDirectory = _dir,
            OutputDirectory = Path.Combine(_dir, "obj"),
            RootNamespace = "Snap",
            SourceFiles = [file]
        }, Ct));
    }

    private static string Loader(string itemType, string expression, string name = "Items")
    {
        return $$"""
                 [DataSet("{{name}}")]
                 public sealed class {{name}}Loader : IBevelDataLoader<IReadOnlyList<{{itemType}}>>
                 {
                     public string Name => "{{name}}";
                     public Task<IReadOnlyList<{{itemType}}>> LoadAsync(BevelLoadContext c, CancellationToken ct = default)
                         => Task.FromResult<IReadOnlyList<{{itemType}}>>({{expression}});
                 }
                 """;
    }

    [Fact]
    public async Task RoundTrip_HappyPath_Passes()
    {
        var (result, _, _) =
            await BuildAsync("namespace Snap;\npublic sealed record Item(string Name, int Count, string[] Tags);\n" +
                             Loader("Item", "[new(\"a\", 1, [\"x\"])]"));
        Assert.Equal(["Items"], result.DatasetNames);
    }

    [Fact]
    public async Task RoundTrip_PrivateSetter_IsReported_WithLocationAndGuidance()
    {
        var ex = await FailsAsync("""
                                  namespace Snap;
                                  public sealed class Item { public string Name { get; set; } = ""; public string Secret { get; private set; } = ""; public static Item Make() => new() { Name = "n", Secret = "s" }; }
                                  """ + "\n" + Loader("Item", "[Item.Make()]"));
        var d = Assert.Single(ex.Diagnostics);
        Assert.Equal("BEVEL050", d.Id);
        Assert.True(d.IsError);
        Assert.Contains("'Items'", d.Message);
        Assert.Contains("Snap.Item", d.Message);
        Assert.Contains("$[0].Secret", d.Message);
        Assert.Contains("get and set/init", d.Message);
        Assert.EndsWith("Models.cs", d.File);
        Assert.Matches(@"Models\.cs\(\d+,\d+\): error BEVEL050:", d.ToString());
    }

    [Fact]
    public async Task RoundTrip_InterfaceTypedMember_IsReported()
    {
        var ex = await FailsAsync("""
                                  namespace Snap;
                                  public interface IShape { string Kind { get; } }
                                  public sealed record Circle(string Kind) : IShape;
                                  public sealed record Item(string Name, IShape Shape);
                                  """ + "\n" + Loader("Item", "[new(\"a\", new Circle(\"circle\"))]"));
        var d = Assert.Single(ex.Diagnostics);
        Assert.Equal("BEVEL050", d.Id);
        Assert.Contains("'Items'", d.Message);
        Assert.Contains("IShape", d.Message);
        Assert.Contains("polymorphic", d.Message);
    }

    [Fact]
    public async Task RoundTrip_Cycle_IsReportedAsCycle()
    {
        var ex = await FailsAsync("""
                                  namespace Snap;
                                  public sealed class Node { public string Name { get; set; } = ""; public Node? Next { get; set; } }
                                  [DataSet("Items")]
                                  public sealed class ItemsLoader : IBevelDataLoader<IReadOnlyList<Node>>
                                  {
                                      public string Name => "Items";
                                      public Task<IReadOnlyList<Node>> LoadAsync(BevelLoadContext c, CancellationToken ct = default)
                                      {
                                          var n = new Node { Name = "a" };
                                          n.Next = n;
                                          return Task.FromResult<IReadOnlyList<Node>>([n]);
                                      }
                                  }
                                  """);
        var d = Assert.Single(ex.Diagnostics);
        Assert.Equal("BEVEL051", d.Id);
        Assert.Contains("'Items'", d.Message);
        Assert.Contains("cycle", d.Message, StringComparison.OrdinalIgnoreCase);
    }

    // ---- BEVEL052: unsupported [Reference] shapes ---------------------------------------------------------

    [Theory]
    [InlineData("string Author", "must reference a class or record type")]
    [InlineData("int Author", "must reference a class or record type")]
    [InlineData("HashSet<Author> Author", "unsupported collection type")]
    [InlineData("Dictionary<string, Author> Author", "unsupported type")]
    public async Task UnsupportedReferenceShape_FailsWithBevel052_AtDeclaringType(string member, string expected)
    {
        await File.WriteAllTextAsync(Path.Combine(_dir, "Content", "authors.json"), AuthorsJson, Ct);
        await File.WriteAllTextAsync(Path.Combine(_dir, "Content", "posts.json"),
            """[{"title":"One","authorId":"ada"}]""", Ct);
        var ex = await FailsAsync($$"""
                                    namespace Snap;
                                    [DataSource("Authors", "Content/authors.json")]
                                    public sealed record Author(string Id, string Name);
                                    [DataSource("Posts", "Content/posts.json")]
                                    public sealed record Post(string Title, [Reference("Authors")] {{member}});
                                    """);
        var d = Assert.Single(ex.Diagnostics, x => x.Id == "BEVEL052");
        Assert.True(d.IsError);
        Assert.Matches(@"Models\.cs\(\d+,\d+\): error BEVEL052:", d.ToString());
        Assert.Contains("'Posts'", d.Message);
        Assert.Contains("Post.Author", d.Message);
        Assert.Contains(expected, d.Message);
        if (expected.Contains("collection") || expected.Contains("unsupported type"))
            Assert.Contains("IReadOnlyList<T>", d.Message);
    }

    [Theory]
    [InlineData("Default")]
    [InlineData("Options")]
    [InlineData("GeneratedSerializerOptions")]
    [InlineData("GetTypeInfo")]
    [InlineData("SiteDataJsonContext")]
    [InlineData("class")]
    public async Task DatasetNames_CollidingWithContextMembers_CompileAndHydrate(string name)
    {
        var models = $$"""
                       namespace Snap;
                       public sealed record Item(string Name);
                       [DataSet("{{name}}")]
                       public sealed class L : IBevelDataLoader<IReadOnlyList<Item>>
                       {
                           public string Name => "{{name}}";
                           public Task<IReadOnlyList<Item>> LoadAsync(BevelLoadContext c, CancellationToken ct = default)
                               => Task.FromResult<IReadOnlyList<Item>>([new("x")]);
                       }
                       """;
        var (result, code, file) = await BuildAsync(models);
        var asm = SnapshotCompileHarness.CompileAndLoad(await File.ReadAllTextAsync(file, Ct), code);
        var data = Activator.CreateInstance(asm.GetType("Snap.SiteData")!)!;
        var prop = result.DatasetNames[0].Replace("class", "class");
        var items = ((IEnumerable)data.GetType().GetProperty(prop)!.GetValue(data)!).Cast<object>().ToList();
        Assert.Equal("x", Get(Assert.Single(items), "Name"));
    }

    private static string TwoLoaders(params string[] names)
    {
        return "namespace Snap;\npublic sealed record Item(string Name);\n" + string.Join("\n", names.Select((n, i) =>
            $$"""
              [DataSet("{{n}}")]
              public sealed class L{{i}} : IBevelDataLoader<IReadOnlyList<Item>>
              {
                  public string Name => "{{n}}";
                  public Task<IReadOnlyList<Item>> LoadAsync(BevelLoadContext c, CancellationToken ct = default)
                      => Task.FromResult<IReadOnlyList<Item>>([new("{{n}}")]);
              }
              """));
    }

    private async Task<(string Code, Assembly Asm)> BuildCustomAsync(string models, string className)
    {
        var file = Path.Combine(_dir, "Data", "Models.cs");
        await File.WriteAllTextAsync(file, models, Ct);
        var result = await PrebuildEngine.RunAsync(new PrebuildOptions
        {
            ProjectDirectory = _dir,
            OutputDirectory = Path.Combine(_dir, "obj"),
            RootNamespace = "Snap",
            ClassName = className,
            InterfaceName = "I" + className,
            SourceFiles = [file]
        }, Ct);
        var code = await SnapshotCompileHarness.ReadGeneratedAsync(result.GeneratedFilePath, Ct);
        return (code, SnapshotCompileHarness.CompileAndLoad(models, code));
    }

    [Fact]
    public async Task CustomClassName_Colliding_WithDatasetTypeInfoName_CompilesAndHydrates()
    {
        // context class = Dataset_FooJsonContext; dataset FooJsonContext would otherwise get TypeInfoPropertyName Dataset_FooJsonContext
        var (_, asm) = await BuildCustomAsync(TwoLoaders("FooJsonContext"), "Dataset_Foo");
        var data = Activator.CreateInstance(asm.GetType("Snap.Dataset_Foo")!)!;
        Assert.Equal("FooJsonContext", Get(Assert.Single(Items(data, "FooJsonContext")), "Name"));
    }

    [Fact]
    public async Task DatasetNames_SanitizingToTheSameIdentifier_FailWithBevel053_AtBothDeclaringTypes()
    {
        var ex = await FailsAsync(TwoLoaders("my-data", "my_data"));
        Assert.Equal(2, ex.Diagnostics.Count);
        Assert.All(ex.Diagnostics, d =>
        {
            Assert.Equal("BEVEL053", d.Id);
            Assert.Matches(@"Models\.cs\(\d+,\d+\): error BEVEL053:", d.ToString());
            Assert.Contains("'my-data'", d.Message);
            Assert.Contains("'my_data'", d.Message);
            Assert.Contains("property 'my_data'", d.Message);
            Assert.Contains("Rename one dataset", d.Message);
        });
        Assert.NotEqual(ex.Diagnostics[0].Line, ex.Diagnostics[1].Line);
    }

    [Fact]
    public async Task InterfaceNamedLikeTheOldContextName_NoLongerCollides_AndHydrates()
    {
        var file = Path.Combine(_dir, "Data", "Models.cs");
        var models = TwoLoaders("A");
        await File.WriteAllTextAsync(file, models, Ct);
        var result = await PrebuildEngine.RunAsync(new PrebuildOptions
        {
            ProjectDirectory = _dir,
            OutputDirectory = Path.Combine(_dir, "obj"),
            RootNamespace = "Snap",
            ClassName = "SiteData",
            InterfaceName = "SiteDataJsonContext",
            SourceFiles = [file]
        }, Ct);
        var code = await SnapshotCompileHarness.ReadGeneratedAsync(result.GeneratedFilePath, Ct);
        var asm = SnapshotCompileHarness.CompileAndLoad(models, code);
        var data = Activator.CreateInstance(asm.GetType("Snap.SiteData")!)!;
        Assert.Equal("A", Get(Assert.Single(Items(data, "A")), "Name"));
    }

    [Theory]
    [InlineData("Same", "Same", "both 'Same'")]
    [InlineData("IData", "not valid", "not a valid C# type identifier")]
    [InlineData("class", "Data", "not a valid C# type identifier")]
    public async Task InvalidOrEqualGeneratedTypeNames_FailWithBevel054(string iface, string cls, string expected)
    {
        var file = Path.Combine(_dir, "Data", "Models.cs");
        await File.WriteAllTextAsync(file, TwoLoaders("A"), Ct);
        var ex = await Assert.ThrowsAsync<BevelDataGraphException>(() => PrebuildEngine.RunAsync(new PrebuildOptions
        {
            ProjectDirectory = _dir,
            OutputDirectory = Path.Combine(_dir, "obj"),
            RootNamespace = "Snap",
            ClassName = cls,
            InterfaceName = iface,
            SourceFiles = [file]
        }, Ct));
        var d = Assert.Single(ex.Diagnostics);
        Assert.Equal("BEVEL054", d.Id);
        Assert.StartsWith("BevelPrebuild: error BEVEL054:", d.ToString());
        Assert.Contains(expected, d.Message);
    }

    [Fact]
    public async Task GeneratedTypeNameEqualToDatasetTypeInSameNamespace_FailsWithBevel054()
    {
        var file = Path.Combine(_dir, "Data", "Models.cs");
        await File.WriteAllTextAsync(file, TwoLoaders("A"), Ct); // record Item lives in namespace Snap
        var ex = await Assert.ThrowsAsync<BevelDataGraphException>(() => PrebuildEngine.RunAsync(new PrebuildOptions
        {
            ProjectDirectory = _dir,
            OutputDirectory = Path.Combine(_dir, "obj"),
            RootNamespace = "Snap",
            ClassName = "Item",
            InterfaceName = "IItem",
            SourceFiles = [file]
        }, Ct));
        var d = Assert.Single(ex.Diagnostics);
        Assert.Equal("BEVEL054", d.Id);
        Assert.Contains("Snap.Item", d.Message);
    }

    [Fact]
    public async Task DatasetNamedLikeTheDataClass_FailsWithBevel053()
    {
        var ex = await FailsAsync(TwoLoaders("SiteData"));
        var d = Assert.Single(ex.Diagnostics);
        Assert.Equal("BEVEL053", d.Id);
        Assert.Contains("generated data class 'SiteData'", d.Message);
    }

    [Theory]
    [InlineData("ReferenceOptions")]
    [InlineData("Snapshot_Other")]
    [InlineData("_lazy_Other")]
    public async Task InternalHelperLookalikeNames_KeepTheirExactPublicName(string name)
    {
        var (_, asm) = await BuildCustomAsync(TwoLoaders(name, "Other"), "SiteData");
        var data = Activator.CreateInstance(asm.GetType("Snap.SiteData")!)!;
        Assert.Equal(name, Get(Assert.Single(Items(data, name)), "Name"));
        Assert.Equal("Other", Get(Assert.Single(Items(data, "Other")), "Name"));
    }

    [Fact]
    public async Task InternalReferenceHelperNames_NeverCollideWithPublicDatasetNames()
    {
        await File.WriteAllTextAsync(Path.Combine(_dir, "Content", "authors.json"), AuthorsJson, Ct);
        await File.WriteAllTextAsync(Path.Combine(_dir, "Content", "posts.json"), PostsJson, Ct);
        await File.WriteAllTextAsync(Path.Combine(_dir, "Content", "books.json"), BooksJson, Ct);
        var odd = new[]
        {
            "_refIndex_0Value", "__BevelReferenceOptions", "__BevelCreateReferenceOptions", "__BevelRefIndex_0",
            "__bevelRefIndex_1"
        };
        var extra = TwoLoaders(odd).Replace("namespace Snap;\npublic sealed record Item(string Name);\n",
            "public sealed record Item(string Name);\n");
        var (_, asm) = await BuildCustomAsync(Models + "\n" + extra, "SiteData");
        var type = asm.GetType("Snap.SiteData")!;
        var data = Activator.CreateInstance(type)!;
        foreach (var n in odd) Assert.Equal(n, Get(Assert.Single(Items(data, n)), "Name"));
        // reference identity still works alongside the lookalike names
        Assert.Same(Items(data, "Authors")[0], Get(Items(data, "Posts")[0], "Author"));
    }

    private static int Count(string text, string needle)
    {
        var n = 0;
        for (var i = text.IndexOf(needle, StringComparison.Ordinal);
             i >= 0;
             i = text.IndexOf(needle, i + needle.Length, StringComparison.Ordinal)) n++;
        return n;
    }

    private static object? Get(object o, string name)
    {
        return o.GetType().GetProperty(name)!.GetValue(o);
    }

    private static List<object> Items(object data, string name)
    {
        return ((IEnumerable)Get(data, name)!).Cast<object>().ToList();
    }
}
