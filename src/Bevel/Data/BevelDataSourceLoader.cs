using Microsoft.Extensions.FileSystemGlobbing;
using System.Collections;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Xml.Linq;
using YamlDotNet.Core;
using YamlDotNet.Core.Events;

namespace Bevel;

/// <summary>
///     Loader backing <see cref="DataSourceAttribute" />. The dataset shape (single value vs list) is inferred
///     from file content, so <see cref="DataType" /> is only available after <see cref="LoadAsync" /> has completed.
/// </summary>
internal sealed class BevelDataSourceLoader : IBevelDataLoader
{
    private readonly List<(string Member, string Message)> _uniqueWarnings = [];

    /// <summary>BEVEL089 warnings of the last load: [Unique] values that differ only by case.</summary>
    public IReadOnlyList<(string Member, string Message)> UniqueWarnings => _uniqueWarnings;

    private readonly DataSourceAttribute _source;
    private readonly Type _targetType;
    private Type? _dataType;

    private string _full = ""; // resolved absolute file/directory (or directory for patterns)
    private bool _isMarkdown;
    private bool _isFileGlob; // one object per file; items get a SourcePath relative to the dataset directory
    private string? _pattern; // wildcard last segment, if any

    // Development-only provenance tracking (never populated in Production).
    private bool _trackProvenance;
    private string? _singleFileRel;
    private BevelSourceSpan? _singleSpan;
    private Dictionary<object, BevelSourceSpan>? _itemSpans;
    private Dictionary<string, BevelSourceSpan>? _spansBySourcePath;
    private IReadOnlyList<(int StartLine, int EndLine)>? _lastFileLineSpans;

    /// <summary>Single-item provenance span captured during Development prebuild.</summary>
    internal BevelSourceSpan? SingleProvenance => _singleSpan;

    /// <summary>Resolves final index-aligned item provenance spans after processors and ordering.</summary>
    internal IReadOnlyList<BevelSourceSpan?>? BuildItemProvenance(object? finalValue)
    {
        if (!_trackProvenance || finalValue is null || _dataType is not { IsGenericType: true } dt ||
            dt.GetGenericTypeDefinition() != typeof(IReadOnlyList<>))
            return null;

        var sourcePathProp = _targetType.GetProperty("SourcePath",
            BindingFlags.Public | BindingFlags.Instance | BindingFlags.IgnoreCase);
        if (sourcePathProp?.PropertyType != typeof(string)) sourcePathProp = null;

        var result = new List<BevelSourceSpan?>();
        foreach (var item in (IEnumerable)finalValue)
        {
            BevelSourceSpan? span = null;
            if (item is not null)
            {
                if (_itemSpans is not null && _itemSpans.TryGetValue(item, out var exact))
                {
                    span = exact;
                }
                else if (sourcePathProp is not null && _spansBySourcePath is not null &&
                         sourcePathProp.GetValue(item) is string { Length: > 0 } sp)
                {
                    var norm = sp.Replace('\\', '/');
                    if (_spansBySourcePath.TryGetValue(norm, out var bySp))
                        span = bySp;
                }
                else if (_singleFileRel is not null)
                {
                    span = new BevelSourceSpan(_singleFileRel);
                }
            }

            result.Add(span);
        }

        return result;
    }

    private void RecordItemSpan(object? item, string? fullPath, int? startLine = null, int? endLine = null,
        string? sourcePathKey = null)
    {
        if (!_trackProvenance || _ctx is null || fullPath is null) return;
        var rel = _ctx.ToRelativeContentPath(fullPath);
        if (rel is null) return;
        var span = new BevelSourceSpan(rel, startLine, endLine);
        if (item is not null)
        {
            _itemSpans ??= new Dictionary<object, BevelSourceSpan>(ReferenceEqualityComparer.Instance);
            _itemSpans[item] = span;
        }

        if (!string.IsNullOrEmpty(sourcePathKey))
        {
            _spansBySourcePath ??= new Dictionary<string, BevelSourceSpan>(StringComparer.OrdinalIgnoreCase);
            _spansBySourcePath[sourcePathKey.Replace('\\', '/')] = span;
        }
    }

    private void RecordSingleSpan(string? fullPath, int? startLine = null, int? endLine = null)
    {
        if (!_trackProvenance || _ctx is null || fullPath is null) return;
        var rel = _ctx.ToRelativeContentPath(fullPath);
        if (rel is not null) _singleSpan = new BevelSourceSpan(rel, startLine, endLine);
    }

