using System.Collections;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Xml.Linq;
using YamlDotNet.Core;
using YamlDotNet.Core.Events;

namespace Strop;

/// <summary>
/// Loader backing <see cref="StropDataSourceAttribute"/>. The dataset shape (single value vs list) is inferred
/// from file content, so <see cref="DataType"/> is only available after <see cref="LoadAsync"/> has completed.
/// </summary>
internal sealed class StropDataSourceLoader : IStropDataLoader
{
    private readonly Type _targetType;
    private readonly StropDataSourceAttribute _source;
    private Type? _dataType;

    public StropDataSourceLoader(Type targetType, StropDataSourceAttribute source)
    {
        _targetType = targetType ?? throw new ArgumentNullException(nameof(targetType));
        _source = source ?? throw new ArgumentNullException(nameof(source));
    }

    public string Name => _source.Name;

    /// <summary>
    /// Directory of the source file declaring the attribute. Paths starting with <c>./</c> or <c>../</c> resolve
    /// against it; when null they resolve against the project root like every other path.
    /// </summary>
    public string? SourceDirectory { get; init; }

    private string _full = "";        // resolved absolute file/directory (or directory for patterns)
    private string? _pattern;         // wildcard last segment, if any

    /// <summary>Concrete inferred type. Throws until <see cref="LoadAsync"/> has run.</summary>
    public Type DataType => _dataType
        ?? throw new InvalidOperationException($"Dataset '{Name}': DataType is inferred from '{_source.Path}' and is unavailable before LoadAsync.");

    public async Task<object?> LoadAsync(StropLoadContext context, CancellationToken cancellationToken = default)
    {
        try
        {
            var result = await LoadCoreAsync(context, cancellationToken);
            return ApplyOrderBy(result);
        }
        catch (Exception ex) when (ex is not OperationCanceledException && ex is not StropDataSourceException)
        {
            throw new StropDataSourceException($"Dataset '{Name}' (path '{_source.Path}'{(_full.Length > 0 ? $", resolved '{_full}'" : "")}): {ex.Message}", ex);
        }
    }

    private async Task<object?> LoadCoreAsync(StropLoadContext context, CancellationToken ct)
    {
        var declared = _source.Path;
        var full = Resolve(context, declared, out var pattern);
        _full = full;
        _pattern = pattern;

        if (pattern is not null)
        {
            if (!Directory.Exists(full))
            {
                throw new StropDataSourceException($"Dataset '{Name}': directory for path '{declared}' (resolved to '{full}') does not exist.");
            }
            var ext0 = Path.GetExtension(pattern).ToLowerInvariant();
            return ext0 switch
            {
                ".json" => await InvokeAsync(nameof(JsonGlob), context, ct),
                ".yaml" or ".yml" => await InvokeAsync(nameof(YamlGlob), context, ct),
                ".md" or ".markdown" => await InvokeAsync(nameof(MarkdownDir), context, ct),
                _ => throw new StropDataSourceException(
                    $"Dataset '{Name}': unsupported pattern '{pattern}' for path '{declared}'. Patterns support .json, .yaml, .yml, .md, .markdown.")
            };
        }

        var isDir = Directory.Exists(full);
        if (!isDir && !File.Exists(full))
        {
            throw new StropDataSourceException($"Dataset '{Name}': path '{declared}' (resolved to '{full}') does not exist.");
        }

        if (isDir)
        {
            return await InvokeAsync(nameof(MarkdownDir), context, ct);
        }

        var ext = Path.GetExtension(full).ToLowerInvariant();
        switch (ext)
        {
            case ".json":
                return await InvokeAsync(IsJsonArray(full) ? nameof(JsonList) : nameof(JsonOne), context, ct);
            case ".yaml":
            case ".yml":
                return await InvokeAsync(IsYamlSequence(full) ? nameof(YamlList) : nameof(YamlOne), context, ct);
            case ".xml":
                return await InvokeAsync(string.IsNullOrWhiteSpace(_source.Element) ? nameof(XmlOne) : nameof(XmlList), context, ct);
            case ".md":
            case ".markdown":
                return await InvokeAsync(nameof(MarkdownOne), context, ct);
            default:
                throw new StropDataSourceException(
                    $"Dataset '{Name}': unsupported file extension '{ext}' for path '{_source.Path}'. Use .json, .yaml, .yml, .xml, .md, .markdown or a directory.");
        }
    }

