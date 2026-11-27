using Strop.Prebuild;
using Xunit;

namespace Strop.Tests;

public sealed class StropDataGraphTests : IDisposable
{
    private const string AuthorType = """
                                      [StropDataSource("Authors", "Content/authors.json")]
                                      public sealed record Author(string Id, string Name);
                                      """;

    private const string PostType = """
                                    [StropDataSource("Posts", "Content/posts", OrderBy = "Date desc, Title")]
                                    public sealed record Post(string Slug, string Title, DateOnly Date, string Summary, string[] Tags, bool Featured,
                                        [StropReference("Authors")] Author Author, string Html, string Excerpt, int WordCount, int ReadingMinutes,
                                        IReadOnlyList<MarkdownHeading> Headings);
                                    """;

    private const string SinglePost =
        "[StropDataSource(\"Posts\", \"Content/posts\")]\npublic sealed record Post(string Title, [StropReference(\"Authors\")] Author Author);";

    private const string ManyPost =
        "[StropDataSource(\"Posts\", \"Content/posts\")]\npublic sealed record Post(string Title, [StropReference(\"Authors\", From = \"ids\")] Author[] Authors);";

    private const string ManyOptional =
        "[StropDataSource(\"Posts\", \"Content/posts\")]\npublic sealed record Post(string Title, [StropReference(\"Authors\", From = \"ids\", Required = false)] Author[] Authors);";

    private const string Authors2 = """[{"id":"ada","name":"Ada"},{"id":"khalid","name":"Khalid"}]""";
    private readonly string _dir = Path.Combine(Path.GetTempPath(), $"strop-graph-{Guid.NewGuid():N}");

    public StropDataGraphTests()
    {
        Directory.CreateDirectory(Path.Combine(_dir, "Content", "posts"));
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        if (Directory.Exists(_dir)) Directory.Delete(_dir, true);
    }

    private Task Write(string rel, string text)
    {
        var p = Path.Combine(_dir, rel);
        Directory.CreateDirectory(Path.GetDirectoryName(p)!);
        return File.WriteAllTextAsync(p, text, Ct);
    }

    private async Task<PrebuildResult> RunAsync(string code)
    {
        var file = Path.Combine(_dir, "Data", "Types.cs");
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        await File.WriteAllTextAsync(file, code, Ct);
        return await PrebuildEngine.RunAsync(new PrebuildOptions
        {
            ProjectDirectory = _dir,
            OutputDirectory = Path.Combine(_dir, "obj", "Strop"),
            RootNamespace = "Gr",
            SourceFiles = [file]
        }, Ct);
    }

    private async Task<string> GeneratedAsync(PrebuildResult r)
    {
        return await File.ReadAllTextAsync(r.GeneratedFilePath, Ct);
    }

    private async Task<StropDataGraphException> FailGraphAsync(string code)
    {
        return await Assert.ThrowsAsync<StropDataGraphException>(() => RunAsync(code));
    }

    private async Task SeedAuthors()
    {
        await Write("Content/authors.json", """[{"id":"ada","name":"Ada"},{"id":"khalid","name":"Khalid"}]""");
    }

    // ---------- Markdown flat binding, drafts, OrderBy, references ----------

    private async Task SeedPosts()
    {
        await SeedAuthors();
        await Write("Content/posts/b-second.md",
            "---\ntitle: Beta\ndate: 2026-11-12\nauthorId: ADA\nsummary: s2\ntags:\n  - x\n  - y\nfeatured: true\n---\n# Head One\n\nBody text here.\n\n## Head Two\n\nMore.\n");
        await Write("Content/posts/a-first.md",
            "---\ntitle: Alpha\ndate: 2026-11-12\nauthorId: khalid\nsummary: s1\ntags: [z]\nslug: custom-slug\n---\nHello world.\n");
        await Write("Content/posts/c-newest.md",
            "---\ntitle: Gamma\ndate: 2026-11-25\nauthorId: ada\nsummary: s3\ntags: []\n---\nNewest.\n");
        await Write("Content/posts/d-draft.md",
            "---\ntitle: Draft\ndate: 2026-12-01\nauthorId: ada\nsummary: s4\ntags: []\ndraft: true\n---\nWIP.\n");
    }

