using System.Text;
using System.Xml.Linq;
using Strop.Prebuild;
using Xunit;

namespace Strop.Tests;

public sealed class StropDataSourceTests : IDisposable
{
    public enum Kind
    {
        Header,
        Footer
    }

    private readonly string _dir = Path.Combine(Path.GetTempPath(), $"strop-ds-{Guid.NewGuid():N}");

    public StropDataSourceTests()
    {
        Directory.CreateDirectory(Path.Combine(_dir, "Content"));
    }

    public void Dispose()
    {
        if (Directory.Exists(_dir)) Directory.Delete(_dir, true);
    }

    [Fact]
    public void Binder_MatchesAttributesThenChildren_CaseInsensitive_WithDefaults()
    {
        var el = XElement.Parse(
            """<x LABEL="a" active="true"><count>42</count><where>footer</where><when>2026-01-02</when></x>""");
        var item = StropXmlBinder.Bind<Item>(el);
        Assert.Equal("a", item.Label);
        Assert.Equal(42, item.Count);
        Assert.True(item.Active);
        Assert.Equal(Kind.Footer, item.Where);
        Assert.Equal(new DateOnly(2026, 1, 2), item.When);
        Assert.Null(item.Id);

        var d = StropXmlBinder.Bind<Item>(XElement.Parse("<x/>"));
        Assert.Null(d.Label);
        Assert.Equal(7, d.Count);
    }

    [Fact]
    public void Binder_SetsPublicProperties_WhenParameterlessCtor()
    {
        var bag = StropXmlBinder.Bind<Bag>(XElement.Parse("""<b name="n" score="1.5" />"""));
        Assert.Equal("n", bag.Name);
        Assert.Equal(1.5, bag.Score);
    }

    [Fact]
    public void Binder_BadValue_Throws()
    {
        Assert.Throws<InvalidOperationException>(() =>
            StropXmlBinder.Bind<Item>(XElement.Parse("""<x label="a" count="zz"/>""")));
    }

