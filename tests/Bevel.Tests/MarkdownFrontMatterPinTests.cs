using System.Text.Json.Nodes;
using Xunit;

namespace Bevel.Tests;

/// <summary>Pins the dataset loader's front matter behaviour (one read/split/parse per file) and error messages.</summary>
public sealed class MarkdownFrontMatterPinTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), $"bevel-fm-{Guid.NewGuid():N}");
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        if (Directory.Exists(_dir)) Directory.Delete(_dir, true);
    }

    private void Write(string rel, string text)
    {
        var p = Path.Combine(_dir, rel);
        Directory.CreateDirectory(Path.GetDirectoryName(p)!);
        File.WriteAllText(p, text);
    }

    public sealed record Doc(
        string Title,
        string Slug,
        string SourcePath,
        string RawMarkdown,
        List<string>? Tags = null,
        JsonObject? Meta = null);

    public sealed record Loose(string? Title, string Slug, string RawMarkdown);

    private async Task<List<T>> LoadAsync<T>(string path)
    {
        var loader = new BevelDataSourceLoader(typeof(T), new DataSourceAttribute("Docs", path));
        return (List<T>)(await loader.LoadAsync(new BevelLoadContext(_dir, null, null, null), Ct))!;
    }

    private async Task<string> ErrorOf<T>(string path)
    {
        var ex = await Assert.ThrowsAnyAsync<Exception>(() => LoadAsync<T>(path));
        var inner = ex.InnerException is null
            ? ""
            : "|" + ex.InnerException.GetType().Name + "|" + ex.InnerException.Message;
        return (ex.GetType().Name + "|" + ex.Message + inner).Replace(_dir, "<dir>");
    }

    [Theory]
    [InlineData("Docs")]
    [InlineData("Docs/*.md")]
    [InlineData("Docs/**/*.md")]
    public async Task NestedObjects_AndLists_Bind(string path)
    {
        Write("Docs/a.md", "---\ntitle: T\ntags:\n  - x\n  - y\nmeta:\n  a: 1\n  b:\n    c: [1, 2]\n---\nBody\n");
        var d = Assert.Single(await LoadAsync<Doc>(path));
        Assert.Equal(["x", "y"], d.Tags);
        Assert.Equal("1", d.Meta!["a"]!.GetValue<string>());
        Assert.Equal(2, d.Meta["b"]!["c"]!.AsArray().Count);
        Assert.Equal("Body\n", d.RawMarkdown);
        Assert.Equal("a.md", d.SourcePath);
    }

    [Theory]
    [InlineData("Docs")]
    [InlineData("Docs/**/*.md")]
    public async Task EmptyFrontMatter_IsEmptyObject(string path)
    {
        Write("Docs/a.md", "---\n---\nBody\n");
        Write("Docs/b.md", "---\n  \n---\nBody\n");
        Write("Docs/c.md", "no front matter\n");
        var items = await LoadAsync<Loose>(path);
        Assert.Equal(3, items.Count);
        Assert.All(items, i => Assert.Null(i.Title));
    }

    [Fact]
    public async Task NullRoot_IsEmptyObject()
    {
        Write("Docs/a.md", "---\n~\n---\nBody\n");
        Assert.Null(Assert.Single(await LoadAsync<Loose>("Docs")).Title);
    }

    // The dataset error is the YAML exception's message, wrapped with the dataset/path; it never names the file.
    private async Task<string> Tail<T>(string path)
    {
        var all = await ErrorOf<T>(path);
        var ix = all.IndexOf("): ", StringComparison.Ordinal);
        return all[(ix + 3)..];
    }

    [Theory]
    [InlineData("Docs")]
    [InlineData("Docs/**/*.md")]
    public async Task NonMappingRoot_Throws_YamlError(string path)
    {
        Write("Docs/a.md", "---\njust a scalar\n---\nBody\n");
        Assert.Equal("Exception during deserialization|YamlException|Exception during deserialization",
            await Tail<Loose>(path));
        Write("Docs/a.md", "---\n- a\n- b\n---\nBody\n");
        Assert.Equal(
            "Expected 'MappingStart', got 'SequenceStart' (at Line: 1, Col: 1, Idx: 0).|YamlException|Expected 'MappingStart', got 'SequenceStart' (at Line: 1, Col: 1, Idx: 0).",
            await Tail<Loose>(path));
    }

    [Theory]
    [InlineData("Docs")]
    [InlineData("Docs/**/*.md")]
    public async Task InvalidYaml_Throws_YamlError(string path)
    {
        Write("Docs/a.md", "---\ntitle: [unclosed\n---\nBody\n");
        Assert.Equal(
            "While parsing a flow sequence, did not find expected ',' or ']'.|SemanticErrorException|While parsing a flow sequence, did not find expected ',' or ']'.",
            await Tail<Loose>(path));
    }

    [Fact]
    public async Task DuplicateKeys_LastWins()
    {
        Write("Docs/a.md", "---\ntitle: a\ntitle: b\n---\n");
        Assert.Equal("b", Assert.Single(await LoadAsync<Loose>("Docs")).Title);
    }
}