    [Fact]
    public async Task Markdown_FlatBinding_Drafts_OrderBy_Reference_AndAutoDependency()
    {
        await SeedPosts();
        // Authors has a HIGHER Order than Posts; the reference alone must make it load first.
        var r = await RunAsync($$"""
                                 namespace Gr;
                                 [StropDataSource("Authors", "Content/authors.json", Order = 9)]
                                 public sealed record Author(string Id, string Name);
                                 {{PostType}}
                                 """);
        var code = await GeneratedAsync(r);
        Assert.True(r.DatasetNames.ToList().IndexOf("Authors") < r.DatasetNames.ToList().IndexOf("Posts"));
        Assert.Contains("IReadOnlyList<global::Gr.Post> Posts", code);
        Assert.DoesNotContain("Draft", code.Split('\n').First(l => l.StartsWith("[{\"Slug\"")));
        var json = code.Split('\n').First(l => l.StartsWith("[{\"Slug\""));
        // Order: Gamma (11-25), then 11-12 ties by Title: Alpha, Beta.
        var iG = json.IndexOf("\"Title\":\"Gamma\"", StringComparison.Ordinal);
        var iA = json.IndexOf("\"Title\":\"Alpha\"", StringComparison.Ordinal);
        var iB = json.IndexOf("\"Title\":\"Beta\"", StringComparison.Ordinal);
        Assert.True(iG >= 0 && iG < iA && iA < iB);
        Assert.Contains("\"Slug\":\"custom-slug\"", json); // front-matter slug override
        Assert.Contains("\"Slug\":\"b-second\"", json);
        Assert.Contains("\"Tags\":[\"x\",\"y\"]", json);
        Assert.Contains("\"Featured\":true", json);
        Assert.Contains("\"Author\":\"ada\"", json); // case-insensitive key (ADA); stored as the key only
        Assert.Contains("\"Headings\":[{\"Level\":1,\"Text\":\"Head One\"", json);
        Assert.Contains("Head Two", json);
        Assert.Contains("WordCount", json);
    }

    [Fact]
    public async Task Drafts_IncludedWhenRequested()
    {
        await SeedPosts();
        var r = await RunAsync("""
                               namespace Gr;
                               [StropDataSource("Posts", "Content/posts", IncludeDrafts = true)]
                               public sealed record Post(string Slug, string Title, bool Draft);
                               """);
        var code = await GeneratedAsync(r);
        Assert.Contains("\"Title\":\"Draft\",\"Draft\":true", code);
    }

    [Fact]
    public async Task OrderBy_UnknownMember_ErrorNamesDataset()
    {
        await SeedPosts();
        var ex = await Assert.ThrowsAnyAsync<Exception>(() => RunAsync("""
                                                                       namespace Gr;
                                                                       [StropDataSource("Posts", "Content/posts", OrderBy = "Nope")]
                                                                       public sealed record Post(string Slug, string Title);
                                                                       """));
        Assert.Contains("Posts", ex.Message);
        Assert.Contains("Nope", ex.Message);
    }

    [Fact]
    public async Task Reference_Collection_FromYamlListOfKeys()
    {
        await SeedAuthors();
        await Write("Content/posts/p.md", "---\ntitle: P\nauthors: [ada, khalid]\n---\nx\n");
        var r = await RunAsync($$"""
                                 namespace Gr;
                                 {{AuthorType}}
                                 [StropDataSource("Posts", "Content/posts")]
                                 public sealed record Post(string Title, [StropReference("Authors", From = "authors")] IReadOnlyList<Author> Writers);
                                 """);
        var code = await GeneratedAsync(r);
        Assert.Contains("\"Writers\":[\"ada\",\"khalid\"]", code);
    }

    [Fact]
    public async Task Reference_MissingRequired_ErrorNamesDatasetFileAndValue()
    {
        await SeedAuthors();
        await Write("Content/posts/p.md", "---\ntitle: P\nauthorId: ghost\n---\nx\n");
        var ex = await Assert.ThrowsAnyAsync<Exception>(() => RunAsync($$"""
                                                                         namespace Gr;
                                                                         {{AuthorType}}
                                                                         [StropDataSource("Posts", "Content/posts")]
                                                                         public sealed record Post(string Title, [StropReference("Authors")] Author Author);
                                                                         """));
        Assert.Contains("Posts", ex.Message);
        Assert.Contains("p.md", ex.Message);
        Assert.Contains("ghost", ex.Message);
        Assert.Contains("Authors", ex.Message);
    }

