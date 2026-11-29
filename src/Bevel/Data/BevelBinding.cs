using System.Collections;
using System.Globalization;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace Bevel;

/// <summary>A member annotated with <see cref="ReferenceAttribute" />.</summary>
internal sealed record BevelRefMember(string Member, Type Elem, bool IsCollection, ReferenceAttribute Attr);

/// <summary>Merges source nodes, resolves <see cref="ReferenceAttribute" /> members and binds to a target type.</summary>
internal static class BevelBinding
{
    public static JsonSerializerOptions Options { get; } = CreateOptions();

    private static JsonSerializerOptions CreateOptions()
    {
        var o = new JsonSerializerOptions(BevelJsonDefaults.SnapshotOptions);
        o.Converters.Add(new LenientBoolConverter());
        return o;
    }

    public static List<BevelRefMember> GetReferences(Type type, List<string>? conflicts = null)
    {
        var result = new List<BevelRefMember>();
        foreach (var r in AttributeDeclarations.Discover<ReferenceAttribute>(type))
        {
            if (r.Conflict is not null)
            {
                conflicts?.Add($"[Reference] on '{type.Name}.{r.Name}': {r.Conflict}");
                continue;
            }

            result.Add(Make(r.Name, r.ParameterType ?? r.Property!.PropertyType, r.Attributes[0]));
        }

        return result;
    }

    private static BevelRefMember Make(string member, Type t, ReferenceAttribute attr)
    {
        if (t.IsArray) return new BevelRefMember(member, t.GetElementType()!, true, attr);
        if (t != typeof(string) && t.IsGenericType && t.GetGenericArguments().Length == 1
            && typeof(IEnumerable).IsAssignableFrom(t))
            return new BevelRefMember(member, t.GetGenericArguments()[0], true, attr);
        return new BevelRefMember(member, Nullable.GetUnderlyingType(t) ?? t, false, attr);
    }

    public static JsonNode? Find(JsonObject obj, string name)
    {
        foreach (var kv in obj)
            if (string.Equals(kv.Key, name, StringComparison.OrdinalIgnoreCase))
                return kv.Value;
        return null;
    }

    public static void Set(JsonObject obj, string name, JsonNode? value)
    {
        foreach (var k in obj.Select(static kv => kv.Key)
                     .Where(k => string.Equals(k, name, StringComparison.OrdinalIgnoreCase)).ToList()) obj.Remove(k);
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
            throw new BevelDataSourceException(
                $"Dataset '{dataset}': {where}: cannot bind to {type.Name}: {ex.Message}", ex);
        }
    }

    public static JsonNode ParseJson(string text)
    {
        return JsonNode.Parse(text, null,
                   new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true })
               ?? throw new InvalidOperationException("JSON document is null.");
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

        public override void Write(Utf8JsonWriter writer, bool value, JsonSerializerOptions options)
        {
            writer.WriteBooleanValue(value);
        }
    }
}

/// <summary>Resolves references for one dataset's items against earlier datasets.</summary>
internal sealed class BevelReferenceResolver
{
    private readonly BevelLoadContext _context;
    private readonly string _dataset;
    private readonly Dictionary<(string Dataset, string Key), Dictionary<string, object>> _index = [];
    private readonly List<BevelRefMember> _refs;

