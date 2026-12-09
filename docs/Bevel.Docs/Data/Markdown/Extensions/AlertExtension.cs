// Classes: alert alert--note|tip|important|warning|caution|try; alert__rail; alert__body; alert__label. Icons: info, lightbulb, priority_high, warning, dangerous, play_arrow.
// DOCS010: unknown alert kind.

using Markdig;
using Markdig.Extensions.Alerts;
using Markdig.Renderers;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;

namespace Bevel.Docs.Data.Markdown;

/// <summary>Renders GitHub alert blocks (<c>&gt; [!NOTE]</c>) as <c>&lt;aside class="alert alert--note"&gt;</c> with an icon rail and a text label.</summary>
public sealed class AlertExtension : IDocsMarkdownExtension
{
    private static readonly Dictionary<string, (string Label, string Icon)> Kinds =
        new(StringComparer.OrdinalIgnoreCase)
        {
            ["NOTE"] = ("Note", "info"),
            ["TIP"] = ("Tip", "lightbulb"),
            ["IMPORTANT"] = ("Important", "priority_high"),
            ["WARNING"] = ("Warning", "warning"),
            ["CAUTION"] = ("Caution", "dangerous"),
            ["TRY"] = ("Try it", "play_arrow")
        };

    public int Order => 10;

    public void Setup(MarkdownPipelineBuilder pipeline)
    {
    }

    public void Setup(MarkdownPipeline pipeline, IMarkdownRenderer renderer)
    {
    }

    public void Process(MarkdownDocument document, DocsRenderContext context)
    {
        // Markdig's alert parser only fires for top-level quotes, so `> [!NOTE]` inside a container, list item or
        // another quote stays a plain blockquote. Handle both here: real AlertBlocks and nested quotes with a marker line.
        // Reverse pre-order: inner quotes are rewritten before the quotes that contain them.
        foreach (var quote in document.Descendants<QuoteBlock>().ToList().AsEnumerable().Reverse())
        {
            string kind;
            if (quote is AlertBlock alert)
                kind = alert.Kind.ToString();
            else if (!TryTakeMarker(quote, out kind))
                continue;

            if (!Kinds.TryGetValue(kind, out var info))
            {
                context.Error("DOCS010",
                    $"Unknown alert kind '[!{kind}]'. Use one of: {string.Join(", ", Kinds.Keys)}.", quote.Line);
                continue;
            }

            var key = kind.ToLowerInvariant();
            var children = ComponentBlocks.Detach(quote);
            var blocks = new List<Block>
            {
                ComponentBlocks.Html(
                    $"<aside class=\"alert alert--{key}\" role=\"note\"><div class=\"alert__rail\">{ComponentBlocks.Icon(info.Icon)}</div>" +
                    $"<div class=\"alert__body\"><p class=\"alert__label\">{info.Label}</p>")
            };
            blocks.AddRange(children);
            blocks.Add(ComponentBlocks.Html("</div></aside>"));
            ComponentBlocks.Replace(quote, blocks);
        }
    }

    /// <summary>A plain quote whose first line is exactly <c>[!KIND]</c>: strips that line and returns the kind.</summary>
    private static bool TryTakeMarker(QuoteBlock quote, out string kind)
    {
        kind = string.Empty;
        if (quote.Count == 0 || quote[0] is not ParagraphBlock { Inline: { } inline } paragraph) return false;
        var sb = new System.Text.StringBuilder();
        foreach (var n in inline)
        {
            if (n is LineBreakInline) break;
            if (n is LiteralInline lit) sb.Append(lit.Content.ToString());
            else
            {
                sb.Clear();
                sb.Append('\0');
                break;
            }
        }

        var first = sb.ToString().Trim();
        var match = Marker.Match(first);
        if (!match.Success) return false;
        kind = match.Groups[1].Value;

        // Drop the marker inlines up to and including the first line break.
        var node = inline.FirstChild;
        while (node is not null)
        {
            var next = node.NextSibling;
            node.Remove();
            if (node is LineBreakInline) break;
            node = next;
        }

        if (inline.FirstChild is null) quote.Remove(paragraph);
        return true;
    }

    private static readonly System.Text.RegularExpressions.Regex Marker = new(@"^\[!([A-Za-z]+)\]$");
}