    public BevelDataSourceLoader(Type targetType, DataSourceAttribute source)
    {
        _targetType = targetType ?? throw new ArgumentNullException(nameof(targetType));
        _source = source ?? throw new ArgumentNullException(nameof(source));
    }

    /// <summary>
    ///     Directory of the source file declaring the attribute. Paths starting with <c>./</c> or <c>../</c> resolve
    ///     against it; when null they resolve against the project root like every other path.
    /// </summary>
    public string? SourceDirectory { get; init; }

    /// <summary>Processed members ([Process&lt;T&gt;]) planned by prebuild; empty when there are none.</summary>
    public IReadOnlyList<ProcessorBinding> Processors { get; init; } = [];

    /// <summary>Type-level processors ([Process&lt;T&gt;] on the item type), in run order.</summary>
    public IReadOnlyList<TypeProcessorBinding> TypeProcessors { get; init; } = [];

    /// <summary>Dataset post-processors ([PostProcess&lt;T&gt;] on the item type), in run order.</summary>
    public IReadOnlyList<PostProcessorBinding> PostProcessors { get; init; } = [];

    private bool HasProcessing => Processors.Count > 0 || TypeProcessors.Count > 0;

    private void Process(JsonObject obj, string where)
    {
        if (Processors.Count == 0) return;
        var started = System.Diagnostics.Stopwatch.GetTimestamp();
        try
        {
            ProcessorBinding.Apply(Processors, obj, Name, where);
        }
        finally
        {
            _ctx?.AddProcessorTicks(started);
        }
    }

    private BevelLoadContext? _ctx;

    // Binds an item, then runs the type-level processors on it. Member processors already ran on the node.
    // Returns false when a processor removed the item (single-object datasets: error).
    private bool BindItem<T>(JsonObject obj, string where, out T item, bool single = false)
    {
        BevelRequired.Check(typeof(T), obj, Name, where, _isMarkdown, Processors, TypeProcessors.Count > 0, _isFileGlob);
        var bound = BevelBinding.Bind(typeof(T), obj, Name, where)!;
        if (TypeProcessors.Count == 0)
        {
            item = (T)bound;
            return true;
        }

        var started = System.Diagnostics.Stopwatch.GetTimestamp();
        string? removedBy;
        object? result;
        try
        {
            result = TypeProcessorBinding.Apply(TypeProcessors, bound, Name, where, out removedBy);
        }
        finally
        {
            _ctx?.AddProcessorTicks(started);
        }

        if (result is null)
        {
            if (single)
                throw new GroupException("BEVEL093",
                    $"Dataset '{Name}': {where}: processor '{removedBy}' removed the item, but '{_source.Path}' loads a single {typeof(T).Name}. A single-object dataset cannot lose its item; only list datasets can have items removed.");
            _ctx?.RecordRemoved(Name, bound, removedBy!);
            item = default!;
            return false;
        }

        BevelRequired.CheckProcessed(typeof(T), result, Name, where);
        item = (T)result;
        return true;
    }

    // Xml items are bound straight from elements; processing round-trips the bound item through JSON.
    private bool ProcessBound<T>(T item, string where, out T processed, bool single = false)
    {
        processed = item;
        if (!HasProcessing || item is null) return true;
        var obj = (JsonObject)JsonSerializer.SerializeToNode(item, typeof(T), BevelBinding.Options)!;
        Process(obj, where);
        return BindItem(obj, where, out processed, single);
    }

    public string Name => _source.Name;

    /// <summary>The declared path or pattern (build stats derive the dataset kind from it).</summary>
    internal string SourcePath => _source.Path;

    /// <summary>Concrete inferred type. Throws until <see cref="LoadAsync" /> has run.</summary>
    public Type DataType => _dataType
                            ?? throw new InvalidOperationException(
                                $"Dataset '{Name}': DataType is inferred from '{_source.Path}' and is unavailable before LoadAsync.");

    public async Task<object?> LoadAsync(BevelLoadContext context, CancellationToken cancellationToken = default)
    {
        var previous = context.CurrentDataset;
        context.SetCurrentDataset(new BevelDatasetInfo(Name, _source.Path, context.ContentRootPath));
        try
        {
            var result = await LoadCoreAsync(context, cancellationToken);
            result = PostProcess(result);
            result = ApplyOrderBy(result);
            CheckUnique(result);
            return result;
        }
        catch (Exception ex) when (ex is not OperationCanceledException && ex is not BevelDataSourceException &&
                                   ex is not GroupException)
        {
            throw new BevelDataSourceException(
                $"Dataset '{Name}' (path '{_source.Path}'{(_full.Length > 0 ? $", resolved '{_full}'" : "")}): {ex.Message}",
                ex);
        }
        finally
        {
            context.SetCurrentDataset(previous);
        }
    }

