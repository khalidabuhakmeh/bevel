namespace Bevel.Markdown;

/// <summary>HTML and headings produced from a single parse, so heading ids always match the HTML.</summary>
/// <param name="Html">The rendered HTML.</param>
/// <param name="Headings">Headings in document order.</param>
public sealed record RenderedMarkdown(string Html, IReadOnlyList<MarkdownHeading> Headings)
{
    /// <summary>
    ///     Preview: shape may change before 1.0. HTML and component segments in order; <c>null</c> when the Markdown
    ///     has no component tags.
    /// </summary>
    public IReadOnlyList<MarkdownSegment>? Segments { get; init; }
}
