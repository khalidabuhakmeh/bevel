using System.Collections;
using Bevel.Prebuild;
using Xunit;

namespace Bevel.Tests;

/// <summary>
///     Processor-reported diagnostics, repo file access with input tracking, and whole-dataset post-processing.
///     Prebuild runs in-process (the same engine the MSBuild target runs).
/// </summary>
public sealed class ProcessorContextTests : IDisposable
{
    private readonly string _repo = Path.Combine(Path.GetTempPath(), $"bevel-ctx-{Guid.NewGuid():N}");
    private string Site => Path.Combine(_repo, "site");
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public ProcessorContextTests()
    {
        Directory.CreateDirectory(Path.Combine(_repo, ".git"));
        Directory.CreateDirectory(Path.Combine(Site, "Data"));
        Directory.CreateDirectory(Path.Combine(Site, "Content"));
    }

    public void Dispose()
    {
        if (Directory.Exists(_repo)) Directory.Delete(_repo, true);
    }

    private async Task<PrebuildResult> BuildAsync(string models, string posts, string? inputs = null)
    {
        var file = Path.Combine(Site, "Data", "Models.cs");
        await File.WriteAllTextAsync(file, models, Ct);
        await File.WriteAllTextAsync(Path.Combine(Site, "Content", "posts.json"), posts, Ct);
        return await PrebuildEngine.RunAsync(new PrebuildOptions
        {
            ProjectDirectory = Site,
            OutputDirectory = Path.Combine(Site, "obj"),
            RootNamespace = "Snap",
            SourceFiles = [file],
            InputsFile = inputs
        }, Ct);
    }

    private async Task<List<object>> LoadAsync(string models, string posts)
    {
        var result = await BuildAsync(models, posts);
        var code = await SnapshotCompileHarness.ReadGeneratedAsync(result.GeneratedFilePath, Ct);
        var asm = SnapshotCompileHarness.CompileAndLoad(
            await File.ReadAllTextAsync(Path.Combine(Site, "Data", "Models.cs"), Ct), code);
        var data = Activator.CreateInstance(asm.GetType("Snap.SiteData")!)!;
        return ((IEnumerable)data.GetType().GetProperty("Posts")!.GetValue(data)!).Cast<object>().ToList();
    }

    private static object? Get(object o, string name)
    {
        return o.GetType().GetProperty(name)!.GetValue(o);
    }

    private const string TwoPosts =
        """[{"slug":"a","body":"one"},{"slug":"b","body":"two"},{"slug":"c","body":"three"}]""";

    // ---------- 11.4 diagnostics ----------

    private const string WarnModel = """
                                     namespace Snap;

                                     [DataSource("Posts", "Content/posts.json")]
                                     public sealed record Post(string Slug, string Body, [Process<Checker>(nameof(Body))] int Len);

                                     public sealed class Checker(BevelLoadContext ctx) : IProcessor<string, int>
                                     {
                                         public int Process(string body)
                                         {
                                             if (body == "two") ctx./*Call*/;
                                             return body.Length;
                                         }
                                     }
                                     """;

    [Fact]
    public async Task Warning_WithFileAndLine_IsPrintedInMsBuildFormat_AndBuildSucceeds()
    {
        var result = await BuildAsync(
            WarnModel.Replace("/*Call*/",
                "ReportWarning(\"DOC001\", \"Broken xref [[X]]\\nsecond line\", \"Content/page.md\", 12, 5)"),
            TwoPosts);
        var expected =
            $"{Path.Combine(Site, "Content", "page.md")}(12,5): warning DOC001: Broken xref [[X]] second line";
        Assert.Contains(expected, result.Diagnostics);
        Assert.True(BevelDiagnostic.IsCanonical(expected));
        Assert.True(File.Exists(result.GeneratedFilePath));
    }

