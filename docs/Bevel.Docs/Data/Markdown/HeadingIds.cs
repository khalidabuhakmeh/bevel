using System.Text;
using Markdig.Renderers.Html;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;

namespace Bevel.Docs.Data.Markdown;

/// <summary>
///     The single source of heading ids. <see cref="Assign" /> writes an id on every heading of the document (the
///     renderer emits it) and returns the h2/h3 list, so the TOC rail and the anchors can never disagree.
/// </summary>
public static class HeadingIds
{
    /// <summary>GitHub-style: lowercase, letters/digits kept, spaces and hyphens become single hyphens, other characters dropped.</summary>
    public static string Slugify(string text)
    {
        var sb = new StringBuilder();
        foreach (var c in text.Trim().ToLowerInvariant())
            if (char.IsLetterOrDigit(c)) sb.Append(c);
            else if (c is ' ' or '-' or '_' && sb.Length > 0 && sb[^1] != '-') sb.Append('-');
        return sb.ToString().Trim('-') is { Length: > 0 } s ? s : "section";
    }

    /// <summary>Assigns unique ids (<c>name</c>, <c>name-2</c>, <c>name-3</c>...) and returns the h2/h3 headings.</summary>
    public static IReadOnlyList<DocHeading> Assign(MarkdownDocument document)
    {
        var used = new HashSet<string>(StringComparer.Ordinal);
        var toc = new List<DocHeading>();
        foreach (var heading in document.Descendants<HeadingBlock>())
        {
            var text = PlainText(heading.Inline);
            var attributes = heading.GetAttributes();
            var baseId = string.IsNullOrEmpty(attributes.Id) ? Slugify(text) : attributes.Id;
            var id = baseId;
            for (var n = 2; !used.Add(id); n++) id = $"{baseId}-{n}";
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
