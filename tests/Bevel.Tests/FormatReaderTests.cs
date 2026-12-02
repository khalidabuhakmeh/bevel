using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using Bevel.Prebuild;
using Xunit;

namespace Bevel.Tests;

/// <summary>Header row, then one object per line. A list, like a JSON array.</summary>
public sealed class TestCsvReader : IBevelFormatReader
{
    public IReadOnlyCollection<string> Extensions => [".csv"];

    public JsonNode? Read(BevelFormatSource source)
    {
        var lines = source.Text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var header = lines[0].Split(',');
        var list = new JsonArray();
        foreach (var line in lines.Skip(1))
        {
            var cells = line.Split(',');
            var obj = new JsonObject();
            for (var i = 0; i < header.Length && i < cells.Length; i++) obj[header[i].Trim()] = cells[i].Trim();
            list.Add(obj);
        }

        return list;
    }
}

/// <summary><c>key = value</c> lines. One object, like a JSON object.</summary>
public sealed class TestTomlishReader : IBevelFormatReader
{
    public IReadOnlyCollection<string> Extensions => [".toml", ".tml"];

    public JsonNode? Read(BevelFormatSource source)
    {
        var obj = new JsonObject();
        var n = 0;
        foreach (var raw in source.Text.Split('\n'))
        {
            n++;
            var line = raw.Trim();
            if (line.Length == 0 || line[0] == '#') continue;
            var eq = line.IndexOf('=');
            if (eq < 1) throw new BevelFormatException($"expected 'key = value' but found '{line}'", n, 1);
            obj[line[..eq].Trim()] = line[(eq + 1)..].Trim().Trim('"');
        }

        return obj;
    }
}

public sealed class DuplicateCsvReader : IBevelFormatReader
{
    public IReadOnlyCollection<string> Extensions => [".CSV"];
    public JsonNode? Read(BevelFormatSource source) => new JsonArray();
}

public sealed class JsonOverrideReader : IBevelFormatReader
{
    public IReadOnlyCollection<string> Extensions => [".json"];
    public JsonNode? Read(BevelFormatSource source) => new JsonObject { ["name"] = "from-override" };
}

public sealed class MarkdownGrabber : IBevelFormatReader
{
    public IReadOnlyCollection<string> Extensions => [".md"];
    public JsonNode? Read(BevelFormatSource source) => new JsonObject();
}

