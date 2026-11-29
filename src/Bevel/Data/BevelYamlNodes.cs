using System.Collections;
using System.Text.Json.Nodes;
using YamlDotNet.Serialization;

namespace Bevel;

/// <summary>Converts untyped YAML into JSON nodes. Scalars stay strings; <see cref="BevelBinding" /> parses leniently.</summary>
internal static class BevelYamlNodes
{
    // One shared untyped deserializer. YamlDotNet's Deserializer keeps no per-call state (each Deserialize call builds
    // its own parser), so reuse is safe; the dataset loader calls it sequentially. Building one per file was costly.
    internal static readonly IDeserializer Untyped = new DeserializerBuilder().Build();

    public static JsonNode? ParseText(string yaml)
    {
        return ToNode(Untyped.Deserialize<object?>(yaml));
    }

    public static JsonNode? ToNode(object? raw)
    {
        switch (raw)
        {
            case null:
                return null;
            case IDictionary dict:
                var obj = new JsonObject();
                foreach (DictionaryEntry e in dict) obj[e.Key?.ToString() ?? ""] = ToNode(e.Value);
                return obj;
            case IList list:
                var arr = new JsonArray();
                foreach (var i in list) arr.Add(ToNode(i));
                return arr;
            default:
                return JsonValue.Create(raw.ToString());
        }
    }
}
