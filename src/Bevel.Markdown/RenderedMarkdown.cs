namespace Bevel.Markdown;

/// <summary>HTML and headings produced from a single parse, so heading ids always match the HTML.</summary>
/// <param name="Html">The rendered HTML.</param>
/// <param name="Headings">Headings in document order.</param>
public sealed record RenderedMarkdown(string Html, IReadOnlyList<MarkdownHeading> Headings);
