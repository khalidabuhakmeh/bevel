// DOCS030: unknown component tag. DOCS031: bad or missing parameter. DOCS032: malformed component tag.

using System.Globalization;
using System.Text.RegularExpressions;
using Markdig;
using Markdig.Renderers;
using Markdig.Syntax;

namespace Bevel.Docs.Data.Markdown;

/// <summary>
///     Block-level PascalCase tags (<c>&lt;Since Version="0.2" /&gt;</c> alone on a line) become components. At build time this
///     validates the tag against <see cref="ComponentRegistry" /> and swaps it for a marker; <see cref="Split" /> then cuts the
///     rendered HTML at the markers into <see cref="PageSegment" />s. Tags in code fences or inside a paragraph are not blocks
///     and stay as they are.
/// </summary>
public sealed class ComponentSegments : IDocsMarkdownExtension
{
    private const string DataKey = "docs.components";

    public int Order => 50;

    public void Setup(MarkdownPipelineBuilder pipeline)
    {
    }

    public void Setup(MarkdownPipeline pipeline, IMarkdownRenderer renderer)
    {
    }

    private static readonly Regex TagRx =
        new(@"^<(?<name>[A-Z][A-Za-z0-9]*)(?<attrs>(?:\s[^<>]*?)?)\s*(?:/>|>\s*</\k<name>>)$", RegexOptions.Compiled);

    private static readonly Regex AttrRx = new(@"(?<name>[A-Za-z][A-Za-z0-9_-]*)\s*=\s*""(?<value>[^""]*)""",
        RegexOptions.Compiled);

    private static readonly Regex MarkerRx = new(@"<!--docs:component:(\d+)-->", RegexOptions.Compiled);

    public void Process(MarkdownDocument document, DocsRenderContext context)
    {
        var found = new List<PageSegment>();
        foreach (var block in document.Descendants<HtmlBlock>().ToList())
        {
            var text = block.Lines.ToString().Trim();
            if (text.Length < 2 || text[0] != '<' || !char.IsAsciiLetterUpper(text[1])) continue;

            var match = TagRx.Match(text);
            if (!match.Success)
            {
                context.Error("DOCS032",
                    $"Malformed component tag '{Shorten(text)}'. Write it on one line as <Name Param=\"value\" />.",
                    block.Line);
                continue;
            }

            var name = match.Groups["name"].Value;
            var spec = ComponentRegistry.Find(name);
            if (spec is null)
            {
                context.Error("DOCS030", $"Unknown component '<{name}>'. Allowed: {ComponentRegistry.AllowedList}.",
                    block.Line);
                continue;
            }

            var parameters = Validate(spec, match.Groups["attrs"].Value, context, block.Line);
            if (parameters is null) continue;

            found.Add(new PageSegment(Component: spec.Name, Params: parameters));
            ComponentBlocks.Replace(block, [ComponentBlocks.Html($"<!--docs:component:{found.Count - 1}-->")]);
        }

        document.SetData(DataKey, found);
    }

    private static List<ComponentParam>? Validate(ComponentSpec spec, string attrs, DocsRenderContext context, int line)
    {
        var remainder = AttrRx.Replace(attrs, "");
        if (!string.IsNullOrWhiteSpace(remainder))
        {
            context.Error("DOCS031",
                $"<{spec.Name}> has attributes it cannot read: '{remainder.Trim()}'. Use Name=\"value\" with double quotes.",
                line);
            return null;
        }

        var result = new List<ComponentParam>();
        var ok = true;
        var seen = new HashSet<string>();
        foreach (Match m in AttrRx.Matches(attrs))
        {
            var pname = m.Groups["name"].Value;
            var value = System.Net.WebUtility.HtmlDecode(m.Groups["value"].Value);
            var param = spec.Params.FirstOrDefault(p => p.Name == pname);
            seen.Add(pname);
            if (param is null)
            {
                var allowed = spec.Params.Count == 0
                    ? "none"
                    : string.Join(", ", spec.Params.Select(static p => p.Name));
                context.Error("DOCS031", $"<{spec.Name}> has no parameter '{pname}'. Allowed: {allowed}.", line);
                ok = false;
            }
            else if (result.Any(r => r.Name == pname) || seen.Count(x => x == pname) > 1)
            {
                context.Error("DOCS031", $"<{spec.Name}> parameter '{pname}' is given twice.", line);
                ok = false;
            }
            else if (!TypeOk(param, value, out var why))
            {
                context.Error("DOCS031", $"<{spec.Name}> parameter '{pname}' {why}.", line);
                ok = false;
            }
            else result.Add(new ComponentParam(pname, value));
        }

        foreach (var required in spec.Params.Where(static p => p.Required))
            if (!seen.Contains(required.Name))
            {
                context.Error("DOCS031", $"<{spec.Name}> is missing the required parameter '{required.Name}'.", line);
                ok = false;
            }

        return ok ? result : null;
    }

    private static bool TypeOk(ComponentParamSpec param, string value, out string why)
    {
        why = "";
        switch (param.Type)
        {
            case ComponentParamType.Int
                when !int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out _):
                why = $"must be a whole number, not '{value}'";
                return false;
            case ComponentParamType.Bool when !bool.TryParse(value, out _):
                why = $"must be true or false, not '{value}'";
                return false;
            case ComponentParamType.String when param.Required && string.IsNullOrWhiteSpace(value):
                why = "must not be empty";
                return false;
        }

        if (param.OneOf is { Count: > 0 } one && !one.Contains(value))
        {
            why = $"must be one of {string.Join(", ", one)}, not '{value}'";
            return false;
        }

        return true;
    }

    private static string Shorten(string s) => s.Length <= 60 ? s : s[..57] + "...";

    /// <summary>Cuts the rendered HTML at the component markers. Always returns at least one segment.</summary>
    public static IReadOnlyList<PageSegment> Split(string html, MarkdownDocument document)
    {
        var components = document.GetData(DataKey) as List<PageSegment> ?? [];
        var segments = new List<PageSegment>();
        var last = 0;
        foreach (Match m in MarkerRx.Matches(html))
        {
            if (m.Index > last) segments.Add(new PageSegment(Html: html[last..m.Index]));
            segments.Add(components[int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture)]);
            last = m.Index + m.Length;
            while (last < html.Length && html[last] is '\n' or '\r') last++;
        }

        if (last < html.Length || segments.Count == 0) segments.Add(new PageSegment(Html: html[last..]));
        return segments;
    }

    /// <summary>Plain HTML with markers removed (components dropped), for search and plain-text uses.</summary>
    public static string StripMarkers(string html) => MarkerRx.Replace(html, "");
}
