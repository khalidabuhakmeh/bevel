using Xunit;

namespace Bevel.Tests;

public sealed class BevelLoadersTests : IDisposable
{
    private readonly string _tempDir;

    public BevelLoadersTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), $"bevel-loader-tests-{Guid.NewGuid():N}");
        Directory.CreateDirectory(_tempDir);
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempDir)) Directory.Delete(_tempDir, true);
    }

    [Fact]
    public async Task JsonLoader_ReadsSingleAndDirectoryFiles_WithCommentsAndTrailingCommas()
    {
        var file = Path.Combine(_tempDir, "authors.json");
        await File.WriteAllTextAsync(file, """
                                           [
                                             // Comment allowed
                                             { "id": "ada", "name": "Ada Lovelace", "role": "Editor", },
                                             { "id": "grace", "name": "Grace Hopper", "role": "Compiler Engineer" }
                                           ]
                                           """, TestContext.Current.CancellationToken);

        var authors = await BevelLoaders.Json.LoadAsync<IReadOnlyList<AuthorRecord>>(file,
            cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(2, authors.Count);
        Assert.Equal("Ada Lovelace", authors[0].Name);

        var dir = Path.Combine(_tempDir, "json-dir");
        Directory.CreateDirectory(dir);
        await File.WriteAllTextAsync(Path.Combine(dir, "a.json"),
            """{ "id": "a", "name": "Alpha", "role": "Writer" }""", TestContext.Current.CancellationToken);
        await File.WriteAllTextAsync(Path.Combine(dir, "b.json"), """{ "id": "b", "name": "Beta", "role": "Editor" }""",
            TestContext.Current.CancellationToken);

        var dirItems =
            await BevelLoaders.Json.LoadDirectoryAsync<AuthorRecord>(dir,
                cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(["Alpha", "Beta"], dirItems.Select(x => x.Name).ToArray());
    }

    [Fact]
    public async Task YamlLoader_ReadsCamelCaseAndDateOnly()
    {
        var file = Path.Combine(_tempDir, "site.yaml");
        await File.WriteAllTextAsync(file, """
                                           title: Bevel Journal
                                           launched: 2026-11-01
                                           showTags: true
                                           """, TestContext.Current.CancellationToken);

        var site = await BevelLoaders.Yaml.LoadAsync<SiteYaml>(file,
            cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal("Bevel Journal", site.Title);
        Assert.Equal(new DateOnly(2026, 11, 1), site.Launched);
        Assert.True(site.ShowTags);
    }

    [Fact]
    public async Task MarkdownLoader_ParsesFrontMatterHtmlHeadingsAndStats()
    {
        var postsDir = Path.Combine(_tempDir, "posts");
        Directory.CreateDirectory(postsDir);
        var postFile = Path.Combine(postsDir, "hello-bevel.md");
        await File.WriteAllTextAsync(postFile, """
                                               ---
                                               title: Hello Bevel
                                               date: 2026-11-15
                                               tags:
                                                 - dotnet
                                                 - razor
                                               ---
                                               # Welcome to Bevel

                                               Static sites in ASP.NET Core should feel native.

                                               ## Why Razor Components

                                               ```csharp
                                               app.MapStatic<Home>("/");
                                               ```
                                               """, TestContext.Current.CancellationToken);

        var docs = await BevelLoaders.Markdown.LoadDirectoryAsync<PostFrontMatter>(postsDir,
            cancellationToken: TestContext.Current.CancellationToken);
        var doc = Assert.Single(docs);

        Assert.Equal("hello-bevel", doc.Slug);
        Assert.Equal("Hello Bevel", doc.FrontMatter.Title);
        Assert.Equal(new DateOnly(2026, 11, 15), doc.FrontMatter.Date);
        Assert.Equal(["dotnet", "razor"], doc.FrontMatter.Tags);
        Assert.Contains("<h1 id=\"welcome-to-bevel\">Welcome to Bevel</h1>", doc.Html);
        Assert.Contains("language-csharp", doc.Html);
        Assert.Equal(2, doc.Headings.Count);
        Assert.True(doc.WordCount >= 10);
        Assert.True(doc.ReadingMinutes >= 1);
    }

    [Fact]
    public async Task XmlLoader_MapsElementsCleanly()
    {
        var file = Path.Combine(_tempDir, "nav.xml");
        await File.WriteAllTextAsync(file, """
                                           <?xml version="1.0" encoding="utf-8"?>
                                           <navigation>
                                             <link label="Home" href="/" />
                                             <link label="About" href="/about" />
                                           </navigation>
                                           """, TestContext.Current.CancellationToken);

        var links = await BevelLoaders.Xml.LoadElementsAsync(
            file,
            "link",
            el => new NavLinkItem(
                el.Attribute("label")?.Value ?? string.Empty,
                el.Attribute("href")?.Value ?? "/"),
            TestContext.Current.CancellationToken);

        Assert.Equal(2, links.Count);
        Assert.Equal("About", links[1].Label);
        Assert.Equal("/about", links[1].Href);
    }

    private sealed record AuthorRecord(string Id, string Name, string Role);

    private sealed record SiteYaml(string Title, DateOnly Launched, bool ShowTags);

    private sealed record PostFrontMatter(string Title, DateOnly Date, string[] Tags, bool Draft = false);

    private sealed record NavLinkItem(string Label, string Href);
}