    private string Resolve(StropLoadContext context, string declared, out string? pattern)
    {
        var norm = declared.Replace('\\', '/');
        var sourceRelative = norm.StartsWith("./", StringComparison.Ordinal) || norm.StartsWith("../", StringComparison.Ordinal);
        string full;
        pattern = null;
        var last = norm[(norm.LastIndexOf('/') + 1)..];
        if (last.IndexOfAny(['*', '?']) >= 0)
        {
            pattern = last;
            norm = norm[..^last.Length];
            if (norm.Length == 0) norm = "./";
        }
        if (norm.IndexOfAny(['*', '?']) >= 0)
        {
            throw new StropDataSourceException($"Dataset '{Name}': wildcards are only allowed in the last path segment ('{declared}').");
        }
        if (sourceRelative && SourceDirectory is not null)
        {
            full = Path.GetFullPath(Path.Combine(SourceDirectory, norm));
        }
        else
        {
            full = context.ResolvePath(norm);
        }
        // TrimEndingDirectorySeparator keeps filesystem roots intact ("/" or "C:\\" stay as-is).
        return pattern is null ? full : Path.TrimEndingDirectorySeparator(full);
    }

    private IEnumerable<string> GlobFiles(StropLoadContext c)
    {
        var files = Directory.GetFiles(_full, _pattern!, SearchOption.TopDirectoryOnly)
            .OrderBy(static f => f, StringComparer.OrdinalIgnoreCase).ToList();
        foreach (var f in files) c.RegisterInputFile(f);
        return files;
    }

