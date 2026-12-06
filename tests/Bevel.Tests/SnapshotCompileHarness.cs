using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Xunit;

namespace Bevel.Tests;

/// <summary>
///     Compiles loader code + a generated <c>BevelData.g.cs</c> the way the SDK does, including the
///     System.Text.Json source generator (so the generated JsonSerializerContext partial is completed).
/// </summary>
internal static class SnapshotCompileHarness
{
    private const string Usings = """
                                  global using System;
                                  global using System.Collections.Generic;
                                  global using System.Linq;
                                  global using System.Threading;
                                  global using System.Threading.Tasks;
                                  global using Bevel;
                                  """;

    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<string, string> DataDirs = new();

    /// <summary>Reads a generated <c>BevelData.g.cs</c> and remembers where its embedded dataset resources live.</summary>
    public static async Task<string> ReadGeneratedAsync(string generatedFilePath, CancellationToken ct)
    {
        var code = await File.ReadAllTextAsync(generatedFilePath, ct);
        var dir = Path.Combine(Path.GetDirectoryName(generatedFilePath)!, "data");
        // The snapshots are resources now; append them as comments so tests can still assert on stored content.
        if (Directory.Exists(dir))
            foreach (var file in Directory.GetFiles(dir, "*.json").Order(StringComparer.Ordinal))
                code += "\n// " + (await File.ReadAllTextAsync(file, ct)).ReplaceLineEndings(" ").Replace("\u2028", " ")
                    .Replace("\u2029", " ") + "\n";
        DataDirs.AddOrUpdate(code, dir);
        return code;
    }

    /// <summary>The dataset snapshots next to the generated file, as resources of the compilation.</summary>
    private static List<ResourceDescription> ResourcesFor(string generatedCode)
    {
        var list = new List<ResourceDescription>();
        if (!DataDirs.TryGetValue(generatedCode, out var dir) || !Directory.Exists(dir)) return list;
        foreach (var file in Directory.GetFiles(dir, "*.json"))
        {
            var bytes = File.ReadAllBytes(file);
            list.Add(new ResourceDescription(Path.GetFileName(file), () => new MemoryStream(bytes), true));
        }

        return list;
    }

    // MetadataReferences are immutable and expensive to build; share them across all compilations (thread-safe).
    private static readonly Lazy<IReadOnlyList<MetadataReference>> References = new(() =>
    {
        var refs = new List<MetadataReference>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        void AddRef(string path)
        {
            if (File.Exists(path) && seen.Add(Path.GetFileName(path))) refs.Add(MetadataReference.CreateFromFile(path));
        }

        AddRef(typeof(IBevelDataLoader).Assembly.Location);
        var tpa = (string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!;
        foreach (var path in tpa.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries)) AddRef(path);
        return refs;
    }, LazyThreadSafetyMode.ExecutionAndPublication);

    public static CSharpCompilation CreateCompilation(string dataCode, string generatedCode,
        OutputKind kind = OutputKind.DynamicallyLinkedLibrary, string? extraCode = null)
    {
        var parse = new CSharpParseOptions(LanguageVersion.Latest);
        var trees = new List<SyntaxTree>
        {
            CSharpSyntaxTree.ParseText(generatedCode, parse, encoding: Encoding.UTF8),
            CSharpSyntaxTree.ParseText(Usings, parse, encoding: Encoding.UTF8)
        };
        if (!string.IsNullOrWhiteSpace(dataCode))
            trees.Add(CSharpSyntaxTree.ParseText(dataCode, parse, encoding: Encoding.UTF8));
        if (!string.IsNullOrWhiteSpace(extraCode))
            trees.Add(CSharpSyntaxTree.ParseText(extraCode, parse, encoding: Encoding.UTF8));

        return CSharpCompilation.Create(
            $"Compiled_{Guid.NewGuid():N}",
            trees,
            References.Value,
            new CSharpCompilationOptions(kind, nullableContextOptions: NullableContextOptions.Enable));
    }