    // Whole-dataset processors: after every item is bound and processed, before OrderBy, [Unique] and groups.
    private object? PostProcess(object? result)
    {
        if (PostProcessors.Count == 0) return result;
        if (!typeof(List<>).MakeGenericType(_targetType).IsInstanceOfType(result))
            throw new GroupException("BEVEL097",
                $"Dataset '{Name}': [PostProcess<{PostProcessors[0].ProcessorType.Name}>] on '{_targetType.Name}' needs a list dataset, but '{_source.Path}' loads a single {_targetType.Name}. Post-processors only run on lists.");
        var started = System.Diagnostics.Stopwatch.GetTimestamp();
        try
        {
            return PostProcessorBinding.Apply(PostProcessors, result!, Name);
        }
        finally
        {
            _ctx?.AddProcessorTicks(started);
        }
    }

    private async Task<object?> LoadCoreAsync(BevelLoadContext context, CancellationToken ct)
    {
        var declared = _source.Path;
        var full = Resolve(context, declared, out var pattern);
        _full = full;
        _pattern = pattern;
        _ctx = context;
        _trackProvenance = context.IsDevelopment;
        _singleFileRel = null;
        _singleSpan = null;
        _itemSpans = null;
        _spansBySourcePath = null;
        _lastFileLineSpans = null;

        // Item SourcePaths are relative to the dataset directory for directory/pattern datasets, else the content root.
        var perFileBase = pattern is not null || Directory.Exists(full);
        context.SetCurrentDataset(new BevelDatasetInfo(Name, declared, perFileBase ? full : context.ContentRootPath));

        if (pattern is not null)
        {
            if (!Directory.Exists(full))
                throw new BevelDataSourceException(
                    $"Dataset '{Name}': directory for path '{declared}' (resolved to '{full}') does not exist.");
            var ext0 = Path.GetExtension(pattern).ToLowerInvariant();
            if (ext0 is ".md" or ".markdown") return await InvokeAsync(nameof(MarkdownDir), context, ct);
            _reader = ReaderFor(context, ext0, $"pattern '{pattern}' for path '{declared}'");
            return await InvokeAsync(nameof(FileGlob), context, ct);
        }

        var isDir = Directory.Exists(full);
        if (!isDir && !File.Exists(full))
            throw new BevelDataSourceException(
                $"Dataset '{Name}': path '{declared}' (resolved to '{full}') does not exist.");

        if (isDir) return await InvokeAsync(nameof(MarkdownDir), context, ct);

        var ext = Path.GetExtension(full).ToLowerInvariant();
        switch (ext)
        {
            case ".xml":
                return await InvokeAsync(string.IsNullOrWhiteSpace(_source.Element) ? nameof(XmlOne) : nameof(XmlList),
                    context, ct);
            case ".md":
            case ".markdown":
                return await InvokeAsync(nameof(MarkdownOne), context, ct);
            default:
                _reader = ReaderFor(context, ext, $"file extension '{ext}' for path '{_source.Path}'");
                return await InvokeAsync(nameof(FileOne), context, ct);
        }
    }

    private IBevelFormatReader? _reader;

    private IBevelFormatReader ReaderFor(BevelLoadContext context, string extension, string what)
    {
        var registry = Registry(context);
        if (extension.Length > 0 && registry.TryGet(extension, out var reader)) return reader;
        throw new GroupException("BEVEL098",
            $"Dataset '{Name}': unsupported {what}. Bevel can load: {registry.Describe()}, or a directory of Markdown files. " +
            "To load another format, register an IBevelFormatReader (see AddBevelFormat).");
    }

    private static BevelFormatRegistry Registry(BevelLoadContext context)
    {
        return context.Services.GetService(typeof(BevelFormatRegistry)) as BevelFormatRegistry ??
               BevelFormatRegistry.Default;
    }

