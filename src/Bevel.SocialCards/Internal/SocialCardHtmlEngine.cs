using Meziantou.Framework.WebPlatform;
using Meziantou.Framework.WebPlatform.Dom;
using Meziantou.Framework.WebPlatform.Imaging;

namespace Bevel.SocialCards.Internal;

internal sealed class SocialCardRenderException(string message, Exception? inner = null) : Exception(message, inner);

/// <summary>
/// Renders an HTML document to PNG. Singleton, safe for concurrent use; concurrency is capped by a semaphore.
/// A new <see cref="ImagingRenderingBackend"/> and <see cref="BrowsingContext"/> are created per render
/// (a shared backend retains memory; see .weave/research/og-engine-findings.md).
/// </summary>
internal sealed class SocialCardHtmlEngine
{
    private readonly SemaphoreSlim _gate;

    public SocialCardHtmlEngine(int? maxParallelism = null)
    {
        var n = maxParallelism ?? DefaultMaxParallelism;
        if (n < 1) throw new ArgumentOutOfRangeException(nameof(maxParallelism), "MaxParallelism must be at least 1.");
        MaxParallelism = n;
        _gate = new SemaphoreSlim(n, n);
    }

    public static int DefaultMaxParallelism => Math.Min(4, Environment.ProcessorCount);

    public int MaxParallelism { get; }

    public async ValueTask<SocialCardRenderOutput> RenderAsync(string html, ISocialCardAssetSource assets, SocialCardViewport viewport, CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var loader = new RecordingDocumentLoader(html, assets);
            using var context = new BrowsingContext(new BrowsingContextOptions
            {
                Viewport = new ViewportOptions { Width = viewport.Width, Height = viewport.Height, DevicePixelRatio = viewport.DevicePixelRatio },
                DocumentLoader = loader,
                RenderingBackend = new ImagingRenderingBackend(),
            });

            byte[] png;
            IReadOnlyList<string> cssWarnings;
            try
            {
                context.Navigate(RecordingDocumentLoader.DocumentUrl, _ => new DocumentResource(System.Text.Encoding.UTF8.GetBytes(html))
                {
                    Headers = [new KeyValuePair<string, string>("Content-Type", "text/html; charset=utf-8")],
                });
                await context.EventLoop.RunUntilIdleAsync().ConfigureAwait(false);
                cssWarnings = CssDropDetector.Detect(context.Document!);
                png = context.TakeScreenshotAsPng();
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                throw new SocialCardRenderException("The HTML engine failed to render the card: " + ex.Message, ex);
            }

            var served = loader.Served;
            var hits = served.Where(s => s.Sha256 is not null).DistinctBy(s => s.Url).OrderBy(s => s.Url, StringComparer.Ordinal).ToArray();
            var misses = served.Where(s => s.Sha256 is null).Select(s => s.Url).Distinct().Order(StringComparer.Ordinal).ToArray();
            return new SocialCardRenderOutput(png, hits, misses, cssWarnings);
        }
        finally
        {
            _gate.Release();
        }
    }
}
