using Xunit;

namespace Bevel.Tests;

public sealed class DataEdgeCaseTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), $"bevel-edge-{Guid.NewGuid():N}");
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

    private async Task<(List<T> Items, BevelLoadContext Ctx)> LoadAsync<T>(string path)
    {
        var loader = new BevelDataSourceLoader(typeof(T), new DataSourceAttribute("Docs", path));
        var ctx = new BevelLoadContext(_dir, null, null, null);
        return ((List<T>)(await loader.LoadAsync(ctx, Ct))!, ctx);
    }

    public sealed record Doc(string Title, string Slug, string SourcePath, string RawMarkdown);

    [Theory]
    [InlineData("---  \ntitle: T\n---\t\nBody\n")]
    [InlineData("---\ntitle: T\n---   \nBody\n")]
    [InlineData("---\r\ntitle: T\r\n---\r\nBody\r\n")]
    public async Task Delimiters_WithTrailingWhitespace_OrCrlf_AreAccepted(string text)
    {
        Write("Docs/a.md", text);
        var (items, _) = await LoadAsync<Doc>("Docs");
        var d = Assert.Single(items);
        Assert.Equal("T", d.Title);
        Assert.Equal("Body\n", d.RawMarkdown);
    }

    [Fact]
    public async Task ClosingDelimiter_AtEof_WithoutNewline()
    {
        Write("Docs/a.md", "---\ntitle: T\n---");
        var d = Assert.Single((await LoadAsync<Doc>("Docs")).Items);
        Assert.Equal("T", d.Title);
        Assert.Equal("", d.RawMarkdown);
    }

    [Fact]
    public async Task RawMarkdown_IsAlwaysLf_WithAndWithoutFrontMatter()
    {
        Write("Docs/a.md", "---\r\ntitle: A\r\n---\r\nl1\r\nl2\r\n");
        Write("Docs/b.md", "l1\r\nl2\r\n");
        var items = (await LoadAsync<Opt>("Docs")).Items;
        Assert.All(items, i => Assert.DoesNotContain('\r', i.RawMarkdown));
        Assert.Equal("l1\nl2\n", items.Single(i => i.Slug == "b").RawMarkdown);
    }

    public sealed record Opt(string? Title, string Slug, string RawMarkdown);

    [Fact]
    public async Task Slugs_AreNfcNormalized_NotLowercased()
    {
        var nfd = "Cafe\u0301"; // e + combining acute
        Write($"Docs/{nfd}.md", "---\ntitle: T\n---\n");
        Write("Docs/dir/index.md", "---\ntitle: T\nslug: Cafe\u0301-x\n---\n");
        var items = (await LoadAsync<Doc>("Docs/**/*.md")).Items;
        Assert.Contains(items, i => i.Slug == "Caf\u00e9");
        Assert.Contains(items, i => i.Slug == "Caf\u00e9-x");
    }

    [Fact]
    public void Slugify_Unaffected()
    {
        Assert.Equal("hello-world", BevelSlug.Slugify("Hello World"));
    }

    [Fact]
    public async Task Symlinks_AreSkipped_AndLogged_HiddenSilently()
    {
        if (OperatingSystem.IsWindows()) return;
        Write("Docs/a.md", "---\ntitle: T\n---\n");
        Write("Docs/.hidden.md", "---\ntitle: T\n---\n");
        Write("shared/x.md", "---\ntitle: T\n---\n");
        Directory.CreateSymbolicLink(Path.Combine(_dir, "Docs/shared"), Path.Combine(_dir, "shared"));
        File.CreateSymbolicLink(Path.Combine(_dir, "Docs/link.md"), Path.Combine(_dir, "shared/x.md"));
        var (items, ctx) = await LoadAsync<Doc>("Docs/**/*.md");
        Assert.Equal("a", Assert.Single(items).Slug);
        Assert.Contains("Dataset 'Docs': skipped symbolic link 'Docs/shared' (symlinks are not followed).",
            ctx.Diagnostics);
        Assert.Contains("Dataset 'Docs': skipped symbolic link 'Docs/link.md' (symlinks are not followed).",
            ctx.Diagnostics);
        Assert.DoesNotContain(ctx.Diagnostics, d => d.Contains("hidden"));
    }

    public sealed record Req(string Title, int Count, string? Note, bool Flag = false);

    [Fact]
    public async Task MissingRequired_Fails_Bevel092_ListingAllMembers()
    {
        Write("Docs/a.json", "{ \"note\": \"x\" }");
        var ex = await Assert.ThrowsAsync<GroupException>(() => LoadAsync<Req>("Docs/*.json"));
        Assert.Equal("BEVEL092", ex.Id);
        Assert.Equal(
            "Dataset 'Docs': 'a.json': 'Title', 'Count' are required but missing. Add 'title:' to the data, give the parameter a default value, or make it nullable (string?).",
            ex.Message.Split(" Help: ")[0]);
    }

    [Fact]
    public async Task NullForNonNullable_IsError_OptionalsAllowed()
    {
        Write("Docs/a.json", "{ \"title\": null, \"count\": 1 }");
        await Assert.ThrowsAsync<GroupException>(() => LoadAsync<Req>("Docs/*.json"));
        File.WriteAllText(Path.Combine(_dir, "Docs/a.json"), "{ \"title\": \"t\", \"count\": 1 }");
        var item = Assert.Single((await LoadAsync<Req>("Docs/*.json")).Items);
        Assert.Null(item.Note);
        Assert.False(item.Flag);
    }

    public sealed record Doc2(string Title, string Slug, string SourcePath, string RawMarkdown);

    [Fact]
    public async Task Markdown_BevelFilledMembers_AreNotMissing_ButTitleIs()
    {
        Write("Docs/a.md", "no front matter\n");
        var ex = await Assert.ThrowsAsync<GroupException>(() => LoadAsync<Doc2>("Docs"));
        Assert.Contains("'Title' is required but missing", ex.Message);
        Assert.DoesNotContain("Slug", ex.Message);
    }

    public sealed class Props
    {
        public required string Name { get; init; }
        public string? Other { get; init; }
    }

    [Fact]
    public async Task RequiredProperty_MustBePresent()
    {
        Write("Docs/a.yaml", "other: x\n");
        var ex = await Assert.ThrowsAsync<GroupException>(() => LoadAsync<Props>("Docs/*.yaml"));
        Assert.Contains("'Name' is required but missing", ex.Message);
        Assert.Contains("give the member a default value", ex.Message);
    }

    public sealed record XNav(string Label, string Href, string? Note = null, int Order = 0);

    private async Task<List<XNav>> LoadXml(string xml)
    {
        Write("Docs/nav.xml", xml);
        var loader = new BevelDataSourceLoader(typeof(XNav),
            new DataSourceAttribute("Docs", "Docs/nav.xml") { Element = "Item" });
        var ctx = new BevelLoadContext(_dir, null, null, null);
        return (List<XNav>)(await loader.LoadAsync(ctx, Ct))!;
    }

    [Fact]
    public async Task Xml_MissingRequired_Fails_Bevel092()
    {
        var ex = await Assert.ThrowsAsync<GroupException>(() =>
            LoadXml("<Nav><Item Label=\"A\" /></Nav>"));
        Assert.Equal("BEVEL092", ex.Id);
        Assert.Contains("'Href' is required but missing", ex.Message);
        var ex2 = await Assert.ThrowsAsync<GroupException>(() => LoadXml("<Nav><Item/></Nav>"));
        Assert.Contains("'Label', 'Href' are required but missing", ex2.Message);
    }

    [Fact]
    public async Task Xml_OptionalMembers_StillFine_ChildElementsCount()
    {
        var items = await LoadXml("<Nav><Item Label=\"A\"><Href>/a</Href></Item></Nav>");
        var n = Assert.Single(items);
        Assert.Equal("/a", n.Href);
        Assert.Null(n.Note);
    }

    public sealed record XOpt(string? Label = null, string? Href = null);

    public sealed record XRef(string Label, [property: Reference("Authors")] string? AuthorId = null);

    private async Task<List<T>> LoadXmlAs<T>(string xml, string? element)
    {
        Write("Docs/links.xml", xml);
        var loader = new BevelDataSourceLoader(typeof(T),
            new DataSourceAttribute("Docs", "Docs/links.xml") { Element = element });
        var ctx = new BevelLoadContext(_dir, null, null, null);
        return (List<T>)(await loader.LoadAsync(ctx, Ct))!;
    }

    [Theory]
    [InlineData("<Nav><link/></Nav>")]
    [InlineData("<Nav><link></link></Nav>")]
    public async Task Xml_EmptyElements_FailBevel092_ListingRequiredMembers(string xml)
    {
        var ex = await Assert.ThrowsAsync<GroupException>(() => LoadXmlAs<XNav>(xml, "link"));
        Assert.Equal("BEVEL092", ex.Id);
        Assert.Contains("'Label', 'Href' are required but missing", ex.Message);
    }

    [Theory]
    [InlineData("<Nav><link/></Nav>")]
    [InlineData("<Nav><link></link></Nav>")]
    public async Task Xml_EmptyElements_BindWhenAllMembersOptional(string xml)
    {
        var item = Assert.Single(await LoadXmlAs<XOpt>(xml, "link"));
        Assert.Null(item.Label);
        Assert.Null(item.Href);
    }

    [Fact]
    public async Task Xml_AttributeAndChildNames_AreCaseInsensitive()
    {
        var item = Assert.Single(await LoadXmlAs<XNav>("<Nav><link LABEL=\"x\"><Href>/x</Href></link></Nav>", "link"));
        Assert.Equal("x", item.Label);
        Assert.Equal("/x", item.Href);
    }

    [Fact]
    public async Task Xml_ElementFilter_IgnoresUnrelatedSiblings()
    {
        var items = await LoadXmlAs<XNav>(
            "<Nav><meta charset=\"utf-8\"/><link Label=\"a\" Href=\"/a\"/><other/></Nav>", "link");
        Assert.Equal("a", Assert.Single(items).Label);
    }

    [Fact]
    public async Task Xml_Reference_IsRejectedWithClearMessage_NotSilentlyIgnored()
    {
        var ex = await Assert.ThrowsAsync<BevelDataSourceException>(() =>
            LoadXmlAs<XRef>("<Nav><link Label=\"a\"/></Nav>", "link"));
        Assert.Contains("[Reference] is not supported for XML datasets", ex.Message);
    }

    [Fact]
    public async Task CrOnlyLineEndings_FrontMatterParsed_RawMarkdownIsLf()
    {
        Write("Docs/a.md", "---\rtitle: A\r---\rl1\rl2\r");
        Write("Docs/b.md", "---\r\ntitle: B\r---\nl1\rl2\r\n");
        var items = (await LoadAsync<Opt>("Docs")).Items;
        Assert.All(items, i => Assert.DoesNotContain('\r', i.RawMarkdown));
        Assert.Equal("A", items.Single(i => i.Slug == "a").Title);
        Assert.Equal("B", items.Single(i => i.Slug == "b").Title);
        Assert.Equal("l1\nl2\n", items.Single(i => i.Slug == "a").RawMarkdown);
    }
}
