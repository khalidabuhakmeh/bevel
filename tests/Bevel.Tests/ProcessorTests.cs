using System.Collections;
using Bevel.Prebuild;
using Xunit;

namespace Bevel.Tests;

/// <summary>[Process&lt;T&gt;]: build-time computed members, DI, disposal, ordering and diagnostics.</summary>
public sealed class ProcessorTests : IDisposable
{
    private const string Counters = """
                                    public sealed class WordCounter : IProcessor<string, int>
                                    {
                                        public int Process(string text) => text.Split(' ', System.StringSplitOptions.RemoveEmptyEntries).Length;
                                    }
                                    public sealed class Shout : IProcessor<string, string>
                                    {
                                        public string Process(string text) => text.ToUpperInvariant() + "!";
                                    }
                                    """;

    private const string JsonModel = """
                                     namespace Snap;

                                     [DataSource("Posts", "Content/posts.json")]
                                     public sealed record Post(
                                         string Slug,
                                         string Body,
                                         [Process<WordCounter>(nameof(Body))] int Words,
                                         [Process<Shout>(nameof(Body))] string Loud);

                                     /*Extra*/
                                     """;

    private const string Posts = """[{"slug":"a","body":"one two three","words":99},{"slug":"b","body":"x y"}]""";

    private readonly string _dir = Path.Combine(Path.GetTempPath(), $"bevel-proc-tests-{Guid.NewGuid():N}");

