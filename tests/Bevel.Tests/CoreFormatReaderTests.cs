using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using Bevel.Prebuild;
using Xunit;

namespace Bevel.Tests;

public sealed class IniOverrideReader : IBevelFormatReader
{
    public IReadOnlyCollection<string> Extensions => [".ini"];
    public JsonNode? Read(BevelFormatSource source) => new JsonObject { ["name"] = "from-override" };
}

public sealed class SecondIniReader : IBevelFormatReader
{
    public IReadOnlyCollection<string> Extensions => [".INI"];
    public JsonNode? Read(BevelFormatSource source) => new JsonObject();
}

public sealed class CoreFormatReaderTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), $"bevel-core-fmt-{Guid.NewGuid():N}");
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

    private BevelLoadContext Ctx() => new(_dir);

    private static JsonNode? Parse(IBevelFormatReader reader, BevelLoadContext ctx, string text) =>
        reader.Read(new BevelFormatSource(Path.Combine(ctx.ContentRootPath, "f"), text, ctx));

    private static async Task<object?> LoadAsync<T>(BevelLoadContext ctx, string path) =>
        await new BevelDataSourceLoader(typeof(T), new DataSourceAttribute("D", path)).LoadAsync(ctx, Ct);

    public sealed record Thing(string Name, int Size = 1);

    // ---- registry ----

    [Fact]
    public void Registry_Describe_IncludesSoftBuiltIns()
    {
        var text = new BevelFormatRegistry().Describe();
        foreach (var e in new[] { ".env", ".ini", ".jsonl", ".ndjson" }) Assert.Contains(e, text);
        Assert.Equal(text.Split(", ").Order(StringComparer.Ordinal), text.Split(", "));
        Assert.Equal(text.Split(", ").Distinct().Count(), text.Split(", ").Length);
    }

    private static BevelFormatRegistry Registry(Action<IServiceCollection> configure)
    {
        var services = new ServiceCollection();
        configure(services);
        return services.BuildServiceProvider().GetRequiredService<BevelFormatRegistry>();
    }

    [Fact]
    public void Registry_UserReader_ReplacesSoftBuiltIn_Silently()
    {
        var registry = Registry(s => s.AddBevelFormat<IniOverrideReader>());
        Assert.True(registry.TryGet(".ini", out var reader));
        Assert.IsType<IniOverrideReader>(reader);
    }

    [Fact]
    public void Registry_TwoUserReadersForSoftExtension_Throws()
    {
        var ex = Assert.Throws<GroupException>(() =>
            Registry(s => s.AddBevelFormat<IniOverrideReader>().AddBevelFormat<SecondIniReader>()));
        Assert.Equal("BEVEL100", ex.Id);
    }

    [Fact]
    public void Registry_UserReaderForJson_WithoutReplace_StillThrows()
    {
        var ex = Assert.Throws<GroupException>(() => Registry(s => s.AddBevelFormat<JsonOverrideReader>()));
        Assert.Equal("BEVEL100", ex.Id);
    }

    // ---- JSON Lines ----

    [Fact]
    public void Jsonl_ReadsObjects_SkipsBlankLines_HandlesCrlf()
    {
        var node = (JsonArray)Parse(new JsonLinesFormatReader(), Ctx(),
            "{\"name\":\"a\"}\r\n\r\n   \r\n{\"name\":\"b\"}\r\n{\"name\":\"c\"}")!;
        Assert.Equal(["a", "b", "c"], node.Select(n => (string)n!["name"]!));
    }

    [Fact]
    public void Jsonl_Empty_ReturnsEmptyArray()
    {
        Assert.Empty((JsonArray)Parse(new JsonLinesFormatReader(), Ctx(), "")!);
    }

    [Fact]
    public void Jsonl_Malformed_ReportsLineAndColumn()
    {
        var ex = Assert.Throws<BevelFormatException>(() =>
            Parse(new JsonLinesFormatReader(), Ctx(), "{\"a\":1}\n{\"a\":2}\n{\"a\":}\n"));
        Assert.Equal(3, ex.Line);
        Assert.True(ex.Column > 0);
    }

    [Theory]
    [InlineData("{\"a\":1}\n// note\n{\"a\":2}\n", 2)]
    [InlineData("{\"a\":1} // inline\n", 1)]
    [InlineData("{\"a\":1}\n{\"a\":2,}\n", 2)]
    public void Jsonl_CommentsAndTrailingCommas_AreRejected(string text, int line)
    {
        var ex = Assert.Throws<BevelFormatException>(() => Parse(new JsonLinesFormatReader(), Ctx(), text));
        Assert.Equal(line, ex.Line);
    }

    [Fact]
    public void Jsonl_NonObjectLine_IsRejected()
    {
        var ex = Assert.Throws<BevelFormatException>(() =>
            Parse(new JsonLinesFormatReader(), Ctx(), "{\"a\":1}\n[1,2]\n"));
        Assert.Equal(2, ex.Line);
    }

    // ---- .env ----

    private static JsonObject Env(string text, BevelLoadContext? ctx = null) =>
        (JsonObject)Parse(new DotEnvFormatReader(), ctx ?? new BevelLoadContext(Path.GetTempPath()), text)!;

    [Fact]
    public void Env_ParsesQuotesEscapesExportCommentsAndEquals()
    {
        var o = Env("""
                    # comment

                    A=plain
                    export B=exported
                    C="line1\nline2 \"q\" \\"
                    D='lit\n${x}'
                    E=value # trailing
                    F="keep # this"
                    G=a=b=c
                    H=""
                    I=
                    """);
        Assert.Equal("plain", (string)o["A"]!);
        Assert.Equal("exported", (string)o["B"]!);
        Assert.Equal("line1\nline2 \"q\" \\", (string)o["C"]!);
        Assert.Equal("lit\\n${x}", (string)o["D"]!);
        Assert.Equal("value", (string)o["E"]!);
        Assert.Equal("keep # this", (string)o["F"]!);
        Assert.Equal("a=b=c", (string)o["G"]!);
        Assert.Equal("", (string)o["H"]!);
        Assert.Equal("", (string)o["I"]!);
    }

    [Fact]
    public void Env_DuplicateKey_WarnsAndLastWins()
    {
        var ctx = Ctx();
        var o = Env("A=1\nB=2\nA=3\n", ctx);
        Assert.Equal("3", (string)o["A"]!);
        var w = Assert.Single(ctx.ReportedDiagnostics);
        Assert.Equal(BevelSeverity.Warning, w.Severity);
        Assert.Equal(3, w.Line);
    }

    [Fact]
    public void Env_UnterminatedQuote_ReportsLineAndColumn()
    {
        var ex = Assert.Throws<BevelFormatException>(() => Env("A=1\nB=\"oops\n"));
        Assert.Equal(2, ex.Line);
        Assert.Equal(3, ex.Column);
    }

    [Fact]
    public void Env_LineWithoutEquals_Throws()
    {
        var ex = Assert.Throws<BevelFormatException>(() => Env("A=1\n\nnonsense\n"));
        Assert.Equal(3, ex.Line);
    }

    [Fact]
    public void Env_InvalidKey_Throws()
    {
        var ex = Assert.Throws<BevelFormatException>(() => Env("1BAD=x"));
        Assert.Equal(1, ex.Line);
    }

    // ---- INI ----

    private static JsonObject Ini(string text, BevelLoadContext? ctx = null) =>
        (JsonObject)Parse(new IniFormatReader(), ctx ?? new BevelLoadContext(Path.GetTempPath()), text)!;

    [Fact]
    public void Ini_ParsesRootKeysSectionsDottedSectionsSeparatorsCommentsAndQuotes()
    {
        var o = Ini("""
                    ; comment
                    # another
                    root = 1

                    [site]
                    title: "Hello"
                    name='x'

                    [db.primary]
                    host = localhost

                    [site]
                    extra = yes
                    """);
        Assert.Equal("1", (string)o["root"]!);
        Assert.Equal("Hello", (string)o["site"]!["title"]!);
        Assert.Equal("x", (string)o["site"]!["name"]!);
        Assert.Equal("yes", (string)o["site"]!["extra"]!);
        Assert.Equal("localhost", (string)o["db"]!["primary"]!["host"]!);
    }

    [Fact]
    public void Ini_DuplicateKey_WarnsAndLastWins()
    {
        var ctx = Ctx();
        var o = Ini("a=1\na=2\n", ctx);
        Assert.Equal("2", (string)o["a"]!);
        Assert.Equal(2, Assert.Single(ctx.ReportedDiagnostics).Line);
    }

    [Fact]
    public void Ini_MalformedSection_ReportsLine()
    {
        var ex = Assert.Throws<BevelFormatException>(() => Ini("a=1\n[sec\nb=2\n"));
        Assert.Equal(2, ex.Line);
        Assert.Equal(1, ex.Column);
    }

    [Fact]
    public void Ini_NoSeparator_Throws()
    {
        var ex = Assert.Throws<BevelFormatException>(() => Ini("[s]\njunk\n"));
        Assert.Equal(2, ex.Line);
    }

    [Fact]
    public void Ini_Empty_ReturnsEmptyObject()
    {
        Assert.Empty(Ini(""));
    }

    // ---- loader integration (single file and glob) ----

    [Fact]
    public async Task Loader_BindsJsonlList()
    {
        Write("n.jsonl", "{\"name\":\"A\",\"size\":2}\n{\"name\":\"B\"}\n");
        var items = (IReadOnlyList<Thing>)(await LoadAsync<Thing>(Ctx(), "n.jsonl"))!;
        Assert.Equal([new Thing("A", 2), new Thing("B")], items);
    }

    [Fact]
    public async Task Loader_BindsEnvAndIniObjects_UsingBothExtensionCases()
    {
        Write("a.env", "name=E\nsize=7\n");
        Write("b.INI", "name=I\nsize=8\n");
        var ctx = Ctx();
        Assert.Equal(new Thing("E", 7), (Thing)(await LoadAsync<Thing>(ctx, "a.env"))!);
        Assert.Equal(new Thing("I", 8), (Thing)(await LoadAsync<Thing>(ctx, "b.INI"))!);
    }

    [Fact]
    public async Task Loader_FormatError_IsBevel099WithPathAndLine()
    {
        Write("bad/a.jsonl", "{\"name\":\"A\"}\n{\"name\":}\n");
        var ex = await Assert.ThrowsAnyAsync<Exception>(() => LoadAsync<Thing>(Ctx(), "bad/*.jsonl"));
        Assert.Contains("diagnostics/bevel099", ex.Message);
        Assert.Contains("bad/a.jsonl", ex.Message);
        Assert.Contains("line 2, column", ex.Message);
    }

    // ---- prebuild integration ----

    private PrebuildOptions Options(params string[] sources) => new()
    {
        ProjectDirectory = _dir,
        OutputDirectory = Path.Combine(_dir, "obj", "Bevel"),
        RootNamespace = "Fmt",
        SourceFiles = sources.Select(s => Path.Combine(_dir, s)).ToArray(),
        InputsFile = Path.Combine(_dir, "obj", "Bevel", "bevel-inputs.txt")
    };

    [Fact]
    public async Task Prebuild_BindsJsonl_Env_AndIni()
    {
        Write("Data/Datasets.cs", """
                                  namespace Fmt;
                                  [DataSource("Events", "./events.jsonl")]
                                  public sealed record EventItem(string Title);
                                  [DataSource("Settings", "./settings.env")]
                                  public sealed record Setting(string SiteName);
                                  [DataSource("Venue", "./venue.ini")]
                                  public sealed record VenueItem(string City);
                                  """);
        Write("Data/events.jsonl", "{\"title\":\"Opening\"}\n\n{\"title\":\"Closing\"}\n");
        Write("Data/settings.env", "SiteName=\"Env Site\"\n");
        Write("Data/venue.ini", "city = Lisbon\n");
        var result = await PrebuildEngine.RunAsync(Options("Data/Datasets.cs"), Ct);
        var generated = await SnapshotCompileHarness.ReadGeneratedAsync(result.GeneratedFilePath, Ct);
        Assert.Contains("Opening", generated);
        Assert.Contains("Closing", generated);
        Assert.Contains("Env Site", generated);
        Assert.Contains("Lisbon", generated);
    }

    [Fact]
    public async Task Prebuild_BadJsonl_FailsWithBevel099_PathAndLine()
    {
        Write("Data/Datasets.cs", """
                                  namespace Fmt;
                                  [DataSource("Events", "./events.jsonl")]
                                  public sealed record EventItem(string Title);
                                  """);
        Write("Data/events.jsonl", "{\"title\":\"ok\"}\n{\"title\":}\n");
        var ex = await Assert.ThrowsAnyAsync<Exception>(() =>
            PrebuildEngine.RunAsync(Options("Data/Datasets.cs"), Ct));
        var text = ex.ToString();
        Assert.Contains("BEVEL099", text);
        Assert.Contains("events.jsonl", text);
        Assert.Contains("line 2", text);
    }

    [Fact]
    public async Task Prebuild_UserEnvReaderInData_OverridesCoreReader()
    {
        Write("Data/EnvReader.cs", """
                                   using System.Text.Json.Nodes;
                                   namespace Fmt;
                                   public sealed class MyEnvReader : IBevelFormatReader
                                   {
                                       public IReadOnlyCollection<string> Extensions => [".env"];
                                       public JsonNode? Read(BevelFormatSource source) =>
                                           new JsonObject { ["SiteName"] = "custom-reader" };
                                   }
                                   """);
        Write("Data/Datasets.cs", """
                                  namespace Fmt;
                                  [DataSource("Settings", "./settings.env")]
                                  public sealed record Setting(string SiteName);
                                  """);
        Write("Data/settings.env", "SiteName=core\n");
        var result = await PrebuildEngine.RunAsync(Options("Data/EnvReader.cs", "Data/Datasets.cs"), Ct);
        var generated = await SnapshotCompileHarness.ReadGeneratedAsync(result.GeneratedFilePath, Ct);
        Assert.Contains("custom-reader", generated);
        Assert.DoesNotContain("core", generated.Replace("custom-reader", ""));
    }
}
