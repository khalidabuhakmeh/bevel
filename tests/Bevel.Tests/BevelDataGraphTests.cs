using Bevel.Prebuild;
using Xunit;

namespace Bevel.Tests;

public sealed class BevelDataGraphTests : IDisposable
{
    private const string AuthorType = """
                                      [DataSource("Authors", "Content/authors.json")]
                                      public sealed record Author(string Id, string Name);
                                      """;

    private const string PostType = """
                                    [DataSource("Posts", "Content/posts", OrderBy = "Date desc, Title")]
                                    public sealed record Post(string Slug, string Title, DateOnly Date, string Summary, string[] Tags, bool Featured,
                                        [Reference("Authors")] Author Author, string RawMarkdown);
                                    """;

    private const string SinglePost =
        "[DataSource(\"Posts\", \"Content/posts\")]\npublic sealed record Post(string Title, [Reference(\"Authors\")] Author Author);";

    private const string ManyPost =
        "[DataSource(\"Posts\", \"Content/posts\")]\npublic sealed record Post(string Title, [Reference(\"Authors\", From = \"ids\")] Author[] Authors);";

    private const string ManyOptional =
        "[DataSource(\"Posts\", \"Content/posts\")]\npublic sealed record Post(string Title, [Reference(\"Authors\", From = \"ids\", Required = false)] Author[] Authors);";

    private const string Authors2 = """[{"id":"ada","name":"Ada"},{"id":"khalid","name":"Khalid"}]""";
    private readonly string _dir = Path.Combine(Path.GetTempPath(), $"bevel-graph-{Guid.NewGuid():N}");