    public ProcessorTests()
    {
        Directory.CreateDirectory(Path.Combine(_dir, "Content"));
        Directory.CreateDirectory(Path.Combine(_dir, "Data"));
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private string LogPath => Path.Combine(_dir, "dispose.log");

    public void Dispose()
    {
        if (Directory.Exists(_dir)) Directory.Delete(_dir, true);
    }

    private static string Model(string extra = Counters, string template = JsonModel)
    {
        return template.Replace("/*Extra*/", extra);
    }

    private async Task<(PrebuildResult Result, string Code, string File)> BuildAsync(string models,
        Dictionary<string, string>? content = null)
    {
        var file = Path.Combine(_dir, "Data", "Models.cs");
        await File.WriteAllTextAsync(file, models, Ct);
        foreach (var (rel, text) in content ?? new Dictionary<string, string> { ["posts.json"] = Posts })
        {
            var p = Path.Combine(_dir, "Content", rel);
            Directory.CreateDirectory(Path.GetDirectoryName(p)!);
            await File.WriteAllTextAsync(p, text, Ct);
        }

        var result = await PrebuildEngine.RunAsync(new PrebuildOptions
        {
            ProjectDirectory = _dir,
            OutputDirectory = Path.Combine(_dir, "obj"),
            RootNamespace = "Snap",
            SourceFiles = [file]
        }, Ct);
        return (result, await SnapshotCompileHarness.ReadGeneratedAsync(result.GeneratedFilePath, Ct), file);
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

    private static object? Get(object o, string name)
    {
        return o.GetType().GetProperty(name)!.GetValue(o);
    }

    private static List<object> Items(object data, string name)
    {
        var owner = data.GetType().GetProperty(name) is not null
            ? data
            : data.GetType().GetProperties().Select(p => p.GetValue(data))
                .First(v => v?.GetType().GetProperty(name) is not null)!;
        return ((IEnumerable)Get(owner, name)!).Cast<object>().ToList();
    }

    private static void AssertLocated(BevelDiagnostic d, string id)
    {
        Assert.Equal(id, d.Id);
        Assert.True(d.IsError);
        Assert.Contains("Models.cs(", d.ToString());
        Assert.Contains($"): error {id}:", d.ToString());
    }

    [Fact]
    public async Task Json_IntAndStringResults_ProcessorWinsOverFileValue_AndSurviveSnapshot()
    {
        var posts = Items(await LoadAsync(Model()), "Posts");
        Assert.Equal([3, 2], posts.Select(p => (int)Get(p, "Words")!).ToArray());
        Assert.Equal(["ONE TWO THREE!", "X Y!"], posts.Select(p => (string)Get(p, "Loud")!).ToArray());
    }

    [Fact]
    public async Task SingleObjectDataset_IsProcessed()
    {
        var model = Model(template: JsonModel.Replace("content/posts.json", "x").Replace("Content/posts.json",
            "Content/post.json"));
        var data = await LoadAsync(model,
            new Dictionary<string, string> { ["post.json"] = """{"slug":"a","body":"one two"}""" });
        var post = Get(data, "Posts")!;
        Assert.Equal(2, (int)Get(post, "Words")!);
    }

    [Fact]
    public async Task Markdown_Dataset_ProcessesRawMarkdown_AndFrontMatterValueIsIgnored()
    {
        const string model = """
                             namespace Snap;

                             [DataSource("Posts", "Content/posts/*.md")]
                             public sealed record Post(
                                 string Slug,
                                 string Title,
                                 string RawMarkdown,
                                 [Process<WordCounter>(nameof(RawMarkdown))] int WordCount,
                                 [Process<Shout>(nameof(Title))] string Html);
                             """;
        var data = await LoadAsync(model + Counters.Insert(0, "\n"), new Dictionary<string, string>
        {
            ["posts/hello.md"] = "---\ntitle: Hi\nwordCount: 500\n---\nfour words in here\n"
        });
        var post = Assert.Single(Items(data, "Posts"));
        Assert.Equal(4, (int)Get(post, "WordCount")!); // processor wins over front matter, no error
        Assert.Equal("HI!", Get(post, "Html")); // 'Html' is allowed: no BEVEL080 because it is processed
    }

    [Fact]
    public async Task Xml_Dataset_IsProcessed()
    {
        const string model = """
                             namespace Snap;

                             [DataSource("Items", "Content/items.xml", Element = "item")]
                             public sealed class Item
                             {
                                 public string Body { get; set; } = "";
                                 [Process<WordCounter>(nameof(Body))] public int Words { get; set; }
                             }
                             """;
        var data = await LoadAsync(model + Counters.Insert(0, "\n"), new Dictionary<string, string>
        {
            ["items.xml"] = "<items><item><Body>a b c</Body></item><item><Body>d</Body></item></items>"
        });
        Assert.Equal([3, 1], Items(data, "Items").Select(i => (int)Get(i, "Words")!).ToArray());
    }

    [Fact]
    public async Task Processor_IsCreatedFromBuildTimeDi_WithConstructorInjection()
    {
        const string extra = """
                             public sealed class Settings { public int Boost { get; set; } = 10; }
                             public sealed class Startup : IBevelDataStartup
                             {
                                 public void ConfigureServices(Microsoft.Extensions.DependencyInjection.IServiceCollection s, Microsoft.Extensions.Configuration.IConfiguration c)
                                     => Microsoft.Extensions.DependencyInjection.ServiceCollectionServiceExtensions.AddSingleton(s, new Settings());
                             }
                             public sealed class WordCounter(Settings settings) : IProcessor<string, int>
                             {
                                 public int Process(string text) => text.Split(' ').Length + settings.Boost;
                             }
                             public sealed class Shout : IProcessor<string, string> { public string Process(string t) => t; }
                             """;
        var posts = Items(await LoadAsync(Model(extra)), "Posts");
        Assert.Equal([13, 12], posts.Select(p => (int)Get(p, "Words")!).ToArray());
    }

    [Fact]
    public async Task MissingService_Bevel086()
    {
        const string extra = """
                             public interface IMissing { }
                             public sealed class WordCounter(IMissing m) : IProcessor<string, int> { public int Process(string t) => 0; }
                             public sealed class Shout : IProcessor<string, string> { public string Process(string t) => t; }
                             """;
        var d = await FailAsync(Model(extra));
        AssertLocated(d, "BEVEL086");
        Assert.Contains("IMissing", d.Message);
    }

    // ---- disposal ----

    private string DisposableModel(string kind, bool throwing)
    {
        var dispose = kind == "async"
            ? $"public System.Threading.Tasks.ValueTask DisposeAsync() {{ System.IO.File.AppendAllText(@\"{LogPath}\", \"async\\n\"); return default; }}"
            : $"public void Dispose() {{ System.IO.File.AppendAllText(@\"{LogPath}\", \"sync\\n\"); }}";
        var iface = kind == "async" ? "System.IAsyncDisposable" : "System.IDisposable";
        return Model($$"""
                       public sealed class WordCounter : IProcessor<string, int>, {{iface}}
                       {
                           public int Process(string text) {{(throwing ? "=> throw new System.InvalidOperationException(\"boom\");" : "=> 1;")}}
                           {{dispose}}
                       }
                       public sealed class Shout : IProcessor<string, string> { public string Process(string t) => t; }
                       """);
    }

    [Theory]
    [InlineData("sync")]
    [InlineData("async")]
    public async Task DisposableProcessor_IsDisposedOnce_OnSuccess(string kind)
    {
        await BuildAsync(DisposableModel(kind, false));
        Assert.Equal([kind], File.ReadAllLines(LogPath));
    }

    [Theory]
    [InlineData("sync")]
    [InlineData("async")]
    public async Task DisposableProcessor_IsDisposedOnce_WhenProcessingThrows(string kind)
    {
        await Assert.ThrowsAsync<BevelDataGraphException>(() => BuildAsync(DisposableModel(kind, true)));
        Assert.Equal([kind], File.ReadAllLines(LogPath));
    }

    // ---- diagnostics ----

    [Fact]
    public async Task ProcessorThrowing_Bevel085_NamesDatasetItemMemberProcessorAndInnerMessage()
    {
        var d = await FailAsync(DisposableModel("sync", true));
        AssertLocated(d, "BEVEL085");
        Assert.Contains("Dataset 'Posts'", d.Message);
        Assert.Contains("item 'a'", d.Message);
        Assert.Contains("member 'Words'", d.Message);
        Assert.Contains("processor 'WordCounter'", d.Message);
        Assert.Contains("boom", d.Message);
    }

    [Fact]
    public async Task SourceMemberMissing_Bevel081()
    {
        var d = await FailAsync(Model().Replace("nameof(Body))] int Words", "\"Nope\")] int Words"));
        AssertLocated(d, "BEVEL081");
        Assert.Contains("'Nope'", d.Message);
    }

    [Fact]
    public async Task ChainingAndSelfSource_Bevel082()
    {
        var chained = await FailAsync(Model().Replace("[Process<Shout>(nameof(Body))] string Loud",
            "[Process<Shout>(nameof(Words))] string Loud"));
        AssertLocated(chained, "BEVEL082");
        Assert.Contains("chained", chained.Message);
        var self = await FailAsync(Model().Replace("[Process<Shout>(nameof(Body))] string Loud",
            "[Process<Shout>(nameof(Loud))] string Loud"));
        AssertLocated(self, "BEVEL082");
    }

    [Fact]
    public async Task ProcessorNotImplementingInterfaceExactlyOnce_Bevel083()
    {
        var none = await FailAsync(Model(Counters + "\npublic sealed class Plain { }")
            .Replace("Process<Shout>", "Process<Plain>"));
        AssertLocated(none, "BEVEL083");
        Assert.Contains("IProcessor", none.Message);
        const string twice = """
                             public sealed class Twice : IProcessor<string, string>, IProcessor<string, int>
                             {
                                 public string Process(string t) => t;
                                 int IProcessor<string, int>.Process(string t) => 1;
                             }
                             """;
        var both = await FailAsync(Model(Counters + twice).Replace("Process<Shout>", "Process<Twice>"));
        AssertLocated(both, "BEVEL083");
        Assert.Contains("exactly once", both.Message);
    }

    [Fact]
    public async Task TypeMismatch_Bevel084()
    {
        var source = await FailAsync(
            Model(Counters + "\npublic sealed class Doubler : IProcessor<int, int> { public int Process(int i) => i; }")
                .Replace("Process<WordCounter>", "Process<Doubler>"));
        AssertLocated(source, "BEVEL084");
        Assert.Contains("takes 'Int32'", source.Message.Replace("int", "Int32"));
        var result = await FailAsync(Model().Replace("string Loud", "int Loud")
            .Replace("Process<Shout>(nameof(Body))", "Process<Shout>(nameof(Body))"));
        AssertLocated(result, "BEVEL084");
        Assert.Contains("not assignable", result.Message);
    }

    [Fact]
    public async Task DeclaredOnPropertyAndConstructorParameter_Bevel078()
    {
        const string model = """
                             namespace Snap;

                             [DataSource("Posts", "Content/posts.json")]
                             public sealed class Post
                             {
                                 public Post(string body, [Process<WordCounter>("Body")] int words) { Body = body; Words = words; }
                                 public string Body { get; init; }
                                 [Process<WordCounter>("Body")] public int Words { get; init; }
                             }
                             """;
        var d = await FailAsync(model + Counters.Insert(0, "\n"));
        AssertLocated(d, "BEVEL078");
    }

    // ---- ordering with groups ----

    [Fact]
    public async Task Grouper_CanGroupByProcessedMember()
    {
        const string extra = """
                             public sealed class SizeGrouper : IGrouper<int, int>
                             {
                                 public IEnumerable<GroupKey<int>> GetGroups(int words)
                                 {
                                     yield return new(words > 2 ? 1 : 0, words > 2 ? "Long" : "Short");
                                 }
                             }
                             """;
        var model = Model(Counters + extra).Replace("[Process<WordCounter>(nameof(Body))] int Words",
            "[Process<WordCounter>(nameof(Body)), GroupBy<SizeGrouper>(\"Sizes\")] int Words");
        var sizes = Items(await LoadAsync(model), "Sizes");
        Assert.Equal(["Short", "Long"], sizes.Select(g => (string)Get(g, "Text")!).ToArray());
        Assert.Equal(["a"], ((IEnumerable<string>)Get(sizes[1], "Keys")!).ToArray());
    }

    // ---- BEVEL080 interplay (loader level) ----

    [Fact]
    public async Task Bevel080_IsSkipped_ForProcessedMember_ButStillRaisedOtherwise()
    {
        Directory.CreateDirectory(Path.Combine(_dir, "Docs"));
        await File.WriteAllTextAsync(Path.Combine(_dir, "Docs", "a.md"), "---\ntitle: T\n---\nbody text\n", Ct);
        var source = new DataSourceAttribute("Docs", "Docs");
        var ctx = new BevelLoadContext(_dir, null, null, null);

        var plain = new BevelDataSourceLoader(typeof(Doc), source);
        var ex = await Assert.ThrowsAsync<GroupException>(() => plain.LoadAsync(ctx, Ct));
        Assert.Equal("BEVEL080", ex.Id);
        Assert.Contains("[Process<TProcessor>", ex.Message);

        var processor = new Length();
        var loader = new BevelDataSourceLoader(typeof(Doc), source)
        {
            Processors =
            [
                new ProcessorBinding("WordCount", "RawMarkdown", typeof(string), typeof(int), typeof(Length), processor,
                    typeof(IProcessor<string, int>).GetMethod("Process")!)
            ]
        };
        var list = (List<Doc>)(await loader.LoadAsync(ctx, Ct))!;
        Assert.Equal("body text\n".Length, Assert.Single(list).WordCount);
    }

    // ---- type-level processors ----

    private const string TypeModel = """
                                     namespace Snap;

                                     [DataSource("Posts", "Content/posts.json")]
                                     /*Attrs*/
                                     public sealed record Post(string Slug, string Body)
                                     {
                                         public int Words { get; init; }
                                         public int Minutes { get; init; }
                                         public string Trail { get; init; } = "";
                                     }

                                     public sealed class Stats : IProcessor<Post>
                                     {
                                         public ProcessResult<Post> Process(Post p) { var w = p.Body.Split(' ').Length; return p with { Words = w, Minutes = w * 10 }; }
                                     }
                                     public sealed class Mark(string tag) : IProcessor<Post> { public ProcessResult<Post> Process(Post p) => p with { Trail = p.Trail + tag }; }
                                     public sealed class MarkA : IProcessor<Post> { public ProcessResult<Post> Process(Post p) => p with { Trail = p.Trail + "A" }; }
                                     public sealed class MarkB : IProcessor<Post> { public ProcessResult<Post> Process(Post p) => p with { Trail = p.Trail + "B" }; }
                                     public sealed class MarkC : IProcessor<Post> { public ProcessResult<Post> Process(Post p) => p with { Trail = p.Trail + "C" }; }
                                     public sealed class Nuller : IProcessor<Post> { public ProcessResult<Post> Process(Post p) => new ProcessResult<Post>(null!); }
                                     public sealed class Other : IProcessor<string> { public ProcessResult<string> Process(string s) => s; }
                                     public sealed class SeesWords : IProcessor<Post> { public ProcessResult<Post> Process(Post p) => p with { Trail = "w" + p.Words }; }
                                     """;

    private static string Typed(string attrs, string? members = null)
    {
        var model = TypeModel.Replace("/*Attrs*/", attrs);
        return members is null ? model : model.Replace("public string Trail", members + "\n    public string Trail");
    }

    [Fact]
    public async Task TypeLevel_SetsSeveralMembers_IncludingInitOnly_AndSurvivesSnapshot()
    {
        var posts = Items(await LoadAsync(Typed("[Process<Stats>]")), "Posts");
        Assert.Equal([3, 2], posts.Select(p => (int)Get(p, "Words")!).ToArray());
        Assert.Equal([30, 20], posts.Select(p => (int)Get(p, "Minutes")!).ToArray());
    }

    [Fact]
    public async Task TypeLevel_Multiple_RunInDeclarationOrder_ThenByOrderProperty()
    {
        var plain = Items(await LoadAsync(Typed("[Process<MarkA>]\n[Process<MarkB>]\n[Process<MarkC>]")), "Posts");
        Assert.Equal("ABC", Get(plain[0], "Trail"));
        var ordered = Items(await LoadAsync(Typed("[Process<MarkA>]\n[Process<MarkB>(Order = -1)]\n[Process<MarkC>]")),
            "Posts");
        Assert.Equal("BAC", Get(ordered[0], "Trail"));
    }

    [Fact]
    public async Task MemberLevel_RunsBefore_TypeLevel()
    {
        const string model = """
                             namespace Snap;

                             [DataSource("Posts", "Content/posts.json")]
                             [Process<SeesWords>]
                             public sealed record Post(string Slug, string Body, [Process<WordCounter>(nameof(Body))] int Words = 0, string Trail = "");

                             public sealed class SeesWords : IProcessor<Post> { public ProcessResult<Post> Process(Post p) => p with { Trail = "saw " + p.Words }; }
                             """;
        var posts = Items(await LoadAsync(model + Counters.Insert(0, "\n")), "Posts");
        Assert.Equal("saw 3", Get(posts[0], "Trail"));
    }

    [Fact]
    public async Task TypeLevel_NullReturn_Bevel085()
    {
        var d = await FailAsync(Typed("[Process<Nuller>]"));
        AssertLocated(d, "BEVEL085");
        Assert.Contains("returned null", d.Message);
        Assert.Contains("item 'a'", d.Message);
        Assert.Contains("'Nuller'", d.Message);
    }

    [Fact]
    public async Task TypeLevel_WrongItemType_Bevel084_AndNotAProcessor_Bevel083()
    {
        var wrong = await FailAsync(Typed("[Process<Other>]"));
        AssertLocated(wrong, "BEVEL084");
        Assert.Contains("'String'", wrong.Message);
        var none = await FailAsync(Typed("[Process<Plain>]") + "\npublic sealed class Plain { }");
        AssertLocated(none, "BEVEL083");
    }

    [Fact]
    public async Task ReferenceAndProcessOnSameMember_Bevel088()
    {
        var model = Model().Replace("[Process<Shout>(nameof(Body))] string Loud",
            "[Reference(\"Authors\")] [Process<Shout>(nameof(Body))] string Loud");
        var d = await FailAsync(model);
        AssertLocated(d, "BEVEL088");
        Assert.Contains("cannot have both [Reference] and [Process]", d.Message);
    }

    [Fact]
    public async Task SourceRules_Bevel087()
    {
        var typeWithSource = await FailAsync(Typed("[Process<Stats>(\"Body\")]"));
        AssertLocated(typeWithSource, "BEVEL087");
        var memberWithout = await FailAsync(Model().Replace("[Process<WordCounter>(nameof(Body))]",
            "[Process<WordCounter>]"));
        AssertLocated(memberWithout, "BEVEL087");
    }

    [Fact]
    public async Task TypeLevel_Processor_IsDisposed()
    {
        const string extra = """
                             public sealed class Disp : IProcessor<Post>, System.IDisposable
                             {
                                 public ProcessResult<Post> Process(Post p) => p;
                                 public void Dispose() { System.IO.File.AppendAllText(@"__LOG__", "sync\n"); }
                             }
                             """;
        await BuildAsync(Typed("[Process<Disp>]") + extra.Replace("__LOG__", LogPath));
        Assert.Equal(["sync"], File.ReadAllLines(LogPath));
    }

    [Fact]
    public async Task Bevel080_IsSkipped_WhenTypeHasTypeLevelProcessor()
    {
        Directory.CreateDirectory(Path.Combine(_dir, "Docs"));
        await File.WriteAllTextAsync(Path.Combine(_dir, "Docs", "a.md"), "---\ntitle: T\n---\nbody text\n", Ct);
        var processor = new Fill();
        var loader = new BevelDataSourceLoader(typeof(Doc), new DataSourceAttribute("Docs", "Docs"))
        {
            TypeProcessors =
            [
                new TypeProcessorBinding(typeof(Fill), processor, typeof(IProcessor<Doc>).GetMethod("Process")!)
            ]
        };
        var list = (List<Doc>)(await loader.LoadAsync(new BevelLoadContext(_dir, null, null, null), Ct))!;
        Assert.Equal(7, Assert.Single(list).WordCount);
    }

    private sealed class Fill : IProcessor<Doc>
    {
        public ProcessResult<Doc> Process(Doc item) => item with { WordCount = 7 };
    }

    public sealed record Doc(string Slug, string Title, string RawMarkdown, int WordCount);

    private sealed class Length : IProcessor<string, int>
    {
        public int Process(string source) => source.Length;
    }
}
