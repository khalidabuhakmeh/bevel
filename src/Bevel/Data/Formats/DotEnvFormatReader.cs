using System.Text;
using System.Text.Json.Nodes;

namespace Bevel;

/// <summary>
///     Reads <c>.env</c> files into a flat object of string values. No interpolation and no access to the process
///     environment.
/// </summary>
internal sealed class DotEnvFormatReader : IBevelFormatReader
{
    public IReadOnlyCollection<string> Extensions { get; } = [".env"];

    public JsonNode? Read(BevelFormatSource source)
    {
        var obj = new JsonObject();
        var n = 0;
        foreach (var raw in source.Text.Split('\n'))
        {
            n++;
            var line = raw.TrimEnd('\r');
            var start = 0;
            while (start < line.Length && char.IsWhiteSpace(line[start])) start++;
            if (start == line.Length || line[start] == '#') continue;

            if (string.CompareOrdinal(line, start, "export", 0, 6) == 0 && start + 6 < line.Length &&
                char.IsWhiteSpace(line[start + 6]))
            {
                start += 6;
                while (start < line.Length && char.IsWhiteSpace(line[start])) start++;
            }

            var eq = line.IndexOf('=', start);
            if (eq < 0)
                throw new BevelFormatException("expected 'KEY=VALUE' but found no '='", n, start + 1);
            var key = line[start..eq].TrimEnd();
            if (!IsValidKey(key))
                throw new BevelFormatException(
                    $"invalid key '{key}'; use letters, digits, '_', '.' or '-' and do not start with a digit", n,
                    start + 1);

            var value = ParseValue(line, eq + 1, n);
            if (obj.ContainsKey(key))
            {
                source.Context.ReportWarning("ENV001", $"Duplicate key '{key}'; the last value wins.", source.Path, n,
                    start + 1);
                obj.Remove(key);
            }

            obj[key] = value;
        }

        return obj;
    }

    private static bool IsValidKey(string key)
    {
        if (key.Length == 0 || char.IsAsciiDigit(key[0])) return false;
        return key.All(static c => char.IsAsciiLetterOrDigit(c) || c is '_' or '.' or '-');
    }

    private static string ParseValue(string line, int from, int lineNumber)
    {
        var i = from;
        while (i < line.Length && (line[i] == ' ' || line[i] == '\t')) i++;
        if (i >= line.Length) return "";

        var quote = line[i];
        if (quote == '"')
        {
            var sb = new StringBuilder();
            for (var j = i + 1; j < line.Length; j++)
            {
                var c = line[j];
                if (c == '\\' && j + 1 < line.Length)
                {
                    var next = line[j + 1];
                    switch (next)
                    {
                        case 'n': sb.Append('\n'); j++; continue;
                        case '"': sb.Append('"'); j++; continue;
                        case '\\': sb.Append('\\'); j++; continue;
                        default: sb.Append(c); continue;
                    }
                }

                if (c == '"') return sb.ToString();
                sb.Append(c);
            }

            throw new BevelFormatException("unterminated double-quoted value", lineNumber, i + 1);
        }

        if (quote == '\'')
        {
            var end = line.IndexOf('\'', i + 1);
            if (end < 0) throw new BevelFormatException("unterminated single-quoted value", lineNumber, i + 1);
            return line[(i + 1)..end];
        }

        var rest = line[i..];
        for (var k = 0; k < rest.Length - 1; k++)
            if (rest[k] is ' ' or '\t' && rest[k + 1] == '#')
            {
                rest = rest[..k];
                break;
            }

        return rest.TrimEnd();
    }
}
