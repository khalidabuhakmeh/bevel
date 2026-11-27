using System.Collections;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization.Metadata;

namespace Strop.Prebuild;

/// <summary>A [StropReference] member on a dataset's item type, stored as keys in the snapshot.</summary>
internal sealed record RefBinding(Type Owner, StropRefMember Member, Type PropertyType, string OwnerDataset)
{
    public string Describe => $"{Owner.Name}.{Member.Member} -> {Member.Attr.Dataset}.{Member.Attr.Key}";
}

/// <summary>Creates the JSON options Strop uses at prebuild time and validates that datasets survive a snapshot round-trip.</summary>
internal static class PrebuildSerialization
{
    /// <summary>
    /// Snapshot options for the loaded datasets: <see cref="StropJsonDefaults.SnapshotOptions"/> semantics plus key-only
    /// encoding of <c>[StropReference]</c> members, resolved against the loaded datasets on read.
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
                var source = datasets.FirstOrDefault(d => string.Equals(d.PropertyName, a.Dataset, StringComparison.OrdinalIgnoreCase));
                if (source?.Value is IEnumerable items)
                {
                    foreach (var item in items)
                    {
                        var text = item is null ? null : StropReferences.KeyText(ReadMember(item, a.Key));
                        if (text is not null)
                        {
                            index.TryAdd(text, item!);
                        }
                    }
                }
                indexes[(a.Dataset, a.Key)] = index;
            }
            return index.GetValueOrDefault(key);
        }

        var options = new JsonSerializerOptions(StropJsonDefaults.SnapshotOptions)
        {
            TypeInfoResolver = new DefaultJsonTypeInfoResolver().WithAddedModifier(ti =>
            {
                foreach (var b in refs)
                {
                    if (ti.Type != b.Owner)
                    {
                        continue;
                    }
                    var a = b.Member.Attr;
                    var converter = StropReferences.Create(
                        b.PropertyType, b.Member.Elem, b.Member.IsCollection, a.Required, b.Describe,
                        key => Resolve(b, key),
                        item => StropReferences.KeyText(ReadMember(item, a.Key)));
                    StropReferences.Use(ti, b.Member.Member, converter);
                }
            })
        };
        return options;
    }

    internal static object? ReadMember(object item, string name)
    {
        var t = item.GetType();
        const BindingFlags flags = BindingFlags.Public | BindingFlags.Instance | BindingFlags.IgnoreCase;
        var prop = t.GetProperty(name, flags);
        if (prop is not null)
        {
            return prop.GetValue(item);
        }
        return t.GetField(name, flags)?.GetValue(item);
    }

    /// <summary>
    /// serialize → deserialize → re-serialize and compare. Returns a diagnostic message (without id/location) or null when OK.
    /// </summary>
    public static (string Id, string Message)? RoundTrip(LoadedDataSet ds, JsonSerializerOptions options)
    {
        var typeName = PrebuildCodeGenerator.FormatCSharpType(ds.DataType).Replace("global::", "");
        string first;
        try
        {
            first = JsonSerializer.Serialize(ds.Value, ds.DataType, options);
        }
        catch (Exception ex) when (IsCycle(ex))
        {
            return ("STROP051",
                $"Dataset '{ds.PropertyName}' (CLR type '{typeName}') cannot be frozen: its object graph has a cycle or is nested deeper than the serializer allows ({Root(ex).Message}). " +
                "Break the cycle (e.g. keep only a key on the back-reference and mark it [JsonIgnore], or use [StropReference] to link items by key), or flatten the data.");
        }
        catch (Exception ex)
        {
            return ("STROP050",
                $"Dataset '{ds.PropertyName}' (CLR type '{typeName}') cannot be serialized to a snapshot: {Root(ex).Message} {Guidance}");
        }

        string second;
        try
        {
            var back = JsonSerializer.Deserialize(first, ds.DataType, options);
            second = JsonSerializer.Serialize(back, ds.DataType, options);
        }
        catch (Exception ex) when (IsCycle(ex))
        {
            return ("STROP051",
                $"Dataset '{ds.PropertyName}' (CLR type '{typeName}') exceeds the serializer's maximum depth or contains a cycle while being restored from its snapshot ({Root(ex).Message}). Break the cycle or flatten the data.");
        }
        catch (Exception ex)
        {
            return ("STROP050",
                $"Dataset '{ds.PropertyName}' (CLR type '{typeName}') cannot be restored from its snapshot: {Root(ex).Message} {Guidance}");
        }

        if (string.Equals(first, second, StringComparison.Ordinal))
        {
            return null;
        }

        var a = JsonNode.Parse(first);
        var b = JsonNode.Parse(second);
        var diff = FirstDifference(a, b, "$") ?? ("$", "differs", "differs");
        return ("STROP050",
            $"Dataset '{ds.PropertyName}' (CLR type '{typeName}') does not survive a JSON round-trip: at {diff.Path} the snapshot holds {diff.Before} but after deserialization it becomes {diff.After}. {Guidance}");
    }

    private const string Guidance =
        "Make the member a public property with get and set/init, add a matching constructor parameter, avoid interface-typed or polymorphic members " +
        "(or add [JsonDerivedType]), use concrete collection types, and break reference cycles.";

    private static bool IsCycle(Exception ex)
    {
        for (var e = ex; e is not null; e = e.InnerException!)
        {
            if (e is JsonException or InvalidOperationException or NotSupportedException
                && (e.Message.Contains("cycle", StringComparison.OrdinalIgnoreCase)
                    || e.Message.Contains("MaxDepth", StringComparison.OrdinalIgnoreCase)
                    || e.Message.Contains("depth", StringComparison.OrdinalIgnoreCase)))
            {
                return true;
            }
            if (e.InnerException is null) break;
        }
        return false;
    }

    private static Exception Root(Exception ex) => ex;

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
                {
                    return ($"{path}.{kv.Key}", Show(kv.Value), "(missing)");
                }
                if (FirstDifference(kv.Value, other, $"{path}.{kv.Key}") is { } d)
                {
                    return d;
                }
            }
            foreach (var kv in ob)
            {
                if (!oa.ContainsKey(kv.Key))
                {
                    return ($"{path}.{kv.Key}", "(missing)", Show(kv.Value));
                }
            }
            return null;
        }
        if (a is JsonArray aa && b is JsonArray ab)
        {
            for (var i = 0; i < Math.Min(aa.Count, ab.Count); i++)
            {
                if (FirstDifference(aa[i], ab[i], $"{path}[{i}]") is { } d)
                {
                    return d;
                }
            }
            return aa.Count == ab.Count ? null : ($"{path}.Length", aa.Count.ToString(), ab.Count.ToString());
        }
        return JsonNode.DeepEquals(a, b) ? null : (path, Show(a), Show(b));
    }
}