    public BevelReferenceResolver(BevelLoadContext context, string dataset, List<BevelRefMember> refs)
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
                source = BevelBinding.Find(obj, candidate);
                if (source is not null)
                {
                    sourceName = candidate;
                    break;
                }
            }

            if (source is null)
            {
                if (a.Required)
                    throw new BevelDataSourceException(
                        $"Dataset '{_dataset}': {where}: reference '{r.Member}' to dataset '{a.Dataset}' is required but key '{a.From ?? r.Member + "Id"}' is missing or null.");
                continue;
            }

            // (index, key) pairs; index is -1 for a single value.
            var values = new List<(int Index, string? Key)>();
            if (source is JsonArray arr)
            {
                if (!r.IsCollection)
                    throw new BevelDataSourceException(
                        $"Dataset '{_dataset}': {where}: reference '{r.Member}' is single-valued but '{sourceName}' is a list.");
                for (var n = 0; n < arr.Count; n++) values.Add((n, KeyString(arr[n], r, where)));
            }
            else if (source is JsonValue)
            {
                values.Add((-1, KeyString(source, r, where)));
            }
            else
            {
                throw new BevelDataSourceException(
                    $"Dataset '{_dataset}': {where}: reference '{r.Member}': '{sourceName}' must be a scalar key or a list of keys.");
            }

            var index = GetIndex(a);
            var found = new List<JsonNode?>();
            foreach (var (pos, v) in values)
            {
                var at = pos < 0 ? "" : $" at index {pos}";
                if (v is null)
                {
                    if (a.Required)
                        throw new BevelDataSourceException(
                            $"Dataset '{_dataset}': {where}: reference '{r.Member}' to dataset '{a.Dataset}' has a null or empty key{at} (source '{sourceName}').");
                    continue;
                }

                if (index.TryGetValue(v, out var item))
                    found.Add(JsonSerializer.SerializeToNode(item, item.GetType(), BevelBinding.Options));
                else if (a.Required)
                {
                    var removedBy = _context.RemovedBy(a.Dataset, a.Key, v);
                    throw new BevelDataSourceException(
                        $"Dataset '{_dataset}': {where}: reference '{r.Member}'{at} to dataset '{a.Dataset}' has no item with {a.Key} '{v}'" +
                        (removedBy is null ? "." : $": key '{v}' was removed by processor '{removedBy}'."));
                }
            }

            if (r.IsCollection)
                BevelBinding.Set(obj, r.Member, new JsonArray(found.ToArray()));
            else if (found.Count > 0)
                BevelBinding.Set(obj, r.Member, found[0]);
            else
                BevelBinding.Set(obj, r.Member, null);
        }
    }

    /// <summary>Normalizes a key node to a string; null/blank becomes null. JSON numbers use invariant text (1.0 == 1).</summary>
    private static string? KeyString(JsonNode? node, BevelRefMember r, string where)
    {
        if (node is null) return null;
        if (node is not JsonValue)
            throw new BevelDataSourceException($"reference '{r.Member}' ({where}): keys must be scalars.");
        if (node.GetValueKind() == JsonValueKind.Number
            && decimal.TryParse(node.ToString(), NumberStyles.Float, CultureInfo.InvariantCulture, out var d))
            return d.ToString("0.############################", CultureInfo.InvariantCulture);
        var text = node.ToString();
        return string.IsNullOrWhiteSpace(text) ? null : text;
    }

    private Dictionary<string, object> GetIndex(ReferenceAttribute a)
    {
        if (_index.TryGetValue((a.Dataset, a.Key), out var cached)) return cached;

        object? data;
        try
        {
            data = _context.Get<object>(a.Dataset);
        }
        catch (KeyNotFoundException ex)
        {
            throw new BevelDataSourceException($"Dataset '{_dataset}': referenced dataset '{a.Dataset}' is not loaded.",
                ex);
        }

        if (data is not IEnumerable items)
            throw new BevelDataSourceException(
                $"Dataset '{_dataset}': referenced dataset '{a.Dataset}' must be a list.");

        var map = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
        var dups = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
        var members = new Dictionary<Type, (PropertyInfo? Prop, FieldInfo? Field)>();
        foreach (var item in items)
        {
            if (item is null) continue;
            var t = item.GetType();
            // Member lookup once per item type, not per item.
            if (!members.TryGetValue(t, out var m))
            {
                const BindingFlags flags = BindingFlags.Public | BindingFlags.Instance | BindingFlags.IgnoreCase;
                var prop = t.GetProperty(a.Key, flags);
                members[t] = m = (prop, prop is null ? t.GetField(a.Key, flags) : null);
            }

            object? key;
            if (m.Prop is not null)
            {
                key = m.Prop.GetValue(item);
            }
            else
            {
                var field = m.Field
                            ?? throw new BevelDataSourceException(
                                $"Dataset '{_dataset}': referenced dataset '{a.Dataset}' items ({t.Name}) have no key member '{a.Key}'.");
                key = field.GetValue(item);
            }

            var keyText = key is null ? null : Convert.ToString(key, CultureInfo.InvariantCulture);
            if (string.IsNullOrWhiteSpace(keyText)) continue;
            if (!map.TryAdd(keyText, item)) dups.Add(keyText);
        }

        if (dups.Count > 0)
            throw new BevelDataSourceException(
                $"Dataset '{_dataset}': referenced dataset '{a.Dataset}' has duplicate values for key member '{a.Key}': {string.Join(", ", dups.Select(static d => $"'{d}'"))}. Keys must be unique (case-insensitive).");
        _index[(a.Dataset, a.Key)] = map;
        return map;
    }
}
