using Markdig;

namespace Bevel.Markdown;

/// <summary>
///     Markdown rendering and data-point helpers, all using the pipeline configured through
///     <c>AddBevelMarkdown</c>. Inject it into your own processors:
///     <c>public sealed class MyExcerpt(IBevelMarkdown markdown) : IProcessor&lt;string, string&gt;</c>.
///     Null input is treated as empty.
/// </summary>
public interface IBevelMarkdown
{
    /// <summary>The configured Markdig pipeline.</summary>
    MarkdownPipeline Pipeline { get; }

    /// <summary>
    ///     Renders HTML and collects headings from a single parse. When <paramref name="assetBase"/> is given,
    ///     relative image and link URLs are prefixed with it. This is synchronous and <b>never optimizes images</b>:
    ///     <c>![]()</c> stays a plain <c>&lt;img&gt;</c> and <c>data-bevel-image</c> markers are left as written. Use it
    ///     where there is no render scope (prebuild processors, excerpts, plain text). For the HTML a page shows, use
    ///     <see cref="IBevelMarkdownRenderer.RenderAsync"/>.
    /// </summary>
    RenderedMarkdown Render(string markdown, string? assetBase = null);

    /// <summary>Plain text: HTML skipped, image alt text dropped, whitespace collapsed. Code is included.</summary>
    string PlainText(string markdown);

    /// <summary>Number of whitespace-separated words in <see cref="PlainText"/>.</summary>
    int WordCount(string markdown);

    /// <summary><c>max(1, ceil(words / WordsPerMinute))</c>.</summary>
    int ReadingMinutes(string markdown);

    /// <summary>Reading minutes for an already computed word count.</summary>
    int ReadingMinutes(int wordCount);

    /// <summary>Headings in document order with the ids the rendered HTML uses.</summary>
    IReadOnlyList<MarkdownHeading> Headings(string markdown);

    /// <summary>
    ///     Plain text before the excerpt marker, else the first paragraph. Limited to the configured
    ///     <c>ExcerptMaxLength</c>, if any.
    /// </summary>
    string Excerpt(string markdown);

    /// <summary>
    ///     As <see cref="Excerpt(string)"/> with an explicit limit. Longer text is cut on a word boundary and
    ///     ends with <c>…</c>, which is not counted toward the limit.
    /// </summary>
    string Excerpt(string markdown, int? maxLength);

    /// <summary>URL of the first image, as written in the Markdown, or <c>null</c>.</summary>
    string? FirstImage(string markdown);
}
