using System.Text.Json.Nodes;

namespace Bevel;

/// <summary>
///     Reads <c>.ini</c> files. Keys before the first section land on the root object; each <c>[section]</c> becomes a
///     nested object (<c>[a.b]</c> nests). All values are strings.
/// </summary>
internal sealed class IniFormatReader : IBevelFormatReader
{
    public IReadOnlyCollection<string> Extensions { get; } = [".ini"];

    public JsonNode? Read(BevelFormatSource source)
    {
        var root = new JsonObject();
        var current = root;
        var n = 0;
        foreach (var raw in source.Text.Split('\n'))
        {
            n++;
            var line = raw.TrimEnd('\r');
            var text = line.Trim();
            if (text.Length == 0 || text[0] is ';' or '#') continue;
            var col = line.Length - line.TrimStart().Length + 1;

            if (text[0] == '[')
            {
                if (text[^1] != ']' || text.Length < 3)
                    throw new BevelFormatException($"malformed section header '{text}'; expected '[name]'", n, col);
                var parts = text[1..^1].Split('.').Select(static p => p.Trim()).ToArray();
                if (parts.Any(static p => p.Length == 0))
                    throw new BevelFormatException($"malformed section header '{text}'; empty section name", n, col);
                current = root;
                foreach (var part in parts)
                {
                    if (current[part] is JsonObject child)
                    {
                        current = child;
                    }
                    else if (current.ContainsKey(part))
                    {
                        throw new BevelFormatException($"section '{part}' conflicts with a key of the same name", n,
                            col);
                    }
                    else
                    {
                        var created = new JsonObject();
                        current[part] = created;
                        current = created;
                    }
                }

                continue;
            }

            var sep = text.IndexOfAny(['=', ':']);
            if (sep < 0)
                throw new BevelFormatException($"expected 'key=value' or 'key: value' but found '{text}'", n, col);
            var key = text[..sep].Trim();
            if (key.Length == 0)
                throw new BevelFormatException("missing key before the separator", n, col);
            var value = Unquote(text[(sep + 1)..].Trim());
            if (current.ContainsKey(key))
            {
                source.Context.ReportWarning("INI001", $"Duplicate key '{key}'; the last value wins.", source.Path, n,
                    col);
                current.Remove(key);
            }

            current[key] = value;
        }

        return root;
    }

    private static string Unquote(string value)
    {
        if (value.Length >= 2 && (value[0] == '"' && value[^1] == '"' || value[0] == '\'' && value[^1] == '\''))
            return value[1..^1];
        return value;
    }
}