    private string Resolve(BevelLoadContext context, string declared, out string? pattern)
    {
        var norm = declared.Replace('\\', '/');
        var sourceRelative = norm.StartsWith("./", StringComparison.Ordinal) ||
                             norm.StartsWith("../", StringComparison.Ordinal);
        string full;
        pattern = null;
        // Split at the first segment containing a wildcard: everything before is the root directory, the rest a glob.
        var segments = norm.Split('/');
        var firstWild = Array.FindIndex(segments, static x => x.IndexOfAny(['*', '?']) >= 0);
        if (firstWild >= 0)
        {
            for (var i = firstWild; i < segments.Length; i++)
            {
                var seg = segments[i];
                var wild = seg.IndexOfAny(['*', '?']) >= 0;
                if (wild && i < segments.Length - 1 && seg != "**" ||
                    seg == "**" && i == segments.Length - 1)
                    throw new BevelDataSourceException(
                        $"Dataset '{Name}': wildcards are only allowed in the last path segment, or as '**' ('{declared}').");
            }

            pattern = string.Join('/', segments[firstWild..]);
            norm = string.Join('/', segments[..firstWild]) + "/";
            if (norm == "/" && firstWild == 0) norm = "./";
        }

        if (sourceRelative && SourceDirectory is not null)
            full = Path.GetFullPath(Path.Combine(SourceDirectory, norm));
        else
            full = context.ResolvePath(norm);
        // TrimEndingDirectorySeparator keeps filesystem roots intact ("/" or "C:\\" stay as-is).
        return pattern is null ? full : Path.TrimEndingDirectorySeparator(full);
    }

    private bool IsRecursive => _pattern is not null && _pattern.Contains('/');

    private IEnumerable<string> GlobFiles(BevelLoadContext c)
    {
        c.RegisterInputDirectory(_full);
        if (!IsRecursive)
        {
            var files = Directory.GetFiles(_full, _pattern!, SearchOption.TopDirectoryOnly)
                .OrderBy(static f => f, StringComparer.OrdinalIgnoreCase).ToList();
            foreach (var f in files) c.RegisterInputFile(f);
            return files;
        }

        c.RegisterRecursiveInputDirectory(_full);

        // Hidden/system entries are skipped silently; symlinks/reparse points are skipped (never followed, so
        // loops are impossible) and logged.
        var relative = new List<string>();
        Walk(c, _full, relative);
        var matcher = new Matcher(StringComparison.OrdinalIgnoreCase);
        matcher.AddInclude(_pattern!);
        var matched = matcher.Match(_full, relative).Files.Select(static m => m.Path)
            .OrderBy(static f => f, StringComparer.Ordinal)
            .Select(f => Path.Combine(_full, f)).ToList();
        foreach (var f in matched) c.RegisterInputFile(f);
        return matched;
    }

    private void Walk(BevelLoadContext c, string dir, List<string> files)
    {
        var options = new EnumerationOptions
        {
            AttributesToSkip = 0,
            IgnoreInaccessible = true,
            ReturnSpecialDirectories = false
        };
        foreach (var entry in new DirectoryInfo(dir).EnumerateFileSystemInfos("*", options))
        {
            if (entry.Attributes.HasFlag(FileAttributes.ReparsePoint) || entry.LinkTarget is not null)
            {
                var rel = Path.GetRelativePath(c.ContentRootPath, entry.FullName).Replace('\\', '/');
                c.Log($"Dataset '{Name}': skipped symbolic link '{rel}' (symlinks are not followed).");
                continue;
            }

            if ((entry.Attributes & (FileAttributes.Hidden | FileAttributes.System)) != 0) continue;
            if (entry is DirectoryInfo)
            {
                c.RegisterInputDirectory(entry.FullName);
                Walk(c, entry.FullName, files);
            }
            else
            {
                files.Add(Path.GetRelativePath(_full, entry.FullName).Replace('\\', '/'));
            }
        }
    }

