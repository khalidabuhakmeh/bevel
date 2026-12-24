using System.Collections;
using System.Collections.Concurrent;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text.Json;
using Microsoft.Extensions.Hosting;

namespace Bevel.Editor.Internal;

/// <summary>
///     Loads Development-only <c>&lt;AssemblyName&gt;.bevel-provenance.json</c> sidecars, builds a reference-identity
///     lookup over hydrated <c>ISiteData</c> datasets and items, resolves <see cref="Editable{TModel}" /> models back to
///     project-relative source files and line ranges, and holds the strict allowlist of editable paths.
/// </summary>
internal sealed class EditorProvenanceStore
{
    private const int MaxEnumerableScan = 50;

    private static readonly HashSet<string> BlockedExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".cs", ".csx", ".csproj", ".fs", ".fsproj", ".vb", ".vbproj", ".razor", ".cshtml",
        ".dll", ".exe", ".pdb", ".so", ".dylib", ".sh", ".bash", ".zsh", ".bat", ".cmd", ".ps1",
        ".pfx", ".pem", ".key", ".p12", ".crt", ".cer", ".env", ".user", ".secrets"
    };

    private static readonly HashSet<string> BlockedSegments = new(StringComparer.OrdinalIgnoreCase)
    {
        ".git", "bin", "obj", "node_modules", ".vs", ".idea"
    };

    private readonly string _contentRoot;
    private readonly IServiceProvider _services;
    private readonly IEnumerable<BevelRegisteredDataSource> _dataSources;
    private readonly string? _provenanceDirectoryOverride;
    private readonly ConcurrentDictionary<string, byte> _allowlist = new(StringComparer.OrdinalIgnoreCase);

    private readonly object _initLock = new();
    private bool _initialized;

    // Indexed hydrated objects -> provenance targets (reference identity!).
    private readonly Dictionary<object, ResolvedEntry> _byObject = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<string, BevelDatasetProvenance> _byDatasetName = new(StringComparer.OrdinalIgnoreCase);

    public EditorProvenanceStore(
        IHostEnvironment environment,
        IServiceProvider services,
        IEnumerable<BevelRegisteredDataSource> dataSources,
        IBevelDataChangeNotifier? changes = null)
        : this(environment.ContentRootPath, services, dataSources, null, changes)
    {
    }

    internal EditorProvenanceStore(
        string contentRootPath,
        IServiceProvider services,
        IEnumerable<BevelRegisteredDataSource> dataSources,
        string? provenanceDirectoryOverride,
        IBevelDataChangeNotifier? changes = null)
    {
        _contentRoot = Path.GetFullPath(contentRootPath);
        _services = services;
        _dataSources = dataSources;
        _provenanceDirectoryOverride = provenanceDirectoryOverride;
        if (changes is not null)
            changes.Reloaded += Invalidate;
    }

    /// <summary>Clears cached provenance mappings so the next lookup re-indexes refreshed site data.</summary>
    internal void Invalidate()
    {
        lock (_initLock)
        {
            _initialized = false;
            _byObject.Clear();
            _byDatasetName.Clear();
            _allowlist.Clear();
        }
    }

    public string ContentRootPath => _contentRoot;

    /// <summary>True when <paramref name="relativePath" /> is on the strict editable allowlist.</summary>
    public bool IsAllowlisted(string relativePath)
    {
        EnsureInitialized();
        return TryNormalizeSafeRelativePath(relativePath, out var normalized) && _allowlist.ContainsKey(normalized);
    }

    /// <summary>Adds a validated project-relative file to the allowlist (used by explicit <c>&lt;Editable File="..."&gt;</c> and tests).</summary>
    internal bool TryAllowExplicitFile(string? path, out string normalized)
    {
        EnsureInitialized();
        if (!TryNormalizeSafeRelativePath(path, out normalized)) return false;
        var full = Path.Combine(_contentRoot, normalized.Replace('/', Path.DirectorySeparatorChar));
        if (!File.Exists(full) || HasSymlinkInChain(full, _contentRoot)) return false;
        _allowlist[normalized] = 0;
        return true;
    }

    /// <summary>Resolves a model (and/or explicit file) into an <see cref="EditorRegionDto" />, or null if unresolvable.</summary>
    public EditorRegionDto? Resolve(object? model, Type declaredModelType, string? explicitFile, string? label)
    {
        EnsureInitialized();

        var targets = new List<EditorFileTargetDto>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        void AddTarget(EditorFileTargetDto t)
        {
            var key = $"{t.Path}|{t.StartLine}|{t.EndLine}";
            if (seen.Add(key)) targets.Add(t);
        }

        if (!string.IsNullOrWhiteSpace(explicitFile) && TryAllowExplicitFile(explicitFile, out var explicitNorm))
            AddTarget(new EditorFileTargetDto(explicitNorm, Role: "explicit"));

        if (model is not null)
            CollectTargets(model, declaredModelType, AddTarget, depth: 0);

        if (targets.Count == 0) return null;

        var primary = targets[0];
        var secondary = targets.Count > 1 ? targets.Skip(1).ToList() : null;
        var displayLabel = !string.IsNullOrWhiteSpace(label)
            ? label.Trim()
            : BuildDefaultLabel(primary, model, declaredModelType);

        return new EditorRegionDto(0, displayLabel, primary, secondary);
    }

    private void CollectTargets(object model, Type declaredType, Action<EditorFileTargetDto> add, int depth)
    {
        if (depth > 3) return;

        // 1. Tuple unpacking: Model="@((Page, Sponsor))" exposes each element's source file.
        if (model is ITuple tuple && tuple.Length > 0)
        {
            for (var i = 0; i < tuple.Length; i++)
            {
                var elem = tuple[i];
                if (elem is not null)
                    CollectTargets(elem, elem.GetType(), add, depth + 1);
            }

            return;
        }

        // 2. Exact object match (dataset list, single-object dataset, or individual list item).
        if (_byObject.TryGetValue(model, out var entry))
        {
            add(entry.Target);
            if (entry.SecondaryFiles is { Count: > 0 })
                foreach (var sec in entry.SecondaryFiles)
                    add(sec);

            // Follow [Reference] properties on the item to expose linked source files as secondary tabs.
            if (entry.References is { Count: > 0 })
                CollectReferenceTargets(model, entry.References, add);
            return;
        }

        // 3. IEnumerable / LINQ projections (e.g. Data.Testimonials.Take(3) or .Where(...)).
        if (model is IEnumerable enumerable and not string)
        {
            var matchedAny = false;
            var count = 0;
            foreach (var item in enumerable)
            {
                if (item is null) continue;
                if (++count > MaxEnumerableScan) break;
                if (_byObject.TryGetValue(item, out var itemEntry))
                {
                    // For a list slice from a single file, point to the file itself rather than just item #1's lines
                    // unless there's only one item.
                    add(itemEntry.Target with { Role = itemEntry.Target.Role ?? "collection" });
                    matchedAny = true;
                }
            }

            if (matchedAny) return;
        }

        // 4. Fallback: inspect [DataSource] attribute + SourcePath property when sidecar wasn't present or item was cloned.
        TryFallbackFromAttributes(model, declaredType, add);
    }

    private void CollectReferenceTargets(
        object item,
        IReadOnlyList<BevelReferenceLink> references,
        Action<EditorFileTargetDto> add)
    {
        var type = item.GetType();
        foreach (var link in references)
        {
            var prop = type.GetProperty(link.Member, BindingFlags.Public | BindingFlags.Instance | BindingFlags.IgnoreCase);
            if (prop is null) continue;
            object? refValue;
            try { refValue = prop.GetValue(item); }
            catch { continue; }
            if (refValue is null) continue;

            if (_byObject.TryGetValue(refValue, out var refEntry))
            {
                add(refEntry.Target with { Role = $"ref:{link.Member}" });
            }
            else if (refValue is IEnumerable seq and not string)
            {
                var n = 0;
                foreach (var elem in seq)
                {
                    if (elem is null || ++n > 10) break;
                    if (_byObject.TryGetValue(elem, out var elemEntry))
                        add(elemEntry.Target with { Role = $"ref:{link.Member}" });
                }
            }
        }
    }

    private void TryFallbackFromAttributes(object model, Type declaredType, Action<EditorFileTargetDto> add)
    {
        var itemType = model.GetType();
        if (model is IEnumerable and not string)
        {
            var elemType = GetEnumerableElementType(itemType) ?? GetEnumerableElementType(declaredType);
            if (elemType is not null) itemType = elemType;
        }

        var attrs = itemType.GetCustomAttributes<DataSourceAttribute>(inherit: false).ToArray();
        if (attrs.Length == 0) return;

        // If a single [DataSource] exists on the type, resolve directly; with multiple, try matching SourcePath.
        var sourcePathProp = model.GetType().GetProperty("SourcePath",
            BindingFlags.Public | BindingFlags.Instance | BindingFlags.IgnoreCase);
        var sourcePathVal = sourcePathProp?.PropertyType == typeof(string)
            ? sourcePathProp.GetValue(model) as string
            : null;

        foreach (var attr in attrs)
        {
            var declared = attr.Path.Replace('\\', '/');
            var wildIdx = declared.IndexOfAny(['*', '?']);
            var basePart = wildIdx >= 0 ? declared[..wildIdx].TrimEnd('/') : declared.TrimEnd('/');

            string candidate;
            if (!string.IsNullOrWhiteSpace(sourcePathVal) &&
                (wildIdx >= 0 || Directory.Exists(Path.Combine(_contentRoot, basePart.Replace('/', Path.DirectorySeparatorChar)))))
            {
                candidate = string.IsNullOrEmpty(basePart)
                    ? sourcePathVal.Replace('\\', '/')
                    : $"{basePart}/{sourcePathVal.Replace('\\', '/')}";
            }
            else
            {
                candidate = declared;
            }

            if (TryAllowExplicitFile(candidate, out var norm))
            {
                add(new EditorFileTargetDto(norm, Dataset: attr.Name));
                if (attrs.Length == 1) return;
            }
        }
    }

    private static Type? GetEnumerableElementType(Type t)
    {
        if (t.IsArray) return t.GetElementType();
        if (t.IsGenericType && t.GetGenericTypeDefinition() == typeof(IEnumerable<>))
            return t.GetGenericArguments()[0];
        foreach (var iface in t.GetInterfaces())
            if (iface.IsGenericType && iface.GetGenericTypeDefinition() == typeof(IEnumerable<>))
                return iface.GetGenericArguments()[0];
        return null;
    }

    private static string BuildDefaultLabel(EditorFileTargetDto primary, object? model, Type declaredType)
    {
        var fileName = Path.GetFileName(primary.Path);
        if (!string.IsNullOrWhiteSpace(primary.Dataset))
        {
            if (primary.StartLine is > 0 && model is not IEnumerable or string)
                return $"{primary.Dataset} ({fileName}:{primary.StartLine})";
            return $"{primary.Dataset} ({fileName})";
        }

        if (declaredType != typeof(object) && !declaredType.Name.StartsWith("ValueTuple", StringComparison.Ordinal))
            return $"{declaredType.Name} ({fileName})";

        return fileName;
    }

    private void EnsureInitialized()
    {
        if (_initialized) return;
        lock (_initLock)
        {
            if (_initialized) return;
            LoadAllProvenance();
            _initialized = true;
        }
    }

    private void LoadAllProvenance()
    {
        var seenAssemblies = new HashSet<Assembly>();
        var baseDir = _provenanceDirectoryOverride ?? AppContext.BaseDirectory;

        foreach (var reg in _dataSources)
        {
            BevelProvenanceSnapshot? snapshot = null;
            if (seenAssemblies.Add(reg.Assembly))
            {
                snapshot = ReadSnapshotForAssembly(reg.Assembly, baseDir);
                if (snapshot is not null)
                    IndexSnapshotFiles(snapshot);
            }
            else
            {
                snapshot = ReadSnapshotForAssembly(reg.Assembly, baseDir);
            }

            if (snapshot is null) continue;

            object? dataInstance;
            try { dataInstance = _services.GetService(reg.InterfaceType) ?? _services.GetService(reg.ImplementationType); }
            catch { continue; }
            if (dataInstance is null) continue;

            IndexDataInstance(dataInstance, snapshot);
        }

        // Also support loading a provenance sidecar for the entry assembly if no explicit BevelRegisteredDataSource
        // was found (for example in unit tests or custom setups).
        if (seenAssemblies.Count == 0 && Assembly.GetEntryAssembly() is { } entryAsm)
        {
            if (ReadSnapshotForAssembly(entryAsm, baseDir) is { } snap)
                IndexSnapshotFiles(snap);
        }
    }

    /// <summary>Allows tests to seed a snapshot and data instance directly without disk sidecar lookup.</summary>
    internal void SeedForTesting(BevelProvenanceSnapshot snapshot, object? dataInstance = null)
    {
        lock (_initLock)
        {
            IndexSnapshotFiles(snapshot);
            if (dataInstance is not null)
                IndexDataInstance(dataInstance, snapshot);
            _initialized = true;
        }
    }

    private void IndexSnapshotFiles(BevelProvenanceSnapshot snapshot)
    {
        foreach (var ds in snapshot.Datasets)
        {
            _byDatasetName[ds.Name] = ds;
            foreach (var f in ds.Files)
                if (TryNormalizeSafeRelativePath(f, out var norm))
                    _allowlist[norm] = 0;

            if (ds.Single?.File is { Length: > 0 } sf && TryNormalizeSafeRelativePath(sf, out var snorm))
                _allowlist[snorm] = 0;

            if (ds.Items is not null)
                foreach (var span in ds.Items)
                    if (span?.File is { Length: > 0 } itemFile && TryNormalizeSafeRelativePath(itemFile, out var inorm))
                        _allowlist[inorm] = 0;
        }
    }

    private void IndexDataInstance(object dataInstance, BevelProvenanceSnapshot snapshot)
    {
        var type = dataInstance.GetType();
        foreach (var ds in snapshot.Datasets)
        {
            var prop = type.GetProperty(ds.Name, BindingFlags.Public | BindingFlags.Instance | BindingFlags.IgnoreCase);
            if (prop is null || !prop.CanRead) continue;

            object? val;
            try { val = prop.GetValue(dataInstance); }
            catch { continue; }
            if (val is null) continue;

            // Index the dataset object/collection itself.
            if (ds.Single is not null && TryNormalizeSafeRelativePath(ds.Single.File, out var singlePath))
            {
                _byObject[val] = new ResolvedEntry(
                    new EditorFileTargetDto(singlePath, ds.Name, "dataset", ds.Single.StartLine, ds.Single.EndLine),
                    BuildAdditionalFiles(ds.Files, singlePath, ds.Name),
                    ds.References);
            }
            else if (ds.Files.Count > 0)
            {
                var safeFiles = ds.Files
                    .Select(f => TryNormalizeSafeRelativePath(f, out var n) ? n : null)
                    .Where(static n => n is not null)
                    .Select(static n => n!)
                    .ToList();
                if (safeFiles.Count > 0)
                {
                    _byObject[val] = new ResolvedEntry(
                        new EditorFileTargetDto(safeFiles[0], ds.Name, "dataset"),
                        safeFiles.Count > 1
                            ? safeFiles.Skip(1).Take(20).Select(f => new EditorFileTargetDto(f, ds.Name, "dataset")).ToList()
                            : null,
                        ds.References);
                }
            }

            // Index each item of a list dataset (aligned with BevelDatasetProvenance.Items).
            if (val is IEnumerable seq and not string)
            {
                var idx = 0;
                foreach (var item in seq)
                {
                    if (item is not null && !item.GetType().IsValueType)
                    {
                        BevelSourceSpan? span = ds.Items is not null && idx < ds.Items.Count ? ds.Items[idx] : null;
                        var file = span?.File ?? (ds.Files.Count == 1 ? ds.Files[0] : null);
                        if (file is not null && TryNormalizeSafeRelativePath(file, out var norm))
                        {
                            _byObject.TryAdd(item, new ResolvedEntry(
                                new EditorFileTargetDto(norm, ds.Name, "item", span?.StartLine, span?.EndLine),
                                null,
                                ds.References));
                        }
                    }

                    idx++;
                }
            }
        }
    }

    private static List<EditorFileTargetDto>? BuildAdditionalFiles(IReadOnlyList<string> files, string primary, string dataset)
    {
        var extra = files
            .Where(f => !string.Equals(f, primary, StringComparison.OrdinalIgnoreCase))
            .Take(20)
            .Select(f => new EditorFileTargetDto(f, dataset, "dataset"))
            .ToList();
        return extra.Count > 0 ? extra : null;
    }

    private static BevelProvenanceSnapshot? ReadSnapshotForAssembly(Assembly assembly, string baseDir)
    {
        try
        {
            var name = assembly.GetName().Name;
            if (string.IsNullOrWhiteSpace(name)) return null;
            var path = Path.Combine(baseDir, name + ".bevel-provenance.json");
            if (!File.Exists(path)) return null;
            var json = File.ReadAllText(path);
            return JsonSerializer.Deserialize<BevelProvenanceSnapshot>(json, BevelProvenanceSnapshot.JsonOptions);
        }
        catch
        {
            return null;
        }
    }

    /// <summary>
    ///     Validates and normalizes a project-relative path (forward slashes, no traversal, no rooted paths, no blocked
    ///     code/secret extensions, stays strictly inside <see cref="ContentRootPath" />).
    /// </summary>
    public bool TryNormalizeSafeRelativePath(string? raw, out string normalized)
    {
        normalized = "";
        if (string.IsNullOrWhiteSpace(raw) || raw.Length > 512) return false;
        foreach (var ch in raw)
            if (char.IsControl(ch) || ch == '\0') return false;

        var slash = raw.Trim().Replace('\\', '/').TrimStart('/');
        if (slash.Length == 0 || Path.IsPathRooted(raw) || slash.Contains(':', StringComparison.Ordinal))
            return false;

        var segments = slash.Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (segments.Length == 0) return false;
        foreach (var seg in segments)
        {
            if (seg is "." or ".." || BlockedSegments.Contains(seg)) return false;
        }

        var fileName = segments[^1];
        if (fileName.StartsWith("appsettings", StringComparison.OrdinalIgnoreCase) &&
            fileName.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
            return false;
        if (fileName.StartsWith(".env", StringComparison.OrdinalIgnoreCase))
            return false;

        var ext = Path.GetExtension(fileName);
        if (BlockedExtensions.Contains(ext)) return false;

        var candidate = string.Join('/', segments);
        var full = Path.GetFullPath(Path.Combine(_contentRoot, candidate.Replace('/', Path.DirectorySeparatorChar)));
        var rootPrefix = Path.TrimEndingDirectorySeparator(_contentRoot) + Path.DirectorySeparatorChar;
        var cmp = OperatingSystem.IsWindows() || OperatingSystem.IsMacOS()
            ? StringComparison.OrdinalIgnoreCase
            : StringComparison.Ordinal;
        if (!full.StartsWith(rootPrefix, cmp)) return false;

        normalized = candidate;
        return true;
    }

    /// <summary>Returns true if <paramref name="fullPath" /> or any parent directory up to <paramref name="root" /> is a symlink/reparse point.</summary>
    public static bool HasSymlinkInChain(string fullPath, string root)
    {
        var normRoot = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
        var current = Path.TrimEndingDirectorySeparator(Path.GetFullPath(fullPath));
        var cmp = OperatingSystem.IsWindows() || OperatingSystem.IsMacOS()
            ? StringComparison.OrdinalIgnoreCase
            : StringComparison.Ordinal;

        while (current.Length > normRoot.Length && current.StartsWith(normRoot, cmp))
        {
            FileSystemInfo info = Directory.Exists(current) ? new DirectoryInfo(current) : new FileInfo(current);
            if (info.Exists && (info.Attributes.HasFlag(FileAttributes.ReparsePoint) || info.LinkTarget is not null))
                return true;

            var parent = Path.GetDirectoryName(current);
            if (string.IsNullOrEmpty(parent) || string.Equals(parent, current, cmp)) break;
            current = parent;
        }

        return false;
    }

    private sealed record ResolvedEntry(
        EditorFileTargetDto Target,
        IReadOnlyList<EditorFileTargetDto>? SecondaryFiles,
        IReadOnlyList<BevelReferenceLink>? References);
}
