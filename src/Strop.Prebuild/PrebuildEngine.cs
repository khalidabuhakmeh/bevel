using System.Reflection;
using System.Runtime.Loader;
using System.Text;
using System.Text.Json;
using System.Xml.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Strop.Prebuild;

/// <summary>
/// Compiles project <c>Data/*.cs</c> loaders, executes them in dependency order alongside any
/// declarative <c>strop.json</c> datasets, and emits <c>StropData.g.cs</c>.
/// </summary>
public static class PrebuildEngine
{
    public static async Task<PrebuildResult> RunAsync(
        PrebuildOptions options,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(options);

        var projectDir = Path.GetFullPath(options.ProjectDirectory);
        var outputDir = Path.GetFullPath(options.OutputDirectory);
        Directory.CreateDirectory(outputDir);

        var generatedFile = Path.Combine(outputDir, "StropData.g.cs");
        var manifestPath = Path.Combine(projectDir, "strop.json");
        var hasManifest = File.Exists(manifestPath);
        var sourceFiles = options.SourceFiles
            .Where(File.Exists)
            .Select(Path.GetFullPath)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(static p => p, StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (sourceFiles.Count == 0 && !hasManifest)
        {
            if (File.Exists(generatedFile))
            {
                File.Delete(generatedFile);
            }
            return new PrebuildResult(false, generatedFile, [], []);
        }

        var environmentName = StropBuildHost.ResolveEnvironmentName(options.EnvironmentName);
        var configuration = StropBuildHost.BuildConfiguration(projectDir, environmentName, options.UserSecretsId, options.UserSecretsRoot);
        var loadContext = new StropLoadContext(projectDir, configuration, environmentName, null);
        var datasets = new List<LoadedDataSet>();

        Task LoadManifestAsync() => hasManifest
            ? LoadFromManifestAsync(manifestPath, loadContext, datasets, cancellationToken)
            : Task.CompletedTask;

        if (sourceFiles.Count > 0)
        {
            var manifestNames = hasManifest ? await ReadManifestNamesAsync(manifestPath, cancellationToken) : [];
            // The graph is validated before the manifest is loaded or any loader runs.
            await CompileAndRunLoadersAsync(sourceFiles, options, projectDir, configuration, environmentName, loadContext, datasets, manifestNames, LoadManifestAsync, cancellationToken);
        }
        else
        {
            await LoadManifestAsync();
        }

        if (datasets.Count == 0)
        {
            if (File.Exists(generatedFile))
            {
                File.Delete(generatedFile);
            }
            return new PrebuildResult(false, generatedFile, [], loadContext.Diagnostics);
        }

        var nameErrors = PrebuildCodeGenerator.CheckTypeNames(datasets, options.RootNamespace, options.InterfaceName, options.ClassName).ToList();
        if (nameErrors.Count == 0)
        {
            nameErrors.AddRange(PrebuildCodeGenerator.CheckPropertyNames(datasets, options.InterfaceName, options.ClassName));
        }
        if (nameErrors.Count > 0)
        {
            throw new StropDataGraphException(nameErrors);
        }

        ValidateSnapshots(datasets);

        var code = PrebuildCodeGenerator.Generate(
            options.RootNamespace,
            options.InterfaceName,
            options.ClassName,
            datasets);

        var regenerated = true;
        if (!options.Force && File.Exists(generatedFile))
        {
            var existing = await File.ReadAllTextAsync(generatedFile, cancellationToken);
            if (string.Equals(existing, code, StringComparison.Ordinal))
            {
                regenerated = false;
            }
        }

        if (regenerated)
        {
            await File.WriteAllTextAsync(generatedFile, code, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false), cancellationToken);
        }

        return new PrebuildResult(
            regenerated,
            generatedFile,
            datasets.Select(static d => d.PropertyName).ToList(),
            loadContext.Diagnostics);
    }

