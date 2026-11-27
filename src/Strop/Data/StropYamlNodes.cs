using System.Collections;
using System.Text.Json.Nodes;
using YamlDotNet.Serialization;

namespace Strop;

/// <summary>Converts untyped YAML into JSON nodes. Scalars stay strings; <see cref="StropBinding"/> parses leniently.</summary>
internal static class StropYamlNodes
{
    public static JsonNode? ParseText(string yaml)
        => ToNode(new DeserializerBuilder().Build().Deserialize<object?>(yaml));

    public static JsonNode? ToNode(object? raw)
    {
        switch (raw)
        {
            case null:
                return null;
            case IDictionary dict:
                var obj = new JsonObject();
                foreach (DictionaryEntry e in dict)
                {
                    obj[e.Key?.ToString() ?? ""] = ToNode(e.Value);
                }
                return obj;
            case IList list:
                var arr = new JsonArray();
                foreach (var i in list)
                {
                    arr.Add(ToNode(i));
                }
                return arr;
            default:
                return JsonValue.Create(raw.ToString());
        }
    }
}