    private async Task<object?> InvokeAsync(string method, StropLoadContext context, CancellationToken ct)
    {
        var m = typeof(StropDataSourceLoader).GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic)!
            .MakeGenericMethod(_targetType);
        var task = (Task<object?>)m.Invoke(this, [context, ct])!;
        return await task;
    }

    private static bool IsJsonArray(string path)
    {
        ReadOnlySpan<byte> bytes = File.ReadAllBytes(path);
        if (bytes.StartsWith("\uFEFF"u8))
        {
            bytes = bytes[3..]; // Utf8JsonReader rejects a UTF-8 BOM; JsonSerializer tolerates it.
        }
        var reader = new Utf8JsonReader(bytes, new JsonReaderOptions
        {
            CommentHandling = JsonCommentHandling.Skip,
            AllowTrailingCommas = true
        });
        return reader.Read() && reader.TokenType == JsonTokenType.StartArray;
    }

    private static bool IsYamlSequence(string path)
    {
        using var text = new StringReader(File.ReadAllText(path));
        var parser = new Parser(text);
        while (parser.MoveNext())
        {
            switch (parser.Current)
            {
                case SequenceStart: return true;
                case MappingStart: return false;
                case Scalar: return false;
            }
        }
        return false;
    }

    private Task<object?> Done<T>(object? value)
    {
        _dataType = typeof(T);
        return Task.FromResult(value);
    }

    private StropReferenceResolver? Resolver<T>(StropLoadContext c)
    {
        var refs = StropBinding.GetReferences(typeof(T));
        return refs.Count == 0 ? null : new StropReferenceResolver(c, Name, refs);
    }

    private async Task<object?> JsonList<T>(StropLoadContext c, CancellationToken ct)
    {
        var resolver = Resolver<T>(c);
        if (resolver is null)
        {
            var list = await c.ReadJsonAsync<List<T>>(_full, cancellationToken: ct);
            _dataType = typeof(IReadOnlyList<T>);
            return (IReadOnlyList<T>)list;
        }
        return Items<T>(await ReadNodeAsync(c, _full, yaml: false, ct), resolver);
    }

    private async Task<object?> JsonOne<T>(StropLoadContext c, CancellationToken ct)
    {
        var resolver = Resolver<T>(c);
        if (resolver is null)
        {
            return await Done<T>(await c.ReadJsonAsync<T>(_full, cancellationToken: ct));
        }
        return await Done<T>(One<T>(await ReadNodeAsync(c, _full, yaml: false, ct), resolver));
    }

    private async Task<object?> YamlList<T>(StropLoadContext c, CancellationToken ct)
    {
        var resolver = Resolver<T>(c);
        if (resolver is null)
        {
            var list = await c.ReadYamlAsync<List<T>>(_full, cancellationToken: ct);
            _dataType = typeof(IReadOnlyList<T>);
            return (IReadOnlyList<T>)list;
        }
        return Items<T>(await ReadNodeAsync(c, _full, yaml: true, ct), resolver);
    }

    private async Task<object?> YamlOne<T>(StropLoadContext c, CancellationToken ct)
    {
        var resolver = Resolver<T>(c);
        if (resolver is null)
        {
            return await Done<T>(await c.ReadYamlAsync<T>(_full, cancellationToken: ct));
        }
        return await Done<T>(One<T>(await ReadNodeAsync(c, _full, yaml: true, ct), resolver));
    }

    private async Task<object?> JsonGlob<T>(StropLoadContext c, CancellationToken ct) => await Glob<T>(c, yaml: false, ct);

    private async Task<object?> YamlGlob<T>(StropLoadContext c, CancellationToken ct) => await Glob<T>(c, yaml: true, ct);

    private async Task<object?> Glob<T>(StropLoadContext c, bool yaml, CancellationToken ct)
    {
        var resolver = Resolver<T>(c);
        var list = new List<T>();
        foreach (var file in GlobFiles(c))
        {
            var node = await ReadNodeAsync(c, file, yaml, ct);
            var where = $"'{Path.GetFileName(file)}'";
            var obj = node as JsonObject ?? throw new StropDataSourceException($"Dataset '{Name}': {where} must contain an object (pattern datasets bind one {typeof(T).Name} per file).");
            resolver?.Resolve(obj, where);
            list.Add((T)StropBinding.Bind(typeof(T), obj, Name, where)!);
        }
        _dataType = typeof(IReadOnlyList<T>);
        return (IReadOnlyList<T>)list;
    }

    private static async Task<JsonNode?> ReadNodeAsync(StropLoadContext c, string path, bool yaml, CancellationToken ct)
    {
        var full = c.ResolvePath(path);
        c.RegisterInputFile(full);
        var text = await File.ReadAllTextAsync(full, ct);
        return yaml ? StropYamlNodes.ParseText(text) : StropBinding.ParseJson(text);
    }

    private object? Items<T>(JsonNode? root, StropReferenceResolver resolver)
    {
        var list = new List<T>();
        var arr = root as JsonArray ?? throw new InvalidOperationException("Expected a list at the document root.");
        for (var i = 0; i < arr.Count; i++)
        {
            var where = $"'{_source.Path}' item #{i + 1}";
            var obj = arr[i] as JsonObject ?? throw new StropDataSourceException($"Dataset '{Name}': {where} must be an object.");
            resolver.Resolve(obj, where);
            list.Add((T)StropBinding.Bind(typeof(T), obj, Name, where)!);
        }
        _dataType = typeof(IReadOnlyList<T>);
        return (IReadOnlyList<T>)list;
    }

    private T One<T>(JsonNode? root, StropReferenceResolver resolver)
    {
        var where = $"'{_source.Path}'";
        var obj = root as JsonObject ?? throw new StropDataSourceException($"Dataset '{Name}': {where} must contain an object.");
        resolver.Resolve(obj, where);
        return (T)StropBinding.Bind(typeof(T), obj, Name, where)!;
    }

    private async Task<object?> XmlList<T>(StropLoadContext c, CancellationToken ct)
    {
        // "{namespace}name" matches an exact expanded name; a plain name matches the local name in any namespace,
        // so documents with a default xmlns still bind.
        var element = _source.Element!;
        RejectXmlReferences<T>();
        var doc = await c.ReadXmlDocumentAsync(_full, ct);
        var matches = element.StartsWith('{')
            ? doc.Descendants(XName.Get(element))
            : doc.Descendants().Where(e => e.Name.LocalName == element);
        IReadOnlyList<T> list = matches.Select(StropXmlBinder.Bind<T>).ToList();
        _dataType = typeof(IReadOnlyList<T>);
        return list;
    }

    private async Task<object?> XmlOne<T>(StropLoadContext c, CancellationToken ct)
    {
        RejectXmlReferences<T>();
        var doc = await c.ReadXmlDocumentAsync(_full, ct);
        var root = doc.Root ?? throw new InvalidOperationException("XML document has no root element.");
        return await Done<T>(StropXmlBinder.Bind<T>(root));
    }

    private void RejectXmlReferences<T>()
    {
        if (StropBinding.GetReferences(typeof(T)).Count > 0)
        {
            throw new StropDataSourceException($"Dataset '{Name}': [StropReference] is not supported for XML datasets.");
        }
    }

    private JsonObject MergeDocument(string fullPath, StropMarkdownDocument doc, out bool draft)
    {
        var front = StropLoaders.MarkdownDataLoader.ReadFrontMatterNode(fullPath);
        var d = StropBinding.Find(front, "draft");
        draft = d is JsonValue v && string.Equals(v.ToString(), "true", StringComparison.OrdinalIgnoreCase);

        if (StropBinding.Find(front, "slug") is null)
        {
            StropBinding.Set(front, "Slug", doc.Slug);
        }
        StropBinding.Set(front, "SourcePath", doc.SourcePath);
        StropBinding.Set(front, "Html", doc.Html);
        StropBinding.Set(front, "RawMarkdown", doc.RawMarkdown);
        StropBinding.Set(front, "Excerpt", doc.Excerpt);
        StropBinding.Set(front, "WordCount", doc.WordCount);
        StropBinding.Set(front, "ReadingMinutes", doc.ReadingMinutes);
        StropBinding.Set(front, "Headings", JsonSerializer.SerializeToNode(doc.Headings, StropBinding.Options));
        return front;
    }

    private async Task<object?> MarkdownOne<T>(StropLoadContext c, CancellationToken ct)
    {
        var doc = await c.ReadMarkdownAsync(_full, cancellationToken: ct);
        var obj = MergeDocument(_full, doc, out _);
        Resolver<T>(c)?.Resolve(obj, $"'{_source.Path}'");
        return await Done<T>(StropBinding.Bind(typeof(T), obj, Name, $"'{_source.Path}'"));
    }

    private async Task<object?> MarkdownDir<T>(StropLoadContext c, CancellationToken ct)
    {
        var docs = _pattern is null
            ? await c.ReadMarkdownDirectoryAsync(_full, cancellationToken: ct)
            : await c.ReadMarkdownDirectoryAsync(_full, _pattern, SearchOption.TopDirectoryOnly, cancellationToken: ct);
        var resolver = Resolver<T>(c);
        var list = new List<T>();
        var dir = _full;
        foreach (var doc in docs)
        {
            var obj = MergeDocument(Path.Combine(dir, doc.SourcePath), doc, out var draft);
            if (draft && !_source.IncludeDrafts)
            {
                continue;
            }
            var where = $"'{_source.Path}/{doc.SourcePath}'";
            resolver?.Resolve(obj, where);
            list.Add((T)StropBinding.Bind(typeof(T), obj, Name, where)!);
        }
        _dataType = typeof(IReadOnlyList<T>);
        return (IReadOnlyList<T>)list;
    }

    private object? ApplyOrderBy(object? result)
    {
        if (string.IsNullOrWhiteSpace(_source.OrderBy))
        {
            return result;
        }

        var elem = _dataType is { IsGenericType: true } dt && dt.GetGenericTypeDefinition() == typeof(IReadOnlyList<>)
            ? dt.GetGenericArguments()[0]
            : throw new StropDataSourceException($"Dataset '{Name}': OrderBy applies only to list datasets.");

        var sorted = (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(elem))!;
        foreach (var o in StropOrdering.Apply(elem, ((IEnumerable)result!).Cast<object>(), _source.OrderBy, Name)) sorted.Add(o);
        return sorted;
    }
}

