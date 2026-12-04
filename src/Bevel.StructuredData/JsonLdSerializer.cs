using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Bevel.StructuredData;

/// <summary>
///     Serializes values to JSON text that is safe to place inside an HTML <c>&lt;script type="application/ld+json"&gt;</c>
///     element. The serializer owns its options (no caller or site options can weaken them) and escapes the final text, so
///     converter output and dictionary keys are covered too. There is deliberately no API that accepts raw JSON text as markup:
///     a <see cref="string"/> input is serialized as a JSON string literal.
/// </summary>
public static class JsonLdSerializer
{
    private static readonly JsonSerializerOptions Options = new()
    {
        Encoder = JavaScriptEncoder.Default,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        WriteIndented = false,
        MaxDepth = 64,
    };

    /// <summary>
    ///     Serializes <paramref name="value"/> (an anonymous type, record, dictionary, <see cref="System.Text.Json.Nodes.JsonNode"/>,
    ///     <see cref="JsonElement"/> or any object) to compact JSON in which <c>&lt;</c>, <c>&gt;</c>, <c>&amp;</c>, U+2028 and U+2029
    ///     never appear raw.
    /// </summary>
    public static string Serialize(object? value)
    {
        if (value is null) return "null";
        var json = JsonSerializer.Serialize(value, value.GetType(), Options);
        return Escape(json);
    }

    /// <summary>
    ///     Replaces the characters that can break out of a script element. They only ever occur inside JSON strings, so each
    ///     replacement is a valid JSON escape for the same character.
    /// </summary>
    internal static string Escape(string json)
    {
        var first = json.AsSpan().IndexOfAny("<>&\u2028\u2029");
        if (first < 0) return json;
        var sb = new StringBuilder(json.Length + 16);
        foreach (var c in json)
        {
            switch (c)
            {
                case '<': sb.Append("\\u003C"); break;
                case '>': sb.Append("\\u003E"); break;
                case '&': sb.Append("\\u0026"); break;
                case '\u2028': sb.Append("\\u2028"); break;
                case '\u2029': sb.Append("\\u2029"); break;
                default: sb.Append(c); break;
            }
        }

        return sb.ToString();
    }
}