    [Fact]
    public async Task Warning_WithLineOnly_DefaultsColumnToOne_AndWithoutFileHasNoLocation()
    {
        var withLine = await BuildAsync(
            WarnModel.Replace("/*Call*/", "ReportWarning(\"DOC002\", \"m\", \"@/docs/a.md\", 3)"), TwoPosts);
        Assert.Contains($"{Path.Combine(_repo, "docs", "a.md")}(3,1): warning DOC002: m", withLine.Diagnostics);

        var bare = await BuildAsync(WarnModel.Replace("/*Call*/", "ReportWarning(\"DOC003\", \"no file\")"), TwoPosts);
        Assert.Contains("BevelPrebuild: warning DOC003: no file", bare.Diagnostics);
    }

    [Fact]
    public async Task Error_FailsTheBuild_WithAllDiagnostics_AndLeavesNoGeneratedFile()
    {
        var model = WarnModel.Replace("/*Call*/",
            "ReportError(\"DOC010\", \"Missing snippet\", \"Content/page.md\", 7, 2); if (body == \"two\") ctx.ReportWarning(\"DOC011\", \"soft\", \"Content/page.md\", 8)");
        var ex = await Assert.ThrowsAsync<BevelDataGraphException>(() => BuildAsync(model, TwoPosts));
        var error = Assert.Single(ex.Diagnostics, d => d.IsError);
        Assert.Equal("DOC010", error.Id);
        Assert.Equal($"{Path.Combine(Site, "Content", "page.md")}(7,2): error DOC010: Missing snippet",
            error.ToString());
        Assert.Single(ex.Diagnostics, d => !d.IsError && d.Id == "DOC011");
        Assert.False(File.Exists(Path.Combine(Site, "obj", "BevelData.g.cs")));
    }

    [Fact]
    public void Report_RejectsBadCodesAndEmptyMessages()
    {
        var ctx = new BevelLoadContext(Site);
        Assert.Throws<ArgumentException>(() => ctx.ReportWarning("BAD CODE", "m"));
        Assert.Throws<ArgumentException>(() => ctx.ReportWarning("A:B", "m"));
        Assert.Throws<ArgumentException>(() => ctx.ReportError("", "m"));
        Assert.Throws<ArgumentException>(() => ctx.ReportError("X1", " "));
        ctx.Report(BevelSeverity.Warning, "my-code_1", "ok", "page.md", 2);
        var d = Assert.Single(ctx.ReportedDiagnostics);
        Assert.Equal((BevelSeverity.Warning, "my-code_1", Path.Combine(Site, "page.md"), 2, 1),
            (d.Severity, d.Code, d.File, d.Line, d.Column));
    }

    [Theory]
    [InlineData("/a/b.md(3,1): warning DOC001: x", true)]
    [InlineData("C:\\a\\b.md(3,1): error DOC001: x", true)]
    [InlineData("BevelPrebuild: warning DOC001: x", true)]
    [InlineData("/a/b.md: warning DOC001: x", true)]
    [InlineData("data graph: [Posts]", false)]
    [InlineData("Loaded 14 releases: warning is not a diagnostic", false)]
    public void IsCanonical_RecognisesMsBuildLines(string line, bool expected)
    {
        Assert.Equal(expected, BevelDiagnostic.IsCanonical(line));
    }

    // ---------- 11.3 repo files + input tracking ----------

    private const string SnippetModel = """
                                        namespace Snap;

                                        [DataSource("Posts", "Content/posts.json")]
                                        public sealed record Post(string Slug, string Body, [Process<Snippet>(nameof(Body))] string Code);

                                        public sealed class Snippet(BevelLoadContext ctx) : IProcessor<string, string>
                                        {
                                            public string Process(string body) =>
                                                ctx.FileExists("@/samples/missing.cs") ? "missing exists" : ctx.ReadAllText("@/samples/App/Program.cs") + "|" + ctx.ReadAllText("Content/extra.txt");
                                        }
                                        """;