/// <summary>Shared <c>OrderBy</c> parsing and ordering ("Member [asc|desc], ...") over public members.</summary>
internal static class StropOrdering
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
            {
                throw new StropDataSourceException($"Dataset '{dataset}': invalid OrderBy segment '{part}'. Use 'Member [asc|desc]'.");
            }

            const BindingFlags f = BindingFlags.Public | BindingFlags.Instance | BindingFlags.IgnoreCase;
            var prop = elem.GetProperty(bits[0], f);
            var field = prop is null ? elem.GetField(bits[0], f) : null;
            if (prop is null && field is null)
            {
                throw new StropDataSourceException($"Dataset '{dataset}': OrderBy member '{bits[0]}' does not exist on {elem.Name}.");
            }
            keys.Add((prop is not null ? o => prop.GetValue(o) : o => field!.GetValue(o), desc));
        }

        var items = source.ToList();
        IOrderedEnumerable<object>? ordered = null;
        foreach (var (get, desc) in keys)
        {
            ordered = ordered is null
                ? (desc ? items.OrderByDescending(get, KeyComparer.Instance) : items.OrderBy(get, KeyComparer.Instance))
                : (desc ? ordered.ThenByDescending(get, KeyComparer.Instance) : ordered.ThenBy(get, KeyComparer.Instance));
        }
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

/// <summary>Raised when a <see cref="StropDataSourceAttribute"/> dataset cannot be loaded.</summary>
internal sealed class StropDataSourceException : Exception
{
    public StropDataSourceException(string message, Exception? inner = null) : base(message, inner) { }
}
