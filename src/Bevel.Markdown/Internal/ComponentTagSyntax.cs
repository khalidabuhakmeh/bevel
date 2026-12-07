using System.Text.RegularExpressions;

namespace Bevel.Markdown.Internal;

/// <summary>
///     Tag and attribute syntax shared by the block parser. Everything here works on ONE line (the block parser never
///     passes more), and the name/shape scan is a hand-written linear loop, not a regex. The only regex (attributes)
///     has no nested quantifiers and a match timeout.
/// </summary>
internal static partial class ComponentTagSyntax
{
    /// <summary>Longest line the parser will look at; longer lines are never components (keeps work bounded).</summary>
    public const int MaxLineLength = 8192;

    [GeneratedRegex(@"(?<name>[A-Za-z][A-Za-z0-9_-]*)\s*=\s*""(?<value>[^""]*)""", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 250)]
    private static partial Regex AttrRx();

    /// <summary>Line shape of a PascalCase tag opener.</summary>
    internal enum Shape
    {
        /// <summary>Not a PascalCase tag opener at all.</summary>
        None,

        /// <summary><c>&lt;Name attrs /&gt;</c> filling the whole line.</summary>
        SelfClosing,

        /// <summary>Opens a PascalCase tag but does not self-close on this line.</summary>
        Unclosed,
    }

    /// <summary>Classifies a line that starts at <c>&lt;</c>. Linear in the line length.</summary>
    public static Shape Classify(ReadOnlySpan<char> line, out string name, out string attrs)
    {
        name = attrs = string.Empty;
        if (line.Length < 2 || line.Length > MaxLineLength || line[0] != '<' || line[1] is < 'A' or > 'Z') return Shape.None;

        var i = 2;
        while (i < line.Length && IsAsciiAlnum(line[i])) i++;
        if (i >= line.Length) return Shape.None; // "<Name" with nothing after: not a tag
        if (!(char.IsWhiteSpace(line[i]) || line[i] == '/' || line[i] == '>')) return Shape.None;

        name = line[1..i].ToString();
        var rest = line[i..].TrimEnd();
        if (rest.Length >= 2 && rest[^2] == '/' && rest[^1] == '>')
        {
            var body = rest[..^2];
            if (body.IndexOfAny('<', '>') < 0 && (body.IsEmpty || char.IsWhiteSpace(body[0])))
            {
                attrs = body.Trim().ToString();
                return Shape.SelfClosing;
            }
        }

        return Shape.Unclosed;
    }

    /// <summary>Parses <c>Name="value"</c> pairs (double quotes, HTML-decoded). <paramref name="leftover"/> is whatever isn't an attribute.</summary>
    public static List<MarkdownSegmentParameter> ParseAttributes(string attrs, out string leftover)
    {
        var result = new List<MarkdownSegmentParameter>();
        foreach (Match m in AttrRx().Matches(attrs))
            result.Add(new MarkdownSegmentParameter(m.Groups["name"].Value, System.Net.WebUtility.HtmlDecode(m.Groups["value"].Value)));
        leftover = AttrRx().Replace(attrs, "").Trim();
        return result;
    }

    private static bool IsAsciiAlnum(char c) => c is >= 'A' and <= 'Z' or >= 'a' and <= 'z' or >= '0' and <= '9';
}
