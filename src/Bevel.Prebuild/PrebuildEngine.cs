using System.Globalization;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Xml.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Bevel.Prebuild;

/// <summary>
///     Compiles project <c>Data/*.cs</c> loaders, executes them in dependency order alongside any
///     declarative <c>bevel.json</c> datasets, and emits <c>BevelData.g.cs</c>.
/// </summary>
public static class PrebuildEngine
{
    private static readonly string[] BaselineUsings =
    [
        "System", "System.Collections.Generic", "System.IO", "System.Linq", "System.Threading",
        "System.Threading.Tasks", "Bevel"
    ];

    public static async Task<PrebuildResult> RunAsync(
        PrebuildOptions options,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(options);

        var clock = System.Diagnostics.Stopwatch.StartNew();
        var projectDir = Path.GetFullPath(options.ProjectDirectory);
        var outputDir = Path.GetFullPath(options.OutputDirectory);
        Directory.CreateDirectory(outputDir);

        var generatedFile = Path.Combine(outputDir, "BevelData.g.cs");
        var statsFile = Path.Combine(outputDir, "BevelStats.g.cs");
        var timingsFile = Path.Combine(outputDir, "bevel-timings.json");
        var provenanceFile = Path.Combine(outputDir, "bevel-provenance.json");
        var manifestPath = Path.Combine(projectDir, "bevel.json");
        var hasManifest = File.Exists(manifestPath);
        var sourceFiles = options.SourceFiles
            .Where(File.Exists)
            .Select(Path.GetFullPath)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(static p => p, StringComparer.OrdinalIgnoreCase)
            .ToList();

        // A stale list must never outlive a failed or partial run: the next build has to retry.
        if (options.InputsFile is { Length: > 0 } staleInputs && File.Exists(staleInputs)) File.Delete(staleInputs);

        if (sourceFiles.Count == 0 && !hasManifest)
        {
            CleanOutputs(outputDir);
            return new PrebuildResult(false, generatedFile, [], []);
        }

        var environmentName = BevelBuildHost.ResolveEnvironmentName(options.EnvironmentName);
        var configuration = BevelBuildHost.BuildConfiguration(projectDir, environmentName, options.UserSecretsId,
            options.UserSecretsRoot);
        var loadContext = new BevelLoadContext(projectDir, configuration, environmentName, null);
        var datasets = new List<LoadedDataSet>();

        Task LoadManifestAsync()
        {
            return hasManifest
                ? LoadFromManifestAsync(manifestPath, loadContext, datasets, cancellationToken)
                : Task.CompletedTask;
        }

        try
        {
            if (sourceFiles.Count > 0)
            {
                var manifestNames = hasManifest ? await ReadManifestNamesAsync(manifestPath, cancellationToken) : [];
                // The graph is validated before the manifest is loaded or any loader runs.
                await CompileAndRunLoadersAsync(sourceFiles, options, projectDir, configuration, environmentName,
                    loadContext, datasets, manifestNames, LoadManifestAsync, cancellationToken);
            }
            else
            {
                await LoadManifestAsync();
            }
        }
        catch (BevelDataGraphException ex) when (loadContext.ReportedDiagnostics.Count > 0)
        {
            // Keep what processors reported before the failure: the user fixes everything in one pass.
            throw new BevelDataGraphException([.. ReportedAsDiagnostics(loadContext), .. ex.Diagnostics]);
        }

        // Diagnostics reported by processors and loaders: warnings go to the build output, any error fails the build.
        var reported = ReportedAsDiagnostics(loadContext);
        if (reported.Any(static d => d.IsError)) throw new BevelDataGraphException(reported);
        foreach (var w in reported)
        {
            loadContext.Log(w.ToString());
            loadContext.WarningStats.Add(new BevelWarningStats(w.Id, w.Message));
        }

        if (datasets.Count == 0)
        {
            CleanOutputs(outputDir);
            return new PrebuildResult(false, generatedFile, [], loadContext.Diagnostics);
        }

        var nameErrors = PrebuildCodeGenerator
            .CheckTypeNames(datasets, options.RootNamespace, options.InterfaceName, options.ClassName).ToList();
        if (nameErrors.Count == 0)
            nameErrors.AddRange(PrebuildCodeGenerator.CheckPropertyNames(
                datasets.Where(static d => d.Group is null).ToList(), options.InterfaceName, options.ClassName,
                options.BuildInfoEnabled));
        foreach (var g in datasets.Where(static d => d.Group is not null))
        {
            var parent = datasets.FirstOrDefault(d =>
                d.Group is null && string.Equals(d.PropertyName, g.Group!.ParentDataset,
                    StringComparison.OrdinalIgnoreCase));
            if (parent is null || !typeof(IReadOnlyList<>).MakeGenericType(g.Group!.ItemType)
                    .IsAssignableFrom(parent.DataType))
            {
                var msg =
                    $"Group '{g.PropertyName}': parent dataset '{g.Group!.ParentDataset}' must be a list ({PrebuildCodeGenerator.FormatCSharpType(typeof(IReadOnlyList<>).MakeGenericType(g.Group.ItemType)).Replace("global::", "")} or a type implementing it), not '{(parent is null ? "?" : PrebuildCodeGenerator.FormatCSharpType(parent.DataType).Replace("global::", ""))}'.";
                nameErrors.Add(g.Location is { } l
                    ? new BevelDiagnostic("BEVEL062", true, msg, l.File, l.Line, l.Col)
                    : new BevelDiagnostic("BEVEL062", true, msg));
            }
        }

        if (nameErrors.Count > 0) throw new BevelDataGraphException(nameErrors);

        // Dataset snapshots: embedded resources, one file per dataset. Each is staged as soon as it is validated (so only
        // one snapshot is in memory at a time) and promoted after everything validated and the code was generated: a
        // failing build leaves the previous outputs untouched.
        // Consistency invariant: BevelData.g.cs (the MSBuild output) exists only while the resources match it. Before any
        // resource changes it is deleted (the next build's Outputs are then missing and the prebuild reruns), and it is
        // written last (temp file + move), so an interruption at any point is repaired by the next run.
        var dataDir = Path.Combine(outputDir, "data");
        Directory.CreateDirectory(dataDir);
        var stagingDir = Path.Combine(dataDir, ".staging"); // not matched by the data\*.json resource glob
        if (Directory.Exists(stagingDir)) Directory.Delete(stagingDir, true);
        // Recorded inputs first: a failure here must never leave a fresh BevelData.g.cs without them.
        if (options.InputsFile is { Length: > 0 } inputsFile)
        {
            await WriteInputsFileAsync(inputsFile, loadContext, cancellationToken);
            options.FailurePoint?.Invoke("inputs-written");
        }

        Directory.CreateDirectory(stagingDir);
        string code;
        var regenerated = true;
        try
        {
            var staged = ValidateSnapshots(datasets, options.RootNamespace, stagingDir);

            code = PrebuildCodeGenerator.Generate(
                options.RootNamespace,
                options.InterfaceName,
                options.ClassName,
                datasets,
                environmentName);

            var keep = new HashSet<string>(staged.Select(static r => r.Name), StringComparer.OrdinalIgnoreCase);
            var stale = Directory.EnumerateFiles(dataDir).Where(f => !keep.Contains(Path.GetFileName(f))).ToList();
            var changed = new List<(string Target, string Staged)>();
            foreach (var (name, stagedPath) in staged)
            {
                var target = Path.Combine(dataDir, name);
                if (File.Exists(target) && await SameContentAsync(target, stagedPath, cancellationToken)) continue;
                changed.Add((target, stagedPath));
            }

            var codeSame = !options.Force && File.Exists(generatedFile) &&
                           string.Equals(await File.ReadAllTextAsync(generatedFile, cancellationToken), code,
                               StringComparison.Ordinal);
            regenerated = !codeSame || changed.Count > 0 || stale.Count > 0;

            if (regenerated)
            {
                if (File.Exists(generatedFile)) File.Delete(generatedFile); // invalidate first
                options.FailurePoint?.Invoke("invalidated");
                foreach (var s in stale) File.Delete(s);
                foreach (var (target, stagedPath) in changed) File.Move(stagedPath, target, true);
                options.FailurePoint?.Invoke("resources-promoted");
            }
        }
        finally
        {
            if (Directory.Exists(stagingDir)) Directory.Delete(stagingDir, true);
        }

        // Compiled stats carry no per-run timings, so their bytes only change when content does (a rerun stays incremental).
        var statsJson = JsonSerializer.Serialize(
            new BevelStatsSnapshot(0, loadContext.DatasetStats.Select(static d => d with
            {
                LoadTime = default, ProcessorTime = default
            }).ToList(), loadContext.WarningStats),
            BevelStatsSnapshot.Options);
        var statsCode = PrebuildCodeGenerator.GenerateStats(statsJson);
        if (!File.Exists(statsFile) ||
            !string.Equals(await File.ReadAllTextAsync(statsFile, cancellationToken), statsCode, StringComparison.Ordinal))
            await File.WriteAllTextAsync(statsFile, statsCode, new UTF8Encoding(false), cancellationToken);

        // Per-run timings go to a sidecar that is copied to the output, never compiled.
        var timings = new BevelTimingsSnapshot(clock.ElapsedMilliseconds,
            loadContext.DatasetStats.Select(static d => new BevelDatasetTimings(d.Name, d.LoadTime, d.ProcessorTime))
                .ToList());
        await File.WriteAllTextAsync(timingsFile, JsonSerializer.Serialize(timings, BevelStatsSnapshot.Options),
            new UTF8Encoding(false), cancellationToken);

        // Development-only provenance sidecar (dataset/item -> source file & line range). Never emitted outside Development.
        if (loadContext.IsDevelopment)
        {
            var provenance = new BevelProvenanceSnapshot(
                BevelProvenanceSnapshot.CurrentSchemaVersion,
                loadContext.DatasetProvenance);
            var provenanceJson = JsonSerializer.Serialize(provenance, BevelProvenanceSnapshot.JsonOptions);
            var tempProv = provenanceFile + "." + Guid.NewGuid().ToString("N") + ".tmp";
            await File.WriteAllTextAsync(tempProv, provenanceJson, new UTF8Encoding(false), cancellationToken);
            File.Move(tempProv, provenanceFile, true);
        }
        else if (File.Exists(provenanceFile))
        {
            File.Delete(provenanceFile);
        }

        if (regenerated)
        {
            var temp = generatedFile + "." + Guid.NewGuid().ToString("N") + ".tmp";
            await File.WriteAllTextAsync(temp, code, new UTF8Encoding(false), cancellationToken);
            File.Move(temp, generatedFile, true); // last: completes the set
        }
        // Unchanged content keeps its timestamp (the target's stamp file, not this file, records that the prebuild ran).

        return new PrebuildResult(
            regenerated,
            generatedFile,
            datasets.Select(static d => d.PropertyName).ToList(),
            loadContext.Diagnostics);
    }