    public BevelDataGraphTests()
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
            OutputDirectory = Path.Combine(_dir, "obj", "Bevel"),
            RootNamespace = "Gr",
            SourceFiles = [file]
        }, Ct);
    }

    private async Task<string> GeneratedAsync(PrebuildResult r)
    {
        return await SnapshotCompileHarness.ReadGeneratedAsync(r.GeneratedFilePath, Ct);
    }

    private async Task<BevelDataGraphException> FailGraphAsync(string code)
    {
        return await Assert.ThrowsAsync<BevelDataGraphException>(() => RunAsync(code));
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
            "---\ntitle: Alpha\ndate: 2026-11-12\nauthorId: khalid\nsummary: s1\ntags: [z]\nfeatured: false\nslug: custom-slug\n---\nHello world.\n");
        await Write("Content/posts/c-newest.md",
            "---\ntitle: Gamma\ndate: 2026-11-25\nauthorId: ada\nsummary: s3\ntags: []\nfeatured: false\n---\nNewest.\n");
        await Write("Content/posts/d-draft.md",
            "---\ntitle: Draft\ndate: 2026-12-01\nauthorId: ada\nsummary: s4\ntags: []\nfeatured: false\ndraft: true\n---\nWIP.\n");
    }

    [Fact]
    public async Task Markdown_FlatBinding_OrderBy_Reference_AndAutoDependency()
    {
        await SeedPosts();
        // Authors has a HIGHER Order than Posts; the reference alone must make it load first.
        var r = await RunAsync($$"""
                                 namespace Gr;
                                 [DataSource("Authors", "Content/authors.json", LoadOrder = 9)]
                                 public sealed record Author(string Id, string Name);
                                 {{PostType}}
                                 """);
        var code = await GeneratedAsync(r);
        Assert.True(r.DatasetNames.ToList().IndexOf("Authors") < r.DatasetNames.ToList().IndexOf("Posts"));
        Assert.Contains("IReadOnlyList<global::Gr.Post> Posts", code);
        // "draft" is ordinary front matter now: the record has no Draft member, so the key is ignored and the item stays.
        Assert.Contains("\"Title\":\"Draft\"", code);
        var json = code.Split('\n').First(l => l.StartsWith("// [{\"Slug\""));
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
        Assert.Contains("\"RawMarkdown\":\"# Head One\\n\\nBody text here.", json);
        Assert.Contains("## Head Two", json);
        Assert.DoesNotContain("\"Html\"", json);
        Assert.DoesNotContain("WordCount", json);
    }

    [Fact]
    public async Task Draft_IsOrdinaryFrontMatter_BoundWhenDeclared()
    {
        await SeedPosts();
        var r = await RunAsync("""
                               namespace Gr;
                               [DataSource("Posts", "Content/posts")]
                               public sealed record Post(string Slug, string Title, bool Draft = false);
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
                                                                       [DataSource("Posts", "Content/posts", OrderBy = "Nope")]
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
                                 [DataSource("Posts", "Content/posts")]
                                 public sealed record Post(string Title, [Reference("Authors", From = "authors")] IReadOnlyList<Author> Writers);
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
                                                                         [DataSource("Posts", "Content/posts")]
                                                                         public sealed record Post(string Title, [Reference("Authors")] Author Author);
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
                                                                [DataSource("Posts", "Content/posts")]
                                                                public sealed record Post(string Title, [Reference("Authors")] Author Author);
                                                                """));

        var r = await RunAsync($$"""
                                 namespace Gr;
                                 {{AuthorType}}
                                 [DataSource("Posts", "Content/posts")]
                                 public sealed record Post(string Title, [Reference("Authors", Required = false)] Author? Author);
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
                                 [DataSource("Books", "Content/books.json")]
                                 public sealed record Book(string Title, [Reference("Authors")] Author Author);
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
                                        [DependsOn("Autors")]
                                        public sealed class L : IBevelDataLoader<int>
                                        {
                                            public string Name => "Count";
                                            public Task<int> LoadAsync(BevelLoadContext c, CancellationToken ct = default) => Task.FromResult(1);
                                        }
                                        """);
        var d = Assert.Single(ex.Diagnostics);
        Assert.Equal("BEVEL010", d.Id);
        Assert.Contains("Did you mean 'Authors'?", d.Message);
        Assert.Contains("Gr.L", d.Message);
        Assert.Contains("Types.cs(", d.ToString());
        Assert.Contains("): error BEVEL010:", d.ToString());
    }

    [Fact]
    public async Task Cycle_TwoNodes_PrintsPathAndAdvice()
    {
        var ex = await FailGraphAsync("""
                                      namespace Gr;
                                      [DependsOn("Tags")]
                                      public sealed class P : IBevelDataLoader<int> { public string Name => "Posts"; public Task<int> LoadAsync(BevelLoadContext c, CancellationToken ct = default) => Task.FromResult(1); }
                                      [DependsOn("Posts")]
                                      public sealed class T : IBevelDataLoader<int> { public string Name => "Tags"; public Task<int> LoadAsync(BevelLoadContext c, CancellationToken ct = default) => Task.FromResult(1); }
                                      """);
        var d = Assert.Single(ex.Diagnostics);
        Assert.Equal("BEVEL011", d.Id);
        Assert.Contains("Posts -> Tags -> Posts", d.Message);
        Assert.Contains("extracting the shared data into a new dataset", d.Message);
        Assert.Contains("Razor component", d.Message);
    }

    [Fact]
    public async Task SelfDependency_IsCycle()
    {
        var ex = await FailGraphAsync("""
                                      namespace Gr;
                                      [DependsOn("Me")]
                                      public sealed class P : IBevelDataLoader<int> { public string Name => "Me"; public Task<int> LoadAsync(BevelLoadContext c, CancellationToken ct = default) => Task.FromResult(1); }
                                      """);
        var d = Assert.Single(ex.Diagnostics);
        Assert.Equal("BEVEL011", d.Id);
        Assert.Contains("Me -> Me", d.Message);
    }

    [Fact]
    public async Task SelfReference_Single_GivesDedicatedError()
    {
        var ex = await FailGraphAsync("""
                                      namespace Gr;
                                      [DataSource("Posts", "Content/posts")]
                                      public sealed record BlogPost(string Slug, [Reference("Posts", Key = "Slug", Required = false)] BlogPost? Parent);
                                      """);
        var d = Assert.Single(ex.Diagnostics);
        Assert.Equal("BEVEL094", d.Id);
        Assert.Equal(
            "Dataset 'Posts': [Reference(\"Posts\")] on 'BlogPost.Parent' points at its own dataset. Bevel does not resolve references within one dataset, because items would have to exist before they are built. Store the keys instead (for example 'string? ParentSlug') and look the item up when the page renders, for example: Data.Posts.FirstOrDefault(p => p.Slug == blogPost.ParentSlug). Mark the key with [Unique] so each lookup finds one item.",
            d.Message);
        Assert.Contains("Types.cs(", d.ToString());
    }

    [Fact]
    public async Task SelfReference_List_GivesDedicatedError()
    {
        var ex = await FailGraphAsync("""
                                      namespace Gr;
                                      [DataSource("Posts", "Content/posts")]
                                      public sealed record BlogPost(string Slug, [Reference("Posts", Key = "Slug", Required = false)] IReadOnlyList<BlogPost> Related);
                                      """);
        var d = Assert.Single(ex.Diagnostics);
        Assert.Equal("BEVEL094", d.Id);
        Assert.Contains("'BlogPost.Related'", d.Message);
        Assert.Contains("'string[] RelatedSlugs'", d.Message);
        Assert.Contains("Data.Posts.Where(p => blogPost.RelatedSlugs.Contains(p.Slug))", d.Message);
    }

    [Fact]
    public async Task SelfReference_DefaultKey_UsesId()
    {
        var ex = await FailGraphAsync("""
                                      namespace Gr;
                                      [DataSource("Posts", "Content/posts")]
                                      public sealed record BlogPost(string Id, [Reference("Posts")] BlogPost Parent);
                                      """);
        var d = Assert.Single(ex.Diagnostics);
        Assert.Equal("BEVEL094", d.Id);
        Assert.Contains("'string? ParentId'", d.Message);
    }

    [Fact]
    public async Task TwoDatasetReferenceCycle_StaysBevel011()
    {
        var ex = await FailGraphAsync("""
                                      namespace Gr;
                                      [DataSource("Posts", "Content/posts")]
                                      public sealed record Post(string Id, [Reference("Tags")] Tag Tag);
                                      [DataSource("Tags", "Content/tags")]
                                      public sealed record Tag(string Id, [Reference("Posts")] Post Post);
                                      """);
        var d = Assert.Single(ex.Diagnostics);
        Assert.Equal("BEVEL011", d.Id);
    }

    [Fact]
    public async Task MultipleErrors_ReportedTogether_AndNoLoaderRuns()
    {
        var marker = Path.Combine(_dir, "ran.txt");
        var ex = await FailGraphAsync($$"""
                                        namespace Gr;
                                        public sealed class Ok : IBevelDataLoader<int>
                                        {
                                            public string Name => "Ok";
                                            public Task<int> LoadAsync(BevelLoadContext c, CancellationToken ct = default) { File.WriteAllText(@"{{marker}}", "x"); return Task.FromResult(1); }
                                        }
                                        [DependsOn("Missing")]
                                        public sealed class A : IBevelDataLoader<int> { public string Name => "A"; public Task<int> LoadAsync(BevelLoadContext c, CancellationToken ct = default) => Task.FromResult(1); }
                                        [DependsOn("C")]
                                        public sealed class B : IBevelDataLoader<int> { public string Name => "B"; public Task<int> LoadAsync(BevelLoadContext c, CancellationToken ct = default) => Task.FromResult(1); }
                                        [DependsOn("B")]
                                        public sealed class C : IBevelDataLoader<int> { public string Name => "C"; public Task<int> LoadAsync(BevelLoadContext c, CancellationToken ct = default) => Task.FromResult(1); }
                                        """);
        Assert.Equal(["BEVEL010", "BEVEL011"], ex.Diagnostics.Select(static d => d.Id).Order().ToArray());
        Assert.False(File.Exists(marker));
    }

    [Fact]
    public async Task DuplicateNames_ListEveryDeclaringType()
    {
        var ex = await FailGraphAsync("""
                                      namespace Gr;
                                      public sealed class A : IBevelDataLoader<int> { public string Name => "Dup"; public Task<int> LoadAsync(BevelLoadContext c, CancellationToken ct = default) => Task.FromResult(1); }
                                      public sealed class B : IBevelDataLoader<int> { public string Name => "dup"; public Task<int> LoadAsync(BevelLoadContext c, CancellationToken ct = default) => Task.FromResult(1); }
                                      """);
        var d = Assert.Single(ex.Diagnostics);
        Assert.Equal("BEVEL012", d.Id);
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
                                        public sealed class One : IBevelDataLoader<int> { public string Name => "One"; public Task<int> LoadAsync(BevelLoadContext c, CancellationToken ct = default) => Task.FromResult(1); }
                                        [DataSource("Posts", "Content/posts")]
                                        public sealed record Post(string Title,
                                            [Reference("Authors", Key = "Nope")] Author Author,
                                            [Reference("One")] Author Other);
                                        """);
        Assert.All(ex.Diagnostics, static d => Assert.Equal("BEVEL013", d.Id));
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
                               [DataSource("Authors", "Content/authors.json", LoadOrder = 5)]
                               public sealed record Author(string Id, string Name);
                               [DependsOn("Authors")]
                               [LoadOrder(1)]
                               public sealed class L : IBevelDataLoader<int>
                               {
                                   public string Name => "Count";
                                   public Task<int> LoadAsync(BevelLoadContext c, CancellationToken ct = default) => Task.FromResult(c.Get<IReadOnlyList<Author>>("Authors").Count);
                               }
                               """);
        Assert.Contains(r.Diagnostics, static d => d.Contains("warning BEVEL020") && d.Contains("overridden"));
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
                               [DataSource("Zeta", "Content/b.json", LoadOrder = 1)] public sealed record Z(string X);
                               [DataSource("Alpha", "Content/a.json", LoadOrder = 1)] public sealed record A(string X);
                               [DataSource("Mid", "Content/a.json", LoadOrder = 0)] public sealed record M(string X);
                               [DependsOn("Zeta", "Alpha")]
                               public sealed class L : IBevelDataLoader<int> { public string Name => "After"; public Task<int> LoadAsync(BevelLoadContext c, CancellationToken ct = default) => Task.FromResult(1); }
                               """);
        Assert.Equal(["Mid", "Alpha", "Zeta", "After"], r.DatasetNames);
        Assert.Contains("data graph: [Mid, Alpha, Zeta] -> [After]", r.Diagnostics);
    }

    [Fact]
    public async Task ManifestDataset_SatisfiesCodeLoaderDependency()
    {
        await Write("Content/site.json", """{"title":"T"}""");
        await Write("bevel.json", """{"datasets":{"Site":{"format":"json","path":"Content/site.json"}}}""");
        var r = await RunAsync("""
                               namespace Gr;
                               [DependsOn("Site")]
                               public sealed class L : IBevelDataLoader<int>
                               {
                                   public string Name => "UsesSite";
                                   public Task<int> LoadAsync(BevelLoadContext c, CancellationToken ct = default) { c.Get<System.Text.Json.JsonElement>("Site"); return Task.FromResult(1); }
                               }
                               """);
        Assert.Contains("Site", r.DatasetNames);
        Assert.Contains("UsesSite", r.DatasetNames);
        Assert.Contains(r.Diagnostics, static d => d.StartsWith("data graph: [Site] -> [UsesSite]"));
    }

    private static string Loader(string name, params string[] deps)
    {
        return (deps.Length > 0 ? $"[DependsOn({string.Join(", ", deps.Select(static d => $"\"{d}\""))})]\n" : "")
               + $"public sealed class L{name} : IBevelDataLoader<int> {{ public string Name => \"{name}\"; public Task<int> LoadAsync(BevelLoadContext c, CancellationToken ct = default) => Task.FromResult(1); }}\n";
    }

    // ---------- Cycles via SCC ----------

    [Fact]
    public async Task Cycles_OverlappingSccs_ListEveryElementaryCycle_Deterministically()
    {
        // A->B, A->C, B->C, C->A  : cycles A->B->C->A and A->C->A
        var code = "namespace Gr;\n" + Loader("A", "B", "C") + Loader("B", "C") + Loader("C", "A");
        var first = await FailGraphAsync(code);
        var d = Assert.Single(first.Diagnostics);
        Assert.Equal("BEVEL011", d.Id);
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
        Assert.All(ex.Diagnostics, static d => Assert.Equal("BEVEL011", d.Id));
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
                               [DataSource("Authors", "Content/authors.json", LoadOrder = 5)]
                               public sealed record Author(string Id, string Name);
                               [DependsOn("Authors")]
                               public sealed class L : IBevelDataLoader<int>
                               {
                                   public string Name => "Count";
                                   public Task<int> LoadAsync(BevelLoadContext c, CancellationToken ct = default) => Task.FromResult(1);
                               }
                               """);
        Assert.DoesNotContain(r.Diagnostics, static d => d.Contains("BEVEL020"));
        Assert.Equal(["Authors", "Count"], r.DatasetNames);
    }

    [Fact]
    public async Task OrderHint_ExplicitVersusExplicit_Warns_AttributeDatasets()
    {
        await SeedAuthors();
        await Write("Content/posts/p.md", "---\ntitle: P\nauthorId: ada\n---\nx\n");
        var r = await RunAsync("""
                               namespace Gr;
                               [DataSource("Authors", "Content/authors.json", LoadOrder = 5)]
                               public sealed record Author(string Id, string Name);
                               [DataSource("Posts", "Content/posts", LoadOrder = 1)]
                               public sealed record Post(string Title, [Reference("Authors")] Author Author);
                               """);
        Assert.Contains(r.Diagnostics, static d => d.Contains("warning BEVEL020"));
    }

    // ---------- Reference key validation ----------

    private Task<PrebuildResult> RunPostsWithAuthors(string authorsJson, string frontMatter, string postType)
    {
        return Task.Run(async () =>
        {
            await Write("Content/authors.json", authorsJson);
            await Write("Content/posts/p.md", $"---\n{frontMatter}\n---\nx\n");
            return await RunAsync(
                $"namespace Gr;\n[DataSource(\"Authors\", \"Content/authors.json\")]\npublic sealed record Author(string Id, string Name);\n{postType}");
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
            "[DataSource(\"Posts\", \"Content/posts\")]\npublic sealed record Post(string Title, [Reference(\"Authors\", Required = false)] Author? Author);");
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
                               [DataSource("Authors", "Content/authors.json")]
                               public sealed record Author(int Id, string Name);
                               [DataSource("Books", "Content/books.json")]
                               public sealed record Book(string Title, [Reference("Authors")] Author Author);
                               [DataSource("Posts", "Content/posts")]
                               public sealed record Post(string Title, [Reference("Authors")] Author Author);
                               """);
        var code = await GeneratedAsync(r);
        Assert.Contains("{\"Title\":\"A\",\"Author\":\"1\"}", code);
        Assert.Contains("{\"Title\":\"B\",\"Author\":\"2\"}", code);
        Assert.Contains("\"Author\":\"2\"", code);
    }
}
