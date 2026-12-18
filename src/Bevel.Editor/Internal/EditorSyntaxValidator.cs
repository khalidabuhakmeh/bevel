using System.Text.Json;
using System.Xml;
using System.Xml.Linq;
using YamlDotNet.Core;
using YamlDotNet.RepresentationModel;

namespace Bevel.Editor.Internal;

/// <summary>
///     Fast pre-save syntax validation for common Bevel data formats so a typo in the drawer surfaces inline (HTTP 422)
///     instead of breaking <c>dotnet watch --no-hot-reload</c>.
/// </summary>
internal static class EditorSyntaxValidator
{
    public sealed record ValidationFailure(string Message, int? Line = null, int? Column = null);

    public static ValidationFailure? Validate(string relativePath, string content)
    {
        var ext = Path.GetExtension(relativePath).ToLowerInvariant();
        return ext switch
        {
            ".json" => ValidateJson(content),
            ".yml" or ".yaml" => ValidateYaml(content, lineOffset: 0),
            ".md" or ".markdown" => ValidateMarkdownFrontMatter(content),
            ".xml" => ValidateXml(content),
            _ => null
        };
    }

    public static string DetectFormat(string relativePath)
    {
        return Path.GetExtension(relativePath).ToLowerInvariant() switch
        {
            ".md" or ".markdown" => "markdown",
            ".json" => "json",
            ".yml" or ".yaml" => "yaml",
            ".xml" => "xml",
            ".toml" => "toml",
            ".csv" => "csv",
            _ => "text"
        };
    }

    private static ValidationFailure? ValidateJson(string content)
    {
        try
        {
            using var _ = JsonDocument.Parse(content, new JsonDocumentOptions
            {
                CommentHandling = JsonCommentHandling.Skip,
                AllowTrailingCommas = true
            });
            return null;
        }
        catch (JsonException ex)
        {
            var line = ex.LineNumber.HasValue ? (int)ex.LineNumber.Value + 1 : (int?)null;
            var col = ex.BytePositionInLine.HasValue ? (int)ex.BytePositionInLine.Value + 1 : (int?)null;
            return new ValidationFailure(ex.Message, line, col);
        }
    }

    private static ValidationFailure? ValidateYaml(string yaml, int lineOffset)
    {
        if (string.IsNullOrWhiteSpace(yaml)) return null;
        try
        {
            using var reader = new StringReader(yaml);
            var stream = new YamlStream();
            stream.Load(reader);
            return null;
        }
        catch (YamlException ex)
        {
            var line = ex.Start.Line > 0 ? (int)ex.Start.Line + lineOffset : (int?)null;
            var col = ex.Start.Column > 0 ? (int)ex.Start.Column : (int?)null;
            return new ValidationFailure(ex.Message, line, col);
        }
    }

    private static ValidationFailure? ValidateMarkdownFrontMatter(string content)
    {
        var text = content.Length > 0 && content[0] == '\uFEFF' ? content[1..] : content;
        // Front matter starts on line 1 with "---" followed by newline or EOF.
        if (!text.StartsWith("---", StringComparison.Ordinal)) return null;
        var afterFirst = 3;
        while (afterFirst < text.Length && text[afterFirst] is ' ' or '\t') afterFirst++;
        if (afterFirst < text.Length && text[afterFirst] == '\r') afterFirst++;
        if (afterFirst >= text.Length || text[afterFirst] != '\n') return null;

        var start = afterFirst + 1;
        var pos = start;
        while (pos <= text.Length)
        {
            var nl = text.IndexOf('\n', pos);
            var lineEnd = nl < 0 ? text.Length : nl;
            var line = text.AsSpan(pos, lineEnd - pos).TrimEnd('\r').Trim();
            if (line.SequenceEqual("---") || line.SequenceEqual("..."))
            {
                var frontMatter = text[start..pos];
                return ValidateYaml(frontMatter, lineOffset: 1);
            }

            if (nl < 0)
                return new ValidationFailure("Front matter starts with '---' on line 1 but has no closing '---' delimiter.", 1, 1);

            pos = nl + 1;
        }

        return null;
    }

    private static ValidationFailure? ValidateXml(string content)
    {
        try
        {
            _ = XDocument.Parse(content, LoadOptions.SetLineInfo);
            return null;
        }
        catch (XmlException ex)
        {
            return new ValidationFailure(
                ex.Message,
                ex.LineNumber > 0 ? ex.LineNumber : null,
                ex.LinePosition > 0 ? ex.LinePosition : null);
        }
    }
}
