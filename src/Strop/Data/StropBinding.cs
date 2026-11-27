using System.Collections;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace Strop;

/// <summary>A member annotated with <see cref="StropReferenceAttribute"/>.</summary>
internal sealed record StropRefMember(string Member, Type Elem, bool IsCollection, StropReferenceAttribute Attr);

/// <summary>Merges source nodes, resolves <see cref="StropReferenceAttribute"/> members and binds to a target type.</summary>
internal static class StropBinding
{
    public static JsonSerializerOptions Options { get; } = CreateOptions();

    private static JsonSerializerOptions CreateOptions()
    {
        var o = new JsonSerializerOptions(StropJsonDefaults.SnapshotOptions);
        o.Converters.Add(new LenientBoolConverter());
        return o;
    }

    private sealed class LenientBoolConverter : JsonConverter<bool>
    {
        public override bool Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            if (reader.TokenType == JsonTokenType.String)
            {
                var s = reader.GetString();
                if (bool.TryParse(s, out var b)) return b;
                throw new JsonException($"'{s}' is not a valid boolean.");
            }
            return reader.GetBoolean();
        }

        public override void Write(Utf8JsonWriter writer, bool value, JsonSerializerOptions options) => writer.WriteBooleanValue(value);
    }

    public static List<StropRefMember> GetReferences(Type type)
    {
        var result = new List<StropRefMember>();
        var ctors = type.GetConstructors(BindingFlags.Public | BindingFlags.Instance);
        var ctor = ctors.Any(static c => c.GetParameters().Length == 0)
            ? null
            : ctors.OrderByDescending(static c => c.GetParameters().Length).FirstOrDefault();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        if (ctor is not null)
        {
            foreach (var p in ctor.GetParameters())
            {
                var attr = p.GetCustomAttribute<StropReferenceAttribute>()
                    ?? type.GetProperty(p.Name!, BindingFlags.Public | BindingFlags.Instance | BindingFlags.IgnoreCase)?.GetCustomAttribute<StropReferenceAttribute>();
                if (attr is not null && seen.Add(p.Name!))
                {
                    result.Add(Make(p.Name!, p.ParameterType, attr));
                }
            }
        }

        foreach (var prop in type.GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            var attr = prop.GetCustomAttribute<StropReferenceAttribute>();
            if (attr is not null && seen.Add(prop.Name))
            {
                result.Add(Make(prop.Name, prop.PropertyType, attr));
            }
        }
        return result;
    }

    private static StropRefMember Make(string member, Type t, StropReferenceAttribute attr)
    {
        if (t.IsArray)
        {
            return new(member, t.GetElementType()!, true, attr);
        }
        if (t != typeof(string) && t.IsGenericType && t.GetGenericArguments().Length == 1
            && typeof(IEnumerable).IsAssignableFrom(t))
        {
            return new(member, t.GetGenericArguments()[0], true, attr);
        }
        return new(member, Nullable.GetUnderlyingType(t) ?? t, false, attr);
    }

    public static JsonNode? Find(JsonObject obj, string name)
    {
        foreach (var kv in obj)
        {
            if (string.Equals(kv.Key, name, StringComparison.OrdinalIgnoreCase)) return kv.Value;
        }
        return null;
    }

    public static void Set(JsonObject obj, string name, JsonNode? value)
    {
        foreach (var k in obj.Select(static kv => kv.Key).Where(k => string.Equals(k, name, StringComparison.OrdinalIgnoreCase)).ToList())
        {
            obj.Remove(k);
        }
        obj[name] = value;
    }

    public static object? Bind(Type type, JsonObject obj, string dataset, string where)
    {
        try
        {
            return obj.Deserialize(type, Options);
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException or NotSupportedException)
        {
            throw new StropDataSourceException($"Dataset '{dataset}': {where}: cannot bind to {type.Name}: {ex.Message}", ex);
        }
    }

    public static JsonNode ParseJson(string text)
        => JsonNode.Parse(text, null, new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true })
            ?? throw new InvalidOperationException("JSON document is null.");
}

/// <summary>Resolves references for one dataset's items against earlier datasets.</summary>
internal sealed class StropReferenceResolver
{
    private readonly StropLoadContext _context;
    private readonly string _dataset;
    private readonly List<StropRefMember> _refs;
    private readonly Dictionary<(string Dataset, string Key), Dictionary<string, object>> _index = [];

    public StropReferenceResolver(StropLoadContext context, string dataset, List<StropRefMember> refs)
    {
        _context = context;
        _dataset = dataset;
        _refs = refs;
    }

