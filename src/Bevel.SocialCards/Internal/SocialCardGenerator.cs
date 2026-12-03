using System.Collections.Concurrent;
using System.Diagnostics;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Bevel.SocialCards.Internal;

/// <summary>resolve → (HTML build | custom renderer key) → cache → engine/renderer → PNG. Used by every mapped route.</summary>
internal sealed class SocialCardGenerator(
    IOptions<BevelSocialCardOptions> options,
    ISocialCardRenderer renderer,
    SocialCardCache cache,
    ILogger<SocialCardGenerator> logger)
{
    private readonly GlyphCoverage _glyphs = new();
    private readonly ConcurrentDictionary<string, byte> _glyphWarned = new(StringComparer.Ordinal);

    private static readonly InMemorySocialCardAssetSource NoAssets = new();

    private readonly ConcurrentDictionary<string, Lazy<Task<SocialCardCacheResult>>> _inFlight = new(StringComparer.Ordinal);
    private long _generated;
    private long _skipped;
    private long _firstStart;

    /// <summary>Returns the counts since the last call and resets them (used by the export summary).</summary>
    public (long Generated, long Skipped, TimeSpan Elapsed) TakeCounts()
    {
        var start = Interlocked.Exchange(ref _firstStart, 0);
        var elapsed = start == 0 ? TimeSpan.Zero : Stopwatch.GetElapsedTime(start);
        return (Interlocked.Exchange(ref _generated, 0), Interlocked.Exchange(ref _skipped, 0), elapsed);
    }

    /// <summary>One render per pre-key at a time: concurrent requests for the same card share the result.</summary>
    private async Task<SocialCardCacheResult> CoalesceAsync(string preKey, Func<CancellationToken, Task<SocialCardCacheResult>> work, CancellationToken cancellationToken)
    {
        var created = new Lazy<Task<SocialCardCacheResult>>(async () =>
        {
            try
            {
                // Shared work must not die with the first caller's request; waiters observe their own token.
                return await work(CancellationToken.None).ConfigureAwait(false);
            }
            finally
            {
                _inFlight.TryRemove(preKey, out Lazy<Task<SocialCardCacheResult>>? _);
            }
        });
        var lazy = _inFlight.GetOrAdd(preKey, created);
        var owner = ReferenceEquals(lazy, created);
        var result = await lazy.Value.WaitAsync(cancellationToken).ConfigureAwait(false);
        // Callers that joined an in-flight render got the finished image without rendering: they count as skipped.
        return owner ? result : result with { Hit = true };
    }

    private SocialCardRenderOutput Warn(string routePath, SocialCardRenderOutput output)
    {
        foreach (var m in output.Misses)
        {
            logger.LogWarning(Diagnostics.EventFor(Diagnostics.AssetNotFound), "{Message}", Diagnostics.AssetNotFoundMessage(routePath, m));
        }

        foreach (var a in output.ServedAssets)
        {
            if (a.Sha256 is null) logger.LogWarning(Diagnostics.EventFor(Diagnostics.AssetNotFound), "{Message}", Diagnostics.AssetNotFoundMessage(routePath, a.Url));
        }

        foreach (var w in output.CssWarnings ?? [])
        {
            logger.LogWarning(Diagnostics.EventFor(Diagnostics.StylesheetIgnored), "{Message}", Diagnostics.StylesheetIgnoredMessage(routePath, w));
        }

        return output;
    }

    /// <summary>
    ///     BEVEL104. Runs on every export (before the cache lookup) so a warm cache neither hides the problem nor lets
    ///     <c>FailOnMissingGlyphs</c> pass; the warning itself is logged once per route and document per process.
    /// </summary>
    private async Task CheckGlyphsAsync(string routePath, string preKey, string doc, ISocialCardAssetSource assets, bool fail, CancellationToken cancellationToken)
    {
        var missing = await _glyphs.FindMissingAsync(doc, assets, cancellationToken).ConfigureAwait(false);
        if (missing.Count == 0) return;
        var shown = missing.Take(10).ToArray();
        var more = missing.Count > shown.Length ? $" (+{missing.Count - shown.Length} more)" : "";
        var text = Diagnostics.MissingGlyphsText(routePath, shown).Replace(". They render", more + ". They render", StringComparison.Ordinal);
        if (fail) throw new BevelSocialCardException(Diagnostics.MissingGlyphs, text);
        if (_glyphWarned.TryAdd(routePath + "\0" + preKey, 0))
        {
            logger.LogWarning(Diagnostics.EventFor(Diagnostics.MissingGlyphs), "{Message}", Diagnostics.FormatAs("warning", Diagnostics.MissingGlyphs, text));
        }
    }

    public async Task<byte[]> GenerateAsync(string routePath, SocialCardData data, SocialCardMappingConfig? mapping, IServiceProvider services, CancellationToken cancellationToken)
    {
        var o = options.Value;
        var resolved = SocialCardResolver.Resolve(routePath, data, mapping, o);
        var request = new SocialCardRequest(routePath, resolved.Card, resolved.Snapshot, services);
        var viewport = new SocialCardViewport(o.Width, o.Height);
        var version = SocialCardCacheKey.CurrentVersion();
        var template = resolved.Snapshot.TemplateType?.FullName;
        var sw = Stopwatch.StartNew();
        Interlocked.CompareExchange(ref _firstStart, Stopwatch.GetTimestamp(), 0);
        try
        {
            SocialCardCacheResult result;
            if (renderer is HtmlSocialCardRenderer html)
            {
                var doc = await html.BuildHtmlAsync(request, cancellationToken).ConfigureAwait(false);
                var pre = SocialCardCacheKey.PreKey(doc, version, viewport, typeof(HtmlSocialCardRenderer).FullName!, template, resolved.Snapshot.Style);
                await CheckGlyphsAsync(routePath, pre, doc, html.Assets.Source, o.FailOnMissingGlyphs, cancellationToken).ConfigureAwait(false);
                result = await CoalesceAsync(pre, ct => cache.GetOrRenderAsync(pre, html.Assets.Source,
                    async c => Warn(routePath, await html.RenderHtmlAsync(doc, viewport, c).ConfigureAwait(false)), ct).AsTask(), cancellationToken).ConfigureAwait(false);
            }
            else
            {
                var parts = await renderer.GetCacheKeyAsync(request, cancellationToken).ConfigureAwait(false);
                if (parts is null)
                {
                    result = new SocialCardCacheResult((await renderer.RenderAsync(request, cancellationToken).ConfigureAwait(false)).Png.ToArray(), false);
                }
                else
                {
                    var pre = SocialCardCacheKey.PreKey("", version, viewport, renderer.GetType().FullName!, template, resolved.Snapshot.Style, parts);
                    result = await CoalesceAsync(pre, ct => cache.GetOrRenderAsync(pre, NoAssets, async c =>
                    {
                        var r = await renderer.RenderAsync(request, c).ConfigureAwait(false);
                        return new SocialCardRenderOutput(r.Png.ToArray(), [], []);
                    }, ct).AsTask(), cancellationToken).ConfigureAwait(false);
                }
            }

            if (result.Hit)
            {
                Interlocked.Increment(ref _skipped);
                logger.LogDebug(Diagnostics.SkippedEvent, "Social card {Route} skipped (cache)", routePath);
            }
            else
            {
                Interlocked.Increment(ref _generated);
                logger.LogDebug(Diagnostics.GeneratedEvent, "Social card {Route} generated ({Elapsed} ms)", routePath, sw.ElapsedMilliseconds);
            }

            return result.Png;
        }
        catch (Exception ex) when (ex is not (BevelSocialCardException or OperationCanceledException))
        {
            var failure = new BevelSocialCardException(Diagnostics.RenderFailure, $"Rendering '{routePath}' failed: {ex.Message}", ex);
            logger.LogError(Diagnostics.EventFor(Diagnostics.RenderFailure), ex, "{Message}", failure.Message);
            throw failure;
        }
    }
}
