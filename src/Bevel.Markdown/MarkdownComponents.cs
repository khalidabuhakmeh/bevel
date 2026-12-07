using System.Text.RegularExpressions;
using Bevel.Markdown.Internal;
using Markdig.Syntax;

namespace Bevel.Markdown;

/// <summary>
///     Preview: shape may change before 1.0. A problem found while parsing a component tag.
/// </summary>
/// <param name="Id">Diagnostic id, e.g. <c>BEVELMD004</c>.</param>
/// <param name="Message">Message without source or line decoration.</param>
/// <param name="Line">1-based line in the Markdown body.</param>
public sealed record MarkdownComponentProblem(string Id, string Message, int Line);

/// <summary>
///     Preview: shape may change before 1.0. Helpers for hosts that run their own Markdig calls (for example rendering at
///     prebuild) with a pipeline built by <c>AddBevelMarkdown</c> and <see cref="MarkdownComponentTags.Always"/>.
/// </summary>
public static class MarkdownComponents
{
    /// <summary>Problems the parser recorded for <paramref name="document"/> (empty when there are none).</summary>
    public static IReadOnlyList<MarkdownComponentProblem> Problems(MarkdownDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        return ComponentExtension.ProblemsOf(document).Select(static p => new MarkdownComponentProblem(p.Id, p.Message, p.Line)).ToList();
    }

    /// <summary>
    ///     Cuts rendered <paramref name="html"/> at this document's component markers. <c>Html</c> is the marker-free HTML
    ///     (components dropped); <c>Segments</c> alternates HTML and component segments, or is <c>null</c> when there are no
    ///     components. All CR/LF after a marker are consumed. Markers with a different nonce are left alone.
    /// </summary>
    public static (string Html, IReadOnlyList<MarkdownSegment>? Segments) Split(MarkdownDocument document, string html)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(html);
        var nonce = ComponentExtension.NonceOf(document);
        var components = ComponentExtension.ComponentsOf(document);
        if (nonce is null || components is null)
        {
            return (html, null);
        }

        var marker = new Regex($@"<!--bevelmd:{Regex.Escape(nonce)}:(\d+)-->", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));
        var segments = new List<MarkdownSegment>();
        var plain = new System.Text.StringBuilder();
        var last = 0;
        foreach (Match m in marker.Matches(html))
        {
            if (!int.TryParse(m.Groups[1].Value, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var index) || index >= components.Count)
            {
                continue;
            }

            if (m.Index > last)
            {
                var piece = html[last..m.Index];
                segments.Add(new MarkdownSegment(Html: piece));
                plain.Append(piece);
            }

            segments.Add(components[index]);
            last = m.Index + m.Length;
            while (last < html.Length && html[last] is '\n' or '\r')
            {
                last++;
            }
        }

        if (segments.Count == 0)
        {
            return (html, null);
        }

        if (last < html.Length)
        {
            segments.Add(new MarkdownSegment(Html: html[last..]));
            plain.Append(html, last, html.Length - last);
        }

        return (plain.ToString(), segments);
    }
}
