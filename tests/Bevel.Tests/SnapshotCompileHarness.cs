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

        var refs = new List<MetadataReference>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        void AddRef(string path)
        {
            if (File.Exists(path) && seen.Add(Path.GetFileName(path))) refs.Add(MetadataReference.CreateFromFile(path));
        }

        AddRef(typeof(IBevelDataLoader).Assembly.Location);
        var tpa = (string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!;
        foreach (var path in tpa.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries)) AddRef(path);

        return CSharpCompilation.Create(
            $"Compiled_{Guid.NewGuid():N}",
            trees,
            refs,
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
    public static Assembly CompileAndLoad(string dataCode, string generatedCode)
    {
        var compilation = CreateCompilation(dataCode, generatedCode);
        var updated = RunJsonGenerator(compilation, out var genDiagnostics);
        using var ms = new MemoryStream();
        var emit = updated.Emit(ms);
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
        var emit = updated.Emit(exe);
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
