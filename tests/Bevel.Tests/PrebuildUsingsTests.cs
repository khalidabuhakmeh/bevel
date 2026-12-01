using Bevel.Prebuild;
using Xunit;

namespace Bevel.Tests;

/// <summary>Prebuild compiles Data code with the project's global usings, LangVersion, Nullable and DefineConstants.</summary>
public sealed class PrebuildUsingsTests : IDisposable
{
    // Types that live in namespaces Bevel's own baseline usings do not cover.
    private const string UsesImplicitTypes = "typeof(IServiceCollection).Name + typeof(IConfiguration).Name";

    private const string IfCode = """
                                  namespace U;

                                  public sealed class L : IBevelDataLoader<string>
                                  {
                                      public string Name => "Value";
                                      public Task<string> LoadAsync(BevelLoadContext context, CancellationToken ct = default)
                                      {
                                  #if MY_FLAG
                                          return Task.FromResult("flag-on");
                                  #else
                                          return Task.FromResult("flag-off");
                                  #endif
                                      }
                                  }
                                  """;

    private readonly string _dir = Path.Combine(Path.GetTempPath(), $"bevel-usings-tests-{Guid.NewGuid():N}");

    public PrebuildUsingsTests()
    {
        Directory.CreateDirectory(Path.Combine(_dir, "Data"));
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        if (Directory.Exists(_dir)) Directory.Delete(_dir, true);
    }

    private static string Loader(string expression)
    {
        return $$"""
                 namespace U;

                 public sealed class L : IBevelDataLoader<string>
                 {
                     public string Name => "Value";
                     public Task<string> LoadAsync(BevelLoadContext context, CancellationToken ct = default) => Task.FromResult({{expression}});
                 }
                 """;
    }

    private async Task<(PrebuildResult Result, string Code)> RunAsync(string code,
        IReadOnlyList<PrebuildUsing>? usings = null,
        string? langVersion = null, string? nullable = null, string? defines = null)
    {
        var file = Path.Combine(_dir, "Data", "Code.cs");
        await File.WriteAllTextAsync(file, code, Ct);
        var result = await PrebuildEngine.RunAsync(new PrebuildOptions
        {
            ProjectDirectory = _dir,
            OutputDirectory = Path.Combine(_dir, "obj", "Bevel"),
            RootNamespace = "U",
            SourceFiles = [file],
            Usings = usings ?? [],
            LangVersion = langVersion,
            Nullable = nullable,
            DefineConstants = defines
        }, Ct);
        return (result, await SnapshotCompileHarness.ReadGeneratedAsync(result.GeneratedFilePath, Ct));
    }

    [Fact]
    public async Task ProjectGlobalUsings_AreApplied_ToDataCode()
    {
        var (_, code) = await RunAsync(Loader(UsesImplicitTypes),
        [
            new PrebuildUsing("Microsoft.Extensions.DependencyInjection"),
            new PrebuildUsing("Microsoft.Extensions.Configuration")
        ]);
        Assert.Contains("IServiceCollectionIConfiguration", code);
    }

    [Fact]
    public async Task WithoutTheProjectUsings_TheSameCodeFailsWithAHint()
    {
        var ex = await Assert.ThrowsAsync<PrebuildCompilationException>(() => RunAsync(Loader(UsesImplicitTypes)));
        Assert.Contains(ex.Errors, static e => e.Contains("CS0246"));
        Assert.Contains(ex.Errors, static e => e.Contains("BEVEL074"));
    }