    private async Task<object?> InvokeAsync(string method, BevelLoadContext context, CancellationToken ct)
    {
        var m = typeof(BevelDataSourceLoader).GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic)!
            .MakeGenericMethod(_targetType);
        var task = (Task<object?>)m.Invoke(this, [context, ct])!;
        return await task;
    }

    private Task<object?> Done<T>(object? value)
    {
        _dataType = typeof(T);
        return Task.FromResult(value);
    }

    private BevelReferenceResolver? Resolver<T>(BevelLoadContext c)
    {
        var refs = BevelBinding.GetReferences(typeof(T));
        return refs.Count == 0 ? null : new BevelReferenceResolver(c, Name, refs);
    }

    private async Task<object?> FileOne<T>(BevelLoadContext c, CancellationToken ct)
    {
        // A list at the root (JSON array, YAML sequence, reader-returned array) makes a list dataset.
        _singleFileRel = _trackProvenance ? c.ToRelativeContentPath(_full) : null;
        var root = await ReadNodeAsync(c, _full, _reader!, ct);
        if (root is JsonArray) return Items<T>(root, Resolver<T>(c));
        return await Done<T>(One<T>(root, Resolver<T>(c)));
    }

    private async Task<object?> FileGlob<T>(BevelLoadContext c, CancellationToken ct)
    {
        _isFileGlob = true;
        var resolver = Resolver<T>(c);
        var list = new List<T>();
        var declaresSourcePath = typeof(T).GetProperty("SourcePath", BindingFlags.Public | BindingFlags.Instance |
                                                                     BindingFlags.IgnoreCase)?.PropertyType == typeof(string);
        foreach (var file in GlobFiles(c))
        {
            var node = await ReadNodeAsync(c, file, _reader!, ct);
            var where = $"'{Path.GetFileName(file)}'";
            var obj = node as JsonObject ?? throw new BevelDataSourceException(
                $"Dataset '{Name}': {where} must contain an object (pattern datasets bind one {typeof(T).Name} per file).");
            var spKey = Path.GetRelativePath(_full, c.ResolvePath(file)).Replace('\\', '/')
                .Normalize(System.Text.NormalizationForm.FormC);
            if (declaresSourcePath && BevelBinding.Find(obj, "SourcePath") is null)
                BevelBinding.Set(obj, "SourcePath", spKey);
            resolver?.Resolve(obj, where);
            Process(obj, where);
            if (BindItem<T>(obj, where, out var kept))
            {
                list.Add(kept);
                RecordItemSpan(kept, file, 1, null, spKey);
            }
        }

        _dataType = typeof(IReadOnlyList<T>);
        return list;
    }

    private async Task<JsonNode?> ReadNodeAsync(BevelLoadContext c, string path, IBevelFormatReader reader,
        CancellationToken ct)
    {
        var full = c.ResolvePath(path);
        c.RegisterInputFile(full);
        var text = await File.ReadAllTextAsync(full, ct);
        if (_trackProvenance)
        {
            var ext = Path.GetExtension(full).ToLowerInvariant();
            _lastFileLineSpans = ext switch
            {
                ".yml" or ".yaml" => BevelSourceLineScanner.ScanYamlItems(text),
                ".json" => BevelSourceLineScanner.ScanJsonItems(text),
                _ => null
            };
        }

        if (reader is IBuiltInFormatReader)
            return reader.Read(new BevelFormatSource(full, text, c)); // built-in: errors surface unchanged
        try
        {
            return reader.Read(new BevelFormatSource(full, text, c));
        }
        catch (Exception ex) when (ex is not OperationCanceledException && ex is not GroupException)
        {
            var rel = Path.GetRelativePath(c.ContentRootPath, full).Replace('\\', '/');
            var line = ex is BevelFormatException { Line: > 0 } fe
                ? $" (line {fe.Line}{(fe.Column > 0 ? $", column {fe.Column}" : "")})"
                : "";
            throw new GroupException("BEVEL099",
                $"Dataset '{Name}': format reader '{reader.GetType().Name}' could not read '{rel}'{line}: {ex.Message}");
        }
    }

    private object? Items<T>(JsonNode? root, BevelReferenceResolver? resolver)
    {
        var list = new List<T>();
        var arr = root as JsonArray ?? throw new InvalidOperationException("Expected a list at the document root.");
        var spans = _lastFileLineSpans;
        for (var i = 0; i < arr.Count; i++)
        {
            var where = $"'{_source.Path}' item #{i + 1}";
            var obj = arr[i] as JsonObject ??
                      throw new BevelDataSourceException($"Dataset '{Name}': {where} must be an object.");
            resolver?.Resolve(obj, where);
            Process(obj, where);
            if (BindItem<T>(obj, where, out var kept))
            {
                list.Add(kept);
                if (spans is not null && i < spans.Count)
                    RecordItemSpan(kept, _full, spans[i].StartLine, spans[i].EndLine);
                else
                    RecordItemSpan(kept, _full);
            }
        }

        _dataType = typeof(IReadOnlyList<T>);
        return list;
    }

    private T One<T>(JsonNode? root, BevelReferenceResolver? resolver)
    {
        var where = $"'{_source.Path}'";
        var obj = root as JsonObject ??
                  throw new BevelDataSourceException($"Dataset '{Name}': {where} must contain an object.");
        resolver?.Resolve(obj, where);
        Process(obj, where);
        BindItem<T>(obj, where, out var one, single: true);
        if (_lastFileLineSpans is { Count: > 0 } spans)
            RecordSingleSpan(_full, spans[0].StartLine, spans[0].EndLine);
        else
            RecordSingleSpan(_full, 1);
        return one;
    }

    private async Task<object?> XmlList<T>(BevelLoadContext c, CancellationToken ct)
    {
        // "{namespace}name" matches an exact expanded name; a plain name matches the local name in any namespace,
        // so documents with a default xmlns still bind.
        var element = _source.Element!;
        RejectXmlReferences<T>();
        _singleFileRel = _trackProvenance ? c.ToRelativeContentPath(_full) : null;
        var doc = await c.ReadXmlDocumentAsync(_full, ct);
        var matches = element.StartsWith('{')
            ? doc.Descendants(XName.Get(element))
            : doc.Descendants().Where(e => e.Name.LocalName == element);
        var list = new List<T>();
        foreach (var e in matches)
            if (ProcessBound(XmlBind<T>(e), $"'{_source.Path}'", out var kept))
            {
                list.Add(kept);
                RecordItemSpan(kept, _full, BevelSourceLineScanner.ScanXmlLine(e));
            }

        _dataType = typeof(IReadOnlyList<T>);
        return list;
    }

    private async Task<object?> XmlOne<T>(BevelLoadContext c, CancellationToken ct)
    {
        RejectXmlReferences<T>();
        var doc = await c.ReadXmlDocumentAsync(_full, ct);
        var root = doc.Root ?? throw new InvalidOperationException("XML document has no root element.");
        ProcessBound(XmlBind<T>(root), $"'{_source.Path}'", out var one, single: true);
        RecordSingleSpan(_full, BevelSourceLineScanner.ScanXmlLine(root) ?? 1);
        return await Done<T>(one);
    }

    // Same BEVEL092 rule set as JSON/YAML/Markdown: a presence node (attribute/child names) goes through BevelRequired
    // before the binder, which would otherwise silently default missing constructor parameters.
    private T XmlBind<T>(XElement e)
    {
        var presence = new JsonObject();
        foreach (var a in e.Attributes()) presence[a.Name.LocalName] = a.Value;
        foreach (var c in e.Elements()) presence[c.Name.LocalName] = c.Value;
        BevelRequired.Check(typeof(T), presence, Name, $"'{_source.Path}'", false, Processors,
            TypeProcessors.Count > 0);
        return BevelXmlBinder.Bind<T>(e);
    }

    private void RejectXmlReferences<T>()
    {
        if (BevelBinding.GetReferences(typeof(T)).Count > 0)
            throw new BevelDataSourceException(
                $"Dataset '{Name}': [Reference] is not supported for XML datasets.");
    }

    private static JsonObject MergeDocument(BevelLoaders.MarkdownDataLoader.ParsedDocument doc)
    {
        var front = doc.Front;
        if (BevelBinding.Find(front, "slug") is JsonValue sv && sv.TryGetValue<string>(out var fs))
            BevelBinding.Set(front, "slug", fs.Normalize(System.Text.NormalizationForm.FormC));
        if (BevelBinding.Find(front, "slug") is null)
        {
            // index.md inside a folder takes the folder's name; an index.md at the root keeps "index".
            var slug = doc.Slug;
            var rel = doc.SourcePath.Split('/');
            if (rel.Length > 1 && slug.Equals("index", StringComparison.OrdinalIgnoreCase))
                slug = rel[^2].Normalize(System.Text.NormalizationForm.FormC);
            BevelBinding.Set(front, "Slug", slug);
        }

        BevelBinding.Set(front, "SourcePath", doc.SourcePath);
        BevelBinding.Set(front, "RawMarkdown", doc.Body);
        return front;
    }

    private string[]? _declaredRemoved;

    private static readonly string[] RemovedMarkdownMembers =
        ["Html", "Excerpt", "WordCount", "ReadingMinutes", "Headings"];

    // Bevel used to render Markdown at build time. A record that still declares those members would silently get
    // defaults, so fail with a clear message (unless the document's front matter supplies the value itself).
    private void RejectRemovedMembers<T>(JsonObject front, string where)
    {
        // Which of the removed members the item type declares is a per-dataset constant; look it up once.
        _declaredRemoved ??= RemovedMarkdownMembers.Where(name =>
            TypeProcessors.Count == 0 &&
            !Processors.Any(p => string.Equals(p.Member, name, StringComparison.OrdinalIgnoreCase)) &&
            typeof(T).GetProperty(name, BindingFlags.Public | BindingFlags.Instance | BindingFlags.IgnoreCase) is not
                null).ToArray();
        foreach (var name in _declaredRemoved)
        {
            if (BevelBinding.Find(front, name) is null)
                throw new GroupException("BEVEL080",
                    $"Dataset '{Name}': {where}: '{name}' is not provided for Markdown datasets. Bevel no longer " +
                    "renders Markdown at build time. Remove it from the record and render 'RawMarkdown' (the body " +
                    "without front matter) in a Razor component, or compute the value at build time with [Process<TProcessor>(nameof(RawMarkdown))] and an IProcessor<TSource, TResult>.");
        }
    }

    private async Task<object?> MarkdownOne<T>(BevelLoadContext c, CancellationToken ct)
    {
        _isMarkdown = true;
        var file = c.ResolvePath(_full);
        c.RegisterInputFile(file);
        var obj = MergeDocument(await BevelLoaders.MarkdownDataLoader.ReadParsedAsync(file, c.ContentRootPath, ct));
        RejectRemovedMembers<T>(obj, $"'{_source.Path}'");
        Resolver<T>(c)?.Resolve(obj, $"'{_source.Path}'");
        Process(obj, $"'{_source.Path}'");
        BindItem<T>(obj, $"'{_source.Path}'", out var one, single: true);
        RecordSingleSpan(file, 1);
        return await Done<T>(one);
    }

    private async Task<object?> MarkdownDir<T>(BevelLoadContext c, CancellationToken ct)
    {
        _isMarkdown = true;
        var files = (_pattern is null
            ? c.ListMarkdownFiles(_full, "*.md", SearchOption.AllDirectories)
            : !IsRecursive
                ? c.ListMarkdownFiles(_full, _pattern, SearchOption.TopDirectoryOnly)
                : GlobFiles(c)).ToList();

        // Every file is read and parsed once, before any item is processed, so a bad file is reported before a
        // processing error in an earlier one (as before). Entries are released as they are consumed.
        var docs = new List<BevelLoaders.MarkdownDataLoader.ParsedDocument>(files.Count);
        foreach (var file in files)
            docs.Add(await BevelLoaders.MarkdownDataLoader.ReadParsedAsync(file, _full, ct));

        var resolver = Resolver<T>(c);
        var list = new List<T>(docs.Count);
        for (var i = 0; i < docs.Count; i++)
        {
            var sourcePath = docs[i].SourcePath;
            var obj = MergeDocument(docs[i]);
            docs[i] = default;
            var where = $"'{_source.Path}/{sourcePath}'";
            RejectRemovedMembers<T>(obj, where);

            resolver?.Resolve(obj, where);
            Process(obj, where);
            if (BindItem<T>(obj, where, out var kept))
            {
                list.Add(kept);
                RecordItemSpan(kept, files[i], 1, null, sourcePath);
            }
        }

        _dataType = typeof(IReadOnlyList<T>);
        return list;
    }

    // [Unique]: runs on the final values (after processors and OrderBy). Null values are skipped.
    private void CheckUnique(object? result)
    {
        _uniqueWarnings.Clear();
        var members = AttributeDeclarations.Discover<UniqueAttribute>(_targetType);
        if (members.Count == 0) return;
        foreach (var m in members.Where(static m => m.Conflict is not null))
            throw new GroupException("BEVEL078",
                $"Dataset '{Name}': [Unique] on '{_targetType.Name}.{m.Name}': {m.Conflict}");
        if (result is null || _dataType is not { IsGenericType: true } dt ||
            dt.GetGenericTypeDefinition() != typeof(IReadOnlyList<>))
            throw new GroupException("BEVEL090",
                $"Dataset '{Name}': [Unique] on '{_targetType.Name}.{members[0].Name}' applies only to list datasets. '{_source.Path}' loads a single {_targetType.Name}.");

        var items = ((IEnumerable)result).Cast<object?>().ToList();
        var sourcePath = _targetType.GetProperty("SourcePath", BindingFlags.Public | BindingFlags.Instance);
        string Label(int i) => sourcePath?.GetValue(items[i]) is string { Length: > 0 } sp ? sp : $"item #{i + 1}";

        foreach (var m in members)
        {
            var prop = m.Property ?? throw new GroupException("BEVEL090",
                $"Dataset '{Name}': [Unique] on '{_targetType.Name}.{m.Name}': the member must be a public property (or a constructor parameter backed by one).");
            var ignoreCase = m.Attributes[0].IgnoreCase;
            if (ignoreCase && prop.PropertyType != typeof(string))
                throw new GroupException("BEVEL091",
                    $"Dataset '{Name}': [Unique(IgnoreCase = true)] on '{_targetType.Name}.{m.Name}' needs a string member, but it is {prop.PropertyType.Name}.");

            var exact = new Dictionary<object, int>(ignoreCase
                ? new IgnoreCaseComparer()
                : EqualityComparer<object>.Default);
            var folded = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            var warned = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (var i = 0; i < items.Count; i++)
            {
                if (items[i] is null || prop.GetValue(items[i]) is not { } value) continue;
                if (exact.TryGetValue(value, out var first))
                    throw new GroupException("BEVEL079",
                        $"Dataset '{Name}': '{m.Name}' value '{value}' is used by '{Label(first)}' and '{Label(i)}'.");
                exact[value] = i;
                if (ignoreCase || value is not string text) continue;
                if (folded.TryGetValue(text, out var other))
                {
                    if (warned.Add(text))
                        _uniqueWarnings.Add((m.Name,
                            $"Dataset '{Name}': '{m.Name}' values '{(string)prop.GetValue(items[other])!}' ('{Label(other)}') and '{text}' ('{Label(i)}') differ only by case. They are unique, but if they are used in file names or URLs they can overwrite each other on case-insensitive file systems (Windows, macOS by default). Use [Unique(IgnoreCase = true)] to make this an error."));
                }
                else
                {
                    folded[text] = i;
                }
            }
        }
    }

    private sealed class IgnoreCaseComparer : IEqualityComparer<object>
    {
        public new bool Equals(object? x, object? y) =>
            string.Equals((string?)x, (string?)y, StringComparison.OrdinalIgnoreCase);

        public int GetHashCode(object o) => StringComparer.OrdinalIgnoreCase.GetHashCode((string)o);
    }

    private object? ApplyOrderBy(object? result)
    {
        if (string.IsNullOrWhiteSpace(_source.OrderBy)) return result;

        var elem = _dataType is { IsGenericType: true } dt && dt.GetGenericTypeDefinition() == typeof(IReadOnlyList<>)
            ? dt.GetGenericArguments()[0]
            : throw new BevelDataSourceException($"Dataset '{Name}': OrderBy applies only to list datasets.");

        var sorted = (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(elem))!;
        foreach (var o in BevelOrdering.Apply(elem, ((IEnumerable)result!).Cast<object>(), _source.OrderBy, Name))
            sorted.Add(o);
        return sorted;
    }
}

