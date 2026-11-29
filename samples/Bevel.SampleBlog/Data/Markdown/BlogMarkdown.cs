using Markdig;
using Markdig.Extensions.AutoIdentifiers;
using Markdig.Renderers.Html;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;

namespace Bevel.SampleBlog.Data;

public sealed record MarkdownHeading(int Level, string Text, string Id);

/// <summary>Everything the sample derives from one Markdown body: HTML, headings for the TOC, and word count.</summary>
public sealed record RenderedMarkdown(string Html, IReadOnlyList<MarkdownHeading> Headings, int WordCount);

/// <summary>
///     Sample-owned Markdown rendering. Bevel only hands over <c>RawMarkdown</c>; this service parses it with
///     Markdig, so the TOC ids always match the ids in the rendered HTML.
/// </summary>
public interface IBlogMarkdown
{
    RenderedMarkdown Render(string markdown);

    /// <summary>Word count only: parses the Markdown, renders no HTML and caches nothing (for build-time use).</summary>
    int CountWords(string markdown);
}

internal sealed class BlogMarkdown : IBlogMarkdown
{
    #region pipeline
    private static readonly MarkdownPipeline Pipeline = new MarkdownPipelineBuilder()
        .UseAdvancedExtensions()
        .UseAutoIdentifiers(AutoIdentifierOptions.GitHub)
        .Build();
    #endregion pipeline

    // No cache: the Markdown component renders a body once and shares the result with its table of contents, and the build-time
    // processor only counts words. Caching by the whole Markdown text would keep every rendered post in memory.
    public RenderedMarkdown Render(string markdown)
    {
        var document = Markdown.Parse(markdown ?? string.Empty, Pipeline);
        var html = document.ToHtml(Pipeline);
        var headings = document.Descendants<HeadingBlock>()
            .Select(static h => new MarkdownHeading(h.Level, Text(h.Inline), h.TryGetAttributes()?.Id ?? string.Empty))
            .ToList();
        return new RenderedMarkdown(html, headings, CountWords(document));
    }

    // Same pipeline and same counting as Render, so the numbers match.
    public int CountWords(string markdown)
    {
        return CountWords(Markdown.Parse(markdown ?? string.Empty, Pipeline));
    }

    private static int CountWords(MarkdownDocument document)
    {
        return document.Descendants<LeafBlock>()
            .Where(static b => b.Inline is not null)
            .Sum(static b =>
                Text(b.Inline).Split([' ', '\t', '\n', '\r'], StringSplitOptions.RemoveEmptyEntries).Length);
    }

    private static string Text(ContainerInline? container)
    {
        return container is null
            ? string.Empty
            : string.Concat(container.FindDescendants<LiteralInline>().Select(static l => l.Content.ToString())).Trim();
    }
}