    [Fact]
    public async Task Reference_MissingKey_Required_Errors_NotRequired_IsNull()
    {
        await SeedAuthors();
        await Write("Content/posts/p.md", "---\ntitle: P\n---\nx\n");
        await Assert.ThrowsAnyAsync<Exception>(() => RunAsync($$"""
                                                                namespace Gr;
                                                                {{AuthorType}}
                                                                [StropDataSource("Posts", "Content/posts")]
                                                                public sealed record Post(string Title, [StropReference("Authors")] Author Author);
                                                                """));

        var r = await RunAsync($$"""
                                 namespace Gr;
                                 {{AuthorType}}
                                 [StropDataSource("Posts", "Content/posts")]
                                 public sealed record Post(string Title, [StropReference("Authors", Required = false)] Author? Author);
                                 """);
        Assert.Contains("\"Author\":null", await GeneratedAsync(r));
    }

    [Fact]
    public async Task Reference_InJsonDataset_Resolves()
    {
        await SeedAuthors();
        await Write("Content/books.json", """[{"title":"T","authorId":"khalid"}]""");
        var r = await RunAsync($$"""
                                 namespace Gr;
                                 {{AuthorType}}
                                 [StropDataSource("Books", "Content/books.json")]
                                 public sealed record Book(string Title, [StropReference("Authors")] Author Author);
                                 """);
        Assert.Contains("\"Author\":\"khalid\"", await GeneratedAsync(r));
    }

    // ---------- Data graph validation ----------

    [Fact]
    public async Task UnknownDependency_SuggestsClosestName_WithLocation()
    {
        await SeedAuthors();
        var ex = await FailGraphAsync($$"""
                                        namespace Gr;
                                        {{AuthorType}}
                                        [StropDependsOn("Autors")]
                                        public sealed class L : IStropDataLoader<int>
                                        {
                                            public string Name => "Count";
                                            public Task<int> LoadAsync(StropLoadContext c, CancellationToken ct = default) => Task.FromResult(1);
                                        }
                                        """);
        var d = Assert.Single(ex.Diagnostics);
        Assert.Equal("STROP010", d.Id);
        Assert.Contains("Did you mean 'Authors'?", d.Message);
        Assert.Contains("Gr.L", d.Message);
        Assert.Contains("Types.cs(", d.ToString());
        Assert.Contains("): error STROP010:", d.ToString());
    }

    [Fact]
    public async Task Cycle_TwoNodes_PrintsPathAndAdvice()
    {
        var ex = await FailGraphAsync("""
                                      namespace Gr;
                                      [StropDependsOn("Tags")]
                                      public sealed class P : IStropDataLoader<int> { public string Name => "Posts"; public Task<int> LoadAsync(StropLoadContext c, CancellationToken ct = default) => Task.FromResult(1); }
                                      [StropDependsOn("Posts")]
                                      public sealed class T : IStropDataLoader<int> { public string Name => "Tags"; public Task<int> LoadAsync(StropLoadContext c, CancellationToken ct = default) => Task.FromResult(1); }
                                      """);
        var d = Assert.Single(ex.Diagnostics);
        Assert.Equal("STROP011", d.Id);
        Assert.Contains("Posts -> Tags -> Posts", d.Message);
        Assert.Contains("extracting the shared data into a new dataset", d.Message);
        Assert.Contains("Razor component", d.Message);
    }

    [Fact]
    public async Task SelfDependency_IsCycle()
    {
        var ex = await FailGraphAsync("""
                                      namespace Gr;
                                      [StropDependsOn("Me")]
                                      public sealed class P : IStropDataLoader<int> { public string Name => "Me"; public Task<int> LoadAsync(StropLoadContext c, CancellationToken ct = default) => Task.FromResult(1); }
                                      """);
        var d = Assert.Single(ex.Diagnostics);
        Assert.Equal("STROP011", d.Id);
        Assert.Contains("Me -> Me", d.Message);
    }