    /// <summary>Runs the in-box System.Text.Json source generator over the compilation.</summary>
    public static Compilation RunJsonGenerator(CSharpCompilation compilation,
        out IReadOnlyList<Diagnostic> generatorDiagnostics)
    {
        var generator = LoadJsonGenerator();
        var driver = CSharpGeneratorDriver.Create(generator);
        driver.RunGeneratorsAndUpdateCompilation(compilation, out var updated, out var diagnostics);
        generatorDiagnostics = diagnostics;
        return updated;
    }

    private static ISourceGenerator LoadJsonGenerator()
    {
        var dotnetRoot = Path.GetFullPath(Path.Combine(RuntimeEnvironment.GetRuntimeDirectory(), "..", "..", ".."));
        var refPack = Path.Combine(dotnetRoot, "packs", "Microsoft.NETCore.App.Ref");
        var dll = Directory.GetDirectories(refPack, "10.*")
                      .OrderByDescending(static d => d, StringComparer.Ordinal)
                      .Select(static d =>
                          Path.Combine(d, "analyzers", "dotnet", "cs", "System.Text.Json.SourceGeneration.dll"))
                      .FirstOrDefault(File.Exists)
                  ?? throw new InvalidOperationException(
                      $"System.Text.Json.SourceGeneration.dll not found under '{refPack}'.");
        var asm = Assembly.LoadFrom(dll);
        var type = asm.GetType("System.Text.Json.SourceGeneration.JsonSourceGenerator", true)!;
        var incremental = (IIncrementalGenerator)Activator.CreateInstance(type)!;
        return incremental.AsSourceGenerator();
    }

    /// <summary>Compiles (with the JSON generator), asserts zero errors and returns the loaded assembly.</summary>
    public static Assembly CompileAndLoad(string dataCode, string generatedCode, string? extraCode = null)
    {
        var compilation = CreateCompilation(dataCode, generatedCode, extraCode: extraCode);
        var updated = RunJsonGenerator(compilation, out var genDiagnostics);
        using var ms = new MemoryStream();
        var emit = updated.Emit(ms, manifestResources: ResourcesFor(generatedCode));
        Assert.True(emit.Success,
            string.Join(Environment.NewLine,
                genDiagnostics.Concat(emit.Diagnostics).Where(d => d.Severity == DiagnosticSeverity.Error)));
        return Assembly.Load(ms.ToArray());
    }

    /// <summary>
    ///     Compiles an executable (with the JSON generator) and runs it in a child process with
    ///     <c>JsonSerializer.IsReflectionEnabledByDefault=false</c>, proving no reflection fallback is used.
    /// </summary>
    public static (int ExitCode, string Output) RunWithoutReflection(string dataCode, string generatedCode,
        string mainCode, string workDir)
    {
        var compilation = CreateCompilation(dataCode, generatedCode, OutputKind.ConsoleApplication, mainCode);
        var updated = RunJsonGenerator(compilation, out var genDiagnostics);
        Directory.CreateDirectory(workDir);
        var exe = Path.Combine(workDir, "app.dll");
        var emit = updated.Emit(exe, manifestResources: ResourcesFor(generatedCode));
        Assert.True(emit.Success,
            string.Join(Environment.NewLine,
                genDiagnostics.Concat(emit.Diagnostics).Where(d => d.Severity == DiagnosticSeverity.Error)));

        foreach (var file in new[] { typeof(IBevelDataLoader).Assembly.Location })
            File.Copy(file, Path.Combine(workDir, Path.GetFileName(file)), true);
        var version = Environment.Version;
        File.WriteAllText(Path.Combine(workDir, "app.runtimeconfig.json"), $$"""
                                                                             {
                                                                               "runtimeOptions": {
                                                                                 "tfm": "net{{version.Major}}.0",
                                                                                 "framework": { "name": "Microsoft.NETCore.App", "version": "{{version}}" },
                                                                                 "configProperties": { "System.Text.Json.JsonSerializer.IsReflectionEnabledByDefault": false }
                                                                               }
                                                                             }
                                                                             """);

        var psi = new ProcessStartInfo("dotnet", $"\"{exe}\"")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        using var process = Process.Start(psi)!;
        var stdout = process.StandardOutput.ReadToEndAsync();
        var stderr = process.StandardError.ReadToEndAsync();
        process.WaitForExit();
        return (process.ExitCode, stdout.Result + stderr.Result);
    }
}