    [Fact]
    public async Task Processor_ReadsRepoAndContentRootFiles_AndTheyAreRecordedAsInputs()
    {
        var program = Path.Combine(_repo, "samples", "App", "Program.cs");
        Directory.CreateDirectory(Path.GetDirectoryName(program)!);
        await File.WriteAllTextAsync(program, "// v1", Ct);
        var extra = Path.Combine(Site, "Content", "extra.txt");
        await File.WriteAllTextAsync(extra, "extra", Ct);
        var inputs = Path.Combine(Site, "obj", "bevel-inputs.txt");

        var posts = await LoadAsync(SnippetModel, """[{"slug":"a","body":"x"}]""");
        Assert.Equal("// v1|extra", Get(Assert.Single(posts), "Code"));

        await BuildAsync(SnippetModel, """[{"slug":"a","body":"x"}]""", inputs);
        var lines = await File.ReadAllLinesAsync(inputs, Ct);
        Assert.Contains(program, lines); // repo file outside the project
        Assert.Contains(extra, lines);
        // a file that does not exist yet is tracked through its directory, so creating it reruns the build
        Assert.Contains(Path.Combine(_repo, "samples") + Path.DirectorySeparatorChar, lines);
    }

    [Fact]
    public async Task ChangedRepoFile_ChangesGeneratedOutput_AndInputsPointAtIt()
    {
        var program = Path.Combine(_repo, "samples", "App", "Program.cs");
        Directory.CreateDirectory(Path.GetDirectoryName(program)!);
        var extra = Path.Combine(Site, "Content", "extra.txt");
        await File.WriteAllTextAsync(extra, "e", Ct);
        await File.WriteAllTextAsync(program, "// v1", Ct);
        var inputs = Path.Combine(Site, "obj", "bevel-inputs.txt");
        var json = """[{"slug":"a","body":"x"}]""";

        var first = await BuildAsync(SnippetModel, json, inputs);
        Assert.True(first.Regenerated);
        var second = await BuildAsync(SnippetModel, json, inputs);
        Assert.False(second.Regenerated); // unchanged inputs: same output

        await File.WriteAllTextAsync(program, "// v2", Ct);
        var third = await BuildAsync(SnippetModel, json, inputs);
        Assert.True(third.Regenerated);
        Assert.Contains(program, await File.ReadAllLinesAsync(inputs, Ct));
    }

    [Fact]
    public void RepoRoot_PrefersGit_ThenSolution_ThenContentRoot_AndConfigOverrides()
    {
        Assert.Equal(_repo, new BevelLoadContext(Site).RepoRootPath);
        Assert.Equal(Path.Combine(_repo, "x.cs"), new BevelLoadContext(Site).ResolvePath("@/x.cs"));
        Assert.Equal(Path.Combine(Site, "x.cs"), new BevelLoadContext(Site).ResolvePath("x.cs"));
        Assert.Equal(Path.Combine(_repo, "a", "b.cs"), new BevelLoadContext(Site).ResolveRepoPath("a/b.cs"));

        var lone = Path.Combine(Path.GetTempPath(), $"bevel-ctx-lone-{Guid.NewGuid():N}");
        try
        {
            Directory.CreateDirectory(Path.Combine(lone, "app"));
            File.WriteAllText(Path.Combine(lone, "All.slnx"), "<Solution />");
            Assert.Equal(lone, new BevelLoadContext(Path.Combine(lone, "app")).RepoRootPath);
        }
        finally
        {
            Directory.Delete(lone, true);
        }

        var config = new Microsoft.Extensions.Configuration.ConfigurationBuilder()
            .Add(new Microsoft.Extensions.Configuration.Memory.MemoryConfigurationSource
                { InitialData = new Dictionary<string, string?> { ["Bevel:RepoRoot"] = ".." } }).Build();
        Assert.Equal(_repo, new BevelLoadContext(Site, config, null, null).RepoRootPath);
        var set = new BevelLoadContext(Site) { RepoRootPath = "Data" };
        Assert.Equal(Path.Combine(Site, "Data"), set.RepoRootPath);
    }

