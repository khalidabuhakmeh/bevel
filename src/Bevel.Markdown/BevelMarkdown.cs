using Bevel.Markdown.Internal;
using System.Runtime.CompilerServices;
using Markdig;
using Markdig.Renderers;
using Markdig.Renderers.Html;
using Markdig.Renderers.Html.Inlines;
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
        var document = Prepare(markdown, assetBase);
        var html = document.ToHtml(Pipeline);
        return Track(new RenderedMarkdown(html, CollectHeadings(document)), markdown, assetBase);
    }

    /// <summary>
    ///     Like <see cref="Render"/>, but wraps eligible images in responsive markup using <paramref name="images"/>.
    ///     Output is identical to <see cref="Render"/> when <paramref name="images"/> is null, the document has no
    ///     candidate image, no image is processed, or the pipeline has no replaceable link renderer.
    /// </summary>
    internal async ValueTask<RenderedMarkdown> RenderAsync(
        string markdown, string? assetBase, IBevelResponsiveImages? images, string? sizes, CancellationToken ct)
    {
        var (result, _) = await RenderCoreAsync(markdown, assetBase, images, sizes, ct);
        return Track(result, markdown, assetBase);
    }

    /// <summary>True when <paramref name="rendered"/> is an untouched result this service produced.</summary>
    internal bool HasOrigin(RenderedMarkdown rendered) => _origins.TryGetValue(rendered, out _);

    /// <summary>
    ///     Re-renders a result this service produced, from its origin, with responsive images. Returns
    ///     <paramref name="rendered"/> itself when it has no origin or when no image was processed, so the output is then
    ///     exactly what the caller already holds.
    /// </summary>
    internal async ValueTask<RenderedMarkdown> ReRenderAsync(
        RenderedMarkdown rendered, IBevelResponsiveImages images, string? sizes, CancellationToken ct)
    {
        if (!_origins.TryGetValue(rendered, out var origin))
        {
            return rendered;
        }

        var (result, processed) = await RenderCoreAsync(origin.Source, origin.AssetBase, images, sizes, ct);
        return processed ? Track(result, origin.Source, origin.AssetBase) : rendered;
    }

    // Origins live in a weak table keyed by the result instance, so nothing is added to the public record and the
    // origin is collected with the result. A copy (with), a hand-built or replaced-service result has no entry.
    private readonly ConditionalWeakTable<RenderedMarkdown, RenderOrigin> _origins = new();

    private sealed record RenderOrigin(string Source, string? AssetBase);

    private RenderedMarkdown Track(RenderedMarkdown result, string? source, string? assetBase)
    {
        _origins.Add(result, new RenderOrigin(source ?? string.Empty, assetBase));
        return result;
    }

    private async ValueTask<(RenderedMarkdown Result, bool Processed)> RenderCoreAsync(
        string markdown, string? assetBase, IBevelResponsiveImages? images, string? sizes, CancellationToken ct)
    {
        var document = Prepare(markdown, assetBase);
        if (images is null)
        {
            return (Plain(document), false);
        }

        // Decide whether the renderer can be replaced BEFORE the service is called: a result the service has already
        // produced (and recorded variants for) must always reach the HTML.
        using var writer = new StringWriter { NewLine = "\n" };
        var renderer = new HtmlRenderer(writer);
        Pipeline.Setup(renderer);
        var index = renderer.ObjectRenderers.FindIndex(static r => r.GetType() == typeof(LinkInlineRenderer));
        if (index < 0)
        {
            return (Plain(document), false);
        }

        var original = (LinkInlineRenderer)renderer.ObjectRenderers[index];

        // RULE: responsive images apply only when the link renderer is Markdig's own and every TryWriters entry on it is
        // Markdig's built-in media-link writer (BuiltInMediaWriter: exact type, exact method, Markdig-only host providers). An unknown writer is never executed during the pre-pass (it could mutate
        // the inline or its own state and so change the output of an image that was never processed); the whole document
        // then stays plain, and the service is not called.
        if (original.TryWriters.Any(static t => !BuiltInMediaWriter.IsBuiltIn(t)))
        {
            return (Plain(document), false);
        }

        var candidates = document.Descendants<LinkInline>()
            .Where(static l => l.IsImage && l.GetDynamicUrl is null && MarkdownImageUrls.IsCandidate(l.Url))
            .ToList();
        if (candidates.Count > 0 && original.TryWriters.Count > 0)
        {
            // Images the media-link writer would take over (audio, video, known providers) keep that output and are never
            // offered to the service. The writer only reads Url/Title/IsImage and writes to the renderer it is given, so it
            // is asked on a scratch renderer and a throwaway inline carrying just those values: neither the rendered
            // document nor the real renderer can be touched.
            using var scratchWriter = new StringWriter();
            var scratch = new HtmlRenderer(scratchWriter);
            candidates = candidates
                .Where(l => !original.TryWriters.Any(t => t(scratch, new LinkInline(l.Url!, l.Title!) { IsImage = true })))
                .ToList();
        }

        if (candidates.Count == 0)
        {
            return (Plain(document), false);
        }

        // One call per distinct (URL, sizes), strictly sequential.
        var byUrl = new Dictionary<(string Url, string? Sizes), BevelResponsiveImage?>();
        var map = new Dictionary<LinkInline, BevelResponsiveImage>(ReferenceEqualityComparer.Instance);
        foreach (var link in candidates)
        {
            var url = link.Url!;
            // A per-image {sizes="..."} attribute wins over the component-level value.
            var effective = ResponsiveLinkInlineRenderer.AuthorSizes(link) ?? sizes;
            if (!byUrl.TryGetValue((url, effective), out var result))
            {
                ct.ThrowIfCancellationRequested();
                result = await images.PrepareAsync(new BevelResponsiveImageRequest(url, effective), ct);
                byUrl[(url, effective)] = result;
            }

            if (result is not null)
            {
                map[link] = result;
            }
        }

        if (map.Count == 0)
        {
            return (Plain(document), false);
        }

        var replacement = new ResponsiveLinkInlineRenderer(map) { Rel = original.Rel };
        foreach (var tryWriter in original.TryWriters)
        {
            replacement.TryWriters.Add(tryWriter);
        }

        renderer.ObjectRenderers[index] = replacement;
        renderer.Render(document);
        writer.Flush();
        return (new RenderedMarkdown(writer.ToString(), CollectHeadings(document)), true);
    }

    private RenderedMarkdown Plain(MarkdownDocument document) =>
        new(document.ToHtml(Pipeline), CollectHeadings(document));

    private MarkdownDocument Prepare(string? markdown, string? assetBase)
    {
        var document = Markdig.Markdown.Parse(markdown ?? string.Empty, Pipeline);
        if (!_options.AllowRawHtml)
        {
            UnsafeUrlGuard.Neutralize(document);
        }

        AssetBaseRewriter.Rewrite(document, assetBase);
        return document;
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