    [Fact]
    public async Task MultipleErrors_ReportedTogether_AndNoLoaderRuns()
    {
        var marker = Path.Combine(_dir, "ran.txt");
        var ex = await FailGraphAsync($$"""
                                        namespace Gr;
                                        public sealed class Ok : IStropDataLoader<int>
                                        {
                                            public string Name => "Ok";
                                            public Task<int> LoadAsync(StropLoadContext c, CancellationToken ct = default) { File.WriteAllText(@"{{marker}}", "x"); return Task.FromResult(1); }
                                        }
                                        [StropDependsOn("Missing")]
                                        public sealed class A : IStropDataLoader<int> { public string Name => "A"; public Task<int> LoadAsync(StropLoadContext c, CancellationToken ct = default) => Task.FromResult(1); }
                                        [StropDependsOn("C")]
                                        public sealed class B : IStropDataLoader<int> { public string Name => "B"; public Task<int> LoadAsync(StropLoadContext c, CancellationToken ct = default) => Task.FromResult(1); }
                                        [StropDependsOn("B")]
                                        public sealed class C : IStropDataLoader<int> { public string Name => "C"; public Task<int> LoadAsync(StropLoadContext c, CancellationToken ct = default) => Task.FromResult(1); }
                                        """);
        Assert.Equal(["STROP010", "STROP011"], ex.Diagnostics.Select(static d => d.Id).Order().ToArray());
        Assert.False(File.Exists(marker));
    }

    [Fact]
    public async Task DuplicateNames_ListEveryDeclaringType()
    {
        var ex = await FailGraphAsync("""
                                      namespace Gr;
                                      public sealed class A : IStropDataLoader<int> { public string Name => "Dup"; public Task<int> LoadAsync(StropLoadContext c, CancellationToken ct = default) => Task.FromResult(1); }
                                      public sealed class B : IStropDataLoader<int> { public string Name => "dup"; public Task<int> LoadAsync(StropLoadContext c, CancellationToken ct = default) => Task.FromResult(1); }
                                      """);
        var d = Assert.Single(ex.Diagnostics);
        Assert.Equal("STROP012", d.Id);
        Assert.Contains("Gr.A", d.Message);
        Assert.Contains("Gr.B", d.Message);
    }

    [Fact]
    public async Task Reference_BadKey_AndNonCollectionTarget()
    {
        await SeedAuthors();
        await Write("Content/posts/p.md", "---\ntitle: P\n---\nx\n");
        var ex = await FailGraphAsync($$"""
                                        namespace Gr;
                                        {{AuthorType}}
                                        public sealed class One : IStropDataLoader<int> { public string Name => "One"; public Task<int> LoadAsync(StropLoadContext c, CancellationToken ct = default) => Task.FromResult(1); }
                                        [StropDataSource("Posts", "Content/posts")]
                                        public sealed record Post(string Title,
                                            [StropReference("Authors", Key = "Nope")] Author Author,
                                            [StropReference("One")] Author Other);
                                        """);
        Assert.All(ex.Diagnostics, static d => Assert.Equal("STROP013", d.Id));
        Assert.Equal(2, ex.Diagnostics.Count);
        Assert.Contains(ex.Diagnostics, static d => d.Message.Contains("'Nope'"));
        Assert.Contains(ex.Diagnostics, static d => d.Message.Contains("not a collection"));
    }

    [Fact]
    public async Task OrderHintContradiction_IsWarning_AndGraphWins()
    {
        await SeedAuthors();
        var r = await RunAsync("""
                               namespace Gr;
                               [StropDataSource("Authors", "Content/authors.json", Order = 5)]
                               public sealed record Author(string Id, string Name);
                               [StropDependsOn("Authors")]
                               [StropOrder(1)]
                               public sealed class L : IStropDataLoader<int>
                               {
                                   public string Name => "Count";
                                   public Task<int> LoadAsync(StropLoadContext c, CancellationToken ct = default) => Task.FromResult(c.Get<IReadOnlyList<Author>>("Authors").Count);
                               }
                               """);
        Assert.Contains(r.Diagnostics, static d => d.Contains("warning STROP020") && d.Contains("overridden"));
        Assert.Equal(["Authors", "Count"], r.DatasetNames);
    }

    [Fact]
    public async Task Layers_AreDeterministic_OrderIsOnlyTieBreaker()
    {
        await SeedAuthors();
        await Write("Content/b.json", "[]");
        await Write("Content/a.json", "[]");
        var r = await RunAsync("""
                               namespace Gr;
                               [StropDataSource("Zeta", "Content/b.json", Order = 1)] public sealed record Z(string X);
                               [StropDataSource("Alpha", "Content/a.json", Order = 1)] public sealed record A(string X);
                               [StropDataSource("Mid", "Content/a.json", Order = 0)] public sealed record M(string X);
                               [StropDependsOn("Zeta", "Alpha")]
                               public sealed class L : IStropDataLoader<int> { public string Name => "After"; public Task<int> LoadAsync(StropLoadContext c, CancellationToken ct = default) => Task.FromResult(1); }
                               """);
        Assert.Equal(["Mid", "Alpha", "Zeta", "After"], r.DatasetNames);
        Assert.Contains("data graph: [Mid, Alpha, Zeta] -> [After]", r.Diagnostics);
    }