public sealed class FormatReaderTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), $"bevel-fmt-{Guid.NewGuid():N}");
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

    private BevelLoadContext Context(Action<IServiceCollection>? configure = null)
    {
        var services = new ServiceCollection();
        services.AddBevelFormat<TestCsvReader>().AddBevelFormat<TestTomlishReader>();
        configure?.Invoke(services);
        return new BevelLoadContext(_dir, null, null, services.BuildServiceProvider());
    }

    private static async Task<object?> LoadAsync<T>(BevelLoadContext ctx, string path)
    {
        return await new BevelDataSourceLoader(typeof(T), new DataSourceAttribute("D", path)).LoadAsync(ctx, Ct);
    }

    public sealed record Row(string Id, string Name, int Qty);

    public sealed record Thing(string Name, int Size = 1);

    public sealed record UniqueRow([property: Unique] string Id, string Name);

    [Fact]
    public async Task SingleFile_List_BindsAndConvertsTypes()
    {
        Write("rows.csv", "id,name,qty\na,Apple,3\nb,Pear,5\n");
        var items = (IReadOnlyList<Row>)(await LoadAsync<Row>(Context(), "rows.csv"))!;
        Assert.Equal(["Apple", "Pear"], items.Select(i => i.Name));
        Assert.Equal([3, 5], items.Select(i => i.Qty));
    }

    [Fact]
    public async Task SingleFile_Object_BindsOne_ExtensionIgnoresCase()
    {
        Write("one.TOML", "name = \"Hat\"\nsize = 4\n");
        var one = (Thing)(await LoadAsync<Thing>(Context(), "one.TOML"))!;
        Assert.Equal(new Thing("Hat", 4), one);
    }

    [Fact]
    public async Task Glob_BindsOneObjectPerFile_InOrder_AndSecondExtensionWorks()
    {
        Write("things/b.toml", "name = B");
        Write("things/a.toml", "name = A");
        Write("things/c.json", """{"name":"ignored"}""");
        var items = (IReadOnlyList<Thing>)(await LoadAsync<Thing>(Context(), "things/*.toml"))!;
        Assert.Equal(["A", "B"], items.Select(i => i.Name));
        Write("alt/x.tml", "name = X");
        Assert.Equal("X", ((IReadOnlyList<Thing>)(await LoadAsync<Thing>(Context(), "alt/*.tml"))!).Single().Name);
    }

    [Fact]
    public async Task RecursiveGlob_FindsNestedFiles_AndTracksThem()
    {
        Write("deep/a.toml", "name = A");
        Write("deep/x/y/b.toml", "name = B");
        Write("deep/x/skip.csv", "id\n1");
        var ctx = Context();
        var items = (IReadOnlyList<Thing>)(await LoadAsync<Thing>(ctx, "deep/**/*.toml"))!;
        Assert.Equal(["A", "B"], items.Select(i => i.Name));
        Assert.Contains(Path.GetFullPath(Path.Combine(_dir, "deep", "x", "y", "b.toml")), ctx.InputFiles);
        Assert.Contains(Path.GetFullPath(Path.Combine(_dir, "deep")), ctx.RecursiveInputDirectories);
    }

    [Fact]
    public async Task SingleFile_IsTrackedAsInput()
    {
        Write("rows.csv", "id,name,qty\na,Apple,3\n");
        var ctx = Context();
        await LoadAsync<Row>(ctx, "rows.csv");
        Assert.Contains(Path.Combine(_dir, "rows.csv"), ctx.InputFiles);
    }

    [Fact]
    public async Task Required_Member_MissingInReaderOutput_Fails()
    {
        Write("t.toml", "size = 2");
        var ex = await Assert.ThrowsAnyAsync<Exception>(() => LoadAsync<Thing>(Context(), "t.toml"));
        Assert.Contains("'Name' is required", ex.Message);
    }

    [Fact]
    public async Task Unique_AppliesToReaderOutput()
    {
        Write("u.csv", "id,name\na,One\na,Two\n");
        var ex = await Assert.ThrowsAnyAsync<Exception>(() => LoadAsync<UniqueRow>(Context(), "u.csv"));
        Assert.Contains("diagnostics/bevel079", ex.Message);
        Assert.Contains("'Id' value 'a'", ex.Message);
    }

    [Fact]
    public async Task UnknownExtension_ListsRegisteredFormats()
    {
        Write("data.xyz", "x");
        var ex = await Assert.ThrowsAnyAsync<Exception>(() => LoadAsync<Thing>(Context(), "data.xyz"));
        Assert.Contains("diagnostics/bevel098", ex.Message);
        Assert.Contains(".xyz", ex.Message);
        Assert.Contains(".csv, .env, .ini, .json, .jsonl, .markdown, .md, .ndjson, .tml, .toml, .xml, .yaml, .yml",
            ex.Message);
    }

    [Fact]
    public async Task UnknownExtension_InGlob_ListsRegisteredFormats()
    {
        Write("g/a.xyz", "x");
        var ex = await Assert.ThrowsAnyAsync<Exception>(() => LoadAsync<Thing>(new BevelLoadContext(_dir), "g/*.xyz"));
        Assert.Contains("diagnostics/bevel098", ex.Message);
        Assert.Contains(".json", ex.Message);
        Assert.DoesNotContain(".toml", ex.Message);
    }

    [Fact]
    public async Task ReaderFailure_NamesFileAndLine()
    {
        Write("bad/a.toml", "name = A\n\nnonsense\n");
        var ex = await Assert.ThrowsAnyAsync<Exception>(() => LoadAsync<Thing>(Context(), "bad/*.toml"));
        Assert.Contains("diagnostics/bevel099", ex.Message);
        Assert.Contains("bad/a.toml", ex.Message);
        Assert.Contains("line 3, column 1", ex.Message);
        Assert.Contains("TestTomlishReader", ex.Message);
    }

    [Fact]
    public async Task ReaderThrowingAnythingElse_IsWrapped()
    {
        Write("empty.csv", "");
        var ex = await Assert.ThrowsAnyAsync<Exception>(() => LoadAsync<Row>(Context(), "empty.csv"));
        Assert.Contains("diagnostics/bevel099", ex.Message);
        Assert.Contains("empty.csv", ex.Message);
    }

    [Fact]
    public async Task DuplicateExtension_IsAnError()
    {
        var ctx = Context(s => s.AddBevelFormat<DuplicateCsvReader>());
        Write("rows.csv", "id\n1");
        var ex = await Assert.ThrowsAnyAsync<Exception>(() => LoadAsync<Row>(ctx, "rows.csv"));
        Assert.Contains("diagnostics/bevel100", ex.Message);
        Assert.Contains("'.csv'", ex.Message);
        Assert.Contains("TestCsvReader", ex.Message);
        Assert.Contains("DuplicateCsvReader", ex.Message);
    }

    [Fact]
    public async Task BuiltInExtension_IsAnError_UnlessReplaceIsExplicit()
    {
        Write("t.json", """{"name":"disk"}""");
        var clash = Context(s => s.AddBevelFormat<JsonOverrideReader>());
        var ex = await Assert.ThrowsAnyAsync<Exception>(() => LoadAsync<Thing>(clash, "t.json"));
        Assert.Contains("diagnostics/bevel100", ex.Message);
        Assert.Contains("replaceBuiltIn: true", ex.Message);

        var replaced = Context(s => s.AddBevelFormat<JsonOverrideReader>(true));
        Assert.Equal("from-override", ((Thing)(await LoadAsync<Thing>(replaced, "t.json"))!).Name);
    }

    [Fact]
    public async Task Markdown_CannotBeReplaced()
    {
        var ctx = Context(s => s.AddBevelFormat<MarkdownGrabber>(true));
        Write("a.toml", "name = x");
        var ex = await Assert.ThrowsAnyAsync<Exception>(() => LoadAsync<Thing>(ctx, "a.toml"));
        Assert.Contains("diagnostics/bevel100", ex.Message);
    }

    [Fact]
    public async Task BuiltInFormats_StillWork_WithoutAnyRegistration()
    {
        Write("a.yaml", "name: Y");
        Write("a.json", """{"name":"J"}""");
        var ctx = new BevelLoadContext(_dir);
        Assert.Equal("Y", ((Thing)(await LoadAsync<Thing>(ctx, "a.yaml"))!).Name);
        Assert.Equal("J", ((Thing)(await LoadAsync<Thing>(ctx, "a.json"))!).Name);
    }
}