    [Fact]
    public async Task MissingUsing_ForReferencedType_GetsUsingHint()
    {
        var file = Path.Combine(_dir, "Data", "Code.cs");
        await File.WriteAllTextAsync(file, """
                                           namespace U;
                                           public sealed class Holder { public object? M(IBevelMarkdown md) => md; }
                                           """, Ct);
        var refs = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!)
            .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries).ToList();
        var ex = await Assert.ThrowsAsync<PrebuildCompilationException>(() => PrebuildEngine.RunAsync(
            new PrebuildOptions
            {
                ProjectDirectory = _dir, OutputDirectory = Path.Combine(_dir, "obj", "Bevel"), RootNamespace = "U",
                SourceFiles = [file], ReferencePaths = refs
            }, Ct));
        Assert.Contains(ex.Errors, static e => e.Contains("BEVEL074") && e.Contains("'IBevelMarkdown' exists in namespace 'Bevel.Markdown'") &&
                                               e.Contains("`using Bevel.Markdown;`") && e.Contains("_Imports.razor"));
    }

    [Fact]
    public async Task UnknownType_KeepsOriginalGuidance()
    {
        var ex = await Assert.ThrowsAsync<PrebuildCompilationException>(() => RunAsync(Loader("typeof(TotallyUnknownThing).Name")));
        Assert.DoesNotContain(ex.Errors, static e => e.Contains("exists in namespace"));
        Assert.Contains(ex.Errors, static e => e.Contains("BEVEL074") && e.Contains("must be declared under Data/"));
    }

    [Fact]
    public async Task StaticAndAliasUsings_Work()
    {
        var (_, code) = await RunAsync(Loader("Max(3, 9) + \"-\" + new SB().Append(\"x\")"),
        [
            new PrebuildUsing("System.Math", IsStatic: true),
            new PrebuildUsing("System.Text.StringBuilder", "SB")
        ]);
        Assert.Contains("\"9-x\"", code);
    }

    [Fact]
    public async Task UsingThatCannotBeResolved_IsTolerated_AndLogged()
    {
        var (result, code) = await RunAsync(Loader("\"ok\""),
        [
            new PrebuildUsing("Nowhere.ProjectLocal"),
            new PrebuildUsing("Microsoft.Extensions.Validation.Embedded"),
            new PrebuildUsing("Nowhere.Statics", IsStatic: true),
            new PrebuildUsing("System.Text")
        ]);
        Assert.Contains("\"ok\"", code);
        Assert.Contains(result.Diagnostics, static d => d.Contains("Nowhere.ProjectLocal") && d.Contains("skipped"));
        Assert.Contains(result.Diagnostics, static d => d.Contains("Nowhere.Statics") && d.Contains("skipped"));
    }

    [Fact]
    public async Task UsingsDuplicatingTheBaseline_AreFine()
    {
        var (_, code) = await RunAsync(Loader("new List<int> { 1 }.Count.ToString()"),
        [
            new PrebuildUsing("System"), new PrebuildUsing("System.Collections.Generic"), new PrebuildUsing("Bevel"),
            new PrebuildUsing("System.Linq")
        ]);
        Assert.Contains("\"1\"", code);
    }

    [Fact]
    public async Task DefineConstants_AreRespected()
    {
        var (_, on) = await RunAsync(IfCode, defines: "TRACE;DEBUG;MY_FLAG");
        Assert.Contains("flag-on", on);
        File.Delete(Path.Combine(_dir, "obj", "Bevel", "BevelData.g.cs"));
        var (_, off) = await RunAsync(IfCode, defines: "TRACE;DEBUG");
        Assert.Contains("flag-off", off);
    }

    [Fact]
    public async Task LangVersion_IsRespected()
    {
        // Collection expressions need C# 12.
        const string code = """
                            namespace U;
                            public sealed class L : IBevelDataLoader<IReadOnlyList<string>>
                            {
                                public string Name => "Value";
                                public Task<IReadOnlyList<string>> LoadAsync(BevelLoadContext context, CancellationToken ct = default)
                                    => Task.FromResult<IReadOnlyList<string>>(["a"]);
                            }
                            """;
        var ex = await Assert.ThrowsAsync<PrebuildCompilationException>(() => RunAsync(code, langVersion: "11"));
        Assert.True(ex.Errors.Any(static e => e.Contains("CS9058")), string.Join("\n", ex.Errors));
        var (_, ok) = await RunAsync(code, langVersion: "latest");
        Assert.Contains("\"a\"", ok);
    }

    [Fact]
    public async Task Nullable_Disabled_IsAccepted()
    {
        var (_, code) = await RunAsync(Loader("((string?)null) ?? \"fallback\""), nullable: "disable");
        Assert.Contains("fallback", code);
    }
}