    /// <summary>
    /// Proves every dataset survives serialize → deserialize → re-serialize with the snapshot options, so the
    /// generated hydration code returns exactly what the loaders produced. Fails the build otherwise.
    /// </summary>
    private static void ValidateSnapshots(IReadOnlyList<LoadedDataSet> datasets)
    {
        var options = PrebuildSerialization.CreateOptions(datasets);
        var errors = new List<StropDiagnostic>();
        foreach (var ds in datasets)
        {
            var problem = PrebuildCodeGenerator.CheckReferenceShape(ds) ?? PrebuildSerialization.RoundTrip(ds, options);
            if (problem is not { } p)
            {
                continue;
            }
            errors.Add(ds.Location is { } l
                ? new StropDiagnostic(p.Id, true, p.Message, l.File, l.Line, l.Col)
                : new StropDiagnostic(p.Id, true, p.Message));
        }
        if (errors.Count > 0)
        {
            throw new StropDataGraphException(errors);
        }
    }

    private static async Task<IReadOnlyList<string>> ReadManifestNamesAsync(string manifestPath, CancellationToken cancellationToken)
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
        StropLoadContext context,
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

        if (!doc.RootElement.TryGetProperty("datasets", out var dsElement) || dsElement.ValueKind != JsonValueKind.Object)
        {
            return;
        }

        foreach (var prop in dsElement.EnumerateObject())
        {
            var name = prop.Name;
            var cfg = prop.Value;
            var format = cfg.TryGetProperty("format", out var fProp) ? fProp.GetString()?.ToLowerInvariant() : null;
            var path = cfg.TryGetProperty("path", out var pProp) ? pProp.GetString() : null;
            if (cfg.TryGetProperty("routePattern", out _) || cfg.TryGetProperty("routeKey", out _))
            {
                throw new InvalidOperationException(
                    $"STROP030: Dataset '{name}' in strop.json declares 'routePattern'/'routeKey', which are no longer supported. " +
                    "Routes now live only at the mapping site: app.MapStatic<TPage>(\"/pattern/{Token}\", (ISiteData d) => d.Items) in Program.cs. " +
                    "Remove these properties from strop.json and use ISiteLinks (Links.To<TPage>(...)) to build links.");
            }

            if (string.IsNullOrWhiteSpace(format) || string.IsNullOrWhiteSpace(path))
            {
                throw new InvalidOperationException($"Dataset '{name}' in strop.json must specify both 'format' and 'path'.");
            }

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
                        loadedType = typeof(IReadOnlyList<StropMarkdownDocument>);
                    }
                    else
                    {
                        var singleDoc = await context.ReadMarkdownAsync(path, cancellationToken: cancellationToken);
                        loadedValue = singleDoc;
                        loadedType = typeof(StropMarkdownDocument);
                    }
                    break;

                case "json":
                    if (Directory.Exists(resolved))
                    {
                        var list = await context.ReadJsonDirectoryAsync<JsonElement>(path, cancellationToken: cancellationToken);
                        loadedValue = list;
                        loadedType = typeof(IReadOnlyList<JsonElement>);
                    }
                    else
                    {
                        var element = await context.ReadJsonAsync<JsonElement>(path, cancellationToken: cancellationToken);
                        loadedValue = element;
                        loadedType = typeof(JsonElement);
                    }
                    break;

                case "yaml":
                case "yml":
                    if (Directory.Exists(resolved))
                    {
                        var list = await context.ReadYamlDirectoryAsync<Dictionary<string, string>>(path, cancellationToken: cancellationToken);
                        loadedValue = list;
                        loadedType = typeof(IReadOnlyList<Dictionary<string, string>>);
                    }
                    else
                    {
                        var dict = await context.ReadYamlAsync<Dictionary<string, string>>(path, cancellationToken: cancellationToken);
                        loadedValue = dict;
                        loadedType = typeof(Dictionary<string, string>);
                    }
                    break;

                case "xml":
                    var elementName = cfg.TryGetProperty("element", out var eProp) ? eProp.GetString() : null;
                    if (string.IsNullOrWhiteSpace(elementName))
                    {
                        var xdoc = await context.ReadXmlDocumentAsync(path, cancellationToken);
                        var root = xdoc.Root ?? throw new InvalidOperationException($"XML file '{path}' has no root element.");
                        loadedValue = ConvertXElement(root);
                        loadedType = typeof(StropXmlNode);
                    }
                    else
                    {
                        var nodes = await context.ReadXmlElementsAsync(path, elementName, ConvertXElement, cancellationToken);
                        loadedValue = nodes;
                        loadedType = typeof(IReadOnlyList<StropXmlNode>);
                    }
                    break;

