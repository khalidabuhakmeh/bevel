using Bevel.Markdown.Internal;
using Markdig;
using Markdig.Renderers.Html;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;

namespace Bevel.Markdown;

internal sealed class BevelMarkdown : IBevelMarkdown
{
    private readonly BevelMarkdownOptions _options;
    private readonly ParseCache _cache;

    public BevelMarkdown(BevelMarkdownOptions options)
    {
        _options = options;
        Pipeline = options.BuildPipeline();
        _cache = new ParseCache(Pipeline);
    }

    public MarkdownPipeline Pipeline { get; }

    internal ParseCache Cache => _cache;

    // Render parses fresh: rewriting and rendering can mutate the AST, and the cache must stay read-only and HTML-free.
    public RenderedMarkdown Render(string markdown, string? assetBase = null)
    {
        var document = Markdig.Markdown.Parse(markdown ?? string.Empty, Pipeline);
        if (!_options.AllowRawHtml)
        {
            UnsafeUrlGuard.Neutralize(document);
        }

        AssetBaseRewriter.Rewrite(document, assetBase);
        var html = document.ToHtml(Pipeline);
        return new RenderedMarkdown(html, CollectHeadings(document));
    }

    public string PlainText(string markdown) => PlainTextWalker.Text(Parse(markdown));

    public int WordCount(string markdown)
    {
        var text = PlainText(markdown);
        return text.Length == 0 ? 0 : text.Split(' ').Length;
    }

    public int ReadingMinutes(string markdown) => ReadingMinutes(WordCount(markdown));

    public int ReadingMinutes(int wordCount) =>
        Math.Max(1, (int)Math.Ceiling(Math.Max(0, wordCount) / (double)_options.WordsPerMinute));

    public IReadOnlyList<MarkdownHeading> Headings(string markdown) => CollectHeadings(Parse(markdown));

    public string Excerpt(string markdown) => Excerpt(markdown, null);

    public string Excerpt(string markdown, int? maxLength)
    {
        if (maxLength is <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(maxLength), "Must be greater than zero.");
        }

        var document = Parse(markdown);
        string text;
        var marker = string.IsNullOrWhiteSpace(_options.ExcerptMarker) ? null : _options.ExcerptMarker.Trim();
        var before = PlainTextWalker.Text(document, marker, out var found);
        if (found)
        {
            text = before;
        }
        else
        {
            var first = document.Descendants<ParagraphBlock>().FirstOrDefault();
            text = first is null ? string.Empty : PlainTextWalker.Inlines(first.Inline);
        }

        return Truncate(text, maxLength ?? _options.ExcerptMaxLength);
    }

    public string? FirstImage(string markdown) =>
        Parse(markdown).Descendants<LinkInline>()
            .FirstOrDefault(l => l.IsImage && (_options.AllowRawHtml || !UnsafeUrlGuard.IsUnsafe(l.Url, true)))?.Url;

    private MarkdownDocument Parse(string? markdown) => _cache.Get(markdown ?? string.Empty);

    private static List<MarkdownHeading> CollectHeadings(MarkdownDocument document) =>
        document.Descendants<HeadingBlock>()
            .Select(static h => new MarkdownHeading(h.Level, PlainTextWalker.Inlines(h.Inline), h.TryGetAttributes()?.Id ?? string.Empty))
            .ToList();

    private static string Truncate(string text, int? max)
    {
        if (max is not { } limit || text.Length <= limit)
        {
            return text;
        }

        var cut = limit;
        if (!char.IsWhiteSpace(text[cut]))
        {
            var space = text.LastIndexOf(' ', cut - 1, cut);
            if (space > 0)
            {
                cut = space;
            }
        }

        return text[..cut].TrimEnd() + "…";
    }
}
