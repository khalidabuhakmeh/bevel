using Xunit;
using static Bevel.Tests.Data.DataHarness;

namespace Bevel.Tests.Data;

/// <summary>FileGlob items get a <c>SourcePath</c> relative to the dataset directory.</summary>
public sealed class FileGlobSourcePathTests : IDisposable
{
    private readonly DataHarness _h = new();

    public void Dispose()
    {
        _h.Dispose();
    }

    private static string Dataset(string name, string pattern, string record)
    {
        return $"""
                [DataSource("{name}", "{pattern}")]
                {record}
                """;
    }

    private static Dictionary<string, object> BySource(object data, string name)
    {
        return Items(data, name).ToDictionary(i => (string)Get(i, "SourcePath")!);
    }

    private const string Ns = "namespace Snap;\n";

    private const string Reader = """
                                  using System.Text.Json.Nodes;
                                  namespace Snap;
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

    [Fact]
    public async Task Json_Yaml_AndRegisteredReader_GetRelativeForwardSlashPaths()
    {
        await _h.WriteAsync("Content/j/a.json", """{"name":"a"}""");
        await _h.WriteAsync("Content/j/sub/deeper/b.json", """{"name":"b"}""");
        await _h.WriteAsync("Content/y/c.yaml", "name: c\n");
        await _h.WriteAsync("Content/y/n/d.yaml", "name: d\n");
        await _h.WriteAsync("Content/k/e.kv", "name=e\n");
        await _h.WriteAsync("Content/k/n/f.kv", "name=f\n");
        const string rec = "public sealed record {0}(string Name, string SourcePath);\n";
        var models = Reader + "\n" +
                     Dataset("J", "Content/j/**/*.json", string.Format(rec, "J")) +
                     Dataset("Y", "Content/y/**/*.yaml", string.Format(rec, "Y")) +
                     Dataset("K", "Content/k/**/*.kv", string.Format(rec, "K"));

        var data = await _h.LoadAsync(models);

        Assert.Equal(["a.json", "sub/deeper/b.json"], BySource(data, "J").Keys.Order());
        Assert.Equal(["c.yaml", "n/d.yaml"], BySource(data, "Y").Keys.Order());
        Assert.Equal(["e.kv", "n/f.kv"], BySource(data, "K").Keys.Order());
        Assert.Equal("b", Get(BySource(data, "J")["sub/deeper/b.json"], "Name"));
    }

    [Fact]
    public async Task ExplicitSourcePath_InTheFile_Wins()
    {
        await _h.WriteAsync("Content/j/a.json", """{"name":"a","sourcePath":"custom/a.json"}""");
        await _h.WriteAsync("Content/j/b.json", """{"name":"b"}""");
        var data = await _h.LoadAsync(Ns + Dataset("J", "Content/j/*.json",
            "public sealed record J(string Name, string SourcePath);"));
        Assert.Equal(["b.json", "custom/a.json"], BySource(data, "J").Keys.Order());
    }

    [Fact]
    public async Task NonAsciiPath_IsNormalisedToFormC()
    {
        var decomposed = "cafe\u0301.json";
        await _h.WriteAsync("Content/j/" + decomposed, """{"name":"a"}""");
        var data = await _h.LoadAsync(Ns + Dataset("J", "Content/j/*.json",
            "public sealed record J(string Name, string SourcePath);"));
        Assert.Equal("caf\u00e9.json", Assert.Single(BySource(data, "J").Keys));
    }

    [Fact]
    public async Task TypeWithoutSourcePath_IsUnaffected()
    {
        await _h.WriteAsync("Content/j/a.json", """{"name":"a"}""");
        var data = await _h.LoadAsync(Ns + Dataset("J", "Content/j/*.json", "public sealed record J(string Name);"));
        Assert.Equal("a", Get(Assert.Single(Items(data, "J")), "Name"));
    }

    [Fact]
    public async Task RequiredSourcePath_NoLongerRaisesBevel092_ForFileGlob()
    {
        await _h.WriteAsync("Content/j/a.json", """{"name":"a"}""");
        var data = await _h.LoadAsync(Ns + Dataset("J", "Content/j/*.json",
            "public sealed record J(string Name, string SourcePath);"));
        Assert.Equal("a.json", Get(Assert.Single(Items(data, "J")), "SourcePath"));
    }

    [Fact]
    public async Task FileOne_StillRequiresSourcePath()
    {
        await _h.WriteAsync("Content/one.json", """{"name":"a"}""");
        var ex = await Assert.ThrowsAnyAsync<Exception>(() => _h.BuildAsync(Ns + Dataset("One", "Content/one.json",
            "public sealed record One(string Name, string SourcePath);")));
        Assert.Contains("BEVEL092", ex.ToString());
    }
}
