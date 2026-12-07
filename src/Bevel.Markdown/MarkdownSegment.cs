namespace Bevel.Markdown;

/// <summary>
///     A string name/value parameter of a component tag. Preview: shape may change before 1.0.
/// </summary>
/// <param name="Name">The attribute name as written.</param>
/// <param name="Value">The HTML-decoded attribute value.</param>
public sealed record MarkdownSegmentParameter(string Name, string Value);

/// <summary>
///     One piece of rendered Markdown: either HTML, or a component to bind at render time. String-only, so it can be
///     stored in a snapshot. Preview: shape may change before 1.0.
/// </summary>
/// <param name="Html">HTML for a plain segment; <c>null</c> for a component segment.</param>
/// <param name="Component">Component tag name for a component segment; <c>null</c> for HTML.</param>
/// <param name="Parameters">Parameters of a component segment.</param>
/// <param name="Line">1-based line of the tag in the Markdown body (0 when unknown).</param>
public sealed record MarkdownSegment(
    string? Html = null,
    string? Component = null,
    IReadOnlyList<MarkdownSegmentParameter>? Parameters = null,
    int Line = 0);
