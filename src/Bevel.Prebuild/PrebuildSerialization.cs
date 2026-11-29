using System.Collections;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization.Metadata;

namespace Bevel.Prebuild;

/// <summary>A [Reference] member on a dataset's item type, stored as keys in the snapshot.</summary>
internal sealed record RefBinding(Type Owner, BevelRefMember Member, Type PropertyType, string OwnerDataset)
{
    public string Describe => $"{Owner.Name}.{Member.Member} -> {Member.Attr.Dataset}.{Member.Attr.Key}";
}

/// <summary>
///     Creates the JSON options Bevel uses at prebuild time and validates that datasets survive a snapshot
///     round-trip.
/// </summary>
internal static class PrebuildSerialization
{
    private const string Guidance =
        "Make the member a public property with get and set/init, add a matching constructor parameter, avoid interface-typed or polymorphic members " +
        "(or add [JsonDerivedType]), use concrete collection types, and break reference cycles.";

    /// <summary>
    ///     Snapshot options for the loaded datasets: <see cref="BevelJsonDefaults.SnapshotOptions" /> semantics plus key-only
    ///     encoding of <c>[Reference]</c> members, resolved against the loaded datasets on read.
    /// </summary>
    public static JsonSerializerOptions CreateOptions(IReadOnlyList<LoadedDataSet> datasets)
    {
        var refs = datasets.SelectMany(static d => d.Bindings).ToList();
        var indexes = new Dictionary<(string Dataset, string Key), Dictionary<string, object>>();

        object? Resolve(RefBinding b, string key)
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

        var options = new JsonSerializerOptions(BevelJsonDefaults.SnapshotOptions)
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
        return options;
    }

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<(Type, string), MemberInfo?> Members =
        new();

    internal static object? ReadMember(object item, string name)
    {
        // Looked up once per (type, member name), not per item.
        var member = Members.GetOrAdd((item.GetType(), name), static k =>
        {
            const BindingFlags flags = BindingFlags.Public | BindingFlags.Instance | BindingFlags.IgnoreCase;
            return (MemberInfo?)k.Item1.GetProperty(k.Item2, flags) ?? k.Item1.GetField(k.Item2, flags);
        });
        return member switch
        {
            PropertyInfo p => p.GetValue(item),
            FieldInfo f => f.GetValue(item),
            _ => null
        };
    }

    /// <summary>
    ///     serialize → deserialize → re-serialize and compare, all on UTF-8 bytes. Returns a diagnostic message (without
    ///     id/location) or null when OK; on success <paramref name="snapshot" /> is the validated snapshot, which is also
    ///     the resource content. Text and nodes are only materialized to describe a mismatch.
    /// </summary>
    public static (string Id, string Message)? RoundTrip(LoadedDataSet ds, JsonSerializerOptions options,
        out byte[]? snapshot)
    {
        snapshot = null;
        var typeName = PrebuildCodeGenerator.FormatCSharpType(ds.DataType).Replace("global::", "");
        byte[] first;
        try
        {
            first = JsonSerializer.SerializeToUtf8Bytes(ds.Value, ds.DataType, options);
        }
        catch (Exception ex) when (IsCycle(ex))
        {
            return ("BEVEL051",
                $"Dataset '{ds.PropertyName}' (CLR type '{typeName}') cannot be frozen: its object graph has a cycle or is nested deeper than the serializer allows ({ex.Message}). " +
                "Break the cycle (e.g. keep only a key on the back-reference and mark it [JsonIgnore], or use [Reference] to link items by key), or flatten the data.");
        }
        catch (Exception ex)
        {
            return ("BEVEL050",
                $"Dataset '{ds.PropertyName}' (CLR type '{typeName}') cannot be serialized to a snapshot: {ex.Message} {Guidance}");
        }

        byte[] second;
        try
        {
            // The restored graph is garbage as soon as it has been re-serialized.
            var back = JsonSerializer.Deserialize(first.AsSpan(), ds.DataType, options);
            second = JsonSerializer.SerializeToUtf8Bytes(back, ds.DataType, options);
        }
        catch (Exception ex) when (IsCycle(ex))
        {
            return ("BEVEL051",
                $"Dataset '{ds.PropertyName}' (CLR type '{typeName}') exceeds the serializer's maximum depth or contains a cycle while being restored from its snapshot ({ex.Message}). Break the cycle or flatten the data.");
        }
        catch (Exception ex)
        {
            return ("BEVEL050",
                $"Dataset '{ds.PropertyName}' (CLR type '{typeName}') cannot be restored from its snapshot: {ex.Message} {Guidance}");
        }

        if (first.AsSpan().SequenceEqual(second))
        {
            snapshot = first;
            return null;
        }

        var a = JsonNode.Parse(first);
        var b = JsonNode.Parse(second);
        var diff = FirstDifference(a, b, "$") ?? ("$", "differs", "differs");
        return ("BEVEL050",
            $"Dataset '{ds.PropertyName}' (CLR type '{typeName}') does not survive a JSON round-trip: at {diff.Path} the snapshot holds {diff.Before} but after deserialization it becomes {diff.After}. {Guidance}");
    }

    /// <summary>
    ///     True for System.Text.Json's cycle and maximum-depth failures: the serializer's "possible object cycle" (and
    ///     its writer/reader depth limits) are <see cref="JsonException" />/<see cref="InvalidOperationException" />
    ///     with a message naming the cycle or the maximum depth. Other exceptions that merely mention "depth" are not
    ///     cycles.
    /// </summary>
    internal static bool IsCycle(Exception ex)
    {
        for (var e = ex; e is not null; e = e.InnerException!)
        {
            if (e is JsonException or InvalidOperationException &&
                (e.Message.Contains("object cycle", StringComparison.OrdinalIgnoreCase)
                 || e.Message.Contains("maximum configured depth", StringComparison.OrdinalIgnoreCase)
                 || e.Message.Contains("maximum allowed depth", StringComparison.OrdinalIgnoreCase)
                 || e.Message.Contains("MaxDepth", StringComparison.Ordinal)))
                return true;
            if (e.InnerException is null) break;
        }

        return false;
    }

    private static (string Path, string Before, string After)? FirstDifference(JsonNode? a, JsonNode? b, string path)
    {
        static string Show(JsonNode? n)
        {
            var s = n?.ToJsonString() ?? "null";
            return s.Length > 80 ? s[..80] + "…" : s;
        }

        if (a is JsonObject oa && b is JsonObject ob)
        {
            foreach (var kv in oa)
            {
                if (!ob.TryGetPropertyValue(kv.Key, out var other))
                    return ($"{path}.{kv.Key}", Show(kv.Value), "(missing)");
                if (FirstDifference(kv.Value, other, $"{path}.{kv.Key}") is { } d) return d;
            }

            foreach (var kv in ob)
                if (!oa.ContainsKey(kv.Key))
                    return ($"{path}.{kv.Key}", "(missing)", Show(kv.Value));

            return null;
        }

        if (a is JsonArray aa && b is JsonArray ab)
        {
            for (var i = 0; i < Math.Min(aa.Count, ab.Count); i++)
                if (FirstDifference(aa[i], ab[i], $"{path}[{i}]") is { } d)
                    return d;

            return aa.Count == ab.Count ? null : ($"{path}.Length", aa.Count.ToString(), ab.Count.ToString());
        }

        return JsonNode.DeepEquals(a, b) ? null : (path, Show(a), Show(b));
    }
}
