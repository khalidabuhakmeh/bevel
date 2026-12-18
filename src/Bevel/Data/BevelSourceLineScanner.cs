using System.Text;
using System.Text.Json;
using System.Xml;
using System.Xml.Linq;
using YamlDotNet.Core;
using YamlDotNet.Core.Events;

namespace Bevel;

/// <summary>
///     Fast, best-effort line-range scanners used only during Development prebuilds to record where each item lives
///     inside a YAML, JSON, or XML file. Never throws on unexpected formatting (returns empty/null spans instead).
/// </summary>
internal static class BevelSourceLineScanner
{
    /// <summary>
    ///     Returns 1-based <c>(StartLine, EndLine)</c> for each element of a root YAML sequence, or a single span for a
    ///     root mapping.
    /// </summary>
    public static IReadOnlyList<(int StartLine, int EndLine)> ScanYamlItems(string text)
    {
        var spans = new List<(int, int)>();
        try
        {
            using var reader = new StringReader(text);
            var parser = new Parser(reader);
            if (!parser.TryConsume<StreamStart>(out _)) return spans;
            if (!parser.TryConsume<DocumentStart>(out _)) return spans;

            if (parser.TryConsume<SequenceStart>(out _))
            {
                while (!parser.Accept<SequenceEnd>(out _) && parser.Current is not null)
                {
                    var start = (int)parser.Current.Start.Line;
                    var end = SkipYamlNode(parser);
                    spans.Add((Math.Max(1, start), Math.Max(start, end)));
                }
            }
            else if (parser.Current is not null)
            {
                var start = (int)parser.Current.Start.Line;
                var end = SkipYamlNode(parser);
                spans.Add((Math.Max(1, start), Math.Max(start, end)));
            }
        }
        catch
        {
            // Best-effort: never fail a build because of line scanning.
        }

        return spans;
    }

    private static int SkipYamlNode(IParser parser)
    {
        if (parser.Current is null) return 1;
        var depth = 0;
        var lastEnd = (int)parser.Current.Start.Line;
        do
        {
            var ev = parser.Current;
            if (ev is null) break;
            if (ev is MappingStart or SequenceStart)
            {
                depth++;
            }
            else if (ev is MappingEnd or SequenceEnd)
            {
                depth--;
                // Flow delimiters (}, ]) carry their own real line; block end events sit at the next item's start.
                if (ev.End.Column > ev.Start.Column && (int)ev.End.Line > lastEnd)
                    lastEnd = (int)ev.End.Line;
            }
            else
            {
                var endLine = (int)ev.End.Line;
                if (ev.End.Column <= 1 && endLine > ev.Start.Line) endLine--;
                if (endLine > lastEnd) lastEnd = endLine;
            }

            parser.MoveNext();
        } while (depth > 0);

        return lastEnd;
    }

    /// <summary>
    ///     Returns 1-based <c>(StartLine, EndLine)</c> for each element of a root JSON array, or a single span for a
    ///     root object.
    /// </summary>
    public static IReadOnlyList<(int StartLine, int EndLine)> ScanJsonItems(string text)
    {
        var spans = new List<(int, int)>();
        try
        {
            var bytes = Encoding.UTF8.GetBytes(text);
            var lineStarts = BuildLineStarts(bytes);
            var reader = new Utf8JsonReader(bytes, new JsonReaderOptions
            {
                CommentHandling = JsonCommentHandling.Skip,
                AllowTrailingCommas = true
            });

            if (!reader.Read()) return spans;
            if (reader.TokenType == JsonTokenType.StartArray)
            {
                while (reader.Read() && reader.TokenType != JsonTokenType.EndArray)
                {
                    var startOffset = reader.TokenStartIndex;
                    if (reader.TokenType is JsonTokenType.StartObject or JsonTokenType.StartArray)
                        reader.Skip();
                    var endOffset = Math.Max(startOffset, reader.BytesConsumed - 1);
                    spans.Add((OffsetToLine(lineStarts, startOffset), OffsetToLine(lineStarts, endOffset)));
                }
            }
            else if (reader.TokenType == JsonTokenType.StartObject)
            {
                var startOffset = reader.TokenStartIndex;
                reader.Skip();
                var endOffset = Math.Max(startOffset, reader.BytesConsumed - 1);
                spans.Add((OffsetToLine(lineStarts, startOffset), OffsetToLine(lineStarts, endOffset)));
            }
        }
        catch
        {
            // Best-effort.
        }

        return spans;
    }

    /// <summary>Returns the 1-based start line of an <see cref="XElement" /> loaded with <see cref="LoadOptions.SetLineInfo" />.</summary>
    public static int? ScanXmlLine(XElement element)
    {
        return element is IXmlLineInfo info && info.HasLineInfo() && info.LineNumber > 0
            ? info.LineNumber
            : null;
    }

    /// <summary>Counts lines in a text file (1-based).</summary>
    public static int CountLines(string text)
    {
        if (string.IsNullOrEmpty(text)) return 1;
        var count = 1;
        foreach (var ch in text)
            if (ch == '\n')
                count++;
        return count;
    }

    private static List<long> BuildLineStarts(byte[] utf8)
    {
        var starts = new List<long> { 0 };
        for (var i = 0; i < utf8.Length; i++)
            if (utf8[i] == (byte)'\n')
                starts.Add(i + 1);
        return starts;
    }

    private static int OffsetToLine(List<long> lineStarts, long offset)
    {
        var idx = lineStarts.BinarySearch(offset);
        return idx >= 0 ? idx + 1 : (~idx);
    }
}