                default:
                    throw new InvalidOperationException($"Unsupported strop.json dataset format '{format}' for dataset '{name}'.");
            }

            SetDataset(context, datasets, name, loadedType, loadedValue);
        }
    }

    private static StropXmlNode ConvertXElement(XElement element)
    {
        var attrs = element.Attributes()
            .ToDictionary(static a => a.Name.LocalName, static a => a.Value, StringComparer.OrdinalIgnoreCase);
        var children = element.Elements().Select(ConvertXElement).ToList();
        var value = children.Count == 0 ? element.Value : string.Empty;
        return new StropXmlNode(element.Name.LocalName, value, attrs, children);
    }

    private static async Task CompileAndRunLoadersAsync(
        IReadOnlyList<string> sourceFiles,
        PrebuildOptions options,
        string projectDir,
        IConfiguration configuration,
        string environmentName,
        StropLoadContext context,
        List<LoadedDataSet> datasets,
        IReadOnlyList<string> manifestNames,
        Func<Task> loadManifest,
        CancellationToken cancellationToken)
    {
        var syntaxTrees = new List<SyntaxTree>(sourceFiles.Count + 1);
        foreach (var file in sourceFiles)
        {
            var text = await File.ReadAllTextAsync(file, cancellationToken);
            syntaxTrees.Add(CSharpSyntaxTree.ParseText(
                text,
                new CSharpParseOptions(LanguageVersion.Latest),
                path: file,
                encoding: Encoding.UTF8));
        }

        syntaxTrees.Add(CSharpSyntaxTree.ParseText(
            """
            global using System;
            global using System.Collections.Generic;
            global using System.IO;
            global using System.Linq;
            global using System.Threading;
            global using System.Threading.Tasks;
            global using Strop;
            """,
            new CSharpParseOptions(LanguageVersion.Latest),
            path: "__StropPrebuildUsings.g.cs",
            encoding: Encoding.UTF8));

        var referencePaths = options.ReferencePaths;
        var references = BuildMetadataReferences(referencePaths);
        var compilation = CSharpCompilation.Create(
            assemblyName: $"StropPrebuild_{Guid.NewGuid():N}",
            syntaxTrees: syntaxTrees,
            references: references,
            options: new CSharpCompilationOptions(
                OutputKind.DynamicallyLinkedLibrary,
                nullableContextOptions: NullableContextOptions.Enable));

        await using var peStream = new MemoryStream();
        var emitResult = compilation.Emit(peStream, cancellationToken: cancellationToken);
        if (!emitResult.Success)
        {
            var errors = emitResult.Diagnostics
                .Where(static d => d.Severity == DiagnosticSeverity.Error)
                .Select(FormatMsBuildDiagnostic)
                .ToList();
            throw new PrebuildCompilationException(errors);
        }

        peStream.Position = 0;
        var alc = new PrebuildAssemblyLoadContext(referencePaths, options.RuntimeAssetPaths);
        StropBuildHost? host = null;
        var scopes = new Dictionary<IStropDataLoader, AsyncServiceScope>(ReferenceEqualityComparer.Instance);
        try
        {
            var assembly = alc.LoadFromStream(peStream);
            var errors = new List<StropDiagnostic>();
            host = StropBuildHost.Create(assembly, compilation, options, projectDir, context, configuration, environmentName, errors);
            if (host is null)
            {
                throw new StropDataGraphException(errors);
            }
            context.Services = host.Services;

            var discovered = DiscoverLoaders(assembly, compilation, host, scopes, errors);
            if (errors.Count > 0)
            {
                throw new StropDataGraphException(errors);
            }
            var nodes = manifestNames
                .Select(static n => new GraphNode(n, null, 0, false, [], [], null, null, null, PreResolved: true))
                .Concat(discovered)
                .ToList();

            var plan = DataGraph.Build(nodes, type => Locate(compilation, type));
            foreach (var w in plan.Warnings)
            {
                context.Log(w.ToString());
            }
            context.Log(DataGraph.Describe(plan, manifestNames));

            // Reference members must be storable as keys; check before loaders run (binding would fail first otherwise).
            var shapeErrors = new List<StropDiagnostic>();
            foreach (var node in plan.Ordered.Where(static n => n.References.Count > 0 && n.ItemType is not null))
            {
                var bindings = node.References.Select(r => new RefBinding(node.ItemType!, r, MemberType(node.ItemType!, r.Member), node.Name)).ToList();
                if (PrebuildCodeGenerator.CheckReferenceShape(node.Name, bindings) is { } problem)
                {
                    shapeErrors.Add(Locate(compilation, node.DeclaringType) is { } l
                        ? new StropDiagnostic(problem.Id, true, problem.Message, l.File, l.Line, l.Col)
                        : new StropDiagnostic(problem.Id, true, problem.Message));
                }
            }
            if (shapeErrors.Count > 0)
            {
                throw new StropDataGraphException(shapeErrors);
            }

            await loadManifest();

            foreach (var descriptor in plan.Ordered)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var instance = descriptor.Instance!;
                scopes.TryGetValue(instance, out var scope);
                context.Services = scopes.ContainsKey(instance) ? scope.ServiceProvider : host.Services;
                try
                {
                    var value = await instance.LoadAsync(context, cancellationToken);
                    SetDataset(context, datasets, descriptor.Name, instance.DataType, value, descriptor, compilation);
                }
                finally
                {
                    context.Services = host.Services;
                    if (scopes.Remove(instance))
                    {
                        await scope.DisposeAsync();
                    }
                }
            }
        }
        finally
        {
            foreach (var scope in scopes.Values)
            {
                await scope.DisposeAsync();
            }
            if (host is not null)
            {
                await host.DisposeAsync();
            }
            alc.Unload();
        }
    }

    private static void SetDataset(
        StropLoadContext context,
        List<LoadedDataSet> datasets,
        string name,
        Type dataType,
        object? value,
        GraphNode? node = null,
        CSharpCompilation? compilation = null)
    {
        // Note: context holds datasets by name for downstream loaders
        var existingIdx = datasets.FindIndex(d => string.Equals(d.PropertyName, name, StringComparison.OrdinalIgnoreCase));
        var owner = node?.ItemType;
        var bindings = owner is null || node is null
            ? []
            : node.References.Select(r => new RefBinding(owner, r, MemberType(owner, r.Member), name)).ToList();
        var entry = new LoadedDataSet(name, dataType, value)
        {
            Bindings = bindings,
            DeclaringType = node?.DeclaringType,
            Location = compilation is null ? null : Locate(compilation, node?.DeclaringType)
        };
        if (existingIdx >= 0)
        {
            datasets[existingIdx] = entry;
        }
        else
        {
            datasets.Add(entry);
        }

        var setMethod = typeof(StropLoadContext).GetMethod("Set", BindingFlags.Instance | BindingFlags.NonPublic);
        setMethod?.Invoke(context, [name, value]);
    }

    private static Type MemberType(Type owner, string member)
    {
        const BindingFlags flags = BindingFlags.Public | BindingFlags.Instance | BindingFlags.IgnoreCase;
        return owner.GetProperty(member, flags)?.PropertyType
            ?? owner.GetConstructors().SelectMany(static c => c.GetParameters())
                .FirstOrDefault(p => string.Equals(p.Name, member, StringComparison.OrdinalIgnoreCase))?.ParameterType
            ?? typeof(object);
    }

    private static List<MetadataReference> BuildMetadataReferences(IReadOnlyList<string> referencePaths)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var refs = new List<MetadataReference>();

        void TryAdd(string path)
        {
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
            {
                return;
            }
            var fileName = Path.GetFileName(path);
            if (seen.Add(fileName))
            {
                refs.Add(MetadataReference.CreateFromFile(path));
            }
        }

        if (referencePaths.Count > 0)
        {
            foreach (var path in referencePaths)
            {
                TryAdd(path);
            }
            TryAdd(typeof(IStropDataLoader).Assembly.Location);
            return refs;
        }

        // Fallback when invoked standalone (e.g. unit tests) without MSBuild reference paths.
        TryAdd(typeof(object).Assembly.Location);
        TryAdd(typeof(IStropDataLoader).Assembly.Location);
        TryAdd(typeof(Enumerable).Assembly.Location);

        var tpa = AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") as string;
        if (!string.IsNullOrWhiteSpace(tpa))
        {
            foreach (var path in tpa.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
            {
                TryAdd(path);
            }
        }

        return refs;
    }

    internal static (string File, int Line, int Col)? Locate(CSharpCompilation compilation, Type? type)
    {
        if (type?.FullName is null)
        {
            return null;
        }
        var symbol = compilation.GetTypeByMetadataName(type.FullName);
        var loc = symbol?.Locations.FirstOrDefault(static l => l.IsInSource);
        if (loc is null)
        {
            return null;
        }
        var span = loc.GetLineSpan();
        return (span.Path, span.StartLinePosition.Line + 1, span.StartLinePosition.Character + 1);
    }

    /// <summary>Directory of the source file holding this [StropDataSource] attribute (null if not found).</summary>
    private static string? DeclaringDirectory(CSharpCompilation compilation, Type type, StropDataSourceAttribute src)
    {
        if (type.FullName is null)
        {
            return null;
        }
        // Reflection and Roslyn metadata names agree (nested types use '+'), so pass FullName through unchanged.
        var symbol = compilation.GetTypeByMetadataName(type.FullName);
        if (symbol is null)
        {
            return null;
        }
        foreach (var attr in symbol.GetAttributes())
        {
            if (attr.AttributeClass?.Name is not ("StropDataSourceAttribute" or "StropDataSource")
                || attr.ConstructorArguments.Length == 0
                || !string.Equals(attr.ConstructorArguments[0].Value as string, src.Name, StringComparison.Ordinal))
            {
                continue;
            }
            var path = attr.ApplicationSyntaxReference?.SyntaxTree.FilePath;
            if (!string.IsNullOrEmpty(path))
            {
                return Path.GetDirectoryName(Path.GetFullPath(path));
            }
        }
        return null;
    }

    private static List<GraphNode> DiscoverLoaders(
        Assembly assembly,
        CSharpCompilation compilation,
        StropBuildHost host,
        Dictionary<IStropDataLoader, AsyncServiceScope> scopes,
        List<StropDiagnostic> errors)
    {
        var list = new List<GraphNode>();
        foreach (var type in assembly.GetTypes())
        {
            foreach (var src in type.GetCustomAttributes<StropDataSourceAttribute>(inherit: false))
            {
                list.Add(new GraphNode(
                    src.Name,
                    new StropDataSourceLoader(type, src) { SourceDirectory = DeclaringDirectory(compilation, type, src) },
                    src.Order,
                    src.HasOrder,
                    [],
                    StropBinding.GetReferences(type),
                    type,
                    type,
                    null,
                    PreResolved: false));
            }

            if (type.IsAbstract || type.IsInterface || !typeof(IStropDataLoader).IsAssignableFrom(type))
            {
                continue;
            }

            var created = host.CreateLoader(type, compilation, errors);
            if (created is null)
            {
                continue;
            }
            var instance = (IStropDataLoader)created.Value.Instance;
            scopes[instance] = created.Value.Scope;

            var dataSetAttr = type.GetCustomAttribute<StropDataSetAttribute>();
            var name = !string.IsNullOrWhiteSpace(dataSetAttr?.Name) ? dataSetAttr.Name! : instance.Name;
            var orderAttr = type.GetCustomAttribute<StropOrderAttribute>();
            var order = orderAttr?.Order ?? 0;
            var deps = type.GetCustomAttributes<StropDependsOnAttribute>()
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
                PreResolved: false));
        }
        return list;
    }

    private static string FormatMsBuildDiagnostic(Diagnostic d)
    {
        var span = d.Location.GetLineSpan();
        var path = string.IsNullOrWhiteSpace(span.Path) ? "StropPrebuild" : span.Path;
        var line = span.StartLinePosition.Line + 1;
        var col = span.StartLinePosition.Character + 1;
        return $"{path}({line},{col}): error {d.Id}: {d.GetMessage()}";
    }
}

public sealed class PrebuildCompilationException : Exception
{
    public PrebuildCompilationException(IReadOnlyList<string> errors)
        : base("Strop prebuild compilation failed." + Environment.NewLine + string.Join(Environment.NewLine, errors))
    {
        Errors = errors;
    }

    public IReadOnlyList<string> Errors { get; }
}
