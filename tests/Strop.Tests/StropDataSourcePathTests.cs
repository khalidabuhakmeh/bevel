using Strop.Prebuild;
using Xunit;

namespace Strop.Tests;

public sealed class StropDataSourcePathTests : IDisposable
{
    private const string Post = "---\ntitle: {0}\ndate: {1}\n{2}---\nBody.\n";
    private readonly string _dir = Path.Combine(Path.GetTempPath(), $"strop-paths-{Guid.NewGuid():N}");
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        if (Directory.Exists(_dir)) Directory.Delete(_dir, true);
    }

    private async Task Write(string rel, string text)
    {
        var p = Path.Combine(_dir, rel);
        Directory.CreateDirectory(Path.GetDirectoryName(p)!);
        await File.WriteAllTextAsync(p, text, Ct);
    }

    private async Task<string> RunAsync(string declaringFile, string code)
    {
        await Write(declaringFile, code);
        var r = await PrebuildEngine.RunAsync(new PrebuildOptions
        {
            ProjectDirectory = _dir,
            OutputDirectory = Path.Combine(_dir, "obj", "Strop"),
            RootNamespace = "Pt",
            SourceFiles = [Path.Combine(_dir, declaringFile)]
        }, Ct);
        return await File.ReadAllTextAsync(r.GeneratedFilePath, Ct);
    }

    [Fact]
    public async Task DotSlash_ResolvesBesideDeclaringFile()
    {
        await Write("Data/Feature/x.json", """{"name":"beside"}""");
        var code = await RunAsync("Data/Feature/X.cs", """
                                                       namespace Pt;
                                                       [StropDataSource("X", "./x.json")]
                                                       public sealed record X(string Name);
                                                       """);
        Assert.Contains("beside", code);
    }

    [Fact]
    public async Task DotDotSlash_ResolvesRelativeToDeclaringFile()
    {
        await Write("Data/shared/s.json", """{"name":"shared-up"}""");
        var code = await RunAsync("Data/Feature/X.cs", """
                                                       namespace Pt;
                                                       [StropDataSource("S", "../shared/s.json")]
                                                       public sealed record S(string Name);
                                                       """);
        Assert.Contains("shared-up", code);
    }

    [Fact]
    public async Task ProjectRootPath_Unchanged()
    {
        await Write("Content/r.json", """{"name":"rooted"}""");
        var code = await RunAsync("Data/Feature/X.cs", """
                                                       namespace Pt;
                                                       [StropDataSource("R", "Content/r.json")]
                                                       public sealed record R(string Name);
                                                       """);
        Assert.Contains("rooted", code);
    }

    [Fact]
    public async Task MarkdownPattern_Drafts_OrderBy_TopDirectoryOnly()
    {
        await Write("Data/Posts/a.md", string.Format(Post, "Alpha", "2026-01-01", ""));
        await Write("Data/Posts/b.md", string.Format(Post, "Beta", "2026-02-01", ""));
        await Write("Data/Posts/c.md", string.Format(Post, "Draft", "2026-03-01", "draft: true\n"));
        await Write("Data/Posts/sub/d.md", string.Format(Post, "Nested", "2026-04-01", ""));
        var code = await RunAsync("Data/Posts/P.cs", """
                                                     namespace Pt;
                                                     [StropDataSource("Posts", "./*.md", OrderBy = "Date desc")]
                                                     public sealed record P(string Slug, string Title, DateOnly Date);
                                                     """);
        var line = code.Split('\n').First(l => l.StartsWith("[{\"Slug\""));
        Assert.DoesNotContain("Draft", line);
        Assert.DoesNotContain("Nested", line);
        Assert.True(line.IndexOf("Beta", StringComparison.Ordinal) < line.IndexOf("Alpha", StringComparison.Ordinal));
    }

    [Fact]
    public async Task JsonPattern_BindsOneItemPerFile_AsList()
    {
        await Write("Data/Shared/b.json", """{"name":"two"}""");
        await Write("Data/Shared/a.json", """{"name":"one"}""");
        var code = await RunAsync("Data/Feature/X.cs", """
                                                       namespace Pt;
                                                       [StropDataSource("Items", "../Shared/*.json")]
                                                       public sealed record Item(string Name);
                                                       """);
        Assert.Contains("IReadOnlyList<global::Pt.Item> Items", code);
        Assert.True(code.IndexOf("one", StringComparison.Ordinal) < code.IndexOf("two", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Pattern_NoMatches_ExistingDirectory_IsEmptyList()
    {
        Directory.CreateDirectory(Path.Combine(_dir, "Data", "Empty"));
        var code = await RunAsync("Data/Empty/E.cs", """
                                                     namespace Pt;
                                                     [StropDataSource("Es", "./*.json")]
                                                     public sealed record E(string Name);
                                                     """);
        Assert.Contains("IReadOnlyList<global::Pt.E> Es", code);
    }

    [Fact]
    public async Task MissingDirectory_ErrorShowsDeclaredAndResolvedPath()
    {
        var ex = await Assert.ThrowsAnyAsync<Exception>(() => RunAsync("Data/Feature/X.cs", """
            namespace Pt;
            [StropDataSource("G", "../nowhere/*.md")]
            public sealed record G(string Title);
            """));
        Assert.Contains("../nowhere/*.md", ex.Message);
        Assert.Contains(Path.Combine("Data", "nowhere"), ex.Message);
    }

    [Fact]
    public async Task MissingFile_SourceRelative_ErrorShowsResolvedPath()
    {
        var ex = await Assert.ThrowsAnyAsync<Exception>(() => RunAsync("Data/Feature/X.cs", """
            namespace Pt;
            [StropDataSource("G", "./gone.json")]
            public sealed record G(string Name);
            """));
        Assert.Contains("./gone.json", ex.Message);
        Assert.Contains(Path.Combine("Data", "Feature", "gone.json"), ex.Message);
    }

    [Fact]
    public async Task Direct_NoSourceDirectory_FallsBackToProjectRoot()
    {
        await Write("x.json", """{"name":"root"}""");
        var v = await new StropDataSourceLoader(typeof(Item), new StropDataSourceAttribute("T", "./x.json"))
            .LoadAsync(new StropLoadContext(_dir), Ct);
        Assert.Equal("root", ((Item)v!).Name);
    }

    [Fact]
    public async Task DotSlash_OnNestedType_ResolvesBesideDeclaringFile()
    {
        // A decoy at the project root catches a silent fallback to project-root resolution.
        await Write("x.json", """{"name":"root-decoy"}""");
        await Write("Data/Feature/x.json", """{"name":"nested-beside"}""");
        var code = await RunAsync("Data/Feature/Outer.cs", """
                                                           namespace Pt;
                                                           public static class Outer
                                                           {
                                                               [StropDataSource("Nested", "./x.json")]
                                                               public sealed record Inner(string Name);
                                                           }
                                                           """);
        Assert.Contains("nested-beside", code);
        Assert.DoesNotContain("root-decoy", code);
    }

    [Fact]
    public async Task WildcardAtFilesystemRoot_KeepsRootDirectory()
    {
        var root = Path.GetPathRoot(Path.GetFullPath(_dir))!;
        var pattern = Path.Combine(root, $"strop-no-match-{Guid.NewGuid():N}-*.md");
        var loader = new StropDataSourceLoader(typeof(Doc), new StropDataSourceAttribute("Root", pattern));

        var value = await loader.LoadAsync(new StropLoadContext(_dir), Ct);

        Assert.Empty(Assert.IsAssignableFrom<IReadOnlyList<Doc>>(value));
    }

    public sealed record Item(string Name);

    public sealed record Doc(string Title);
}