    public void Resolve(JsonObject obj, string where)
    {
        foreach (var r in _refs)
        {
            var a = r.Attr;
            JsonNode? source = null;
            string? sourceName = null;
            foreach (var candidate in a.From is not null ? new[] { a.From } : [r.Member + "Id", r.Member])
            {
                source = StropBinding.Find(obj, candidate);
                if (source is not null)
                {
                    sourceName = candidate;
                    break;
                }
            }

            if (source is null)
            {
                if (a.Required)
                {
                    throw new StropDataSourceException(
                        $"Dataset '{_dataset}': {where}: reference '{r.Member}' to dataset '{a.Dataset}' is required but key '{a.From ?? r.Member + "Id"}' is missing or null.");
                }
                continue;
            }

            // (index, key) pairs; index is -1 for a single value.
            var values = new List<(int Index, string? Key)>();
            if (source is JsonArray arr)
            {
                if (!r.IsCollection)
                {
                    throw new StropDataSourceException($"Dataset '{_dataset}': {where}: reference '{r.Member}' is single-valued but '{sourceName}' is a list.");
                }
                for (var n = 0; n < arr.Count; n++)
                {
                    values.Add((n, KeyString(arr[n], r, where)));
                }
            }
            else if (source is JsonValue)
            {
                values.Add((-1, KeyString(source, r, where)));
            }
            else
            {
                throw new StropDataSourceException($"Dataset '{_dataset}': {where}: reference '{r.Member}': '{sourceName}' must be a scalar key or a list of keys.");
            }

            var index = GetIndex(a);
            var found = new List<JsonNode?>();
            foreach (var (pos, v) in values)
            {
                var at = pos < 0 ? "" : $" at index {pos}";
                if (v is null)
                {
                    if (a.Required)
                    {
                        throw new StropDataSourceException(
                            $"Dataset '{_dataset}': {where}: reference '{r.Member}' to dataset '{a.Dataset}' has a null or empty key{at} (source '{sourceName}').");
                    }
                    continue;
                }
                if (index.TryGetValue(v, out var item))
                {
                    found.Add(JsonSerializer.SerializeToNode(item, item.GetType(), StropBinding.Options));
                }
                else if (a.Required)
                {
                    throw new StropDataSourceException(
                        $"Dataset '{_dataset}': {where}: reference '{r.Member}'{at} to dataset '{a.Dataset}' has no item with {a.Key} '{v}'.");
                }
            }

            if (r.IsCollection)
            {
                StropBinding.Set(obj, r.Member, new JsonArray(found.ToArray()));
            }
            else if (found.Count > 0)
            {
                StropBinding.Set(obj, r.Member, found[0]);
            }
            else
            {
                StropBinding.Set(obj, r.Member, null);
            }
        }
    }

    /// <summary>Normalizes a key node to a string; null/blank becomes null. JSON numbers use invariant text (1.0 == 1).</summary>
    private static string? KeyString(JsonNode? node, StropRefMember r, string where)
    {
        if (node is null)
        {
            return null;
        }
        if (node is not JsonValue)
        {
            throw new StropDataSourceException($"reference '{r.Member}' ({where}): keys must be scalars.");
        }
        if (node.GetValueKind() == JsonValueKind.Number
            && decimal.TryParse(node.ToString(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var d))
        {
            return d.ToString("0.############################", System.Globalization.CultureInfo.InvariantCulture);
        }
        var text = node.ToString();
        return string.IsNullOrWhiteSpace(text) ? null : text;
    }

    private Dictionary<string, object> GetIndex(StropReferenceAttribute a)
    {
        if (_index.TryGetValue((a.Dataset, a.Key), out var cached)) return cached;

        object? data;
        try
        {
            data = _context.Get<object>(a.Dataset);
        }
        catch (KeyNotFoundException ex)
        {
            throw new StropDataSourceException($"Dataset '{_dataset}': referenced dataset '{a.Dataset}' is not loaded.", ex);
        }
        if (data is not IEnumerable items)
        {
            throw new StropDataSourceException($"Dataset '{_dataset}': referenced dataset '{a.Dataset}' must be a list.");
        }

        var map = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
        var dups = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var item in items)
        {
            if (item is null) continue;
            var t = item.GetType();
            object? key;
            var prop = t.GetProperty(a.Key, BindingFlags.Public | BindingFlags.Instance | BindingFlags.IgnoreCase);
            if (prop is not null) key = prop.GetValue(item);
            else
            {
                var field = t.GetField(a.Key, BindingFlags.Public | BindingFlags.Instance | BindingFlags.IgnoreCase)
                    ?? throw new StropDataSourceException($"Dataset '{_dataset}': referenced dataset '{a.Dataset}' items ({t.Name}) have no key member '{a.Key}'.");
                key = field.GetValue(item);
            }
            var keyText = key is null ? null : Convert.ToString(key, System.Globalization.CultureInfo.InvariantCulture);
            if (string.IsNullOrWhiteSpace(keyText)) continue;
            if (!map.TryAdd(keyText, item)) dups.Add(keyText);
        }
        if (dups.Count > 0)
        {
            throw new StropDataSourceException(
                $"Dataset '{_dataset}': referenced dataset '{a.Dataset}' has duplicate values for key member '{a.Key}': {string.Join(", ", dups.Select(static d => $"'{d}'"))}. Keys must be unique (case-insensitive).");
        }
        _index[(a.Dataset, a.Key)] = map;
        return map;
    }
}
