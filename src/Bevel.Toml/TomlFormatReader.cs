using System.Text.Json.Nodes;
using Tomlyn;
using Tomlyn.Model;

namespace Bevel.Toml;

/// <summary>Reads a TOML file into a JSON object.</summary>
internal sealed class TomlFormatReader : IBevelFormatReader
{
    public IReadOnlyCollection<string> Extensions { get; } = [".toml"];

    private static readonly TomlSerializerOptions Options = new() { DuplicateKeyHandling = TomlDuplicateKeyHandling.Error };

    public JsonNode? Read(BevelFormatSource source)
    {
        TomlTable table;
        try
        {
            // Semantic validation (duplicate keys, table redefinition) only runs in the strict syntax parse.
            Tomlyn.Parsing.SyntaxParser.ParseStrict(source.Text, Options, source.Path, true);
            table = TomlSerializer.Deserialize<TomlTable>(source.Text, Options)
                    ?? throw new BevelFormatException("the TOML document is empty");
        }
        catch (TomlException ex)
        {
            var (line, column) = Position(ex);
            throw new BevelFormatException(Describe(ex), line, column, ex);
        }

        return ConvertTable(table, "");
    }

    // Tomlyn reports 0-based line/column; Bevel wants 1-based.
    private static (int Line, int Column) Position(TomlException ex)
    {
        var d = ex.Diagnostics?.FirstOrDefault(static m => m.Kind == Tomlyn.Syntax.DiagnosticMessageKind.Error);
        if (d is not null) return (d.Span.Start.Line + 1, d.Span.Start.Column + 1);
        return ex.Line is { } l ? (l + 1, (ex.Column ?? 0) + 1) : (0, 0);
    }

    private static string Describe(TomlException ex)
    {
        var errors = ex.Diagnostics?.Where(static m => m.Kind == Tomlyn.Syntax.DiagnosticMessageKind.Error).ToList();
        if (errors is null || errors.Count == 0) return "invalid TOML: " + FirstLine(ex.Message);
        var msg = "invalid TOML: " + errors[0].Message;
        if (errors.Count > 1)
            msg += "; also: " + string.Join("; ",
                errors.Skip(1).Take(4).Select(static e => $"{e.Message} ({e.Span.Start.Line + 1}:{e.Span.Start.Column + 1})"));
        return msg;
    }

    private static string FirstLine(string s) => s.Split('\n')[0].Trim();

    private static JsonObject ConvertTable(TomlTable table, string path)
    {
        var obj = new JsonObject();
        foreach (var (key, value) in table) obj[key] = Convert(path.Length == 0 ? key : path + "." + key, value);
        return obj;
    }

    private static JsonNode? Convert(string key, object? value)
    {
        switch (value)
        {
            case null: return null;
            case string s: return JsonValue.Create(s);
            case bool b: return JsonValue.Create(b);
            case long l: return JsonValue.Create(l);
            case int i: return JsonValue.Create((long)i);
            case double d:
                if (double.IsNaN(d) || double.IsInfinity(d))
                    throw new BevelFormatException(
                        $"the value of '{key}' is {(double.IsNaN(d) ? "nan" : "inf")}, which JSON cannot represent (position unknown)");
                return JsonValue.Create(d);
            case TomlDateTime dt: return JsonValue.Create(dt.ToString());
            case TomlTable t: return ConvertTable(t, key);
            case TomlTableArray ta:
            {
                var arr = new JsonArray();
                for (var n = 0; n < ta.Count; n++) arr.Add(ConvertTable(ta[n], $"{key}[{n}]"));
                return arr;
            }
            case TomlArray a:
            {
                var arr = new JsonArray();
                for (var n = 0; n < a.Count; n++) arr.Add(Convert($"{key}[{n}]", a[n]));
                return arr;
            }
            default: return JsonValue.Create(System.Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture));
        }
    }
}