    private static List<BevelDiagnostic> ReportedAsDiagnostics(BevelLoadContext context)
    {
        return context.ReportedDiagnostics
            .Select(static r => new BevelDiagnostic(r.Code, r.Severity == BevelSeverity.Error, r.Message, r.File,
                r.Line,
                r.Column))
            .ToList();
    }

    /// <summary>No datasets: remove every generated output (code, stats, snapshots) so nothing stale is compiled or embedded.</summary>
    private static void CleanOutputs(string outputDir)
    {
        var generated = Path.Combine(outputDir, "BevelData.g.cs");
        if (File.Exists(generated)) File.Delete(generated); // first: invalidates the set
        var stats = Path.Combine(outputDir, "BevelStats.g.cs");
        if (File.Exists(stats)) File.Delete(stats);
        var timings = Path.Combine(outputDir, "bevel-timings.json");
        if (File.Exists(timings)) File.Delete(timings);
        var provenance = Path.Combine(outputDir, "bevel-provenance.json");
        if (File.Exists(provenance)) File.Delete(provenance);
        var data = Path.Combine(outputDir, "data");
        if (Directory.Exists(data)) Directory.Delete(data, true);
    }

    private static string KindOf(IBevelDataLoader instance, GraphNode node)
    {
        if (node.Group is not null) return "group";
        if (instance is not BevelDataSourceLoader source) return "loader";
        return KindOfPath(source.SourcePath);
    }

    private static string KindOfPath(string path)
    {
        return Path.GetExtension(path).ToLowerInvariant() switch
        {
            ".json" => "json",
            ".yaml" or ".yml" => "yaml",
            ".xml" => "xml",
            _ => "markdown"
        };
    }

    private static int CountItems(object? value)
    {
        return value switch
        {
            null => 0,
            string => 1,
            System.Collections.IDictionary => 1,
            JsonElement { ValueKind: JsonValueKind.Array } e => e.GetArrayLength(),
            System.Collections.ICollection c => c.Count,
            System.Collections.IEnumerable e => e.Cast<object?>().Count(),
            _ => 1
        };
    }

    internal const string RecursiveMarker = "#recursive";
    internal const string MissingMarker = "#missing";

    private static string AsDirectory(string path)
    {
        return Path.TrimEndingDirectorySeparator(path) + Path.DirectorySeparatorChar;
    }

    /// <summary>
    ///     Writes the files and directories the loaders read (absolute, sorted, deduplicated) atomically. Directories end with a separator; recursive roots are written as <c>root/#recursive</c>. Parent
    ///     directories of every input are included so that deleting a file changes a tracked timestamp.
    /// </summary>
    internal static async Task WriteInputsFileAsync(string path, BevelLoadContext context,
        CancellationToken cancellationToken)
    {
        var entries = new HashSet<string>(StringComparer.Ordinal);
        foreach (var f in context.InputFiles)
        {
            entries.Add(f);
            if (Path.GetDirectoryName(f) is { Length: > 0 } parent) entries.Add(AsDirectory(parent));
        }

        foreach (var d in context.InputDirectories)
        {
            entries.Add(AsDirectory(d));
            if (!Directory.Exists(d)) continue;
            foreach (var sub in Directory.EnumerateDirectories(d, "*", SearchOption.AllDirectories))
                entries.Add(AsDirectory(sub));
        }

        // Recursive roots: "<root>/#recursive" (not a wildcard char: MSBuild escapes them when reading lines) lets Bevel.targets list every file beneath, so a new nested folder (or a deletion) changes the listing.
        foreach (var r in context.RecursiveInputDirectories)
            entries.Add(AsDirectory(r) + RecursiveMarker);

        // Missing ancestors of missing files: "<path>#missing". Bevel.targets lists the path once it exists, so creating it reruns the build.
        foreach (var m in context.MissingInputs)
            if (!Directory.Exists(m) && !File.Exists(m))
                entries.Add(Path.TrimEndingDirectorySeparator(m) + MissingMarker);

        var full = Path.GetFullPath(path);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        var temp = full + "." + Guid.NewGuid().ToString("N") + ".tmp";
        await File.WriteAllLinesAsync(temp, entries.OrderBy(static e => e, StringComparer.Ordinal),
            new UTF8Encoding(false), cancellationToken);
        File.Move(temp, full, true);
    }

    /// <summary>
    ///     Proves every dataset survives serialize → deserialize → re-serialize with the snapshot options, so the
    ///     generated hydration code returns exactly what the loaders produced. Fails the build otherwise. Each validated
    ///     snapshot is written to <paramref name="stagingDir" /> straight away (it is the resource content) and its
    ///     bytes released; returns the staged files by resource name.
    /// </summary>
    private static List<(string Name, string Path)> ValidateSnapshots(IReadOnlyList<LoadedDataSet> datasets,
        string rootNamespace, string stagingDir)
    {
        var staged = new List<(string, string)>();
        var safeNs = PrebuildCodeGenerator.SanitizeNamespace(rootNamespace);
        var options = PrebuildSerialization.CreateOptions(datasets);
        var errors = new List<BevelDiagnostic>();
        var collisions = PrebuildCodeGenerator.CheckResourceNames(
            datasets.Select(d => (d.PropertyName, PrebuildCodeGenerator.ResourceName(safeNs, d))));
        if (collisions.Count > 0) throw new BevelDataGraphException(collisions);
        foreach (var ds in datasets)
        {
            var target = ds.Group is null
                ? ds
                : new LoadedDataSet(ds.PropertyName, PrebuildCodeGenerator.GroupSnapshotListType(ds),
                    PrebuildCodeGenerator.ToGroupSnapshot(ds));
            byte[]? snapshot = null;
            var problem = PrebuildCodeGenerator.CheckReferenceShape(ds) ??
                          PrebuildSerialization.RoundTrip(target, options, out snapshot);
            if (problem is not { } p)
            {
                var name = PrebuildCodeGenerator.ResourceName(safeNs, ds);
                var path = Path.Combine(stagingDir, name);
                File.WriteAllBytes(path, snapshot!);
                staged.Add((name, path));
                continue;
            }

            errors.Add(ds.Location is { } l
                ? new BevelDiagnostic(p.Id, true, p.Message, l.File, l.Line, l.Col)
                : new BevelDiagnostic(p.Id, true, p.Message));
        }

        if (errors.Count > 0) throw new BevelDataGraphException(errors);
        return staged;
    }

    /// <summary>Length first, then a streamed comparison: neither file is read into memory.</summary>
    private static async Task<bool> SameContentAsync(string a, string b, CancellationToken cancellationToken)
    {
        if (new FileInfo(a).Length != new FileInfo(b).Length) return false;
        await using var sa = new FileStream(a, FileMode.Open, FileAccess.Read, FileShare.Read, 1,
            FileOptions.SequentialScan);
        await using var sb = new FileStream(b, FileMode.Open, FileAccess.Read, FileShare.Read, 1,
            FileOptions.SequentialScan);
        var bufA = new byte[81920];
        var bufB = new byte[81920];
        while (true)
        {
            var n = await sa.ReadAtLeastAsync(bufA, bufA.Length, false, cancellationToken);
            var m = await sb.ReadAtLeastAsync(bufB, bufB.Length, false, cancellationToken);
            if (n != m || !bufA.AsSpan(0, n).SequenceEqual(bufB.AsSpan(0, m))) return false;
            if (n == 0) return true;
        }
    }

    private static async Task<IReadOnlyList<string>> ReadManifestNamesAsync(string manifestPath,
        CancellationToken cancellationToken)
    {
        var json = await File.ReadAllTextAsync(manifestPath, cancellationToken);
        using var doc = JsonDocument.Parse(json, new JsonDocumentOptions
        {
            CommentHandling = JsonCommentHandling.Skip,
            AllowTrailingCommas = true
        });
        return doc.RootElement.TryGetProperty("datasets", out var ds) && ds.ValueKind == JsonValueKind.Object
            ? ds.EnumerateObject().Select(static p => p.Name).ToList()
            : [];
    }

