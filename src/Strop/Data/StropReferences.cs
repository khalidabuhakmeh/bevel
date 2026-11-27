using System.Collections;
using System.ComponentModel;
using System.Globalization;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;

namespace Strop;

/// <summary>
/// Support for <see cref="StropReferenceAttribute"/> members in frozen snapshots. A reference member is written to the
/// snapshot as the referenced item's key only, and re-linked to the referenced dataset's own instance on hydration.
/// Used by generated code and Strop.Prebuild; not intended for direct use.
/// </summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public static class StropReferences
{
    /// <summary>Normalizes a key value to the text stored in snapshots and used for lookups.</summary>
    public static string? KeyText(object? key)
    {
        var text = key is null ? null : Convert.ToString(key, CultureInfo.InvariantCulture);
        return string.IsNullOrWhiteSpace(text) ? null : text;
    }

    /// <summary>Builds a case-insensitive key index over a dataset's items.</summary>
    public static Dictionary<string, T> BuildIndex<T>(IEnumerable<T> items, Func<T, object?> key) where T : class
    {
        var map = new Dictionary<string, T>(StringComparer.OrdinalIgnoreCase);
        foreach (var item in items)
        {
            var text = item is null ? null : KeyText(key(item));
            if (text is not null)
            {
                map.TryAdd(text, item!);
            }
        }
        return map;
    }

    /// <summary>Installs <paramref name="converter"/> on the named member (case-insensitive) of <paramref name="typeInfo"/>.</summary>
    public static void Use(JsonTypeInfo typeInfo, string member, JsonConverter converter)
    {
        foreach (var p in typeInfo.Properties)
        {
            if (string.Equals(p.Name, member, StringComparison.OrdinalIgnoreCase))
            {
                p.CustomConverter = converter;
                return;
            }
        }
        throw new InvalidOperationException(
            $"[StropReference] member '{member}' of '{typeInfo.Type}' is not serializable (it must be a public property with a getter and a setter/init or constructor parameter).");
    }

    /// <summary>Reflection-based converter factory used by Strop.Prebuild.</summary>
    internal static JsonConverter Create(
        Type propertyType, Type elementType, bool isCollection, bool required, string description,
        Func<string, object?> resolve, Func<object, string?> keyOf)
    {
        var method = typeof(StropReferences).GetMethod(nameof(CreateCore), BindingFlags.NonPublic | BindingFlags.Static)!
            .MakeGenericMethod(propertyType, elementType);
        return (JsonConverter)method.Invoke(null, [isCollection, required, description, resolve, keyOf])!;
    }

    private static JsonConverter CreateCore<TProp, TElem>(
        bool isCollection, bool required, string description,
        Func<string, object?> resolve, Func<object, string?> keyOf) where TElem : class
    {
        Func<string, TElem?> r = k => (TElem?)resolve(k);
        Func<TElem, string?> key = x => keyOf(x);
        if (!isCollection)
        {
            return new StropReferenceConverter<TElem>(r, key, required, description);
        }
        Func<List<TElem>, TProp> create = typeof(TProp).IsArray
            ? l => (TProp)(object)l.ToArray()
            : l => (TProp)(object)l;
        return new StropReferenceListConverter<TProp, TElem>(r, key, create, required, description);
    }
}

/// <summary>Reads/writes a single reference as its key; resolves it to the referenced instance on read.</summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public sealed class StropReferenceConverter<T> : JsonConverter<T> where T : class
{
    private readonly Func<string, T?> _resolve;
    private readonly Func<T, string?> _keyOf;
    private readonly bool _required;
    private readonly string _description;

    /// <summary>Creates a converter for a single reference.</summary>
    public StropReferenceConverter(Func<string, T?> resolve, Func<T, string?> keyOf, bool required, string description)
    {
        _resolve = resolve;
        _keyOf = keyOf;
        _required = required;
        _description = description;
    }

    /// <summary>Reads a reference key and resolves it to the referenced item.</summary>
    public override T? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        var key = StropReferenceConverterHelpers.ReadKey(ref reader, _description);
        if (key is null)
        {
            return null;
        }
        var item = _resolve(key);
        if (item is null && _required)
        {
            throw new JsonException($"Reference {_description}: no item with key '{key}'.");
        }
        return item;
    }

    /// <summary>Writes the referenced item's key.</summary>
    public override void Write(Utf8JsonWriter writer, T value, JsonSerializerOptions options)
    {
        var key = _keyOf(value);
        if (key is null) writer.WriteNullValue();
        else writer.WriteStringValue(key);
    }
}

/// <summary>Reads/writes a collection of references as an array of keys; resolves each to the referenced instance.</summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public sealed class StropReferenceListConverter<TList, T> : JsonConverter<TList> where T : class
{
    private readonly Func<string, T?> _resolve;
    private readonly Func<T, string?> _keyOf;
    private readonly Func<List<T>, TList> _create;
    private readonly bool _required;
    private readonly string _description;

    /// <summary>Creates a converter for a list of references.</summary>
    public StropReferenceListConverter(
        Func<string, T?> resolve, Func<T, string?> keyOf, Func<List<T>, TList> create, bool required, string description)
    {
        _resolve = resolve;
        _keyOf = keyOf;
        _create = create;
        _required = required;
        _description = description;
    }

    /// <summary>Reads reference keys and resolves them to a list of referenced items.</summary>
    public override TList? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType != JsonTokenType.StartArray)
        {
            throw new JsonException($"Reference {_description}: expected an array of keys.");
        }
        var list = new List<T>();
        while (reader.Read() && reader.TokenType != JsonTokenType.EndArray)
        {
            var key = StropReferenceConverterHelpers.ReadKey(ref reader, _description);
            if (key is null)
            {
                continue;
            }
            var item = _resolve(key);
            if (item is null)
            {
                if (_required)
                {
                    throw new JsonException($"Reference {_description}: no item with key '{key}'.");
                }
                continue;
            }
            list.Add(item);
        }
        return _create(list);
    }

    /// <summary>Writes the keys of the referenced items.</summary>
    public override void Write(Utf8JsonWriter writer, TList value, JsonSerializerOptions options)
    {
        writer.WriteStartArray();
        foreach (var item in (IEnumerable)value!)
        {
            var key = item is T t ? _keyOf(t) : null;
            if (key is null) writer.WriteNullValue();
            else writer.WriteStringValue(key);
        }
        writer.WriteEndArray();
    }
}

internal static class StropReferenceConverterHelpers
{
    public static string? ReadKey(ref Utf8JsonReader reader, string description)
    {
        switch (reader.TokenType)
        {
            case JsonTokenType.Null:
                return null;
            case JsonTokenType.String:
                var s = reader.GetString();
                return string.IsNullOrWhiteSpace(s) ? null : s;
            case JsonTokenType.Number:
                return Encoding.UTF8.GetString(reader.ValueSpan);
            default:
                throw new JsonException($"Reference {description}: keys must be strings or numbers.");
        }
    }
}
