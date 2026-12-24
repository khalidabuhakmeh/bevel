using System.Collections;
using System.Diagnostics;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using System.Xml.Linq;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Bevel;

/// <summary>Outcome of a single Development in-process data reload attempt.</summary>
internal sealed record DevDataReloadResult(
    bool Success,
    long ElapsedMs,
    long Generation,
    int DatasetCount,
    IReadOnlyCollection<string> InputFiles,
    IReadOnlyCollection<string> InputDirectories,
    IReadOnlyCollection<string> RecursiveDirectories,
    DevLiveError? Error = null)
{
    public static DevDataReloadResult Noop(long elapsedMs) =>
        new(true, elapsedMs, 0, 0, [], [], []);
}

/// <summary>
///     Development-only, zero-Roslyn in-process dataset reloader. Executes <c>bevel.json</c> datasets,
///     <c>[DataSource]</c> types, <c>IBevelDataLoader</c> implementations, processors, and <c>[GroupBy*]</c> loaders
///     directly against the already-compiled entry/data assemblies and atomically swaps snapshots on
///     <see cref="IBevelReloadableData" />. On any error, the previous healthy data stays live untouched.
/// </summary>
internal sealed class DevDataReloader(
    IServiceProvider rootServices,
    IHostEnvironment environment,
    IEnumerable<BevelRegisteredDataSource> dataSources,
    BevelDataChangeNotifier notifier,
    BevelStatsProvider statsProvider,
    ILoggerFactory loggerFactory)
{
    private readonly ILogger<DevDataReloader> _logger = loggerFactory.CreateLogger<DevDataReloader>();
    private readonly Dictionary<string, string> _sourceDirHints = new(StringComparer.OrdinalIgnoreCase);
    private bool _hintsLoaded;
    private readonly object _hintsLock = new();

    private void EnsureSourceDirHints(IEnumerable<BevelRegisteredDataSource> sources)
    {
        lock (_hintsLock)
        {
            if (_hintsLoaded) return;
            _hintsLoaded = true;
            foreach (var asm in sources.Select(static s => s.Assembly).Distinct())
            {
                var name = asm.GetName().Name;
                if (string.IsNullOrWhiteSpace(name)) continue;
                var path = Path.Combine(AppContext.BaseDirectory, name + ".bevel-provenance.json");
                if (!File.Exists(path)) continue;
                try
                {
                    var snap = JsonSerializer.Deserialize<BevelProvenanceSnapshot>(
                        File.ReadAllText(path), BevelProvenanceSnapshot.JsonOptions);
                    if (snap is null) continue;
                    foreach (var ds in snap.Datasets)
                    {
                        if (!string.IsNullOrWhiteSpace(ds.SourceDirectory))
                        {
                            _sourceDirHints[$"{name}:{ds.Name}"] = Path.GetFullPath(
                                Path.Combine(environment.ContentRootPath, ds.SourceDirectory));
                        }
                        else if (ds.Files.Count > 0 && !string.IsNullOrWhiteSpace(ds.DeclaredPath) &&
                                 ds.DeclaredPath.StartsWith("./", StringComparison.Ordinal))
                        {
                            // Fallback for provenance files written before SourceDirectory was added:
                            // infer the declaring directory from the first matched file path and DeclaredPath.
                            var inferred = InferSourceDirectory(environment.ContentRootPath, ds.DeclaredPath, ds.Files[0]);
                            if (inferred is not null)
                                _sourceDirHints[$"{name}:{ds.Name}"] = inferred;
                        }
                    }
                }
                catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
                {
                    _logger.LogDebug(ex, "Could not read provenance hints from {Path}", path);
                }
            }
        }
    }

    private static string? InferSourceDirectory(string contentRoot, string declaredPath, string firstFileRel)
    {
        var fileFull = Path.GetFullPath(Path.Combine(contentRoot, firstFileRel.Replace('/', Path.DirectorySeparatorChar)));
        var relSuffix = declaredPath[2..].Replace('/', Path.DirectorySeparatorChar).TrimEnd(Path.DirectorySeparatorChar);
        var idx = relSuffix.IndexOfAny(['*', '?']);
        if (idx >= 0)
        {
            var slash = relSuffix.LastIndexOf(Path.DirectorySeparatorChar, idx);
            relSuffix = slash >= 0 ? relSuffix[..slash] : "";
        }

        // Walk upward from the file's directory trying to match relSuffix.
        var dir = Path.GetDirectoryName(fileFull);
        while (dir is not null && BevelOutputSafety.IsSameOrUnder(contentRoot, dir))
        {
            if (relSuffix.Length == 0)
                return dir;
            if (dir.EndsWith(Path.DirectorySeparatorChar + relSuffix, StringComparison.OrdinalIgnoreCase))
                return dir[..^(relSuffix.Length + 1)];
            var candidate = Path.Combine(dir, relSuffix);
            if (File.Exists(candidate) || Directory.Exists(candidate))
                return dir;
            var parent = Path.GetDirectoryName(dir);
            if (parent == dir) break;
            dir = parent;
        }

        return null;
    }

    public async Task<DevDataReloadResult> ReloadAsync(CancellationToken cancellationToken = default)
    {
        var clock = Stopwatch.StartNew();
        var registered = dataSources.DistinctBy(static s => s.ImplementationType).ToList();
        if (registered.Count == 0) return DevDataReloadResult.Noop(clock.ElapsedMilliseconds);

        EnsureSourceDirHints(registered);

        var contentRoot = Path.GetFullPath(environment.ContentRootPath);
        var envName = environment.EnvironmentName;
        var config = BuildConfiguration(contentRoot, envName);

        var allInputFiles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var allInputDirs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var allRecursiveDirs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var totalDatasets = 0;
        long lastGen = notifier.Generation;

        var pendingCommits = new List<PendingCommit>();

        foreach (var src in registered)
        {
            if (rootServices.GetService(src.ImplementationType) is not IBevelReloadableData reloadable)
                continue;

            try
            {
                var commit = await LoadSourceAsync(src, reloadable, contentRoot, envName, config, cancellationToken);
                pendingCommits.Add(commit);
                foreach (var f in commit.Context.InputFiles) allInputFiles.Add(f);
                foreach (var d in commit.Context.InputDirectories) allInputDirs.Add(d);
                foreach (var r in commit.Context.RecursiveInputDirectories) allRecursiveDirs.Add(r);
                totalDatasets += commit.DatasetCount;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                var err = ToLiveError(ex, contentRoot);
                _logger.LogWarning("Bevel live reload failed ({Code}): {Message} — keeping previous data.",
                    err.Code, err.Message);
                return new DevDataReloadResult(false, clock.ElapsedMilliseconds, lastGen, 0,
                    allInputFiles, allInputDirs, allRecursiveDirs, err);
            }
        }

        if (pendingCommits.Count == 0)
            return DevDataReloadResult.Noop(clock.ElapsedMilliseconds);

        // Atomic commit: every registered data source loaded and serialized cleanly before any state swaps.
        foreach (var c in pendingCommits)
        {
            c.Reloadable.ApplySnapshots(c.Snapshots);
            var statsSnap = new BevelStatsSnapshot(clock.ElapsedMilliseconds, c.Context.DatasetStats, c.Context.WarningStats);
            var timingsSnap = new BevelTimingsSnapshot(clock.ElapsedMilliseconds,
                c.Context.DatasetStats.Select(static d => new BevelDatasetTimings(d.Name, d.LoadTime, d.ProcessorTime)).ToList());
            statsProvider.UpdateLive(c.AssemblyFullName, statsSnap, timingsSnap);
            TryWriteProvenanceSidecar(c.AssemblyName, c.Context.DatasetProvenance);
        }

        lastGen = notifier.Notify();
        _logger.LogInformation("Bevel live reload applied {Datasets} dataset(s) in {Ms} ms (gen #{Gen}).",
            totalDatasets, clock.ElapsedMilliseconds, lastGen);

        return new DevDataReloadResult(true, clock.ElapsedMilliseconds, lastGen, totalDatasets,
            allInputFiles, allInputDirs, allRecursiveDirs);
    }

    private async Task<PendingCommit> LoadSourceAsync(
        BevelRegisteredDataSource src,
        IBevelReloadableData reloadable,
        string contentRoot,
        string envName,
        IConfiguration config,
        CancellationToken ct)
    {
        var assembly = src.Assembly;
        var asmName = assembly.GetName().Name ?? "";
        var context = new BevelLoadContext(contentRoot, config, envName, null);
        var services = new ServiceCollection();
        services.AddSingleton(config);
        services.AddSingleton<IHostEnvironment>(new ReloadEnvironment(envName, contentRoot));
        services.AddSingleton(context);
        services.AddSingleton(loggerFactory);
        services.AddLogging();

        var startups = GetLoadableTypes(assembly)
            .Where(static t => !t.IsAbstract && !t.IsInterface && typeof(IBevelDataStartup).IsAssignableFrom(t))
            .OrderBy(static t => t.FullName, StringComparer.Ordinal)
            .ToList();

        if (startups.Count > 1)
            throw new DevReloadException("BEVEL040", $"Multiple IBevelDataStartup implementations found: {string.Join(", ", startups.Select(static t => t.Name))}.");

        if (startups.Count == 1)
        {
            var startup = (IBevelDataStartup)Activator.CreateInstance(startups[0])!;
            startup.ConfigureServices(services, config);
        }

        await using var sp = services.BuildServiceProvider();
        context.Services = sp;

        var datasets = new List<LoadedDataset>();
        var scopes = new Dictionary<IBevelDataLoader, LoaderLease>(ReferenceEqualityComparer.Instance);
        try
        {
            var manifestPath = Path.Combine(contentRoot, "bevel.json");
            var hasManifest = File.Exists(manifestPath);
            var manifestNames = hasManifest ? await ReadManifestNamesAsync(manifestPath, ct) : [];

            var nodes = new List<ReloadNode>();
            foreach (var n in manifestNames)
                nodes.Add(new ReloadNode(n, null, 0, false, [], [], null, null, null, true));

            var discovered = DiscoverLoaders(assembly, asmName, contentRoot, sp, scopes);
            var groupNodes = PlanGroups(discovered, manifestNames, sp, scopes);
            nodes.AddRange(discovered);
            nodes.AddRange(groupNodes);

            var ordered = TopoSort(nodes);

            if (hasManifest)
                await LoadFromManifestAsync(manifestPath, context, datasets, ct);

            foreach (var node in ordered)
            {
                ct.ThrowIfCancellationRequested();
                var instance = node.Instance!;
                scopes.TryGetValue(instance, out var lease);
                context.Services = lease is not null ? lease.Scope.ServiceProvider : sp;
                context.BeginDataset();
                var dsClock = Stopwatch.StartNew();
                try
                {
                    var value = await instance.LoadAsync(context, ct);
                    var owner = node.ItemType;
                    var bindings = owner is null
                        ? []
                        : node.References.Select(r => new ReloadRefBinding(owner, r, MemberType(owner, r.Member), node.Name)).ToList();

                    SetDataset(context, datasets, node.Name, instance.DataType, value, bindings, node.Group);

                    var (load, processing) = context.SplitTime(dsClock.Elapsed);
                    var files = context.EndDatasetWithFiles();
                    var kind = KindOf(instance, node);
                    context.DatasetStats.Add(new BevelDatasetStats(node.Name, kind, CountItems(value), files.Count,
                        context.RemovedCounts(node.Name), load, processing));

                    if (context.IsDevelopment)
                    {
                        var sourceLoader = instance as BevelDataSourceLoader;
                        var refs = node.References.Count > 0
                            ? node.References.Select(static r => new BevelReferenceLink(r.Member, r.Attr.Dataset)).ToList()
                            : null;
                        var itemSpans = sourceLoader?.BuildItemProvenance(value);
                        var singleSpan = sourceLoader?.SingleProvenance
                                         ?? (itemSpans is null && files.Count == 1
                                             ? new BevelSourceSpan(files[0], 1)
                                             : null);
                        string? relSourceDir = null;
                        if (sourceLoader?.SourceDirectory is { Length: > 0 } sd &&
                            BevelOutputSafety.IsSameOrUnder(contentRoot, sd))
                        {
                            relSourceDir = Path.GetRelativePath(contentRoot, sd).Replace('\\', '/');
                        }

                        context.DatasetProvenance.Add(new BevelDatasetProvenance(
                            node.Name, kind, sourceLoader?.SourcePath, files, singleSpan, itemSpans, refs, relSourceDir));
                    }
                }
                finally
                {
                    context.Services = sp;
                    if (scopes.Remove(instance) && lease is not null)
                        await lease.DisposeAsync();
                }
            }

            // Check reported processor/loader error diagnostics before committing.
            var firstErr = context.ReportedDiagnostics.FirstOrDefault(static d => d.Severity == BevelSeverity.Error);
            if (firstErr is not null)
                throw new DevReloadException(firstErr.Code, firstErr.Message, firstErr.File, firstErr.Line);

            // Serialize all datasets + group snapshots using identical SnapshotOptions + [Reference] converters.
            var options = CreateSnapshotOptions(datasets);
            var snapshots = new Dictionary<string, byte[]>(StringComparer.Ordinal);
            foreach (var ds in datasets)
            {
                var resName = ResourceName(reloadable.RootNamespace, ds.PropertyName);
                byte[] bytes;
                if (ds.Group is not null)
                {
                    var snapType = GroupSnapshotListType(ds.Group.ValueType);
                    var snapValue = ToGroupSnapshot(ds);
                    bytes = JsonSerializer.SerializeToUtf8Bytes(snapValue, snapType, options);
                }
                else
                {
                    bytes = JsonSerializer.SerializeToUtf8Bytes(ds.Value, ds.DataType, options);
                }

                snapshots[resName] = bytes;
            }

            return new PendingCommit(reloadable, assembly.FullName ?? asmName, asmName, snapshots, context,
                datasets.Count(static d => d.Group is null));
        }
        finally
        {
            foreach (var lease in scopes.Values) await lease.DisposeAsync();
        }
    }

    private List<ReloadNode> DiscoverLoaders(
        Assembly assembly,
        string asmName,
        string contentRoot,
        IServiceProvider sp,
        Dictionary<IBevelDataLoader, LoaderLease> scopes)
    {
        var list = new List<ReloadNode>();
        foreach (var type in GetLoadableTypes(assembly))
        {
            foreach (var src in type.GetCustomAttributes<DataSourceAttribute>(false))
            {
                var refs = BevelBinding.GetReferences(type);
                var (processors, typeProcessors, postProcessors, procLease) = PlanProcessors(type, sp);
                var sourceDir = ResolveSourceDirectory(asmName, src, contentRoot);
                var loader = new BevelDataSourceLoader(type, src)
                {
                    SourceDirectory = sourceDir,
                    Processors = processors,
                    TypeProcessors = typeProcessors,
                    PostProcessors = postProcessors
                };
                if (procLease is not null) scopes[loader] = procLease;
                list.Add(new ReloadNode(
                    src.Name,
                    loader,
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
            // Skip internal GroupLoader instances (created by PlanGroups).
            if (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(GroupLoader<,>)) continue;

            var scope = sp.CreateAsyncScope();
            IBevelDataLoader instance;
            try
            {
                instance = (IBevelDataLoader)ActivatorUtilities.CreateInstance(scope.ServiceProvider, type);
            }
            catch
            {
                scope.DisposeAsync().AsTask().GetAwaiter().GetResult();
                throw;
            }

            scopes[instance] = new LoaderLease(scope, instance);
            var dsAttr = type.GetCustomAttribute<DataSetAttribute>();
            var name = !string.IsNullOrWhiteSpace(dsAttr?.Name) ? dsAttr.Name! : instance.Name;
            var orderAttr = type.GetCustomAttribute<LoadOrderAttribute>();
            var deps = type.GetCustomAttributes<DependsOnAttribute>()
                .SelectMany(static a => a.DatasetNames)
                .Where(static n => !string.IsNullOrWhiteSpace(n))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToArray();
            var (itemType, isCollection) = InspectLoaderType(type);
            list.Add(new ReloadNode(name, instance, orderAttr?.LoadOrder ?? 0, orderAttr is not null, deps, [], type,
                itemType, isCollection, false));
        }

        return list;
    }

    private string? ResolveSourceDirectory(string asmName, DataSourceAttribute src, string contentRoot)
    {
        if (!src.Path.StartsWith("./", StringComparison.Ordinal) && !src.Path.StartsWith("../", StringComparison.Ordinal))
            return null;

        if (_sourceDirHints.TryGetValue($"{asmName}:{src.Name}", out var hinted) && Directory.Exists(hinted))
            return hinted;

        // Fallback: search Data/ subdirectories for the declared file/folder.
        var dataRoot = Path.Combine(contentRoot, "Data");
        if (!Directory.Exists(dataRoot)) return null;
        var rel = src.Path[2..].Replace('/', Path.DirectorySeparatorChar);
        var wild = rel.IndexOfAny(['*', '?']);
        var prefix = wild >= 0 ? (rel.LastIndexOf(Path.DirectorySeparatorChar, wild) is var s && s >= 0 ? rel[..s] : "") : rel;
        if (prefix.Length == 0) return dataRoot;
        foreach (var dir in Directory.EnumerateDirectories(dataRoot, "*", SearchOption.AllDirectories).Prepend(dataRoot))
        {
            var probe = Path.Combine(dir, prefix);
            if (File.Exists(probe) || Directory.Exists(probe))
                return dir;
        }

        return null;
    }

    private static (List<ProcessorBinding>, List<TypeProcessorBinding>, List<PostProcessorBinding>, LoaderLease?)
        PlanProcessors(Type type, IServiceProvider sp)
    {
        var members = AttributeDeclarations.Discover<ProcessAttributeBase>(type);
        var typeAttrs = type.GetCustomAttributes<ProcessAttributeBase>(false).OrderBy(static a => a.Order).ToList();
        var postAttrs = type.GetCustomAttributes<PostProcessAttributeBase>(false).OrderBy(static a => a.Order).ToList();
        if (members.Count == 0 && typeAttrs.Count == 0 && postAttrs.Count == 0)
            return ([], [], [], null);

        const BindingFlags flags = BindingFlags.Public | BindingFlags.Instance | BindingFlags.IgnoreCase;
        var owned = new List<LoaderLease>();
        var result = new List<ProcessorBinding>();
        var typeBound = new List<TypeProcessorBinding>();
        var postBound = new List<PostProcessorBinding>();

        foreach (var member in members)
        {
            var attr = member.Attributes[0];
            if (member.Property is null || attr.Source is null) continue;
            var sourceProp = type.GetProperty(attr.Source, flags);
            if (sourceProp is null) continue;
            var iface = attr.ProcessorType.GetInterfaces()
                .FirstOrDefault(static i => i.IsGenericType && i.GetGenericTypeDefinition() == typeof(IProcessor<,>));
            if (iface is null) continue;
            var args = iface.GetGenericArguments();
            var scope = sp.CreateAsyncScope();
            var inst = ActivatorUtilities.CreateInstance(scope.ServiceProvider, attr.ProcessorType);
            owned.Add(new LoaderLease(scope, inst));
            result.Add(new ProcessorBinding(member.Property.Name, sourceProp.Name, sourceProp.PropertyType, args[1],
                attr.ProcessorType, inst, iface.GetMethod(nameof(IProcessor<object, object>.Process))!));
        }

        foreach (var attr in typeAttrs)
        {
            var iface = attr.ProcessorType.GetInterfaces()
                .FirstOrDefault(static i => i.IsGenericType && i.GetGenericTypeDefinition() == typeof(IProcessor<>));
            if (iface is null) continue;
            var scope = sp.CreateAsyncScope();
            var inst = ActivatorUtilities.CreateInstance(scope.ServiceProvider, attr.ProcessorType);
            owned.Add(new LoaderLease(scope, inst));
            typeBound.Add(new TypeProcessorBinding(attr.ProcessorType, inst, iface.GetMethod(nameof(IProcessor<object>.Process))!));
        }

        foreach (var attr in postAttrs)
        {
            var iface = attr.ProcessorType.GetInterfaces()
                .FirstOrDefault(static i => i.IsGenericType && i.GetGenericTypeDefinition() == typeof(IDatasetProcessor<>));
            if (iface is null) continue;
            var scope = sp.CreateAsyncScope();
            var inst = ActivatorUtilities.CreateInstance(scope.ServiceProvider, attr.ProcessorType);
            owned.Add(new LoaderLease(scope, inst));
            postBound.Add(new PostProcessorBinding(attr.ProcessorType, type, inst,
                iface.GetMethod(nameof(IDatasetProcessor<object>.Process))!));
        }

        var combined = owned.Count > 0 ? new LoaderLease(sp.CreateAsyncScope(), new LeaseSet(owned)) : null;
        return (result, typeBound, postBound, combined);
    }

    private static List<ReloadNode> PlanGroups(
        List<ReloadNode> discovered,
        IReadOnlyList<string> manifestNames,
        IServiceProvider sp,
        Dictionary<IBevelDataLoader, LoaderLease> scopes)
    {
        var planned = new List<ReloadNode>();
        var byItem = discovered
            .Where(static n => n.ItemType is not null && n.IsCollection != false)
            .GroupBy(static n => n.ItemType!)
            .ToDictionary(static g => g.Key, static g => g.ToList());

        foreach (var (itemType, candidates) in byItem)
        {
            var members = GroupMember.Discover(itemType);
            if (members.Count == 0) continue;
            foreach (var member in members)
            {
                if (member.Conflict is not null) continue;
                var a = member.Attr;
                var parent = a.Source is not null
                    ? candidates.FirstOrDefault(n => string.Equals(n.Name, a.Source, StringComparison.OrdinalIgnoreCase))
                    : candidates.Count == 1 ? candidates[0] : null;
                if (parent is null) continue;

                const BindingFlags pf = BindingFlags.Public | BindingFlags.Instance | BindingFlags.IgnoreCase;
                var keyMember = a.Key ?? (itemType.GetProperty("Slug", pf) is not null ? "Slug" :
                    itemType.GetProperty("Id", pf) is not null ? "Id" : null);
                if (keyMember is null || itemType.GetProperty(keyMember, pf) is not { } keyProp) continue;

                object grouper;
                AsyncServiceScope? gs = null;
                if (member.IsCustom)
                {
                    var scope = sp.CreateAsyncScope();
                    grouper = ActivatorUtilities.CreateInstance(scope.ServiceProvider, a.GrouperType!);
                    gs = scope;
                }
                else
                {
                    grouper = member.CreateBuiltInGrouper()!;
                }

                var loader = (IBevelDataLoader)Activator.CreateInstance(
                    typeof(GroupLoader<,>).MakeGenericType(itemType, member.ValueType),
                    parent.Name, keyProp.Name, member, grouper)!;
                if (gs is { } gScope) scopes[loader] = new LoaderLease(gScope, grouper);
                planned.Add(new ReloadNode(
                    parent.Name + "." + a.Name,
                    loader,
                    0,
                    false,
                    [parent.Name],
                    [],
                    itemType,
                    typeof(Group<>).MakeGenericType(itemType),
                    true,
                    false,
                    new ReloadGroupInfo(parent.Name, keyProp.Name, member.ValueType)));
            }
        }

        return planned;
    }

    private static List<ReloadNode> TopoSort(List<ReloadNode> nodes)
    {
        var byName = nodes.GroupBy(static n => n.Name, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(static g => g.Key, static g => g.First(), StringComparer.OrdinalIgnoreCase);

        var visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var visiting = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var result = new List<ReloadNode>(nodes.Count);

        void Visit(ReloadNode node)
        {
            if (visited.Contains(node.Name)) return;
            if (!visiting.Add(node.Name))
                throw new DevReloadException("BEVEL030", $"Circular dataset dependency involving '{node.Name}'.");

            foreach (var dep in node.DependsOn.Concat(node.References.Select(static r => r.Attr.Dataset)))
            {
                if (!string.Equals(dep, node.Name, StringComparison.OrdinalIgnoreCase) &&
                    byName.TryGetValue(dep, out var target))
                    Visit(target);
            }

            visiting.Remove(node.Name);
            visited.Add(node.Name);
            if (!node.PreResolved && node.Instance is not null)
                result.Add(node);
        }

        foreach (var node in nodes.OrderBy(static n => n.Order).ThenBy(static n => n.Name, StringComparer.OrdinalIgnoreCase))
            Visit(node);

        return result;
    }

    private static async Task<IReadOnlyList<string>> ReadManifestNamesAsync(string manifestPath, CancellationToken ct)
    {
        var json = await File.ReadAllTextAsync(manifestPath, ct);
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
        List<LoadedDataset> datasets,
        CancellationToken ct)
    {
        var json = await File.ReadAllTextAsync(manifestPath, ct);
        using var doc = JsonDocument.Parse(json, new JsonDocumentOptions
        {
            CommentHandling = JsonCommentHandling.Skip,
            AllowTrailingCommas = true
        });
        if (!doc.RootElement.TryGetProperty("datasets", out var dsObj) || dsObj.ValueKind != JsonValueKind.Object)
            return;

        foreach (var prop in dsObj.EnumerateObject())
        {
            var name = prop.Name;
            var cfg = prop.Value;
            var path = cfg.TryGetProperty("path", out var pProp) ? pProp.GetString() : null;
            if (string.IsNullOrWhiteSpace(path))
                throw new DevReloadException("BEVEL001", $"Dataset '{name}' in bevel.json is missing 'path'.");

            var format = cfg.TryGetProperty("format", out var fProp) ? fProp.GetString()?.ToLowerInvariant() : null;
            if (string.IsNullOrWhiteSpace(format))
                format = Path.GetExtension(path).TrimStart('.').ToLowerInvariant();
            if (string.IsNullOrWhiteSpace(format)) format = "json";

            context.BeginDataset();
            var dsClock = Stopwatch.StartNew();
            object? loadedValue;
            Type loadedType;
            switch (format)
            {
                case "json":
                    loadedValue = await context.ReadJsonAsync<JsonElement>(path, null, ct);
                    loadedType = typeof(JsonElement);
                    break;
                case "yaml" or "yml":
                    loadedValue = await context.ReadYamlAsync<JsonElement>(path, null, ct);
                    loadedType = typeof(JsonElement);
                    break;
                case "markdown" or "md":
                    var resolvedDir = context.ResolvePath(path);
                    if (Directory.Exists(resolvedDir))
                    {
                        var docs = await context.ReadMarkdownDirectoryAsync<Dictionary<string, object?>>(path, "*.md", SearchOption.AllDirectories, ct);
                        loadedValue = docs;
                        loadedType = typeof(IReadOnlyList<BevelMarkdownDocument<Dictionary<string, object?>>>);
                    }
                    else
                    {
                        var one = await context.ReadMarkdownAsync<Dictionary<string, object?>>(path, ct);
                        loadedValue = one;
                        loadedType = typeof(BevelMarkdownDocument<Dictionary<string, object?>>);
                    }
                    break;
                case "xml":
                    var elementName = cfg.TryGetProperty("element", out var eProp) ? eProp.GetString() : null;
                    if (string.IsNullOrWhiteSpace(elementName))
                    {
                        var xdoc = await context.ReadXmlDocumentAsync(path, ct);
                        loadedValue = ConvertXElement(xdoc.Root ?? throw new DevReloadException("BEVEL001", $"XML file '{path}' has no root element."));
                        loadedType = typeof(BevelXmlNode);
                    }
                    else
                    {
                        loadedValue = await context.ReadXmlElementsAsync(path, elementName, ConvertXElement, ct);
                        loadedType = typeof(IReadOnlyList<BevelXmlNode>);
                    }
                    break;
                default:
                    throw new DevReloadException("BEVEL001", $"Unsupported bevel.json dataset format '{format}' for dataset '{name}'.");
            }

            SetDataset(context, datasets, name, loadedType, loadedValue, [], null);
            var (load, proc) = context.SplitTime(dsClock.Elapsed);
            var files = context.EndDatasetWithFiles();
            var kind = format is "md" ? "markdown" : format is "yml" ? "yaml" : format;
            context.DatasetStats.Add(new BevelDatasetStats(name, kind, CountItems(loadedValue), files.Count,
                new Dictionary<string, int>(), load, proc));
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

    private static void SetDataset(
        BevelLoadContext context,
        List<LoadedDataset> datasets,
        string name,
        Type dataType,
        object? value,
        IReadOnlyList<ReloadRefBinding> bindings,
        ReloadGroupInfo? group)
    {
        var idx = datasets.FindIndex(d => string.Equals(d.PropertyName, name, StringComparison.OrdinalIgnoreCase));
        var entry = new LoadedDataset(name, dataType, value, bindings, group);
        if (idx >= 0) datasets[idx] = entry;
        else datasets.Add(entry);
        context.Set(name, value);
    }

    private static JsonSerializerOptions CreateSnapshotOptions(IReadOnlyList<LoadedDataset> datasets)
    {
        var refs = datasets.SelectMany(static d => d.Bindings).ToList();
        var indexes = new Dictionary<(string Dataset, string Key), Dictionary<string, object>>();

        object? Resolve(ReloadRefBinding b, string key)
        {
            var a = b.Member.Attr;
            if (!indexes.TryGetValue((a.Dataset, a.Key), out var index))
            {
                index = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
                var source = datasets.FirstOrDefault(d =>
                    string.Equals(d.PropertyName, a.Dataset, StringComparison.OrdinalIgnoreCase));
                if (source?.Value is IEnumerable items)
                    foreach (var item in items)
                    {
                        var text = item is null ? null : BevelReferences.KeyText(ReadMember(item, a.Key));
                        if (text is not null) index.TryAdd(text, item!);
                    }

                indexes[(a.Dataset, a.Key)] = index;
            }

            return index.GetValueOrDefault(key);
        }

        return new JsonSerializerOptions(BevelJsonDefaults.SnapshotOptions)
        {
            TypeInfoResolver = new DefaultJsonTypeInfoResolver().WithAddedModifier(ti =>
            {
                foreach (var b in refs)
                {
                    if (ti.Type != b.Owner) continue;
                    var a = b.Member.Attr;
                    var converter = BevelReferences.Create(
                        b.PropertyType, b.Member.Elem, b.Member.IsCollection, a.Required, b.Describe,
                        key => Resolve(b, key),
                        item => BevelReferences.KeyText(ReadMember(item, a.Key)));
                    BevelReferences.Use(ti, b.Member.Member, converter);
                }
            })
        };
    }

    private static object? ReadMember(object item, string name)
    {
        const BindingFlags flags = BindingFlags.Public | BindingFlags.Instance | BindingFlags.IgnoreCase;
        return item.GetType().GetProperty(name, flags)?.GetValue(item)
               ?? item.GetType().GetField(name, flags)?.GetValue(item);
    }

    private static Type GroupSnapshotListType(Type valueType) =>
        typeof(IReadOnlyList<>).MakeGenericType(typeof(GroupSnapshot<>).MakeGenericType(valueType));

    private static object ToGroupSnapshot(LoadedDataset ds)
    {
        var valueType = ds.Group!.ValueType;
        var snapType = typeof(GroupSnapshot<>).MakeGenericType(valueType);
        var list = (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(snapType))!;
        foreach (var g in (IEnumerable)ds.Value!)
        {
            var value = valueType == typeof(string) ? null : ReadMember(g, "Value");
            list.Add(Activator.CreateInstance(snapType,
                (string)ReadMember(g, "Text")!,
                (string)ReadMember(g, "Slug")!,
                ((IEnumerable<string>)ReadMember(g, "Keys")!).ToArray(),
                value)!);
        }

        return list;
    }

    private void TryWriteProvenanceSidecar(string asmName, IReadOnlyList<BevelDatasetProvenance> provenance)
    {
        if (string.IsNullOrWhiteSpace(asmName)) return;
        try
        {
            var path = Path.Combine(AppContext.BaseDirectory, asmName + ".bevel-provenance.json");
            var snap = new BevelProvenanceSnapshot(BevelProvenanceSnapshot.CurrentSchemaVersion, provenance);
            var json = JsonSerializer.Serialize(snap, BevelProvenanceSnapshot.JsonOptions);
            var temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            File.WriteAllText(temp, json, new UTF8Encoding(false));
            File.Move(temp, path, true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.LogDebug(ex, "Could not update provenance sidecar for {Asm}", asmName);
        }
    }

    private static DevLiveError ToLiveError(Exception ex, string contentRoot)
    {
        if (ex is TargetInvocationException tie && tie.InnerException is not null) ex = tie.InnerException;
        if (ex is DevReloadException dre)
        {
            var rel = dre.File is not null && BevelOutputSafety.IsSameOrUnder(contentRoot, dre.File)
                ? Path.GetRelativePath(contentRoot, dre.File).Replace('\\', '/')
                : dre.File;
            return new DevLiveError(dre.Code, dre.Message, rel, dre.Line);
        }

        if (ex is GroupException gex)
            return new DevLiveError(gex.Id, gex.Message, null, null);

        if (ex is BevelDataSourceException dsex)
            return new DevLiveError("BEVEL001", dsex.Message, null, null);

        return new DevLiveError("BEVEL001", ex.Message, null, null);
    }

    private static IConfiguration BuildConfiguration(string contentRoot, string envName)
    {
        var builder = new ConfigurationBuilder();
        var fp = new PhysicalFileProvider(contentRoot);
        builder.AddJsonFile(fp, "appsettings.json", optional: true, reloadOnChange: false);
        builder.AddJsonFile(fp, $"appsettings.{envName}.json", optional: true, reloadOnChange: false);
        builder.AddEnvironmentVariables();
        return builder.Build();
    }

    private static IEnumerable<Type> GetLoadableTypes(Assembly assembly)
    {
        try
        {
            return assembly.GetTypes();
        }
        catch (ReflectionTypeLoadException ex)
        {
            return ex.Types.OfType<Type>();
        }
    }

    private static (Type? ItemType, bool? IsCollection) InspectLoaderType(Type loaderType)
    {
        var iface = loaderType.GetInterfaces()
            .FirstOrDefault(static i => i.IsGenericType && i.GetGenericTypeDefinition() == typeof(IBevelDataLoader<>));
        if (iface is null) return (null, null);
        var dataType = iface.GetGenericArguments()[0];
        if (dataType == typeof(string)) return (dataType, false);
        if (dataType.IsArray) return (dataType.GetElementType(), true);
        var enumIface = dataType.GetInterfaces().Append(dataType)
            .FirstOrDefault(static i => i.IsGenericType && i.GetGenericTypeDefinition() == typeof(IEnumerable<>));
        return enumIface is not null ? (enumIface.GetGenericArguments()[0], true) : (dataType, false);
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

    private static string KindOf(IBevelDataLoader instance, ReloadNode node)
    {
        if (node.Group is not null) return "group";
        if (instance is not BevelDataSourceLoader source) return "loader";
        return Path.GetExtension(source.SourcePath).ToLowerInvariant() switch
        {
            ".json" => "json",
            ".yaml" or ".yml" => "yaml",
            ".xml" => "xml",
            _ => "markdown"
        };
    }

    private static int CountItems(object? value) => value switch
    {
        null => 0,
        string => 1,
        IDictionary => 1,
        JsonElement { ValueKind: JsonValueKind.Array } e => e.GetArrayLength(),
        ICollection c => c.Count,
        IEnumerable e => e.Cast<object?>().Count(),
        _ => 1
    };

    /// <summary>Matches <c>PrebuildCodeGenerator.ResourceName</c> verbatim.</summary>
    internal static string ResourceName(string safeNamespace, string datasetName)
    {
        var hash = Convert.ToHexString(
            SHA256.HashData(Encoding.UTF8.GetBytes(datasetName)), 0, 4).ToLowerInvariant();
        return $"Bevel.Data.{safeNamespace}.{SanitizeResourceSegment(datasetName)}.{hash}.json";
    }

    private static string SanitizeResourceSegment(string name)
    {
        if (string.IsNullOrWhiteSpace(name)) return "_item";
        var sb = new StringBuilder(name.Length);
        foreach (var ch in name) sb.Append(char.IsLetterOrDigit(ch) || ch == '_' ? ch : '_');
        if (!char.IsLetter(sb[0]) && sb[0] != '_') sb.Insert(0, '_');
        return sb.ToString();
    }

    private sealed record ReloadGroupInfo(string ParentDataset, string KeyMember, Type ValueType);

    private sealed record ReloadRefBinding(Type Owner, BevelRefMember Member, Type PropertyType, string OwnerDataset)
    {
        public string Describe => $"{Owner.Name}.{Member.Member} -> {Member.Attr.Dataset}.{Member.Attr.Key}";
    }

    private sealed record ReloadNode(
        string Name,
        IBevelDataLoader? Instance,
        int Order,
        bool HasOrder,
        string[] DependsOn,
        IReadOnlyList<BevelRefMember> References,
        Type? DeclaringType,
        Type? ItemType,
        bool? IsCollection,
        bool PreResolved,
        ReloadGroupInfo? Group = null);

    private sealed record LoadedDataset(
        string PropertyName,
        Type DataType,
        object? Value,
        IReadOnlyList<ReloadRefBinding> Bindings,
        ReloadGroupInfo? Group);

    private sealed record PendingCommit(
        IBevelReloadableData Reloadable,
        string AssemblyFullName,
        string AssemblyName,
        Dictionary<string, byte[]> Snapshots,
        BevelLoadContext Context,
        int DatasetCount);

    private sealed class ReloadEnvironment(string environmentName, string contentRootPath) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = environmentName;
        public string ApplicationName { get; set; } = "Bevel.DevReload";
        public string ContentRootPath { get; set; } = contentRootPath;
        public IFileProvider ContentRootFileProvider { get; set; } = new PhysicalFileProvider(contentRootPath);
    }

    private sealed class DevReloadException(string code, string message, string? file = null, int? line = null)
        : Exception(message)
    {
        public string Code { get; } = code;
        public string? File { get; } = file;
        public int? Line { get; } = line;
    }

    private sealed class LeaseSet(List<LoaderLease> leases) : IAsyncDisposable
    {
        public async ValueTask DisposeAsync()
        {
            foreach (var lease in leases) await lease.DisposeAsync();
        }
    }

    private sealed class LoaderLease(AsyncServiceScope scope, object? owned) : IAsyncDisposable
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
                    case IAsyncDisposable ad: await ad.DisposeAsync(); break;
                    case IDisposable d: d.Dispose(); break;
                }
            }
            finally
            {
                await Scope.DisposeAsync();
            }
        }
    }
}