    private static async Task LoadFromManifestAsync(
        string manifestPath,
        BevelLoadContext context,
        List<LoadedDataSet> datasets,
        CancellationToken cancellationToken)
    {
        context.RegisterInputFile(manifestPath);
        var json = await File.ReadAllTextAsync(manifestPath, cancellationToken);
        using var doc = JsonDocument.Parse(json, new JsonDocumentOptions
        {
            CommentHandling = JsonCommentHandling.Skip,
            AllowTrailingCommas = true
        });

        if (!doc.RootElement.TryGetProperty("datasets", out var dsElement) ||
            dsElement.ValueKind != JsonValueKind.Object) return;

        foreach (var prop in dsElement.EnumerateObject())
        {
            var name = prop.Name;
            var cfg = prop.Value;
            var format = cfg.TryGetProperty("format", out var fProp) ? fProp.GetString()?.ToLowerInvariant() : null;
            var path = cfg.TryGetProperty("path", out var pProp) ? pProp.GetString() : null;
            if (cfg.TryGetProperty("routePattern", out _) || cfg.TryGetProperty("routeKey", out _))
                throw new InvalidOperationException(
                    $"BEVEL030: Dataset '{name}' in bevel.json declares 'routePattern'/'routeKey', which are no longer supported. " +
                    "Routes now live only at the mapping site: app.MapStatic<TPage>(\"/pattern/{Token}\", (ISiteData d) => d.Items) in Program.cs. " +
                    "Remove these properties from bevel.json and use ISiteLinks (Links.To<TPage>(...)) to build links. Help: " +
                    DiagnosticLinks.For("BEVEL030"));

            if (string.IsNullOrWhiteSpace(format) || string.IsNullOrWhiteSpace(path))
                throw new InvalidOperationException(
                    $"Dataset '{name}' in bevel.json must specify both 'format' and 'path'.");

            context.BeginDataset();
            var manifestClock = System.Diagnostics.Stopwatch.StartNew();
            var resolved = context.ResolvePath(path);
            object? loadedValue;
            Type loadedType;

            switch (format)
            {
                case "markdown":
                case "md":
                    if (Directory.Exists(resolved))
                    {
                        var docs = await context.ReadMarkdownDirectoryAsync(path, cancellationToken: cancellationToken);
                        loadedValue = docs;
                        loadedType = typeof(IReadOnlyList<BevelMarkdownDocument>);
                    }
                    else
                    {
                        var singleDoc = await context.ReadMarkdownAsync(path, cancellationToken: cancellationToken);
                        loadedValue = singleDoc;
                        loadedType = typeof(BevelMarkdownDocument);
                    }

                    break;

                case "json":
                    if (Directory.Exists(resolved))
                    {
                        var list = await context.ReadJsonDirectoryAsync<JsonElement>(path,
                            cancellationToken: cancellationToken);
                        loadedValue = list;
                        loadedType = typeof(IReadOnlyList<JsonElement>);
                    }
                    else
                    {
                        var element =
                            await context.ReadJsonAsync<JsonElement>(path, cancellationToken: cancellationToken);
                        loadedValue = element;
                        loadedType = typeof(JsonElement);
                    }

                    break;

                case "yaml":
                case "yml":
                    if (Directory.Exists(resolved))
                    {
                        var list = await context.ReadYamlDirectoryAsync<Dictionary<string, string>>(path,
                            cancellationToken: cancellationToken);
                        loadedValue = list;
                        loadedType = typeof(IReadOnlyList<Dictionary<string, string>>);
                    }
                    else
                    {
                        var dict = await context.ReadYamlAsync<Dictionary<string, string>>(path,
                            cancellationToken: cancellationToken);
                        loadedValue = dict;
                        loadedType = typeof(Dictionary<string, string>);
                    }

                    break;

                case "xml":
                    var elementName = cfg.TryGetProperty("element", out var eProp) ? eProp.GetString() : null;
                    if (string.IsNullOrWhiteSpace(elementName))
                    {
                        var xdoc = await context.ReadXmlDocumentAsync(path, cancellationToken);
                        var root = xdoc.Root ??
                                   throw new InvalidOperationException($"XML file '{path}' has no root element.");
                        loadedValue = ConvertXElement(root);
                        loadedType = typeof(BevelXmlNode);
                    }
                    else
                    {
                        var nodes = await context.ReadXmlElementsAsync(path, elementName, ConvertXElement,
                            cancellationToken);
                        loadedValue = nodes;
                        loadedType = typeof(IReadOnlyList<BevelXmlNode>);
                    }

                    break;

                default:
                    throw new InvalidOperationException(
                        $"Unsupported bevel.json dataset format '{format}' for dataset '{name}'.");
            }

            SetDataset(context, datasets, name, loadedType, loadedValue);
            var (manifestLoad, manifestProcessing) = context.SplitTime(manifestClock.Elapsed);
            var manifestFiles = context.EndDatasetWithFiles();
            var manifestKind = format is "md" ? "markdown" : format is "yml" ? "yaml" : format!;
            context.DatasetStats.Add(new BevelDatasetStats(name,
                manifestKind, CountItems(loadedValue),
                manifestFiles.Count, new Dictionary<string, int>(), manifestLoad, manifestProcessing));
            if (context.IsDevelopment)
            {
                BevelSourceSpan? single = manifestFiles.Count == 1 && loadedValue is not System.Collections.IEnumerable or string
                    ? new BevelSourceSpan(manifestFiles[0], 1)
                    : null;
                context.DatasetProvenance.Add(new BevelDatasetProvenance(name, manifestKind, path, manifestFiles, single));
            }
        }
    }

    private static BevelXmlNode ConvertXElement(XElement element)
    {
        var attrs = element.Attributes()
            .ToDictionary(static a => a.Name.LocalName, static a => a.Value, StringComparer.OrdinalIgnoreCase);
        var children = element.Elements().Select(ConvertXElement).ToList();
        var value = children.Count == 0 ? element.Value : string.Empty;
        return new BevelXmlNode(element.Name.LocalName, value, attrs, children);
    }