    [Fact]
    public async Task ReadTextAsync_RegistersInput_AndMissingFileThrowsButTracksDirectory()
    {
        var ctx = new BevelLoadContext(Site);
        await File.WriteAllTextAsync(Path.Combine(Site, "Content", "t.txt"), "hi", Ct);
        Assert.Equal("hi", await ctx.ReadTextAsync("Content/t.txt", Ct));
        Assert.Contains(Path.Combine(Site, "Content", "t.txt"), ctx.InputFiles);
        Assert.Throws<FileNotFoundException>(() => ctx.ReadAllText("Content/none.txt"));
        Assert.Contains(Path.Combine(Site, "Content"), ctx.InputDirectories);
    }

    // ---------- 11.5 whole-dataset post-processing ----------

    private const string NavModel = """
                                    namespace Snap;

                                    [DataSource("Posts", "Content/posts.json")]
                                    [PostProcess<Nav>]
                                    public sealed record Post(string Slug, string Body, string? Prev = null, string? Next = null);

                                    public sealed class Nav : IDatasetProcessor<Post>
                                    {
                                        public IReadOnlyList<Post> Process(IReadOnlyList<Post> items) =>
                                            items.Select((p, i) => p with
                                            {
                                                Prev = i > 0 ? items[i - 1].Slug : null,
                                                Next = i < items.Count - 1 ? items[i + 1].Slug : null
                                            }).ToList();
                                    }
                                    """;

    [Fact]
    public async Task PostProcessor_SeesAllItems_AndReplacesThem()
    {
        var posts = await LoadAsync(NavModel, TwoPosts);
        Assert.Equal([(null, "b"), ("a", "c"), ("b", null)],
            posts.Select(p => ((string?)Get(p, "Prev"), (string?)Get(p, "Next"))).ToArray());
    }

    [Fact]
    public async Task PostProcessor_CanFilterAndReorder_BeforeOrderBy()
    {
        const string model = """
                             namespace Snap;

                             [DataSource("Posts", "Content/posts.json", OrderBy = "Slug desc")]
                             [PostProcess<Drop>]
                             public sealed record Post(string Slug, string Body);

                             public sealed class Drop : IDatasetProcessor<Post>
                             {
                                 public IReadOnlyList<Post> Process(IReadOnlyList<Post> items) => items.Where(p => p.Slug != "b").ToList();
                             }
                             """;
        var posts = await LoadAsync(model, TwoPosts);
        Assert.Equal(["c", "a"], posts.Select(p => (string)Get(p, "Slug")!).ToArray()); // OrderBy applied after
    }

    [Fact]
    public async Task PostProcessor_ReadsDependencies_AndReportsDiagnostics()
    {
        const string model = """
                             namespace Snap;

                             [DataSource("Tags", "Content/tags.json")]
                             public sealed record Tag(string Name);

                             [DataSource("Posts", "Content/posts.json")]
                             [DependsOn("Tags")]
                             [PostProcess<Validate>]
                             public sealed record Post(string Slug, string Body);

                             public sealed class Validate(BevelLoadContext ctx) : IDatasetProcessor<Post>
                             {
                                 public IReadOnlyList<Post> Process(IReadOnlyList<Post> items)
                                 {
                                     var tags = ctx.Get<IReadOnlyList<Tag>>("Tags").Select(t => t.Name).ToHashSet();
                                     foreach (var p in items)
                                         if (!tags.Contains(p.Body))
                                             ctx.ReportWarning("DOC020", $"Unknown tag '{p.Body}' in '{p.Slug}'", $"Content/{p.Slug}.md", 4);
                                     return items;
                                 }
                             }
                             """;
        await File.WriteAllTextAsync(Path.Combine(Site, "Content", "tags.json"), """[{"name":"one"}]""", Ct);
        var result = await BuildAsync(model, TwoPosts);
        Assert.Equal(2, result.Diagnostics.Count(d => d.Contains(": warning DOC020: Unknown tag")));
        Assert.Contains($"{Path.Combine(Site, "Content", "b.md")}(4,1): warning DOC020: Unknown tag 'two' in 'b'",
            result.Diagnostics);
    }

