using System.Text.Json;
using Bevel.Prebuild;
using Xunit;

namespace Bevel.Tests;

/// <summary>Datasets whose loader returns a scalar, enum, nullable or collection of scalars (not a record) compile and round-trip.</summary>
public sealed class BareScalarDatasetTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), $"bevel-scalar-{Guid.NewGuid():N}");
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        if (Directory.Exists(_dir)) Directory.Delete(_dir, true);
    }

    public static TheoryData<string, string> Cases() => new()
    {
        { "int", "42" },
        { "long", "9000000000L" },
        { "bool", "true" },
        { "double", "1.5" },
        { "decimal", "12.25m" },
        { "string", "\"hello\"" },
        { "System.DateTime", "new System.DateTime(2026, 1, 2, 3, 4, 5, System.DateTimeKind.Utc)" },
        { "System.DateTimeOffset", "new System.DateTimeOffset(2026, 1, 2, 3, 4, 5, System.TimeSpan.FromHours(2))" },
        { "System.DateOnly", "new System.DateOnly(2026, 1, 2)" },
        { "System.TimeSpan", "System.TimeSpan.FromMinutes(90)" },
        { "System.Guid", "System.Guid.Parse(\"2f1b4b56-6a5e-4c0a-9f43-6a1d5f1c2b11\")" },
        { "System.Uri", "new System.Uri(\"https://example.com/a\")" },
        { "System.TimeOnly", "new System.TimeOnly(13, 14, 15)" },
        { "System.Version", "new System.Version(1, 2, 3)" },
        { "char", "'x'" },
        { "byte", "(byte)200" },
        { "float", "2.5f" },
        { "byte[]", "new byte[] { 1, 2, 3 }" },
        { "System.Int128", "(System.Int128)5" },
        { "System.Text.Json.JsonElement", "System.Text.Json.JsonDocument.Parse(\"{\\\"a\\\":1}\").RootElement" },
        { "System.DateTimeOffset?", "(System.DateTimeOffset?)new System.DateTimeOffset(2026, 1, 2, 3, 4, 5, System.TimeSpan.Zero)" },
        { "System.Memory<byte>", "new byte[] { 1, 2 }.AsMemory()" },
        { "System.ReadOnlyMemory<byte>", "new byte[] { 3, 4 }.AsMemory()" },
        { "System.Collections.Generic.Dictionary<string, int>", "new System.Collections.Generic.Dictionary<string, int> { [\"a\"] = 1 }" },
        { "System.Collections.Generic.KeyValuePair<string, int>", "new System.Collections.Generic.KeyValuePair<string, int>(\"k\", 5)" },
        { "System.ValueTuple<int, int>", "(1, 2)" },
        { "System.Tuple<int, int>", "System.Tuple.Create(1, 2)" },
        { "System.Collections.Generic.HashSet<int>", "new System.Collections.Generic.HashSet<int> { 1 }" },
        { "System.Memory<char>", "new char[] { 'a' }.AsMemory()" },
        { "System.Collections.Generic.IReadOnlyList<byte[]>", "new[] { new byte[] { 1 } }" },
        { "Snap.Level", "Snap.Level.Final" },
        { "int?", "(int?)7" },
        { "System.Collections.Generic.IReadOnlyList<int>", "new[] { 1, 2, 3 }" },
        { "string[]", "new[] { \"a\", \"b\" }" },
        { "System.Collections.Generic.List<string>", "new System.Collections.Generic.List<string> { \"x\", \"y\" }" },
        { "System.Collections.Generic.IReadOnlyDictionary<string, int>", "new System.Collections.Generic.Dictionary<string, int> { [\"a\"] = 1, [\"b\"] = 2 }" }
    };

    private static string Loader(string cls, string name, string type, string value) => $$"""
        public sealed class {{cls}} : IBevelDataLoader<{{type}}>
        {
            public string Name => "{{name}}";
            public Task<{{type}}> LoadAsync(BevelLoadContext context, CancellationToken cancellationToken = default)
                => Task.FromResult<{{type}}>({{value}});
        }
        """;

    private async Task<(string Code, System.Reflection.Assembly Asm)> BuildAsync(string models)
    {
        var file = Path.Combine(_dir, "Data", "Models.cs");
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        await File.WriteAllTextAsync(file, models, Ct);
        var result = await PrebuildEngine.RunAsync(new PrebuildOptions
        {
            ProjectDirectory = _dir,
            OutputDirectory = Path.Combine(_dir, "obj"),
            RootNamespace = "Snap",
            SourceFiles = [file]
        }, Ct);
        var code = await SnapshotCompileHarness.ReadGeneratedAsync(result.GeneratedFilePath, Ct);
        return (code, SnapshotCompileHarness.CompileAndLoad(models, code));
    }

    private static string Json(object? o) => JsonSerializer.Serialize(o);

    private static object Get(System.Reflection.Assembly asm, string prop)
    {
        var data = Activator.CreateInstance(asm.GetType("Snap.SiteData")!)!;
        return data.GetType().GetProperty(prop)!.GetValue(data)!;
    }

    private static object Expected(System.Reflection.Assembly asm, string cls)
    {
        var loader = Activator.CreateInstance(asm.GetType("Snap." + cls)!)!;
        var task = loader.GetType().GetMethod("LoadAsync")!.Invoke(loader, [null, CancellationToken.None])!;
        return task.GetType().GetProperty("Result")!.GetValue(task)!;
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public async Task BareDataset_Compiles_AndRoundTrips(string type, string value)
    {
        var models = "namespace Snap;\npublic enum Level { Draft, Final }\n" + Loader("L", "Value", type, value);
        var (_, asm) = await BuildAsync(models);
        var actual = Get(asm, "Value");
        Assert.Equal(Json(Expected(asm, "L")), Json(actual));
    }

    [Fact]
    public async Task TwoDatasets_ShareingOneScalarType_DoNotCollide()
    {
        var models = "namespace Snap;\n" + Loader("A", "First", "int", "1") + "\n" + Loader("B", "Second", "int", "2")
                     + "\n" + Loader("C", "Third", "string", "\"s\"") + "\n" + Loader("D", "Fourth", "string", "\"t\"");
        var (_, asm) = await BuildAsync(models);
        Assert.Equal(1, Get(asm, "First"));
        Assert.Equal(2, Get(asm, "Second"));
        Assert.Equal("s", Get(asm, "Third"));
        Assert.Equal("t", Get(asm, "Fourth"));
    }

    [Fact]
    public async Task LoadersDocsExample_PostCountLoader_CompilesAndRuns()
    {
        // The PostCountLoader from docs/.../content/loaders.md, verbatim, next to a Posts dataset it depends on.
        const string models = """
                              namespace Snap;

                              public sealed record BlogPost(string Title);

                              public sealed class PostsLoader : IBevelDataLoader<IReadOnlyList<BlogPost>>
                              {
                                  public string Name => "Posts";
                                  public Task<IReadOnlyList<BlogPost>> LoadAsync(BevelLoadContext context, CancellationToken cancellationToken = default)
                                      => Task.FromResult<IReadOnlyList<BlogPost>>([new("a"), new("b"), new("c")]);
                              }

                              [DependsOn("Posts")]
                              public sealed class PostCountLoader : IBevelDataLoader<int>
                              {
                                  public string Name => "PostCount";

                                  public Task<int> LoadAsync(
                                      BevelLoadContext context,
                                      CancellationToken cancellationToken = default)
                                      => Task.FromResult(
                                          context.Get<IReadOnlyList<BlogPost>>("Posts").Count);
                              }
                              """;
        var (_, asm) = await BuildAsync(models);
        Assert.Equal(3, Get(asm, "PostCount"));
    }

    [Fact]
    public async Task BareDateTimeOffset_BuildTimeExample_FromTheBuildInfoDocs()
    {
        const string models = """
                              namespace Snap;

                              public sealed class BuiltAtLoader : IBevelDataLoader<DateTimeOffset>
                              {
                                  public string Name => "BuiltAt";

                                  public Task<DateTimeOffset> LoadAsync(
                                      BevelLoadContext context,
                                      CancellationToken cancellationToken = default)
                                      => Task.FromResult(DateTimeOffset.UtcNow);
                              }
                              """;
        var (_, asm) = await BuildAsync(models);
        Assert.IsType<DateTimeOffset>(Get(asm, "BuiltAt"));
    }

    [Fact]
    public async Task UserRecordInASystemLikeNamespace_StillCompilesAndRoundTrips()
    {
        // A heuristic false positive must stay safe: a user type under System.* is not a framework type.
        const string models = """
                              namespace System.MyCompany;

                              public sealed record Thing(string Name, int Count);

                              public sealed class ThingLoader : IBevelDataLoader<IReadOnlyList<Thing>>
                              {
                                  public string Name => "Things";
                                  public Task<IReadOnlyList<Thing>> LoadAsync(BevelLoadContext context, CancellationToken cancellationToken = default)
                                      => Task.FromResult<IReadOnlyList<Thing>>([new("a", 1), new("b", 2)]);
                              }

                              public sealed class SingleLoader : IBevelDataLoader<Thing>
                              {
                                  public string Name => "Single";
                                  public Task<Thing> LoadAsync(BevelLoadContext context, CancellationToken cancellationToken = default)
                                      => Task.FromResult(new Thing("solo", 9));
                              }
                              """;
        var (_, asm) = await BuildAsync(models);
        Assert.Equal(2, ((System.Collections.ICollection)Get(asm, "Things")).Count);
        var single = Get(asm, "Single");
        Assert.Equal("solo", single.GetType().GetProperty("Name")!.GetValue(single));
    }

    [Fact]
    public void HasBuiltInConverter_Heuristic()
    {
        Assert.True(PrebuildCodeGenerator.HasBuiltInConverter(typeof(int)));
        Assert.True(PrebuildCodeGenerator.HasBuiltInConverter(typeof(DateTimeOffset)));
        Assert.True(PrebuildCodeGenerator.HasBuiltInConverter(typeof(Uri)));
        Assert.True(PrebuildCodeGenerator.HasBuiltInConverter(typeof(Memory<byte>)));
        Assert.True(PrebuildCodeGenerator.HasBuiltInConverter(typeof(ReadOnlyMemory<byte>)));
        Assert.True(PrebuildCodeGenerator.HasBuiltInConverter(typeof(byte[])));
        Assert.False(PrebuildCodeGenerator.HasBuiltInConverter(typeof(int?)));
        Assert.False(PrebuildCodeGenerator.HasBuiltInConverter(typeof(string[])));
        Assert.False(PrebuildCodeGenerator.HasBuiltInConverter(typeof(IReadOnlyList<int>)));
        Assert.False(PrebuildCodeGenerator.HasBuiltInConverter(typeof(DayOfWeek)));
        Assert.False(PrebuildCodeGenerator.HasBuiltInConverter(typeof(Memory<char>)));
        Assert.False(PrebuildCodeGenerator.HasBuiltInConverter(typeof(BareScalarDatasetTests))); // user assembly
    }
}
