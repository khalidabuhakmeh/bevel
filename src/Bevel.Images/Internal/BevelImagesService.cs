using Microsoft.Extensions.Logging;

namespace Bevel.Images.Internal;

/// <summary>Scoped <see cref="IBevelImages" /> over <see cref="ResponsiveImagePreparer" />: the single entry point for components, Markdown and site code.</summary>
internal sealed class BevelImagesService(ResponsiveImagePreparer preparer, BevelExportState export, ILoggerFactory loggerFactory) : IBevelImages
{
    public async ValueTask<BevelPreparedImage> PrepareAsync(BevelImageRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(request.Src);
        // The same rule the preparer enforces, stated for the public surface: recording into "no run" would lose the variants.
        if (export is { Active: true, Run: null })
            throw new InvalidOperationException(
                "IBevelImages was used in an export scope that has no export run. Resolve IBevelImages from the render or request scope " +
                "(inject it into a component or resolve it from a scope), not from a singleton or the root provider.");

        var light = await PrepareOneAsync(request, request.Src, cancellationToken).ConfigureAwait(false);
        if (string.IsNullOrWhiteSpace(request.DarkSrc)) return light;
        var dark = await PrepareOneAsync(request, request.DarkSrc, cancellationToken).ConfigureAwait(false);
        return light with { Dark = dark };
    }

    public ValueTask<string> RewriteHtmlAsync(string html, BevelHtmlRewriteOptions? options = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(html);
        return MarkedImageRewriter.RewriteAsync(this, loggerFactory.CreateLogger<BevelImage>(), html, options ?? new BevelHtmlRewriteOptions(),
            cancellationToken);
    }

    private async ValueTask<BevelPreparedImage> PrepareOneAsync(BevelImageRequest request, string src, CancellationToken ct)
    {
        var p = await preparer.PrepareAsync(new PrepareRequest(src, request.Widths, request.Quality, request.Lossless, request.Sizes,
            request.Markdown,
            request.OnUnresolved == BevelImageFailureMode.Throw ? UnresolvedPolicy.ThrowOnExport : UnresolvedPolicy.Warn), ct).ConfigureAwait(false);
        var optimized = p.Variants.Count > 0;
        return new BevelPreparedImage(p.FallbackSrc, p.Width, p.Height, optimized ? p.SrcSet : null, p.Sizes,
            optimized ? "image/webp" : null, null)
        {
            Variants = [.. p.Variants.Select(static v => new BevelImageVariant(v.Url, v.Width))],
        };
    }
}
