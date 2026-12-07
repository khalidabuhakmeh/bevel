using Bevel.Markdown.Internal;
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

    // The registry is the DI singleton (shared with MarkdownComponentSlot); it is lazy, so a host without components pays
    // one empty scan when the pipeline is built (Auto) and none at all in Always mode.
    public BevelMarkdown(BevelMarkdownOptions options, ComponentRegistry? registry = null)
    {
        _options = options;
        Registry = registry ?? new ComponentRegistry(options);
        Pipeline = options.BuildPipeline(Registry);
        _cache = new ParseCache(Pipeline);
    }

    public MarkdownPipeline Pipeline { get; }

    internal ComponentRegistry Registry { get; }

    internal ParseCache Cache => _cache;

    // Render parses fresh: rewriting and rendering can mutate the AST, and the cache must stay read-only and HTML-free.
    public RenderedMarkdown Render(string markdown, string? assetBase = null)
    {
        var document = Prepare(markdown, assetBase, null, 0);
        var html = document.ToHtml(Pipeline);
        return Finish(document, new RenderedMarkdown(html, CollectHeadings(document)), html);
    }

    // Split runs last (after any image rewrite) so markers survive the rewrite.
    private static RenderedMarkdown Finish(MarkdownDocument document, RenderedMarkdown result, string html)
    {
        var (clean, segments) = MarkdownComponents.Split(document, html);
        return segments is null ? result : result with { Html = clean, Segments = segments };
    }

    /// <summary>
    ///     Like <see cref="Render"/>, but also wraps eligible Markdown images and marked <c>&lt;img data-bevel-image&gt;</c>
    ///     tags in responsive markup using <paramref name="images"/>. Output is identical to <see cref="Render"/> when
    ///     <paramref name="images"/> is null and nothing is processed.
    /// </summary>
    internal async ValueTask<RenderedMarkdown> RenderAsync(
        string markdown, string? assetBase, IBevelResponsiveImages? images, string? sizes, CancellationToken ct,
        string? sourceName = null, int lineOffset = 0)
    {
        var (result, document) = await RenderCoreAsync(markdown, assetBase, images, sizes, sourceName, lineOffset, ct);
        var html = result.Html;
        if (images is not null && html.Contains("data-bevel-image", StringComparison.Ordinal))
        {
            // The marker pass runs on the final HTML, after the ![]() pass; headings come from the AST and are unaffected.
            html = await images.RewriteMarkedHtmlAsync(html, sizes, ct);
        }

        return Finish(document, ReferenceEquals(html, result.Html) ? result : result with { Html = html }, html);
    }

    private async ValueTask<(RenderedMarkdown Result, MarkdownDocument Document)> RenderCoreAsync(
        string markdown, string? assetBase, IBevelResponsiveImages? images, string? sizes,
        string? sourceName, int lineOffset, CancellationToken ct)
    {
        var document = Prepare(markdown, assetBase, sourceName, lineOffset);
        if (images is null)
        {
            return (Plain(document), document);
        }

        // Decide whether the renderer can be replaced BEFORE the service is called: a result the service has already
        // produced (and recorded variants for) must always reach the HTML.
        using var writer = new StringWriter { NewLine = "\n" };
        var renderer = new HtmlRenderer(writer);
        Pipeline.Setup(renderer);
        var index = renderer.ObjectRenderers.FindIndex(static r => r.GetType() == typeof(LinkInlineRenderer));
        if (index < 0)
        {
            return (Plain(document), document);
        }

        var original = (LinkInlineRenderer)renderer.ObjectRenderers[index];

        // RULE: responsive images apply only when the link renderer is Markdig's own and every TryWriters entry on it is
        // Markdig's built-in media-link writer (BuiltInMediaWriter: exact type, exact method, Markdig-only host providers). An unknown writer is never executed during the pre-pass (it could mutate
        // the inline or its own state and so change the output of an image that was never processed); the whole document
        // then stays plain, and the service is not called.
        if (original.TryWriters.Any(static t => !BuiltInMediaWriter.IsBuiltIn(t)))
        {
            return (Plain(document), document);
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
            return (Plain(document), document);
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
            return (Plain(document), document);
        }

        var replacement = new ResponsiveLinkInlineRenderer(map) { Rel = original.Rel };
        foreach (var tryWriter in original.TryWriters)
        {
            replacement.TryWriters.Add(tryWriter);
        }

        renderer.ObjectRenderers[index] = replacement;
        renderer.Render(document);
        writer.Flush();
        return (new RenderedMarkdown(writer.ToString(), CollectHeadings(document)), document);
    }

    private RenderedMarkdown Plain(MarkdownDocument document) =>
        new(document.ToHtml(Pipeline), CollectHeadings(document));

    private MarkdownDocument Prepare(string? markdown, string? assetBase, string? sourceName, int lineOffset)
    {
        var document = Markdig.Markdown.Parse(markdown ?? string.Empty, Pipeline);
        ValidateComponents(document, sourceName, lineOffset);
        if (!_options.AllowRawHtml)
        {
            UnsafeUrlGuard.Neutralize(document);
        }

        AssetBaseRewriter.Rewrite(document, assetBase);
        return document;
    }

    // Parse problems first (document order), then, with a non-empty registry, binding. Formatted here, never cached.
    private void ValidateComponents(MarkdownDocument document, string? sourceName, int lineOffset)
    {
        var problems = ComponentExtension.ProblemsOf(document);
        if (problems.Count > 0)
        {
            throw Fail(problems[0].Id, problems[0].Message, sourceName, problems[0].Line + lineOffset);
        }

        if (ComponentExtension.ComponentsOf(document) is not { } segments || Registry.Names.Count == 0)
        {
            return;
        }

        foreach (var segment in segments)
        {
            var bound = ComponentBinder.Bind(Registry, segment);
            if (bound.Problems.Count > 0)
            {
                throw Fail(bound.Problems[0].Id, bound.Problems[0].Message, sourceName, segment.Line + lineOffset);
            }
        }
    }

    private static BevelMarkdownException Fail(string id, string message, string? sourceName, int line) =>
        new(id, Diagnostics.Format(id, message, sourceName, line)) { SourceName = string.IsNullOrEmpty(sourceName) ? null : sourceName, Line = line };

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