    [Fact]
    public async Task ManifestDataset_SatisfiesCodeLoaderDependency()
    {
        await Write("Content/site.json", """{"title":"T"}""");
        await Write("strop.json", """{"datasets":{"Site":{"format":"json","path":"Content/site.json"}}}""");
        var r = await RunAsync("""
                               namespace Gr;
                               [StropDependsOn("Site")]
                               public sealed class L : IStropDataLoader<int>
                               {
                                   public string Name => "UsesSite";
                                   public Task<int> LoadAsync(StropLoadContext c, CancellationToken ct = default) { c.Get<System.Text.Json.JsonElement>("Site"); return Task.FromResult(1); }
                               }
                               """);
        Assert.Contains("Site", r.DatasetNames);
        Assert.Contains("UsesSite", r.DatasetNames);
        Assert.Contains(r.Diagnostics, static d => d.StartsWith("data graph: [Site] -> [UsesSite]"));
    }

    private static string Loader(string name, params string[] deps)
    {
        return (deps.Length > 0 ? $"[StropDependsOn({string.Join(", ", deps.Select(static d => $"\"{d}\""))})]\n" : "")
               + $"public sealed class L{name} : IStropDataLoader<int> {{ public string Name => \"{name}\"; public Task<int> LoadAsync(StropLoadContext c, CancellationToken ct = default) => Task.FromResult(1); }}\n";
    }

    // ---------- Cycles via SCC ----------

    [Fact]
    public async Task Cycles_OverlappingSccs_ListEveryElementaryCycle_Deterministically()
    {
        // A->B, A->C, B->C, C->A  : cycles A->B->C->A and A->C->A
        var code = "namespace Gr;\n" + Loader("A", "B", "C") + Loader("B", "C") + Loader("C", "A");
        var first = await FailGraphAsync(code);
        var d = Assert.Single(first.Diagnostics);
        Assert.Equal("STROP011", d.Id);
        Assert.Contains("among: A, B, C", d.Message);
        Assert.Contains("A -> B -> C -> A", d.Message);
        Assert.Contains("A -> C -> A", d.Message);
        Assert.Contains("extracting the shared data", d.Message);

        var second = await FailGraphAsync(code);
        Assert.Equal(d.ToString(), second.Diagnostics[0].ToString());
        Assert.True(d.Message.IndexOf("A -> B -> C -> A", StringComparison.Ordinal) <
                    d.Message.IndexOf("A -> C -> A", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Cycles_DisjointCycles_ProduceTwoErrors()
    {
        var ex = await FailGraphAsync("namespace Gr;\n" + Loader("A", "B") + Loader("B", "A") + Loader("X", "Y") +
                                      Loader("Y", "X"));
        Assert.Equal(2, ex.Diagnostics.Count);
        Assert.All(ex.Diagnostics, static d => Assert.Equal("STROP011", d.Id));
        Assert.Contains("A -> B -> A", ex.Diagnostics[0].Message);
        Assert.Contains("X -> Y -> X", ex.Diagnostics[1].Message);
    }

    // ---------- Order hints ----------

    [Fact]
    public async Task OrderHint_DefaultVersusExplicit_DoesNotWarn()
    {
        await SeedAuthors();
        var r = await RunAsync("""
                               namespace Gr;
                               [StropDataSource("Authors", "Content/authors.json", Order = 5)]
                               public sealed record Author(string Id, string Name);
                               [StropDependsOn("Authors")]
                               public sealed class L : IStropDataLoader<int>
                               {
                                   public string Name => "Count";
                                   public Task<int> LoadAsync(StropLoadContext c, CancellationToken ct = default) => Task.FromResult(1);
                               }
                               """);
        Assert.DoesNotContain(r.Diagnostics, static d => d.Contains("STROP020"));
        Assert.Equal(["Authors", "Count"], r.DatasetNames);
    }

    [Fact]
    public async Task OrderHint_ExplicitVersusExplicit_Warns_AttributeDatasets()
    {
        await SeedAuthors();
        await Write("Content/posts/p.md", "---\ntitle: P\nauthorId: ada\n---\nx\n");
        var r = await RunAsync("""
                               namespace Gr;
                               [StropDataSource("Authors", "Content/authors.json", Order = 5)]
                               public sealed record Author(string Id, string Name);
                               [StropDataSource("Posts", "Content/posts", Order = 1)]
                               public sealed record Post(string Title, [StropReference("Authors")] Author Author);
                               """);
        Assert.Contains(r.Diagnostics, static d => d.Contains("warning STROP020"));
    }

    // ---------- Reference key validation ----------

    private Task<PrebuildResult> RunPostsWithAuthors(string authorsJson, string frontMatter, string postType)
    {
        return Task.Run(async () =>
        {
            await Write("Content/authors.json", authorsJson);
            await Write("Content/posts/p.md", $"---\n{frontMatter}\n---\nx\n");
            return await RunAsync(
                $"namespace Gr;\n[StropDataSource(\"Authors\", \"Content/authors.json\")]\npublic sealed record Author(string Id, string Name);\n{postType}");
        }, Ct);
    }

    [Fact]
    public async Task RefKeys_EmptySingle_Required_Errors_NotRequired_Null()
    {
        var ex = await Assert.ThrowsAnyAsync<Exception>(() =>
            RunPostsWithAuthors(Authors2, "title: P\nauthorId: ''", SinglePost));
        Assert.Contains("Posts", ex.Message);
        Assert.Contains("p.md", ex.Message);
        Assert.Contains("'Author'", ex.Message);
        Assert.Contains("null or empty", ex.Message);

        var r = await RunPostsWithAuthors(Authors2, "title: P\nauthorId: ''",
            "[StropDataSource(\"Posts\", \"Content/posts\")]\npublic sealed record Post(string Title, [StropReference(\"Authors\", Required = false)] Author? Author);");
        Assert.Contains("\"Author\":null", await GeneratedAsync(r));
    }

    [Fact]
    public async Task RefKeys_NullEntryInCollection_Required_ErrorsWithIndex()
    {
        var ex = await Assert.ThrowsAnyAsync<Exception>(() =>
            RunPostsWithAuthors(Authors2, "title: P\nids: [ada, '', khalid]", ManyPost));
        Assert.Contains("index 1", ex.Message);
        Assert.Contains("'Authors'", ex.Message);
        Assert.Contains("p.md", ex.Message);
    }

    [Fact]
    public async Task RefKeys_NullEntryInCollection_NotRequired_Skipped()
    {
        var r = await RunPostsWithAuthors(Authors2, "title: P\nids: [ada, '', khalid]", ManyOptional);
        Assert.Contains("\"Authors\":[\"ada\",\"khalid\"]", await GeneratedAsync(r));
    }

    [Fact]
    public async Task RefKeys_DuplicateTargetKeys_CaseInsensitive_Errors()
    {
        var ex = await Assert.ThrowsAnyAsync<Exception>(() => RunPostsWithAuthors(
            """[{"id":"ada","name":"A"},{"id":"ADA","name":"B"},{"id":"x","name":"C"}]""", "title: P\nauthorId: x",
            SinglePost));
        Assert.Contains("Authors", ex.Message);
        Assert.Contains("duplicate", ex.Message);
        Assert.Contains("'Id'", ex.Message);
        Assert.Contains("'ada'", ex.Message.ToLowerInvariant());
    }

    [Fact]
    public async Task RefKeys_NumericIds_MatchStringAndIntKeys()
    {
        await Write("Content/authors.json", """[{"id":1,"name":"One"},{"id":2,"name":"Two"}]""");
        await Write("Content/books.json", """[{"title":"A","authorId":1},{"title":"B","authorId":2.0}]""");
        await Write("Content/posts/p.md", "---\ntitle: P\nauthorId: 2\n---\nx\n");
        var r = await RunAsync("""
                               namespace Gr;
                               [StropDataSource("Authors", "Content/authors.json")]
                               public sealed record Author(int Id, string Name);
                               [StropDataSource("Books", "Content/books.json")]
                               public sealed record Book(string Title, [StropReference("Authors")] Author Author);
                               [StropDataSource("Posts", "Content/posts")]
                               public sealed record Post(string Title, [StropReference("Authors")] Author Author);
                               """);
        var code = await GeneratedAsync(r);
        Assert.Contains("{\"Title\":\"A\",\"Author\":\"1\"}", code);
        Assert.Contains("{\"Title\":\"B\",\"Author\":\"2\"}", code);
        Assert.Contains("\"Author\":\"2\"", code);
    }
}
