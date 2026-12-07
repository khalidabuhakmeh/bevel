using System.Text;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;

namespace Bevel.Markdown.Internal;

internal static class PlainTextWalker
{
    /// <summary>Plain text of the whole document.</summary>
    public static string Text(MarkdownDocument document, string? stopMarker = null) => Text(document, stopMarker, out _);

    /// <summary>Plain text up to (excluding) the block that equals <paramref name="stopMarker"/>; <paramref name="found"/> says whether it was met.</summary>
    public static string Text(MarkdownDocument document, string? stopMarker, out bool found)
    {
        var parts = new List<string>();
        found = Walk(document, parts, stopMarker);
        return Join(parts);
    }

    public static string Inlines(ContainerInline? inline)
    {
        var sb = new StringBuilder();
        AppendInline(inline, sb);
        return Collapse(sb.ToString());
    }

    public static string Collapse(string text) =>
        string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    private static string Join(List<string> parts) => Collapse(string.Join(' ', parts));

    private static bool Walk(Block block, List<string> parts, string? marker)
    {
        switch (block)
        {
            case MarkdownComponentBlock:
                return false; // component tags contribute no text
            case HtmlBlock html:
                return marker is not null && html.Lines.ToString().Trim() == marker;
            case CodeBlock code:
                parts.Add(code.Lines.ToString());
                return false;
            case LeafBlock leaf:
                if (leaf is ParagraphBlock && marker is not null && leaf.Lines.ToString().Trim() == marker)
                {
                    return true;
                }

                if (leaf.Inline is not null)
                {
                    var sb = new StringBuilder();
                    AppendInline(leaf.Inline, sb);
                    parts.Add(sb.ToString());
                }

                return false;
            case ContainerBlock container:
                foreach (var child in container)
                {
                    if (Walk(child, parts, marker))
                    {
                        return true;
                    }
                }

                return false;
            default:
                return false;
        }
    }

    private static void AppendInline(Inline? inline, StringBuilder sb)
    {
        for (var current = inline is ContainerInline c ? c.FirstChild : inline; current is not null; current = current.NextSibling)
        {
            switch (current)
            {
                case LiteralInline lit:
                    sb.Append(lit.Content.ToString());
                    break;
                case CodeInline code:
                    sb.Append(code.Content);
                    break;
                case LineBreakInline:
                    sb.Append(' ');
                    break;
                case HtmlEntityInline entity:
                    sb.Append(entity.Transcoded.ToString());
                    break;
                case AutolinkInline auto:
                    sb.Append(auto.Url);
                    break;
                case LinkInline { IsImage: true }:
                    break; // alt text dropped
                case ContainerInline nested:
                    AppendInline(nested, sb);
                    break;
            }
        }
    }
}