public sealed class FormatReaderPrebuildTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), $"bevel-fmt-pb-{Guid.NewGuid():N}");
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        if (Directory.Exists(_dir)) Directory.Delete(_dir, true);
    }

    private async Task WriteAsync(string rel, string text)
    {
        var p = Path.Combine(_dir, rel);
        Directory.CreateDirectory(Path.GetDirectoryName(p)!);
        await File.WriteAllTextAsync(p, text, Ct);
    }

    private PrebuildOptions Options(params string[] sources)
    {
        return new PrebuildOptions
        {
            ProjectDirectory = _dir,
            OutputDirectory = Path.Combine(_dir, "obj", "Bevel"),
            RootNamespace = "Fmt",
            SourceFiles = sources.Select(s => Path.Combine(_dir, s)).ToArray(),
            InputsFile = Path.Combine(_dir, "obj", "Bevel", "bevel-inputs.txt")
        };
    }

    private const string Reader = """
                                  using System.Text.Json.Nodes;
                                  namespace Fmt;
                                  public sealed class KvReader : IBevelFormatReader
                                  {
                                      public IReadOnlyCollection<string> Extensions => [".kv"];
                                      public JsonNode? Read(BevelFormatSource source)
                                      {
                                          var o = new JsonObject();
                                          foreach (var l in source.Text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                                          {
                                              var i = l.IndexOf('=');
                                              o[l[..i]] = l[(i + 1)..];
                                          }
                                          return o;
                                      }
                                  }
                                  """;

    private const string Types = """
                                 namespace Fmt;
                                 public sealed record Author([property: Unique] string Slug, string Name);
                                 [DataSource("Authors", "./authors/**/*.kv")]
                                 public static class AuthorsData;
                                 """;

    [Fact]
    public async Task ReaderDeclaredInData_IsDiscovered_AndFeedsReferences()
    {
        await WriteAsync("Data/Reader.cs", Reader);
        await WriteAsync("Data/Models.cs", """
                                           namespace Fmt;
                                           public sealed record Author(string Slug, string Name);
                                           public sealed record Post(string Title, [Reference("Authors", From = "author")] Author Writer);
                                           """);
        await WriteAsync("Data/Datasets.cs", """
                                             namespace Fmt;
                                             [DataSource("Authors", "./authors/*.kv")]
                                             public sealed record AuthorItem(string Slug, string Name);
                                             """);
        await WriteAsync("Data/authors/ada.kv", "slug=ada\nname=Ada\n");
        var opts = Options("Data/Reader.cs", "Data/Datasets.cs");
        var result = await PrebuildEngine.RunAsync(opts, Ct);
        var generated = await SnapshotCompileHarness.ReadGeneratedAsync(result.GeneratedFilePath, Ct);
        Assert.Contains("Ada", generated);
        var lines = await File.ReadAllLinesAsync(opts.InputsFile!, Ct);
        Assert.Contains(Path.Combine(_dir, "Data", "authors", "ada.kv"), lines);
    }

    [Fact]
    public async Task NewFileOfCustomExtension_InvalidatesTheInputList_AndIsLoaded()
    {
        await WriteAsync("Data/Reader.cs", Reader);
        await WriteAsync("Data/Datasets.cs", """
                                             namespace Fmt;
                                             [DataSource("Authors", "./authors/**/*.kv")]
                                             public sealed record AuthorItem(string Slug, string Name);
                                             """);
        await WriteAsync("Data/authors/ada.kv", "slug=ada\nname=Ada\n");
        var opts = Options("Data/Reader.cs", "Data/Datasets.cs");
        await PrebuildEngine.RunAsync(opts, Ct);
        var lines = await File.ReadAllLinesAsync(opts.InputsFile!, Ct);
        var root = Path.Combine(_dir, "Data", "authors");
        Assert.Contains(root + Path.DirectorySeparatorChar + "#recursive", lines);
        Assert.Contains(Path.Combine(root, "ada.kv"), lines);

        await WriteAsync("Data/authors/more/bob.kv", "slug=bob\nname=Bob\n");
        var second = await PrebuildEngine.RunAsync(opts, Ct);
        var generated = await SnapshotCompileHarness.ReadGeneratedAsync(second.GeneratedFilePath, Ct);
        Assert.Contains("Bob", generated);
        Assert.Contains(Path.Combine(root, "more", "bob.kv"), await File.ReadAllLinesAsync(opts.InputsFile!, Ct));
    }

    [Fact]
    public async Task ClashingReaders_FailThePrebuild_WithBevel100()
    {
        await WriteAsync("Data/Reader.cs",
            Reader + "\n" + Reader.Replace("KvReader", "Kv2Reader")
                .Replace("using System.Text.Json.Nodes;\nnamespace Fmt;", ""));
        await WriteAsync("Data/Datasets.cs", """
                                             namespace Fmt;
                                             [DataSource("Authors", "./authors/*.kv")]
                                             public sealed record AuthorItem(string Slug, string Name);
                                             """);
        await WriteAsync("Data/authors/ada.kv", "slug=ada\nname=Ada\n");
        var ex = await Assert.ThrowsAnyAsync<Exception>(() =>
            PrebuildEngine.RunAsync(Options("Data/Reader.cs", "Data/Datasets.cs"), Ct));
        Assert.Contains("BEVEL100", ex.ToString());
    }
}