    private async Task<PrebuildResult> RunAsync(string code)
    {
        var file = Path.Combine(_dir, "Data", "Types.cs");
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        await File.WriteAllTextAsync(file, code, TestContext.Current.CancellationToken);
        return await PrebuildEngine.RunAsync(new PrebuildOptions
        {
            ProjectDirectory = _dir,
            OutputDirectory = Path.Combine(_dir, "obj", "Strop"),
            RootNamespace = "Ds",
            SourceFiles = [file]
        }, TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task AttributeDatasets_Json_Yaml_Xml_AndCodeLoaderDependency()
    {
        var c = Path.Combine(_dir, "Content");
        await File.WriteAllTextAsync(Path.Combine(c, "people.json"), """[{"name":"Ann"},{"name":"Bob"}]""",
            TestContext.Current.CancellationToken);
        await File.WriteAllTextAsync(Path.Combine(c, "site.yaml"), "title: Hello\n",
            TestContext.Current.CancellationToken);
        await File.WriteAllTextAsync(Path.Combine(c, "nav.xml"),
            """<nav><link label="A" href="/a"/><link label="B"/></nav>""", TestContext.Current.CancellationToken);

        var result = await RunAsync("""
                                    namespace Ds;
                                    [StropDataSource("People", "Content/people.json", Order = 1)]
                                    public sealed record Person(string Name);
                                    [StropDataSource("Site", "Content/site.yaml")]
                                    public sealed record SiteInfo(string Title);
                                    [StropDataSource("Nav", "Content/nav.xml", Element = "link")]
                                    public sealed record Link(string Label, string Href = "/");

                                    [StropDependsOn("People")]
                                    public sealed class CountLoader : IStropDataLoader<int>
                                    {
                                        public string Name => "PeopleCount";
                                        public Task<int> LoadAsync(StropLoadContext context, CancellationToken ct = default)
                                            => Task.FromResult(context.Get<IReadOnlyList<Person>>("People").Count);
                                    }
                                    """);

        Assert.Equal(4, result.DatasetNames.Count);
        // Ordering is topological: a dependency always runs before the loader that depends on it.
        var names = result.DatasetNames.ToList();
        Assert.Equal(["Nav", "People", "PeopleCount", "Site"], names.Order());
        Assert.True(names.IndexOf("People") < names.IndexOf("PeopleCount"));
        var code = await File.ReadAllTextAsync(result.GeneratedFilePath, TestContext.Current.CancellationToken);
        Assert.Contains("IReadOnlyList<global::Ds.Person> People", code);
        Assert.Contains("global::Ds.SiteInfo Site", code);
        Assert.Contains("IReadOnlyList<global::Ds.Link> Nav", code);
        Assert.Contains("PeopleCount", code);
        Assert.Contains("Ann", code);
        Assert.Contains("Hello", code);
        Assert.Contains("\"/a\"", code);
    }

    [Fact]
    public async Task AttributeDataset_MissingFile_ErrorNamesDatasetAndPath()
    {
        var ex = await Assert.ThrowsAnyAsync<Exception>(() => RunAsync("""
                                                                       namespace Ds;
                                                                       [StropDataSource("Ghost", "Content/nope.json")]
                                                                       public sealed record G(string A);
                                                                       """));
        Assert.Contains("Ghost", ex.Message);
        Assert.Contains("Content/nope.json", ex.Message);
    }

    [Fact]
    public async Task AttributeDataset_DuplicateName_Errors()
    {
        await File.WriteAllTextAsync(Path.Combine(_dir, "Content", "a.json"), "[]",
            TestContext.Current.CancellationToken);
        var ex = await Assert.ThrowsAnyAsync<Exception>(() => RunAsync("""
                                                                       namespace Ds;
                                                                       [StropDataSource("Dup", "Content/a.json")] public sealed record A(string X);
                                                                       [StropDataSource("Dup", "Content/a.json")] public sealed record B(string X);
                                                                       """));
        Assert.Contains("Dup", ex.Message);
    }

    private Task<object?> LoadDirectAsync<T>(string path, string? element = null)
    {
        return new StropDataSourceLoader(typeof(T), new StropDataSourceAttribute("Test", path) { Element = element })
            .LoadAsync(new StropLoadContext(_dir), TestContext.Current.CancellationToken);
    }

    [Fact]
    public void Binder_SetsExtraProperties_AfterParameterizedCtor()
    {
        var m = StropXmlBinder.Bind<Mixed>(XElement.Parse("""<m label="a"><extra>more</extra></m>"""));
        Assert.Equal("a", m.Label);
        Assert.Equal("more", m.Extra);
    }

    [Fact]
    public async Task Xml_Element_MatchesLocalName_InDefaultNamespace()
    {
        await File.WriteAllTextAsync(Path.Combine(_dir, "Content", "ns.xml"),
            """<nav xmlns="urn:test"><link label="A"/><link label="B"/></nav>""",
            TestContext.Current.CancellationToken);

        var list = Assert.IsAssignableFrom<IReadOnlyList<Mixed>>(
            await LoadDirectAsync<Mixed>("Content/ns.xml", "link"));
        Assert.Equal(["A", "B"], list.Select(static m => m.Label));

        var expanded =
            Assert.IsAssignableFrom<IReadOnlyList<Mixed>>(await LoadDirectAsync<Mixed>("Content/ns.xml",
                "{urn:test}link"));
        Assert.Equal(2, expanded.Count);
    }

    [Fact]
    public async Task Json_WithUtf8Bom_InfersListShape()
    {
        await File.WriteAllTextAsync(Path.Combine(_dir, "Content", "bom.json"),
            """[{"label":"A"}]""", new UTF8Encoding(true), TestContext.Current.CancellationToken);
        Assert.Equal(0xEF,
            (await File.ReadAllBytesAsync(Path.Combine(_dir, "Content", "bom.json"),
                TestContext.Current.CancellationToken))[0]);

        var list = Assert.IsAssignableFrom<IReadOnlyList<Mixed>>(await LoadDirectAsync<Mixed>("Content/bom.json"));
        Assert.Equal("A", Assert.Single(list).Label);
    }

    public sealed record Item(
        string Label,
        int Count = 7,
        bool Active = false,
        Kind Where = Kind.Header,
        DateOnly? When = null,
        Guid? Id = null);

    public sealed class Bag
    {
        public string Name { get; set; } = "";
        public double Score { get; set; }
    }

    public sealed record Mixed(string Label)
    {
        public string? Extra { get; init; }
    }
}