/// <summary>Shared <c>OrderBy</c> parsing and ordering ("Member [asc|desc], ...") over public members.</summary>
internal static class BevelOrdering
{
    public static IEnumerable<object> Apply(Type elem, IEnumerable<object> source, string orderBy, string dataset)
    {
        var keys = new List<(Func<object, object?> Get, bool Desc)>();
        foreach (var part in orderBy.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var bits = part.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            var desc = false;
            if (bits.Length == 2 && bits[1].Equals("desc", StringComparison.OrdinalIgnoreCase)) desc = true;
            else if (bits.Length == 2 && bits[1].Equals("asc", StringComparison.OrdinalIgnoreCase)) desc = false;
            else if (bits.Length != 1)
                throw new BevelDataSourceException(
                    $"Dataset '{dataset}': invalid OrderBy segment '{part}'. Use 'Member [asc|desc]'.");

            const BindingFlags f = BindingFlags.Public | BindingFlags.Instance | BindingFlags.IgnoreCase;
            var prop = elem.GetProperty(bits[0], f);
            var field = prop is null ? elem.GetField(bits[0], f) : null;
            if (prop is null && field is null)
                throw new BevelDataSourceException(
                    $"Dataset '{dataset}': OrderBy member '{bits[0]}' does not exist on {elem.Name}.");
            keys.Add((prop is not null ? o => prop.GetValue(o) : o => field!.GetValue(o), desc));
        }

        var items = source.ToList();
        IOrderedEnumerable<object>? ordered = null;
        foreach (var (get, desc) in keys)
            ordered = ordered is null
                ? desc ? items.OrderByDescending(get, KeyComparer.Instance) : items.OrderBy(get, KeyComparer.Instance)
                : desc
                    ? ordered.ThenByDescending(get, KeyComparer.Instance)
                    : ordered.ThenBy(get, KeyComparer.Instance);
        return ordered ?? (IEnumerable<object>)items;
    }

    private sealed class KeyComparer : IComparer<object?>
    {
        public static readonly KeyComparer Instance = new();

        public int Compare(object? x, object? y)
        {
            if (x is null) return y is null ? 0 : -1;
            if (y is null) return 1;
            if (x is string a && y is string b) return string.Compare(a, b, StringComparison.OrdinalIgnoreCase);
            if (x is IComparable cx) return cx.CompareTo(y);
            return string.Compare(x.ToString(), y.ToString(), StringComparison.OrdinalIgnoreCase);
        }
    }
}

/// <summary>Raised when a <see cref="DataSourceAttribute" /> dataset cannot be loaded.</summary>
internal sealed class BevelDataSourceException : Exception
{
    public BevelDataSourceException(string message, Exception? inner = null) : base(message, inner)
    {
    }
}