    [Fact]
    public async Task PostProcessor_Order_RunsLowerFirst()
    {
        const string model = """
                             namespace Snap;

                             [DataSource("Posts", "Content/posts.json")]
                             [PostProcess<Second>(Order = 2)]
                             [PostProcess<First>(Order = 1)]
                             public sealed record Post(string Slug, string Body);

                             public sealed class First : IDatasetProcessor<Post>
                             {
                                 public IReadOnlyList<Post> Process(IReadOnlyList<Post> items) => items.Select(p => p with { Body = "1" }).ToList();
                             }
                             public sealed class Second : IDatasetProcessor<Post>
                             {
                                 public IReadOnlyList<Post> Process(IReadOnlyList<Post> items) => items.Select(p => p with { Body = p.Body + "2" }).ToList();
                             }
                             """;
        Assert.All(await LoadAsync(model, TwoPosts), p => Assert.Equal("12", Get(p, "Body")));
    }

    [Theory]
    [InlineData("null!", "BEVEL097", "returned null")]
    [InlineData("throw new System.InvalidOperationException(\"boom\")", "BEVEL097", "boom")]
    [InlineData("new Post[] { null! }", "BEVEL097", "contains null")]
    public async Task PostProcessor_Failures_AreBuildErrors(string body, string id, string text)
    {
        var model = $$"""
                      namespace Snap;

                      [DataSource("Posts", "Content/posts.json")]
                      [PostProcess<Bad>]
                      public sealed record Post(string Slug, string Body);

                      public sealed class Bad : IDatasetProcessor<Post>
                      {
                          public IReadOnlyList<Post> Process(IReadOnlyList<Post> items) {{(body.StartsWith("throw") ? "{ " + body + "; }" : "=> " + body + ";")}}
                      }
                      """;
        var ex = await Assert.ThrowsAsync<BevelDataGraphException>(() => BuildAsync(model, TwoPosts));
        var d = Assert.Single(ex.Diagnostics);
        Assert.Equal(id, d.Id);
        Assert.Contains(text, d.Message);
    }

    [Fact]
    public async Task PostProcessor_OnSingleObjectDataset_IsBevel097()
    {
        const string model = """
                             namespace Snap;

                             [DataSource("Posts", "Content/one.json")]
                             [PostProcess<P>]
                             public sealed record Post(string Slug, string Body);

                             public sealed class P : IDatasetProcessor<Post>
                             {
                                 public IReadOnlyList<Post> Process(IReadOnlyList<Post> items) => items;
                             }
                             """;
        await File.WriteAllTextAsync(Path.Combine(Site, "Content", "one.json"), """{"slug":"a","body":"x"}""", Ct);
        var ex = await Assert.ThrowsAsync<BevelDataGraphException>(() => BuildAsync(model, TwoPosts));
        Assert.Equal("BEVEL097", Assert.Single(ex.Diagnostics).Id);
        Assert.Contains("needs a list dataset", ex.Diagnostics[0].Message);
    }

    [Theory]
    [InlineData("public sealed class P { }", "does not implement IDatasetProcessor<Post>")]
    [InlineData(
        "public sealed class P : IDatasetProcessor<Other> { public IReadOnlyList<Other> Process(IReadOnlyList<Other> i) => i; }\npublic sealed record Other(string X);",
        "but the item type is 'Post'")]
    [InlineData(
        "public abstract class P : IDatasetProcessor<Post> { public abstract IReadOnlyList<Post> Process(IReadOnlyList<Post> i); }",
        "non-abstract")]
    public async Task PostProcessor_InvalidType_IsBevel096(string processor, string text)
    {
        var model = $$"""
                      namespace Snap;

                      [DataSource("Posts", "Content/posts.json")]
                      [PostProcess<P>]
                      public sealed record Post(string Slug, string Body);

                      {{processor}}
                      """;
        var ex = await Assert.ThrowsAsync<BevelDataGraphException>(() => BuildAsync(model, TwoPosts));
        var d = Assert.Single(ex.Diagnostics);
        Assert.Equal("BEVEL096", d.Id);
        Assert.Contains(text, d.Message);
        Assert.Contains("Models.cs(", d.ToString());
    }
}
