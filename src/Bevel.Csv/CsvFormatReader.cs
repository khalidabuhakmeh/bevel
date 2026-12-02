using System.Globalization;
using System.Text.Json.Nodes;
using CsvHelper;
using Microsoft.Extensions.Options;

namespace Bevel.Csv;

/// <summary>Reads CSV/TSV files into a JSON array of objects.</summary>
internal sealed class CsvFormatReader(IOptions<BevelCsvOptions> options) : IBevelFormatReader
{
    private readonly BevelCsvOptions _options = options.Value;

    public IReadOnlyCollection<string> Extensions => _options.Extensions.ToArray();

    public JsonNode? Read(BevelFormatSource source)
    {
        var ext = System.IO.Path.GetExtension(source.Path);
        var delimiter = _options.Delimiter ?? (ext.Equals(".tsv", StringComparison.OrdinalIgnoreCase) ? "\t" : ",");
        if (delimiter.Length != 1 || delimiter[0] > 127 || delimiter[0] is '\r' or '\n' or '"')
            throw new BevelFormatException(
                $"the CSV delimiter must be a single ASCII character other than a quote or line break, not '{delimiter}'");
        var csv = new CsvReaderOptions
        {
            Separator = delimiter[0],
            HasHeader = false,
            TrimWhitespace = _options.TrimFields,
            SkipEmptyLines = true,
            TrackLineNumbers = true,
            MalformedData = CsvMalformedDataHandling.Throw,
            FieldCountMismatch = CsvFieldCountHandling.Allow
        };

        var result = new JsonArray();
        string[]? header = null;
        var line = 0;
        try
        {
            using var reader = CsvReader.FromText(source.Text, csv);
            while (reader.Read())
            {
                line = (int)reader.LineNumber;
                var record = new string[reader.FieldCount];
                for (var i = 0; i < record.Length; i++) record[i] = reader.GetString(i);
                if (header is null)
                {
                    if (_options.HasHeaderRecord)
                    {
                        header = ValidateHeader(record, line);
                        continue;
                    }

                    header = Enumerable.Range(1, record.Length).Select(static i => "Column" + i).ToArray();
                }

                if (record.Length != header.Length)
                    throw new BevelFormatException(
                        $"row has {record.Length} field(s) but the header has {header.Length}", line, 1);

                var obj = new JsonObject();
                for (var i = 0; i < header.Length; i++) obj[header[i]] = Convert(record[i]);
                result.Add(obj);
            }
        }
        catch (BevelFormatException)
        {
            throw;
        }
        catch (CsvFormatException ex)
        {
            var at = ex.LineNumber > 0 ? (int)ex.LineNumber : line;
            throw new BevelFormatException($"invalid CSV: {ex.Message.Split('\n')[0].Trim()}", at, 1, ex);
        }

        return result;
    }

    private static string[] ValidateHeader(string[] record, int line)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < record.Length; i++)
        {
            var name = record[i];
            if (string.IsNullOrWhiteSpace(name))
                throw new BevelFormatException($"header column {i + 1} is empty", line, 1);
            if (!seen.Add(name))
                throw new BevelFormatException($"duplicate header '{name}' (header names are compared ignoring case)", line, 1);
        }

        return record;
    }

    private JsonNode? Convert(string value)
    {
        if (!_options.InferTypes) return JsonValue.Create(value);
        if (value.Length == 0) return null;
        if (value.Equals("true", StringComparison.OrdinalIgnoreCase)) return JsonValue.Create(true);
        if (value.Equals("false", StringComparison.OrdinalIgnoreCase)) return JsonValue.Create(false);
        if (IsPlainNumber(value, out var isDecimal))
        {
            if (!isDecimal && long.TryParse(value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var l))
                return JsonValue.Create(l);
            if (decimal.TryParse(value, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint,
                    CultureInfo.InvariantCulture, out var d))
                return JsonValue.Create(d);
        }

        return JsonValue.Create(value);
    }

    // -?(0|[1-9]\d*)(\.\d+)? : no leading zeros, no plus sign, no exponent, no separators.
    private static bool IsPlainNumber(string s, out bool isDecimal)
    {
        isDecimal = false;
        var i = s.Length > 0 && s[0] == '-' ? 1 : 0;
        var start = i;
        while (i < s.Length && char.IsAsciiDigit(s[i])) i++;
        var intLen = i - start;
        if (intLen == 0 || (intLen > 1 && s[start] == '0')) return false;
        if (i == s.Length) return true;
        if (s[i] != '.') return false;
        i++;
        var frac = i;
        while (i < s.Length && char.IsAsciiDigit(s[i])) i++;
        isDecimal = true;
        return i == s.Length && i > frac;
    }
}
