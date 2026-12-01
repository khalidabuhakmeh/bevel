using System.Text;
using Markdig.Renderers.Html;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;

namespace Bevel.Docs.Data.Markdown;

/// <summary>
///     Late id pass. Docs extensions rewrite headings after parsing (badges, includes, steps), so ids are assigned after
///     they run, using Markdig's GitHub slug (the same slug the package's auto identifiers use). Returns the h2/h3 TOC list,
///     minus docs-only <c>step__title</c> headings.
/// </summary>
public static class HeadingIds
{
    /// <summary>Assigns unique GitHub-style ids (<c>name</c>, <c>name-1</c>, <c>name-2</c>...) and returns the h2/h3 headings.</summary>
    public static IReadOnlyList<DocHeading> Assign(MarkdownDocument document)
    {
        var used = new HashSet<string>(StringComparer.Ordinal);
        var toc = new List<DocHeading>();
        foreach (var heading in document.Descendants<HeadingBlock>())
        {
            var text = PlainText(heading.Inline);
            var attributes = heading.GetAttributes();
            var baseId = string.IsNullOrEmpty(attributes.Id)
                ? Markdig.Helpers.LinkHelper.UrilizeAsGfm(System.Text.RegularExpressions.Regex.Replace(text, @"\s+", " ")) is { Length: > 0 } slug ? slug : "section"
                : attributes.Id;
            var id = baseId;
            for (var n = 1; !used.Add(id); n++) id = $"{baseId}-{n}";
            attributes.Id = id;
            if (heading.Level is 2 or 3 && attributes.Classes?.Contains("step__title") != true)
                toc.Add(new DocHeading(heading.Level, text, id));
        }

        return toc;
    }

    public static string PlainText(ContainerInline? container)
    {
        if (container is null) return string.Empty;
        var sb = new StringBuilder();
        Append(container, sb);
        return sb.ToString().Trim();
    }

    private static void Append(ContainerInline container, StringBuilder sb)
    {
        foreach (var inline in container)
            switch (inline)
            {
                case LiteralInline literal: sb.Append(literal.Content.ToString()); break;
                case CodeInline code: sb.Append(code.Content); break;
                case LineBreakInline: sb.Append(' '); break;
                case ContainerInline nested: Append(nested, sb); break;
            }
    }
}
