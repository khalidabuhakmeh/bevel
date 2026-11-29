using Xunit;

namespace Bevel.Tests;

public sealed class MarkdownRawBodyTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), $"bevel-raw-{Guid.NewGuid():N}");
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

    [Fact]
    public async Task Binds_FrontMatter_Slug_SourcePath_And_BodyOnly()
    {
        Write("Docs/hello.md", "---\ntitle: Hi\n---\n# Heading\n\nSome *text*.\n");
        var loader = new BevelDataSourceLoader(typeof(Doc), new DataSourceAttribute("Docs", "Docs"));
        var list = (List<Doc>)(await loader.LoadAsync(new BevelLoadContext(_dir, null, null, null), Ct))!;
        var d = Assert.Single(list);
        Assert.Equal("Hi", d.Title);
        Assert.Equal("hello", d.Slug);
        Assert.Equal("hello.md", d.SourcePath);
        Assert.Equal("# Heading\n\nSome *text*.\n", d.RawMarkdown);
    }

    [Fact]
    public async Task DeclaringHtml_FailsWithClearMessage()
    {
        Write("Docs/hello.md", "---\ntitle: Hi\n---\nBody\n");
        var loader = new BevelDataSourceLoader(typeof(WithHtml), new DataSourceAttribute("Docs", "Docs"));
        var ex = await Assert.ThrowsAsync<GroupException>(
            () => loader.LoadAsync(new BevelLoadContext(_dir, null, null, null), Ct));
        Assert.Equal("BEVEL080", ex.Id);
        Assert.Contains("'Html'", ex.Message);
        Assert.Contains("no longer renders Markdown", ex.Message);
        Assert.Contains("RawMarkdown", ex.Message);
    }

    [Fact]
    public async Task FrontMatterMay_StillProvide_Excerpt()
    {
        Write("Docs/hello.md", "---\ntitle: Hi\nexcerpt: mine\n---\nBody\n");
        var loader = new BevelDataSourceLoader(typeof(WithExcerpt), new DataSourceAttribute("Docs", "Docs"));
        var list = (List<WithExcerpt>)(await loader.LoadAsync(new BevelLoadContext(_dir, null, null, null), Ct))!;
        Assert.Equal("mine", Assert.Single(list).Excerpt);
    }

    public sealed record Doc(string Slug, string Title, string SourcePath, string RawMarkdown);

    public sealed record WithHtml(string Slug, string Title, string Html);

    public sealed record WithExcerpt(string Slug, string Title, string Excerpt);
}
