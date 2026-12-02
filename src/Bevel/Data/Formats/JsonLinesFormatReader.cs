using System.Text.Json;
using System.Text.Json.Nodes;

namespace Bevel;

/// <summary>Reads JSON Lines (<c>.jsonl</c>, <c>.ndjson</c>): one JSON object per non-blank line, returned as an array.</summary>
internal sealed class JsonLinesFormatReader : IBevelFormatReader
{
    public IReadOnlyCollection<string> Extensions { get; } = [".jsonl", ".ndjson"];

    public JsonNode? Read(BevelFormatSource source)
    {
        var list = new JsonArray();
        var n = 0;
        foreach (var raw in source.Text.Split('\n'))
        {
            n++;
            var line = raw.TrimEnd('\r');
            if (string.IsNullOrWhiteSpace(line)) continue;
            JsonNode? node;
            try
            {
                node = JsonNode.Parse(line, null,
                    new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Disallow, AllowTrailingCommas = false });
            }
            catch (JsonException ex)
            {
                var column = (int)Math.Max(ex.BytePositionInLine ?? 0, 0) + 1;
                throw new BevelFormatException($"invalid JSON: {ex.Message}", n, column, ex);
            }

            if (node is not JsonObject)
                throw new BevelFormatException("each line must be a JSON object", n, line.Length - line.TrimStart().Length + 1);
            list.Add(node);
        }

        return list;
    }
}