    private static async Task CompileAndRunLoadersAsync(
        IReadOnlyList<string> sourceFiles,
        PrebuildOptions options,
        string projectDir,
        IConfiguration configuration,
        string environmentName,
        BevelLoadContext context,
        List<LoadedDataSet> datasets,
        IReadOnlyList<string> manifestNames,
        Func<Task> loadManifest,
        CancellationToken cancellationToken)
    {
        var parseOptions = CreateParseOptions(options);
        var syntaxTrees = new List<SyntaxTree>(sourceFiles.Count + 1);
        foreach (var file in sourceFiles)
        {
            var text = await File.ReadAllTextAsync(file, cancellationToken);
            syntaxTrees.Add(CSharpSyntaxTree.ParseText(text, parseOptions, file, Encoding.UTF8));
        }

        // Global usings: Bevel's baseline (projects without ImplicitUsings) plus the project's own @(Using) items,
        // so Data code compiles here exactly as in the main compilation.
        const string usingsPath = "__BevelPrebuildUsings.g.cs";
        var usingLines = BuildUsingLines(options);
        syntaxTrees.Add(CSharpSyntaxTree.ParseText(string.Join('\n', usingLines), parseOptions, usingsPath,
            Encoding.UTF8));

        var referencePaths = options.ReferencePaths;
        var references = BuildMetadataReferences(referencePaths);
        var compilationOptions = new CSharpCompilationOptions(
            OutputKind.DynamicallyLinkedLibrary,
            nullableContextOptions: ParseNullable(options.Nullable));
        var compilation = CSharpCompilation.Create($"BevelPrebuild_{Guid.NewGuid():N}", syntaxTrees, references,
            compilationOptions);

        await using var peStream = new MemoryStream();
        var emitResult = compilation.Emit(peStream, cancellationToken: cancellationToken);

        // A project using that cannot be resolved here (a namespace declared outside Data/) must not break prebuild: drop it and compile again.
        if (!emitResult.Success)
        {
            var bad = emitResult.Diagnostics
                .Where(d => d.Severity == DiagnosticSeverity.Error && d.Id is "CS0246" or "CS0234" or "CS0138"
                                                                   && d.Location.IsInSource &&
                                                                   d.Location.SourceTree?.FilePath == usingsPath)
                .Select(static d => d.Location.GetLineSpan().StartLinePosition.Line)
                .Distinct()
                .ToList();
            if (bad.Count > 0)
            {
                var kept = new List<string>();
                for (var i = 0; i < usingLines.Count; i++)
                    if (bad.Contains(i))
                        context.Log(
                            $"prebuild: skipped '{usingLines[i]}' (not found in the prebuild compilation; it is declared outside Data/ or in a package prebuild does not see)");
                    else
                        kept.Add(usingLines[i]);

                var usingsTree = syntaxTrees[^1];
                syntaxTrees[^1] =
                    CSharpSyntaxTree.ParseText(string.Join('\n', kept), parseOptions, usingsPath, Encoding.UTF8);
                compilation = compilation.ReplaceSyntaxTree(usingsTree, syntaxTrees[^1]);
                peStream.SetLength(0);
                emitResult = compilation.Emit(peStream, cancellationToken: cancellationToken);
            }
        }

        if (!emitResult.Success)
        {
            var errors = emitResult.Diagnostics
                .Where(static d => d.Severity == DiagnosticSeverity.Error)
                .Select(FormatMsBuildDiagnostic)
                .ToList();
            var unresolved = emitResult.Diagnostics
                .Where(static d => d.Severity == DiagnosticSeverity.Error && d.Id is "CS0246" or "CS0234")
                .ToList();
            if (unresolved.Count > 0)
            {
                var hints = new List<string>();
                var cache = new Dictionary<string, List<(string Ns, string Assembly)>>(StringComparer.Ordinal);
                foreach (var name in unresolved.Select(ExtractMissingName).OfType<string>().Distinct().Take(10))
                {
                    var found = FindPublicTypes(compilation, name, cache);
                    if (found.Count == 0) continue;
                    var where = string.Join(" or ", found.Take(3).Select(static f => $"'{f.Ns}' (package {f.Assembly})"));
                    var usings = string.Join(" or ", found.Take(3).Select(static f => $"`using {f.Ns};`"));
                    hints.Add(
                        $"'{name}' exists in namespace {where}. Add {usings} to the Data/ file; prebuild does not read _Imports.razor.");
                }

                if (hints.Count > 0)
                    errors.Add("BevelPrebuild: error BEVEL074: " + string.Join(" ", hints) + " Help: " +
                               DiagnosticLinks.For("BEVEL074"));
            }

            if (unresolved.Count > 0)
                errors.Add(
                    "BevelPrebuild: error BEVEL074: A type used in your Data/ code could not be resolved. Prebuild compiles only Data/**/*.cs and the project's package references, so " +
                    "types such as a grouper used in [GroupBy<TGrouper>(\"...\")] or a processor used in [Process<TProcessor>(\"...\")] must be declared under Data/ or in a package your project references (not in other project folders). Move the type under Data/ or into a package. Help: " +
                    DiagnosticLinks.For("BEVEL074"));
            throw new PrebuildCompilationException(errors);
        }

        peStream.Position = 0;
        var alc = new PrebuildAssemblyLoadContext(referencePaths, options.RuntimeAssetPaths);
        BevelBuildHost? host = null;
        var scopes = new Dictionary<IBevelDataLoader, LoaderLease>(ReferenceEqualityComparer.Instance);
        try
        {
            var assembly = alc.LoadFromStream(peStream);
            var errors = new List<BevelDiagnostic>();
            host = BevelBuildHost.Create(assembly, compilation, options, projectDir, context, configuration,
                environmentName, errors);
            if (host is null) throw new BevelDataGraphException(errors);
            context.Services = host.Services;

            var discovered = DiscoverLoaders(assembly, compilation, host, scopes, errors);
            if (errors.Count > 0) throw new BevelDataGraphException(errors);
            var groupNodes = PlanGroups(discovered, manifestNames, assembly, compilation, options, errors, host,
                scopes);
            if (errors.Count > 0) throw new BevelDataGraphException(errors);
            var nodes = manifestNames
                .Select(static n => new GraphNode(n, null, 0, false, [], [], null, null, null, true))
                .Concat(discovered)
                .Concat(groupNodes)
                .ToList();

            var plan = DataGraph.Build(nodes, type => Locate(compilation, type));
            foreach (var w in plan.Warnings)
            {
                context.Log(w.ToString());
                context.WarningStats.Add(new BevelWarningStats(w.Id, w.Message));
            }

            context.Log(DataGraph.Describe(plan, manifestNames));

            // Reference members must be storable as keys; check before loaders run (binding would fail first otherwise).
            var shapeErrors = new List<BevelDiagnostic>();
            foreach (var node in plan.Ordered.Where(static n => n.References.Count > 0 && n.ItemType is not null))
            {
                var bindings = node.References.Select(r =>
                    new RefBinding(node.ItemType!, r, MemberType(node.ItemType!, r.Member), node.Name)).ToList();
                if (PrebuildCodeGenerator.CheckReferenceShape(node.Name, bindings) is { } problem)
                    shapeErrors.Add(Locate(compilation, node.DeclaringType) is { } l
                        ? new BevelDiagnostic(problem.Id, true, problem.Message, l.File, l.Line, l.Col)
                        : new BevelDiagnostic(problem.Id, true, problem.Message));
            }

            if (shapeErrors.Count > 0) throw new BevelDataGraphException(shapeErrors);

            await loadManifest();

            foreach (var descriptor in plan.Ordered)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var instance = descriptor.Instance!;
                scopes.TryGetValue(instance, out var lease);
                context.Services = lease is not null ? lease.Scope.ServiceProvider : host.Services;
                context.BeginDataset();
                var datasetClock = System.Diagnostics.Stopwatch.StartNew();
                try
                {
                    object? value;
                    try
                    {
                        value = await instance.LoadAsync(context, cancellationToken);
                    }
                    catch (GroupException ex)
                    {
                        throw new BevelDataGraphException([
                            Diagnostic(compilation, ex.Id, ex.Message, descriptor.DeclaringType)
                        ]);
                    }

                    SetDataset(context, datasets, descriptor.Name, instance.DataType, value, descriptor, compilation);
                    var (load, processing) = context.SplitTime(datasetClock.Elapsed);
                    var datasetFiles = context.EndDatasetWithFiles();
                    var kind = KindOf(instance, descriptor);
                    context.DatasetStats.Add(new BevelDatasetStats(descriptor.Name, kind,
                        CountItems(value), datasetFiles.Count, context.RemovedCounts(descriptor.Name), load,
                        processing));
                    if (context.IsDevelopment)
                    {
                        var sourceLoader = instance as BevelDataSourceLoader;
                        var refs = descriptor.References.Count > 0
                            ? descriptor.References
                                .Select(static r => new BevelReferenceLink(r.Member, r.Attr.Dataset))
                                .ToList()
                            : null;
                        var itemSpans = sourceLoader?.BuildItemProvenance(value);
                        var singleSpan = sourceLoader?.SingleProvenance
                                         ?? (itemSpans is null && datasetFiles.Count == 1
                                             ? new BevelSourceSpan(datasetFiles[0], 1)
                                             : null);
                        string? relativeSourceDir = null;
                        if (sourceLoader?.SourceDirectory is { Length: > 0 } sd)
                        {
                            var fullSd = Path.GetFullPath(sd);
                            var fullProj = Path.GetFullPath(projectDir);
                            if (BevelOutputSafety.IsSameOrUnder(fullProj, fullSd))
                                relativeSourceDir = Path.GetRelativePath(fullProj, fullSd).Replace('\\', '/');
                        }
                        context.DatasetProvenance.Add(new BevelDatasetProvenance(
                            descriptor.Name,
                            kind,
                            sourceLoader?.SourcePath,
                            datasetFiles,
                            singleSpan,
                            itemSpans,
                            refs,
                            relativeSourceDir));
                    }
                    if (instance is BevelDataSourceLoader { UniqueWarnings.Count: > 0 } unique)
                        foreach (var (member, text) in unique.UniqueWarnings)
                        {
                            context.WarningStats.Add(new BevelWarningStats("BEVEL089", text));
                            var at = LocateUniqueAttribute(compilation, descriptor.ItemType, member);
                            context.Log((at is { } l
                                ? new BevelDiagnostic("BEVEL089", false, text, l.File, l.Line, l.Col)
                                : new BevelDiagnostic("BEVEL089", false, text)).ToString());
                        }

                    if (instance is IGroupWarnings { Warnings.Count: > 0 } withWarnings)
                    {
                        var at = LocateGroupAttribute(compilation, descriptor.Group);
                        foreach (var w in withWarnings.Warnings)
                        {
                            context.WarningStats.Add(new BevelWarningStats("BEVEL077", w));
                            context.Log((at is { } l
                                ? new BevelDiagnostic("BEVEL077", false, w, l.File, l.Line, l.Col)
                                : new BevelDiagnostic("BEVEL077", false, w)).ToString());
                        }
                    }
                }
                finally
                {
                    context.Services = host.Services;
                    if (scopes.Remove(instance))
                        // Instances made with ActivatorUtilities are not owned by the scope: dispose them (and the scope) here,
                        // also when loading threw.
                        await lease!.DisposeAsync();
                }
            }
        }
        finally
        {
            foreach (var lease in scopes.Values) await lease.DisposeAsync();
            if (host is not null) await host.DisposeAsync();
            alc.Unload();
        }
    }

    private static void SetDataset(
        BevelLoadContext context,
        List<LoadedDataSet> datasets,
        string name,
        Type dataType,
        object? value,
        GraphNode? node = null,
        CSharpCompilation? compilation = null)
    {
        // Note: context holds datasets by name for downstream loaders
        var existingIdx =
            datasets.FindIndex(d => string.Equals(d.PropertyName, name, StringComparison.OrdinalIgnoreCase));
        var owner = node?.ItemType;
        var bindings = owner is null || node is null
            ? []
            : node.References.Select(r => new RefBinding(owner, r, MemberType(owner, r.Member), name)).ToList();
        var entry = new LoadedDataSet(name, dataType, value)
        {
            Bindings = bindings,
            DeclaringType = node?.DeclaringType,
            Group = node?.Group,
            Location = compilation is null ? null : Locate(compilation, node?.DeclaringType)
        };
        if (existingIdx >= 0)
            datasets[existingIdx] = entry;
        else
            datasets.Add(entry);

        var setMethod = typeof(BevelLoadContext).GetMethod("Set", BindingFlags.Instance | BindingFlags.NonPublic);
        setMethod?.Invoke(context, [name, value]);
    }

    /// <summary>Source location of the grouping attribute on the item type's member (falls back to the type).</summary>
    private static (string File, int Line, int Col)? LocateGroupAttribute(CSharpCompilation compilation,
        GroupInfo? group)
    {
        if (group is null) return null;
        var symbol = group.ItemType.FullName is null
            ? null
            : compilation.GetTypeByMetadataName(group.ItemType.FullName);

        IEnumerable<AttributeData> Candidates()
        {
            foreach (var member in symbol?.GetMembers() ?? [])
                if (member is IPropertySymbol prop &&
                    string.Equals(prop.Name, group.PropertyName, StringComparison.OrdinalIgnoreCase))
                    foreach (var a in prop.GetAttributes())
                        yield return a;
                else if (member is IMethodSymbol { MethodKind: MethodKind.Constructor } ctor)
                    foreach (var p in ctor.Parameters.Where(p =>
                                 string.Equals(p.Name, group.PropertyName, StringComparison.OrdinalIgnoreCase)))
                    foreach (var a in p.GetAttributes())
                        yield return a;
        }

        foreach (var attr in Candidates())
            if (IsBevelAttribute(attr.AttributeClass) && attr.AttributeClass!.Name.StartsWith("GroupBy",
                                                          StringComparison.Ordinal)
                                                      && attr.ApplicationSyntaxReference?.GetSyntax().GetLocation() is
                                                          { IsInSource: true } loc)
            {
                var span = loc.GetLineSpan();
                return (span.Path, span.StartLinePosition.Line + 1, span.StartLinePosition.Character + 1);
            }

        return Locate(compilation, group.ItemType);
    }

    /// <summary>Source location of the [Unique] attribute on an item type member (falls back to the type).</summary>
    private static (string File, int Line, int Col)? LocateUniqueAttribute(CSharpCompilation compilation,
        Type? itemType,
        string member)
    {
        if (itemType?.FullName is null) return null;
        var symbol = compilation.GetTypeByMetadataName(itemType.FullName);
        var attrs = (symbol?.GetMembers() ?? []).SelectMany(m => m switch
        {
            IPropertySymbol p when string.Equals(p.Name, member, StringComparison.OrdinalIgnoreCase) =>
                p.GetAttributes(),
            IMethodSymbol { MethodKind: MethodKind.Constructor } c => c.Parameters
                .Where(p => string.Equals(p.Name, member, StringComparison.OrdinalIgnoreCase))
                .SelectMany(p => p.GetAttributes()),
            _ => []
        });
        foreach (var attr in attrs)
            if (attr.AttributeClass?.Name == "UniqueAttribute" &&
                attr.ApplicationSyntaxReference?.GetSyntax().GetLocation() is { IsInSource: true } loc)
            {
                var span = loc.GetLineSpan();
                return (span.Path, span.StartLinePosition.Line + 1, span.StartLinePosition.Character + 1);
            }

        return Locate(compilation, itemType);
    }

    private static BevelDiagnostic Diagnostic(CSharpCompilation compilation, string id, string message, Type? at)
    {
        return Locate(compilation, at) is { } l
            ? new BevelDiagnostic(id, true, message, l.File, l.Line, l.Col)
            : new BevelDiagnostic(id, true, message);
    }

    /// <summary>
    ///     Discovers [Group] members on the item types of the discovered datasets and plans one group dataset each
    ///     (dependent on its parent). Problems are reported together as diagnostics located at the item type.
    /// </summary>
    private static List<GraphNode> PlanGroups(
        IReadOnlyList<GraphNode> discovered,
        IReadOnlyList<string> manifestNames,
        Assembly assembly,
        CSharpCompilation compilation,
        PrebuildOptions options,
        List<BevelDiagnostic> errors,
        BevelBuildHost host,
        Dictionary<IBevelDataLoader, LoaderLease> scopes)
    {
        var planned = new List<GraphNode>();
        var memberNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var reserved = new HashSet<string>(typeof(object).GetMembers().Select(static m => m.Name)
            .Concat(["Count", "Item", "GetEnumerator", "MemberwiseClone", "Finalize"]), StringComparer.Ordinal);
        var typeNames = new Dictionary<string, string>(StringComparer.Ordinal);
        var containers = new Dictionary<string, Type>(StringComparer.Ordinal);
        var ns = options.RootNamespace;
        var userTypes = assembly.GetTypes()
            .Where(t => !t.IsNested && string.Equals(t.Namespace, PrebuildCodeGenerator.SanitizeNamespace(ns),
                StringComparison.Ordinal))
            .Select(static t => t.Name)
            .ToHashSet(StringComparer.Ordinal);

        var itemTypes = discovered
            .Where(static n => n.ItemType is not null && n.Instance is not null && n.IsCollection != false)
            .Select(static n => n.ItemType!)
            .Distinct()
            .OrderBy(static t => t.FullName, StringComparer.Ordinal);

        foreach (var itemType in itemTypes)
        {
            var members = GroupMember.Discover(itemType);
            if (members.Count == 0) continue;
            var candidates = discovered
                .Where(n => n.ItemType == itemType && n.Instance is not null && n.IsCollection != false).ToList();

            foreach (var member in members)
            {
                var a = member.Attr;
                var where = $"[{member.AttributeName}(\"{a.Name}\")] on '{itemType.Name}.{member.Member}'";

                void Fail(string id, string message)
                {
                    errors.Add(Diagnostic(compilation, id, $"{where}: {message}", itemType));
                }

                if (itemType.IsValueType)
                {
                    Fail("BEVEL060", "the item type must be a class or record.");
                    continue;
                }

                if (member.Conflict is not null)
                {
                    Fail("BEVEL076", member.Conflict);
                    continue;
                }

                GrouperBinding? binding;
                if (member.IsCustom)
                {
                    if (member.Property is null)
                    {
                        Fail("BEVEL060",
                            "the member must be a public property (or a constructor parameter backed by one).");
                        continue;
                    }

                    binding = member.BindCustom(out var bindId, out var bindError);
                    if (binding is null)
                    {
                        Fail(bindId!, bindError!);
                        continue;
                    }
                }
                else
                {
                    if (member.Property is null)
                    {
                        Fail("BEVEL060",
                            "the member must be a public property (or a constructor parameter backed by one).");
                        continue;
                    }

                    if (!member.IsSupported)
                    {
                        var typeText = PrebuildCodeGenerator.FormatCSharpType(member.MemberType)
                            .Replace("global::", "");
                        var need = member.Attr switch
                        {
                            GroupByDateAttribute =>
                                "a date property (DateOnly, DateTime, DateTimeOffset or a nullable form)",
                            GroupByFlagAttribute => "a bool or bool? property",
                            _ =>
                                "a text property (string, string?, string[], IReadOnlyList<string>, IEnumerable<string> or List<string>)"
                        };
                        Fail("BEVEL060",
                            $"[{member.AttributeName}] requires {need}, but '{member.Member}' is '{typeText}'. Use {member.SuggestedAttribute}. " +
                            "Supported: text, bool, dates, or any type through [GroupBy<TGrouper>].");
                        continue;
                    }

                    binding = member.Binding!;
                }

                if (member.Attr is GroupByFlagAttribute flag &&
                    BevelSlug.Slugify(flag.TrueText) == BevelSlug.Slugify(flag.FalseText))
                {
                    Fail("BEVEL067",
                        $"trueText '{flag.TrueText}' and falseText '{flag.FalseText}' produce the same slug. Use different texts.");
                    continue;
                }

                if (member.Attr is GroupByDateAttribute { Format: { } format })
                    try
                    {
                        _ = DateOnly.MinValue.ToString(format, CultureInfo.InvariantCulture);
                    }
                    catch (FormatException)
                    {
                        Fail("BEVEL067", $"Format '{format}' is not a valid .NET date format string.");
                        continue;
                    }

                if (string.IsNullOrWhiteSpace(a.Name))
                {
                    Fail("BEVEL061", "the group name is empty.");
                    continue;
                }

                GraphNode? parent;
                if (a.Source is not null)
                {
                    parent = candidates.FirstOrDefault(n =>
                        string.Equals(n.Name, a.Source, StringComparison.OrdinalIgnoreCase));
                    if (parent is null)
                    {
                        Fail("BEVEL062",
                            $"Source '{a.Source}' is not a dataset of {itemType.Name} items (datasets: {string.Join(", ", candidates.Select(static n => $"'{n.Name}'"))}).");
                        continue;
                    }
                }
                else if (candidates.Count == 1)
                {
                    parent = candidates[0];
                }
                else
                {
                    Fail("BEVEL062",
                        $"{itemType.Name} is the item type of several datasets ({string.Join(", ", candidates.Select(static n => $"'{n.Name}'"))}). Set Source = \"...\" to choose the parent.");
                    continue;
                }

                if (!memberNames.Add(parent.Name + "." + a.Name))
                {
                    Fail("BEVEL061",
                        $"a group named '{a.Name}' already exists on dataset '{parent.Name}'. Choose another group name.");
                    continue;
                }

                var memberName = PrebuildCodeGenerator.SanitizeMemberName(a.Name);
                var collectionName = PrebuildCodeGenerator.CollectionName(parent.Name);
                if (reserved.Contains(memberName) || memberName == collectionName)
                {
                    Fail("BEVEL075",
                        $"'{a.Name}' would be a member of '{collectionName}' and collides with {(memberName == collectionName ? "the collection type itself" : "a member of IReadOnlyList<T> or object")} " +
                        "(Count, Item, GetEnumerator, Equals, GetHashCode, GetType, ToString...). Choose another group name.");
                    continue;
                }

                const BindingFlags pf = BindingFlags.Public | BindingFlags.Instance | BindingFlags.IgnoreCase;
                var keyMember = a.Key
                                ?? (itemType.GetProperty("Slug", pf) is not null ? "Slug" :
                                    itemType.GetProperty("Id", pf) is not null ? "Id" : null);
                if (keyMember is null || itemType.GetProperty(keyMember, pf) is not { } keyProp)
                {
                    Fail("BEVEL063", a.Key is null
                        ? $"{itemType.Name} has no 'Slug' or 'Id' property to identify items. Add one, or set Key = \"Member\"."
                        : $"Key '{a.Key}' is not a public property of {itemType.Name}.");
                    continue;
                }

                try
                {
                    BevelOrdering.Apply(typeof(Group<,>).MakeGenericType(itemType, member.ValueType), [],
                        member.EffectiveOrderBy, a.Name);
                }
                catch (BevelDataSourceException ex)
                {
                    Fail("BEVEL066",
                        $"invalid OrderBy '{member.EffectiveOrderBy}': {ex.Message} Group members are Text, Slug, Value and Count.");
                    continue;
                }

                var typeName = a.TypeName ?? GroupByAttributeBase.DefaultTypeName(a.Name);
                var container = itemType.Name + "Groups";
                string? typeProblem = null;
                if (!PrebuildCodeGenerator.IsValidTypeIdentifier(typeName))
                    typeProblem =
                        $"'{typeName}' is not a valid C# type name. Set TypeName = \"...\" to a valid, non-keyword identifier.";
                else if (typeName == container)
                    typeProblem =
                        $"'{typeName}' is the name of the containing class {container}; a nested type cannot have the name of its container. Set TypeName = \"...\" to something else.";
                else if (typeNames.TryGetValue(container + "." + typeName, out var other))
                    typeProblem =
                        $"'{container}.{typeName}' is already the generated type of group dataset '{other}'. Set TypeName = \"...\" on one of them.";
                if (typeProblem is not null)
                {
                    Fail("BEVEL065", typeProblem);
                    continue;
                }

                var containerProblem = containers.TryGetValue(container, out var owner) && owner != itemType
                    ? $"two item types named '{itemType.Name}' ({owner.FullName} and {itemType.FullName}) would both generate '{container}'. Rename one of the types."
                    : container == options.InterfaceName || container == options.ClassName
                        ? $"the generated container class '{container}' has the same name as the generated data interface/class. Rename <BevelDataInterfaceName> / <BevelDataClassName> or the item type."
                        : userTypes.Contains(container)
                            ? $"the generated container class '{container}' clashes with the type '{container}' that already exists in namespace '{ns}'. Rename that type or the item type {itemType.Name}."
                            : null;
                if (containerProblem is not null)
                {
                    Fail("BEVEL054", containerProblem);
                    continue;
                }

                containers[container] = itemType;
                typeNames[container + "." + typeName] = a.Name;

                object? grouper;
                AsyncServiceScope? grouperScope = null;
                if (member.IsCustom)
                {
                    var created = host.CreateLoader(a.GrouperType!, compilation, errors, "Grouper", "BEVEL072",
                        "BEVEL072", itemType);
                    if (created is null) continue;
                    (grouper, var sc) = created.Value;
                    grouperScope = sc;
                }
                else
                {
                    grouper = member.CreateBuiltInGrouper()!;
                }

                var loader = (IBevelDataLoader)Activator.CreateInstance(
                    typeof(GroupLoader<,>).MakeGenericType(itemType, member.ValueType), parent.Name, keyProp.Name,
                    member, grouper)!;
                if (grouperScope is { } gs) scopes[loader] = new LoaderLease(gs, grouper);
                planned.Add(new GraphNode(
                    parent.Name + "." + a.Name, loader, 0, false, [parent.Name], [], itemType,
                    typeof(Group<>).MakeGenericType(itemType), true, false)
                {
                    Group = new GroupInfo(parent.Name, itemType, typeName, keyProp.Name, member.ValueType, a.Name)
                        { PropertyName = member.Member }
                });
            }
        }

        // Namespace-level names of the collection types (<Dataset>Collection).
        var collections = new Dictionary<string, string>(StringComparer.Ordinal);
        var containerNames = planned.Select(static n => n.Group!.Container).ToHashSet(StringComparer.Ordinal);
        foreach (var parentNode in planned.GroupBy(static n => n.Group!.ParentDataset,
                     StringComparer.OrdinalIgnoreCase))
        {
            var collection = PrebuildCodeGenerator.CollectionName(parentNode.Key);
            var at = parentNode.First().Group!.ItemType;
            string? problem = null;
            if (collection == options.InterfaceName || collection == options.ClassName)
                problem = "has the same name as the generated data interface/class";
            else if (containerNames.Contains(collection))
                problem = "has the same name as a generated group container class";
            else if (userTypes.Contains(collection))
                problem = $"clashes with the type '{collection}' that already exists in namespace '{ns}'";
            else if (collections.TryGetValue(collection, out var otherParent))
                problem = $"is also the collection type of dataset '{otherParent}'";
            if (problem is not null)
            {
                errors.Add(Diagnostic(compilation, "BEVEL054",
                    $"The collection type '{collection}' generated for dataset '{parentNode.Key}' (it has [Group] members) {problem}. Rename the dataset or the other type.",
                    at));
                continue;
            }

            collections[collection] = parentNode.Key;
        }

        return planned;
    }

    private static Type MemberType(Type owner, string member)
    {
        const BindingFlags flags = BindingFlags.Public | BindingFlags.Instance | BindingFlags.IgnoreCase;
        return owner.GetProperty(member, flags)?.PropertyType
               ?? owner.GetConstructors().SelectMany(static c => c.GetParameters())
                   .FirstOrDefault(p => string.Equals(p.Name, member, StringComparison.OrdinalIgnoreCase))
                   ?.ParameterType
               ?? typeof(object);
    }

    private static List<MetadataReference> BuildMetadataReferences(IReadOnlyList<string> referencePaths)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var refs = new List<MetadataReference>();

        void TryAdd(string path)
        {
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path)) return;
            var fileName = Path.GetFileName(path);
            if (seen.Add(fileName)) refs.Add(MetadataReference.CreateFromFile(path));
        }

        if (referencePaths.Count > 0)
        {
            foreach (var path in referencePaths) TryAdd(path);
            TryAdd(typeof(IBevelDataLoader).Assembly.Location);
            return refs;
        }

        // Fallback when invoked standalone (e.g. unit tests) without MSBuild reference paths.
        TryAdd(typeof(object).Assembly.Location);
        TryAdd(typeof(IBevelDataLoader).Assembly.Location);
        TryAdd(typeof(Enumerable).Assembly.Location);

        var tpa = AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") as string;
        if (!string.IsNullOrWhiteSpace(tpa))
            foreach (var path in tpa.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
                TryAdd(path);

        return refs;
    }

    internal static (string File, int Line, int Col)? Locate(CSharpCompilation compilation, Type? type)
    {
        if (type?.FullName is null) return null;
        var symbol = compilation.GetTypeByMetadataName(type.FullName);
        var loc = symbol?.Locations.FirstOrDefault(static l => l.IsInSource);
        if (loc is null) return null;
        var span = loc.GetLineSpan();
        return (span.Path, span.StartLinePosition.Line + 1, span.StartLinePosition.Character + 1);
    }

    /// <summary>Directory of the source file holding this [DataSource] attribute (null if not found).</summary>
    /// <summary>
    ///     True for attributes declared by Bevel itself (namespace <c>Bevel</c> in the Bevel assembly). Bevel's attribute
    ///     names are short (<c>[DataSource]</c>, <c>[GroupBy]</c>), so matching by name alone could pick up a same-named
    ///     attribute from another library, such as MSTest's <c>DataSourceAttribute</c>.
    /// </summary>
    private static bool IsBevelAttribute(INamedTypeSymbol? attributeClass)
        => attributeClass is { ContainingNamespace: { Name: "Bevel", ContainingNamespace.IsGlobalNamespace: true } }
           && attributeClass.ContainingAssembly?.Name == "Bevel";

    private static string? DeclaringDirectory(CSharpCompilation compilation, Type type, DataSourceAttribute src)
    {
        if (type.FullName is null) return null;
        // Reflection and Roslyn metadata names agree (nested types use '+'), so pass FullName through unchanged.
        var symbol = compilation.GetTypeByMetadataName(type.FullName);
        if (symbol is null) return null;
        foreach (var attr in symbol.GetAttributes())
        {
            if (!IsBevelAttribute(attr.AttributeClass) || attr.AttributeClass!.Name != "DataSourceAttribute"
                                                       || attr.ConstructorArguments.Length == 0
                                                       || !string.Equals(attr.ConstructorArguments[0].Value as string,
                                                           src.Name, StringComparison.Ordinal))
                continue;
            var path = attr.ApplicationSyntaxReference?.SyntaxTree.FilePath;
            if (!string.IsNullOrEmpty(path)) return Path.GetDirectoryName(Path.GetFullPath(path));
        }

        return null;
    }

    /// <summary>
    ///     Validates the [Process&lt;T&gt;] members of a dataset's item type and creates their processors from the
    ///     build-time service provider. All problems are reported (BEVEL081-BEVEL086) at the item type. The lease owns
    ///     the processors and disposes them when the dataset is loaded (also on failure).
    /// </summary>
    private static List<ProcessorBinding> PlanProcessors(
        Type type, CSharpCompilation compilation, BevelBuildHost host, List<BevelDiagnostic> errors,
        out List<TypeProcessorBinding> typeProcessors, out List<PostProcessorBinding> postProcessors,
        out LoaderLease? lease)
    {
        lease = null;
        typeProcessors = [];
        postProcessors = [];
        var result = new List<ProcessorBinding>();
        var members = AttributeDeclarations.Discover<ProcessAttributeBase>(type);
        var typeAttrs = OrderedTypeProcessors(type, compilation);
        var postAttrs = OrderedPostProcessors(type, compilation);
        if (members.Count == 0 && typeAttrs.Count == 0 && postAttrs.Count == 0) return result;

        const BindingFlags flags = BindingFlags.Public | BindingFlags.Instance | BindingFlags.IgnoreCase;
        var referenced = BevelBinding.GetReferences(type).Select(static r => r.Member)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var processedNames = members.Select(static m => m.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var owned = new List<LoaderLease>();
        var failed = false;

        foreach (var member in members)
        {
            var attr = member.Attributes[0];
            var where = $"[Process<{attr.ProcessorType.Name}>(\"{attr.Source}\")] on '{type.Name}.{member.Name}'";

            void Fail(string id, string message)
            {
                failed = true;
                errors.Add(Diagnostic(compilation, id, $"{where}: {message}", type));
            }

            if (member.Conflict is not null)
            {
                Fail("BEVEL078", member.Conflict);
                continue;
            }

            if (referenced.Contains(member.Name))
            {
                Fail("BEVEL088",
                    "a member cannot have both [Reference] and [Process]: the reference is resolved to the target item before processors run, so the processor would overwrite it. Use [Reference] on one member and [Process] on another.");
                continue;
            }

            if (member.Property is null)
            {
                Fail("BEVEL081", "the member must be a public property (or a constructor parameter backed by one).");
                continue;
            }

            if (attr.Source is null)
            {
                Fail("BEVEL087",
                    "a member-level processor needs the name of its source member, for example [Process<T>(nameof(Body))]. Use the parameterless [Process<T>] only on the item type.");
                continue;
            }

            var sourceProp = type.GetProperty(attr.Source, flags);
            if (sourceProp is null || !sourceProp.CanRead)
            {
                Fail("BEVEL081",
                    $"source member '{attr.Source}' does not exist on '{type.Name}' (it must be a public readable property).");
                continue;
            }

            if (processedNames.Contains(sourceProp.Name))
            {
                Fail("BEVEL082",
                    sourceProp.Name.Equals(member.Name, StringComparison.OrdinalIgnoreCase)
                        ? $"a member cannot be its own source ('{attr.Source}')."
                        : $"source member '{sourceProp.Name}' is itself processed. Processors cannot be chained; process '{member.Name}' from a member that is not processed.");
                continue;
            }

            var processorType = attr.ProcessorType;
            var interfaces = processorType.GetInterfaces()
                .Where(static i => i.IsGenericType && i.GetGenericTypeDefinition() == typeof(IProcessor<,>)).ToList();
            if (processorType.IsAbstract || processorType.IsInterface || processorType.IsGenericTypeDefinition ||
                !processorType.IsClass)
            {
                Fail("BEVEL083", $"processor '{processorType.FullName}' must be a non-abstract, non-generic class.");
                continue;
            }

            if (interfaces.Count != 1)
            {
                Fail("BEVEL083",
                    interfaces.Count == 0
                        ? $"processor '{processorType.FullName}' does not implement IProcessor<TSource, TResult>."
                        : $"processor '{processorType.FullName}' implements IProcessor<TSource, TResult> {interfaces.Count} times; it must implement it exactly once.");
                continue;
            }

            var args = interfaces[0].GetGenericArguments();
            var sourceType = sourceProp.PropertyType;
            var targetType = member.Property.PropertyType;
            var resultOk = targetType.IsAssignableFrom(args[1]) ||
                           Nullable.GetUnderlyingType(targetType) is { } under && under.IsAssignableFrom(args[1]);
            if (!args[0].IsAssignableFrom(sourceType) || !resultOk)
            {
                static string N(Type t) => PrebuildCodeGenerator.FormatCSharpType(t).Replace("global::", "");
                Fail("BEVEL084", !args[0].IsAssignableFrom(sourceType)
                    ? $"processor '{processorType.Name}' takes '{N(args[0])}', but source member '{sourceProp.Name}' is '{N(sourceType)}'."
                    : $"processor '{processorType.Name}' returns '{N(args[1])}', which is not assignable to member '{member.Name}' of type '{N(targetType)}'.");
                continue;
            }

            var created = host.CreateLoader(processorType, compilation, errors, "Processor", "BEVEL086", "BEVEL086",
                type);
            if (created is null)
            {
                failed = true;
                continue;
            }

            owned.Add(new LoaderLease(created.Value.Scope, created.Value.Instance));
            result.Add(new ProcessorBinding(member.Property.Name, sourceProp.Name, sourceType, args[1], processorType,
                created.Value.Instance, interfaces[0].GetMethod(nameof(IProcessor<object, object>.Process))!));
        }

        var typeBound = new List<TypeProcessorBinding>();
        foreach (var attr in typeAttrs)
        {
            var where = $"[Process<{attr.ProcessorType.Name}>] on '{type.Name}'";

            void Fail(string id, string message)
            {
                failed = true;
                errors.Add(Diagnostic(compilation, id, $"{where}: {message}", type));
            }

            if (attr.Source is not null)
            {
                Fail("BEVEL087",
                    $"a type-level processor takes no source member (got '{attr.Source}'). Use [Process<T>] without arguments on the item type.");
                continue;
            }

            var processorType = attr.ProcessorType;
            if (processorType.IsAbstract || processorType.IsInterface || processorType.IsGenericTypeDefinition ||
                !processorType.IsClass)
            {
                Fail("BEVEL083", $"processor '{processorType.FullName}' must be a non-abstract, non-generic class.");
                continue;
            }

            var interfaces = processorType.GetInterfaces()
                .Where(static i => i.IsGenericType && i.GetGenericTypeDefinition() == typeof(IProcessor<>)).ToList();
            if (interfaces.Count != 1)
            {
                Fail("BEVEL083",
                    interfaces.Count == 0
                        ? $"processor '{processorType.FullName}' does not implement IProcessor<{type.Name}>."
                        : $"processor '{processorType.FullName}' implements IProcessor<TItem> {interfaces.Count} times; it must implement it exactly once.");
                continue;
            }

            if (interfaces[0].GetGenericArguments()[0] != type)
            {
                Fail("BEVEL084",
                    $"processor '{processorType.Name}' processes '{interfaces[0].GetGenericArguments()[0].Name}', but the item type is '{type.Name}'.");
                continue;
            }

            var created = host.CreateLoader(processorType, compilation, errors, "Processor", "BEVEL086", "BEVEL086",
                type);
            if (created is null)
            {
                failed = true;
                continue;
            }

            owned.Add(new LoaderLease(created.Value.Scope, created.Value.Instance));
            typeBound.Add(new TypeProcessorBinding(processorType, created.Value.Instance,
                interfaces[0].GetMethod(nameof(IProcessor<object>.Process))!));
        }

        var postBound = new List<PostProcessorBinding>();
        foreach (var attr in postAttrs)
        {
            var where = $"[PostProcess<{attr.ProcessorType.Name}>] on '{type.Name}'";

            void Fail(string message)
            {
                failed = true;
                errors.Add(Diagnostic(compilation, "BEVEL096", $"{where}: {message}", type));
            }

            var processorType = attr.ProcessorType;
            if (processorType.IsAbstract || processorType.IsInterface || processorType.IsGenericTypeDefinition ||
                !processorType.IsClass)
            {
                Fail($"post-processor '{processorType.FullName}' must be a non-abstract, non-generic class.");
                continue;
            }

            var interfaces = processorType.GetInterfaces()
                .Where(static i => i.IsGenericType && i.GetGenericTypeDefinition() == typeof(IDatasetProcessor<>))
                .ToList();
            if (interfaces.Count != 1)
            {
                Fail(interfaces.Count == 0
                    ? $"post-processor '{processorType.FullName}' does not implement IDatasetProcessor<{type.Name}>."
                    : $"post-processor '{processorType.FullName}' implements IDatasetProcessor<TItem> {interfaces.Count} times; it must implement it exactly once.");
                continue;
            }

            if (interfaces[0].GetGenericArguments()[0] != type)
            {
                Fail(
                    $"post-processor '{processorType.Name}' processes '{interfaces[0].GetGenericArguments()[0].Name}', but the item type is '{type.Name}'.");
                continue;
            }

            var created = host.CreateLoader(processorType, compilation, errors, "Post-processor", "BEVEL086",
                "BEVEL086", type);
            if (created is null)
            {
                failed = true;
                continue;
            }

            owned.Add(new LoaderLease(created.Value.Scope, created.Value.Instance));
            postBound.Add(new PostProcessorBinding(processorType, type, created.Value.Instance,
                interfaces[0].GetMethod(nameof(IDatasetProcessor<object>.Process))!));
        }

        if (owned.Count > 0) lease = new LoaderLease(host.Services.CreateAsyncScope(), new LeaseSet(owned));
        if (failed) result.Clear();
        else
        {
            typeProcessors = typeBound;
            postProcessors = postBound;
        }

        return result;
    }

    /// <summary>
    ///     Type-level [Process] attributes in run order: ascending <c>Order</c>, then the order the attributes are
    ///     written in the source (taken from Roslyn, because reflection does not promise attribute order).
    /// </summary>
    private static List<ProcessAttributeBase> OrderedTypeProcessors(Type type, CSharpCompilation compilation)
    {
        var attrs = type.GetCustomAttributes<ProcessAttributeBase>(false).ToList();
        if (attrs.Count < 2) return attrs;
        var written = compilation.GetTypeByMetadataName(type.FullName ?? "")?.GetAttributes()
            .Where(static a => a.AttributeClass is { Name: "ProcessAttribute", TypeArguments.Length: 1 } c &&
                               IsBevelAttribute(c))
            .Select(static a => a.AttributeClass!.TypeArguments[0].ToDisplayString())
            .ToList() ?? [];

        int Position(ProcessAttributeBase a)
        {
            var i = written.IndexOf((a.ProcessorType.FullName ?? "").Replace('+', '.'));
            return i < 0 ? int.MaxValue : i;
        }

        return attrs.OrderBy(static a => a.Order).ThenBy(Position).ToList();
    }

    /// <summary>Type-level [PostProcess] attributes in run order (<c>Order</c>, then source order).</summary>
    private static List<PostProcessAttributeBase> OrderedPostProcessors(Type type, CSharpCompilation compilation)
    {
        var attrs = type.GetCustomAttributes<PostProcessAttributeBase>(false).ToList();
        if (attrs.Count < 2) return attrs;
        var written = compilation.GetTypeByMetadataName(type.FullName ?? "")?.GetAttributes()
            .Where(static a => a.AttributeClass is { Name: "PostProcessAttribute", TypeArguments.Length: 1 } c &&
                               IsBevelAttribute(c))
            .Select(static a => a.AttributeClass!.TypeArguments[0].ToDisplayString())
            .ToList() ?? [];

        int Position(PostProcessAttributeBase a)
        {
            var i = written.IndexOf((a.ProcessorType.FullName ?? "").Replace('+', '.'));
            return i < 0 ? int.MaxValue : i;
        }

        return attrs.OrderBy(static a => a.Order).ThenBy(Position).ToList();
    }

    private static List<GraphNode> DiscoverLoaders(
        Assembly assembly,
        CSharpCompilation compilation,
        BevelBuildHost host,
        Dictionary<IBevelDataLoader, LoaderLease> scopes,
        List<BevelDiagnostic> errors)
    {
        var list = new List<GraphNode>();
        foreach (var type in assembly.GetTypes())
        {
            foreach (var src in type.GetCustomAttributes<DataSourceAttribute>(false))
            {
                var conflicts = new List<string>();
                var refs = BevelBinding.GetReferences(type, conflicts);
                foreach (var conflict in conflicts)
                    if (!errors.Any(e => e.Message == conflict))
                        errors.Add(Diagnostic(compilation, "BEVEL078", conflict, type));

                var processors = PlanProcessors(type, compilation, host, errors, out var typeProcessors,
                    out var postProcessors, out var processorLease);
                var sourceLoader = new BevelDataSourceLoader(type, src)
                {
                    SourceDirectory = DeclaringDirectory(compilation, type, src), Processors = processors,
                    TypeProcessors = typeProcessors, PostProcessors = postProcessors
                };
                if (processorLease is not null) scopes[sourceLoader] = processorLease;
                list.Add(new GraphNode(
                    src.Name,
                    sourceLoader,
                    src.LoadOrder,
                    src.HasLoadOrder,
                    type.GetCustomAttributes<DependsOnAttribute>()
                        .SelectMany(static a => a.DatasetNames)
                        .Where(static n => !string.IsNullOrWhiteSpace(n))
                        .Distinct(StringComparer.OrdinalIgnoreCase)
                        .ToArray(),
                    refs,
                    type,
                    type,
                    null,
                    false));
            }

            if (type.IsAbstract || type.IsInterface || !typeof(IBevelDataLoader).IsAssignableFrom(type)) continue;

            var created = host.CreateLoader(type, compilation, errors);
            if (created is null) continue;
            var instance = (IBevelDataLoader)created.Value.Instance;
            scopes[instance] = new LoaderLease(created.Value.Scope, instance);

            var dataSetAttr = type.GetCustomAttribute<DataSetAttribute>();
            var name = !string.IsNullOrWhiteSpace(dataSetAttr?.Name) ? dataSetAttr.Name! : instance.Name;
            var orderAttr = type.GetCustomAttribute<LoadOrderAttribute>();
            var order = orderAttr?.LoadOrder ?? 0;
            var deps = type.GetCustomAttributes<DependsOnAttribute>()
                .SelectMany(static a => a.DatasetNames)
                .Where(static n => !string.IsNullOrWhiteSpace(n))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToArray();
            var (item, isCollection) = DataGraph.InspectLoaderType(type);

            list.Add(new GraphNode(
                name,
                instance,
                order,
                orderAttr is not null,
                deps,
                [],
                type,
                item,
                isCollection,
                false));
        }

        return list;
    }

    /// <summary>Bevel's baseline usings followed by the project's, without duplicates.</summary>
    internal static List<string> BuildUsingLines(PrebuildOptions options)
    {
        var lines = new List<string>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var directive in BaselineUsings.Select(static n => new PrebuildUsing(n).ToDirective())
                     .Concat(options.Usings.Select(static u => u.ToDirective())))
            if (seen.Add(directive))
                lines.Add(directive);

        return lines;
    }

    internal static CSharpParseOptions CreateParseOptions(PrebuildOptions options)
    {
        var version = !string.IsNullOrWhiteSpace(options.LangVersion) &&
                      LanguageVersionFacts.TryParse(options.LangVersion, out var parsed)
            ? parsed
            : LanguageVersion.Latest;
        var symbols = (options.DefineConstants ?? "")
            .Split([';', ',', ' '], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return new CSharpParseOptions(version).WithPreprocessorSymbols(symbols);
    }

    internal static NullableContextOptions ParseNullable(string? value)
    {
        return value?.Trim().ToLowerInvariant() switch
        {
            "disable" => NullableContextOptions.Disable,
            "warnings" => NullableContextOptions.Warnings,
            "annotations" => NullableContextOptions.Annotations,
            _ => NullableContextOptions.Enable
        };
    }

    private static string? ExtractMissingName(Diagnostic d)
    {
        var m = System.Text.RegularExpressions.Regex.Match(d.GetMessage(CultureInfo.InvariantCulture), "'([^']+)'");
        if (!m.Success) return null;
        var name = m.Groups[1].Value;
        var lt = name.IndexOf('<');
        if (lt >= 0) name = name[..lt];
        var dot = name.LastIndexOf('.');
        if (dot >= 0) name = name[(dot + 1)..];
        return name.Length == 0 ? null : name;
    }

    private static List<(string Ns, string Assembly)> FindPublicTypes(Compilation compilation, string name,
        Dictionary<string, List<(string Ns, string Assembly)>> cache)
    {
        if (cache.TryGetValue(name, out var hit)) return hit;
        var found = new List<(string Ns, string Assembly)>();
        cache[name] = found;
        var visited = 0;
        foreach (var reference in compilation.References)
        {
            if (compilation.GetAssemblyOrModuleSymbol(reference) is not IAssemblySymbol assembly) continue;
            var stack = new Stack<INamespaceSymbol>();
            stack.Push(assembly.GlobalNamespace);
            while (stack.Count > 0 && visited++ < 20000)
            {
                var ns = stack.Pop();
                if (!ns.IsGlobalNamespace && ns.GetTypeMembers(name).Any(static t =>
                        t.DeclaredAccessibility == Accessibility.Public) ||
                    !ns.IsGlobalNamespace && ns.GetTypeMembers().Any(t =>
                        t.DeclaredAccessibility == Accessibility.Public && t.MetadataName.StartsWith(name + "`", StringComparison.Ordinal)))
                {
                    var full = ns.ToDisplayString();
                    if (!found.Any(f => f.Ns == full)) found.Add((full, assembly.Name));
                }

                foreach (var child in ns.GetNamespaceMembers()) stack.Push(child);
            }
        }

        found.Sort(static (a, b) => string.CompareOrdinal(a.Ns, b.Ns));
        return found;
    }

    private static string FormatMsBuildDiagnostic(Diagnostic d)
    {
        var span = d.Location.GetLineSpan();
        var path = string.IsNullOrWhiteSpace(span.Path) ? "BevelPrebuild" : span.Path;
        var line = span.StartLinePosition.Line + 1;
        var col = span.StartLinePosition.Character + 1;
        return $"{path}({line},{col}): error {d.Id}: {d.GetMessage()}";
    }
}

