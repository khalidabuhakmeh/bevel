using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace Bevel.Docs.Data.Markdown.Extensions;

/// <summary>Parsed code block options: language, title, highlight ranges, line numbers, diff mode.</summary>
internal sealed record CodeBlockOptions(string Language, string? Title, string? Highlight, bool LineNumbers, bool Diff);

/// <summary>
///     Shared by fenced code blocks (DOCS020-DOCS022) and snippet includes (DOCS025-DOCS027). Emits the HTML in
///     .weave/notes/code-block-contract.md. Diff lines start with "+ " (added), "- " (removed) or "  " (unchanged); a
///     completely empty line counts as unchanged; a bare "+" or "-" is an added/removed empty line.
/// </summary>
internal static class CodeBlockHtml
{
    private static readonly Dictionary<string, string> Aliases = new(StringComparer.OrdinalIgnoreCase)
    {
        ["cs"] = "csharp", ["cshtml"] = "razor", ["csproj"] = "xml", ["msbuild"] = "xml", ["props"] = "xml",
        ["targets"] = "xml",
        ["slnx"] = "xml", ["yml"] = "yaml", ["sh"] = "bash", ["shell"] = "bash", ["ps1"] = "powershell"
    };

    public static string Canonical(string lang)
        => string.IsNullOrWhiteSpace(lang) ? "text" :
            Aliases.TryGetValue(lang.Trim(), out var a) ? a : lang.Trim().ToLowerInvariant();

    /// <summary>Parses `lang title="x" {3-5,8} showLineNumbers diff`. Returns null and reports errors on invalid input.</summary>
    public static CodeBlockOptions? Parse(string language, string meta, int lineCount, DocsRenderContext ctx, int line,
        string errCode)
    {
        string? title = null, highlight = null;
        var numbers = false;
        var diff = false;
        var rest = meta ?? string.Empty;
        var ok = true;
        var pos = 0;
        while (pos < rest.Length)
        {
            if (char.IsWhiteSpace(rest[pos]))
            {
                pos++;
                continue;
            }

            var m = TokenRegex().Match(rest, pos);
            if (!m.Success || m.Index != pos)
            {
                ctx.Error(errCode, $"Cannot read code block options near '{rest[pos..]}'.", line);
                return null;
            }

            pos += m.Length;
            if (m.Groups["title"].Success) title = m.Groups["title"].Value;
            else if (m.Groups["range"].Success)
            {
                var norm = NormalizeRanges(m.Groups["range"].Value, lineCount, out var error);
                if (norm is null)
                {
                    ctx.Error(errCode, error!, line);
                    ok = false;
                }
                else highlight = norm;
            }
            else
            {
                var word = m.Groups["word"].Value;
                if (word == "showLineNumbers") numbers = true;
                else if (word == "diff") diff = true;
                else if (word == "nocompile")
                {
                    /* test-only opt-out; see DocsSnippetTests */
                }
                else ctx.Warn(errCode, $"Unknown code block option '{word}' ignored.", line);
            }
        }

        return ok ? new CodeBlockOptions(Canonical(language), title, highlight, numbers, diff) : null;
    }

