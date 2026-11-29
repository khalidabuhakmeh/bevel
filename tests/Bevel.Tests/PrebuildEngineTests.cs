using System.Collections;
using System.Reflection;
using Bevel.Prebuild;
using Xunit;

namespace Bevel.Tests;

public sealed class PrebuildEngineTests : IDisposable
{
    private readonly string _tempDir;

    public PrebuildEngineTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), $"bevel-prebuild-tests-{Guid.NewGuid():N}");
        Directory.CreateDirectory(_tempDir);
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempDir)) Directory.Delete(_tempDir, true);
    }

    [Fact]
    public async Task PrebuildEngine_CompilesCustomLoaders_ResolvesDependencies_AndGeneratesCompilableSnapshot()
    {
        var dataDir = Path.Combine(_tempDir, "Data");
        var contentDir = Path.Combine(_tempDir, "Content", "posts");
        var outDir = Path.Combine(_tempDir, "obj", "Bevel");
        Directory.CreateDirectory(dataDir);
        Directory.CreateDirectory(contentDir);

        await File.WriteAllTextAsync(Path.Combine(_tempDir, "Content", "site.yaml"), """
            title: Test Journal
            tagline: Built with Bevel
            """, TestContext.Current.CancellationToken);

        await File.WriteAllTextAsync(Path.Combine(contentDir, "first-post.md"), """
            ---
            title: First Post
            date: 2026-11-10
            tags: [dotnet, static]
            ---
            Hello **world**!
            """, TestContext.Current.CancellationToken);

        var loaderFile = Path.Combine(dataDir, "BlogData.cs");
        await File.WriteAllTextAsync(loaderFile, """
                                                 namespace TestSite.Data;

                                                 public sealed record SiteInfo(string Title, string Tagline);
                                                 public sealed record PostMeta(string Title, DateOnly Date, string[] Tags);
                                                 public sealed record PostItem(string Slug, string Title, DateOnly Date, string[] Tags, string Raw);
                                                 public sealed record TagSummary(string Tag, int Count);

                                                 [LoadOrder(-1)]
                                                 public sealed class SiteLoader : IBevelDataLoader<SiteInfo>
                                                 {
                                                     public string Name => "Site";
                                                     public Task<SiteInfo> LoadAsync(BevelLoadContext context, CancellationToken ct = default)
                                                         => context.ReadYamlAsync<SiteInfo>("Content/site.yaml", cancellationToken: ct);
                                                 }

                                                 [DataSet("Posts")]
                                                 public sealed class PostsLoader : IBevelDataLoader<IReadOnlyList<PostItem>>
                                                 {
                                                     public string Name => "Posts";
                                                     public async Task<IReadOnlyList<PostItem>> LoadAsync(BevelLoadContext context, CancellationToken ct = default)
                                                     {
                                                         var docs = await context.ReadMarkdownDirectoryAsync<PostMeta>("Content/posts", cancellationToken: ct);
                                                         return docs.Select(d => new PostItem(d.Slug, d.FrontMatter.Title, d.FrontMatter.Date, d.FrontMatter.Tags, d.RawMarkdown)).ToList();
                                                     }
                                                 }

                                                 [DependsOn("Posts")]
                                                 public sealed class TagsLoader : IBevelDataLoader<IReadOnlyList<TagSummary>>
                                                 {
                                                     public string Name => "Tags";
                                                     public Task<IReadOnlyList<TagSummary>> LoadAsync(BevelLoadContext context, CancellationToken ct = default)
                                                     {
                                                         var posts = context.Get<IReadOnlyList<PostItem>>("Posts");
                                                         var tags = posts.SelectMany(p => p.Tags)
                                                             .GroupBy(t => t, StringComparer.OrdinalIgnoreCase)
                                                             .Select(g => new TagSummary(g.Key, g.Count()))
                                                             .OrderBy(t => t.Tag)
                                                             .ToList();
                                                         return Task.FromResult<IReadOnlyList<TagSummary>>(tags);
                                                     }
                                                 }
                                                 """, TestContext.Current.CancellationToken);

        var result = await PrebuildEngine.RunAsync(new PrebuildOptions
        {
            ProjectDirectory = _tempDir,
            OutputDirectory = outDir,
            RootNamespace = "TestSite",
            SourceFiles = [loaderFile]
        }, TestContext.Current.CancellationToken);

        Assert.True(result.Regenerated);
        Assert.Equal(["Site", "Posts", "Tags"], result.DatasetNames);
        Assert.True(File.Exists(result.GeneratedFilePath));

        var generatedCode =
            await SnapshotCompileHarness.ReadGeneratedAsync(result.GeneratedFilePath,
                TestContext.Current.CancellationToken);
        Assert.Contains("public partial interface ISiteData", generatedCode);
        Assert.Contains("public sealed partial class SiteData : ISiteData", generatedCode);
        Assert.DoesNotContain("BevelRoutes", generatedCode);

        // Running a second time with identical inputs skips rewriting
        var second = await PrebuildEngine.RunAsync(new PrebuildOptions
        {
            ProjectDirectory = _tempDir,
            OutputDirectory = outDir,
            RootNamespace = "TestSite",
            SourceFiles = [loaderFile]
        }, TestContext.Current.CancellationToken);
        Assert.False(second.Regenerated);

        // Compile BlogData.cs + generated BevelData.g.cs together to verify zero compile errors and valid runtime hydration!
        var compiledAssembly = CompileTogether(
            await File.ReadAllTextAsync(loaderFile, TestContext.Current.CancellationToken),
            generatedCode);

        var regAttr = compiledAssembly.GetCustomAttribute<BevelDataRegistrationAttribute>();
        Assert.NotNull(regAttr);

        var instance = Activator.CreateInstance(regAttr.ImplementationType)!;
        var siteProp = regAttr.InterfaceType.GetProperty("Site")!.GetValue(instance)!;
        Assert.Equal("Test Journal", siteProp.GetType().GetProperty("Title")!.GetValue(siteProp));

        var postsVal = (IEnumerable)regAttr.InterfaceType.GetProperty("Posts")!.GetValue(instance)!;
        var firstPost = postsVal.Cast<object>().Single();
        Assert.Equal("First Post", firstPost.GetType().GetProperty("Title")!.GetValue(firstPost));
        Assert.Contains("**world**",
            firstPost.GetType().GetProperty("Raw")!.GetValue(firstPost) as string);
        Assert.Null(compiledAssembly.GetType("TestSite.BevelRoutes"));
    }

    [Fact]
    public async Task PrebuildEngine_SupportsDeclarativeBevelJsonDatasets()
    {
        var contentDir = Path.Combine(_tempDir, "Content");
        var outDir = Path.Combine(_tempDir, "obj", "Bevel");
        Directory.CreateDirectory(contentDir);

        await File.WriteAllTextAsync(Path.Combine(contentDir, "links.xml"), """
                                                                            <links>
                                                                              <link title="GitHub" href="https://github.com" />
                                                                            </links>
                                                                            """, TestContext.Current.CancellationToken);

        await File.WriteAllTextAsync(Path.Combine(_tempDir, "bevel.json"), """
                                                                           {
                                                                             "datasets": {
                                                                               "NavLinks": { "format": "xml", "path": "Content/links.xml", "element": "link" }
                                                                             }
                                                                           }
                                                                           """, TestContext.Current.CancellationToken);

        var result = await PrebuildEngine.RunAsync(new PrebuildOptions
        {
            ProjectDirectory = _tempDir,
            OutputDirectory = outDir,
            RootNamespace = "DeclarativeSite"
        }, TestContext.Current.CancellationToken);

        Assert.True(result.Regenerated);
        Assert.Equal(["NavLinks"], result.DatasetNames);
        var code = await SnapshotCompileHarness.ReadGeneratedAsync(result.GeneratedFilePath,
            TestContext.Current.CancellationToken);
        var asm = CompileTogether(string.Empty, code);
        var dataType = asm.GetType("DeclarativeSite.SiteData")!;
        var instance = Activator.CreateInstance(dataType)!;
        var links = (IReadOnlyList<BevelXmlNode>)dataType.GetProperty("NavLinks")!.GetValue(instance)!;
        var link = Assert.Single(links);
        Assert.Equal("GitHub", link.Attributes["title"]);
    }

    [Fact]
    public async Task PrebuildEngine_BevelJsonRoutePattern_ThrowsMigrationError()
    {
        var contentDir = Path.Combine(_tempDir, "Content");
        Directory.CreateDirectory(contentDir);
        await File.WriteAllTextAsync(Path.Combine(contentDir, "links.xml"), "<links><link title=\"x\" /></links>",
            TestContext.Current.CancellationToken);
        await File.WriteAllTextAsync(Path.Combine(_tempDir, "bevel.json"), """
                                                                           { "datasets": { "NavLinks": { "format": "xml", "path": "Content/links.xml", "element": "link", "routePattern": "/nav/{Title}" } } }
                                                                           """, TestContext.Current.CancellationToken);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => PrebuildEngine.RunAsync(new PrebuildOptions
        {
            ProjectDirectory = _tempDir,
            OutputDirectory = Path.Combine(_tempDir, "obj"),
            RootNamespace = "X"
        }, TestContext.Current.CancellationToken));

        Assert.Contains("BEVEL030", ex.Message);
        Assert.Contains("MapStatic", ex.Message);
    }

    [Fact]
    public async Task PrebuildEngine_ThrowsDescriptiveErrorOnCompileFailure()
    {
        var dataDir = Path.Combine(_tempDir, "Data");
        Directory.CreateDirectory(dataDir);
        var badFile = Path.Combine(dataDir, "Broken.cs");
        await File.WriteAllTextAsync(badFile, "public class Broken { public UndefinedType X { get; set; } }",
            TestContext.Current.CancellationToken);

        var ex = await Assert.ThrowsAsync<PrebuildCompilationException>(() =>
            PrebuildEngine.RunAsync(new PrebuildOptions
            {
                ProjectDirectory = _tempDir,
                OutputDirectory = Path.Combine(_tempDir, "obj"),
                SourceFiles = [badFile]
            }, TestContext.Current.CancellationToken));

        Assert.NotEmpty(ex.Errors);
    }

    private static Assembly CompileTogether(string dataCode, string generatedCode)
    {
        return SnapshotCompileHarness.CompileAndLoad(dataCode, generatedCode);
    }
}