public sealed class PrebuildCompilationException : Exception
{
    public PrebuildCompilationException(IReadOnlyList<string> errors)
        : base("Bevel prebuild compilation failed." + Environment.NewLine + string.Join(Environment.NewLine, errors))
    {
        Errors = errors;
    }

    public IReadOnlyList<string> Errors { get; }
}

/// <summary>
///     Owns what a loader needs while it runs: its DI scope and the instance created with ActivatorUtilities (the loader
///     itself, or the custom grouper of a group dataset). ActivatorUtilities does not hand ownership to the scope, so
///     disposal is explicit: <see cref="IAsyncDisposable" /> is preferred over <see cref="IDisposable" />.
/// </summary>
/// <summary>Disposes several leases (one per processor) as one.</summary>
internal sealed class LeaseSet(List<LoaderLease> leases) : IAsyncDisposable
{
    public async ValueTask DisposeAsync()
    {
        foreach (var lease in leases) await lease.DisposeAsync();
    }
}

internal sealed class LoaderLease(AsyncServiceScope scope, object? owned)
{
    private bool _disposed;

    public AsyncServiceScope Scope { get; } = scope;

    public async ValueTask DisposeAsync()
    {
        if (_disposed) return;
        _disposed = true;
        try
        {
            switch (owned)
            {
                case IAsyncDisposable asyncDisposable:
                    await asyncDisposable.DisposeAsync();
                    break;
                case IDisposable disposable:
                    disposable.Dispose();
                    break;
            }
        }
        finally
        {
            await Scope.DisposeAsync();
        }
    }
}