    private static string? NormalizeRanges(string text, int lineCount, out string? error)
    {
        error = null;
        var runs = new List<(int Start, int End)>();
        foreach (var raw in text.Split(',', StringSplitOptions.TrimEntries))
        {
            var m = RangeRegex().Match(raw);
            if (!m.Success)
            {
                error = $"Invalid line range '{raw}'. Use numbers like {{3}}, {{3-5}} or {{1,4-6}}.";
                return null;
            }

            var a = int.Parse(m.Groups[1].Value);
            var b = m.Groups[2].Success ? int.Parse(m.Groups[2].Value) : a;
            if (a < 1 || b < a)
            {
                error = $"Invalid line range '{raw}': lines start at 1 and a range must not run backwards.";
                return null;
            }

            if (b > lineCount)
            {
                error = $"Line range '{raw}' is past the end of the code ({lineCount} lines).";
                return null;
            }

            runs.Add((a, b));
        }

        // Join overlapping and touching ranges ({1-2,3} is one run, like {1-3}); a gap keeps two runs. The page script draws
        // each run of consecutive lines as one highlighted block.
        var merged = new List<(int Start, int End)>();
        foreach (var run in runs.OrderBy(static r => r.Start))
            if (merged.Count > 0 && run.Start <= merged[^1].End + 1)
                merged[^1] = (merged[^1].Start, Math.Max(merged[^1].End, run.End));
            else merged.Add(run);

        return merged.Count == 0
            ? null
            : string.Join(',', merged.Select(static r => r.Start == r.End ? r.Start.ToString() : $"{r.Start}-{r.End}"));
    }

    /// <summary>Splits diff markers. Returns null (after reporting) when a line has no valid marker.</summary>
    public static (string[] Lines, string Added, string Removed)? StripDiff(IReadOnlyList<string> lines,
        DocsRenderContext ctx, int line, string errCode)
    {
        var output = new List<string>();
        List<int> added = [], removed = [];
        for (var i = 0; i < lines.Count; i++)
        {
            var l = lines[i];
            if (l.Length == 0)
            {
                output.Add(l);
                continue;
            }

            var marker = l[0];
            if (l.Length == 1 && (marker is '+' or '-'))
            {
                output.Add("");
                {
                    if (marker == '+') added.Add(i + 1);
                    else removed.Add(i + 1);
                }
                continue;
            }

            if (l.Length >= 2 && l[1] == ' ' && (marker is '+' or '-' or ' '))
            {
                output.Add(l[2..]);
                if (marker == '+') added.Add(i + 1);
                else if (marker == '-') removed.Add(i + 1);
                continue;
            }

            ctx.Error(errCode, $"Diff line {i + 1} must start with '+ ', '- ' or two spaces.", line + 1 + i);
            return null;
        }

        return (output.ToArray(), string.Join(',', added), string.Join(',', removed));
    }

    public static string Render(CodeBlockOptions o, IReadOnlyList<string> code, string added = "", string removed = "")
    {
        string enc(string v) => WebUtility.HtmlEncode(v);
        var sb = new StringBuilder();
        sb.Append("<figure class=\"code-block\" data-lang=\"").Append(enc(o.Language)).Append("\">\n");
        sb.Append("<figcaption class=\"code-block__header\" data-pagefind-ignore>");
        if (!string.IsNullOrEmpty(o.Title))
            sb.Append("<span class=\"code-block__title\">").Append(enc(o.Title)).Append("</span>");
        sb.Append("<span class=\"code-block__lang\">").Append(enc(o.Language)).Append("</span></figcaption>\n");
        sb.Append("<pre class=\"code-block__pre\"");
        if (o.LineNumbers) sb.Append(" data-line-numbers");
        if (o.Highlight is not null) sb.Append(" data-highlight=\"").Append(o.Highlight).Append('"');
        if (o.Diff)
        {
            if (added.Length > 0) sb.Append(" data-diff-added=\"").Append(added).Append('"');
            if (removed.Length > 0) sb.Append(" data-diff-removed=\"").Append(removed).Append('"');
        }

        sb.Append("><code class=\"language-").Append(enc(o.Language)).Append("\">").Append(enc(string.Join('\n', code)))
            .Append("</code></pre>\n</figure>\n");
        return sb.ToString();
    }

    private static readonly Regex TokenRx =
        new("""\G(?:title="(?<title>[^"]*)"|\{(?<range>[^}]*)\}|(?<word>[^\s{"]+))""");

    private static readonly Regex RangeRx = new(@"^(\d+)(?:-(\d+))?$");
    private static Regex TokenRegex() => TokenRx;
    private static Regex RangeRegex() => RangeRx;
}
