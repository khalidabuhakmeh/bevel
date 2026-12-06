using Microsoft.Extensions.Logging;

namespace Bevel.Images.Internal;

/// <summary>Scoped <see cref="IBevelImages" /> over <see cref="ResponsiveImagePreparer" />: the single entry point for components, Markdown and site code.</summary>
internal sealed class BevelImagesService(ResponsiveImagePreparer preparer, ILoggerFactory loggerFactory) : IBevelImages
{
    public async ValueTask<BevelPreparedImage> PrepareAsync(BevelImageRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(request.Src);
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
            request.OnUnresolved == BevelImageFailureMode.Throw ? UnresolvedPolicy.ThrowOnExport : UnresolvedPolicy.Warn,
            request.Avif, request.AvifQuality), ct).ConfigureAwait(false);
        var optimized = p.Variants.Count > 0;
        return new BevelPreparedImage(p.FallbackSrc, p.Width, p.Height, optimized ? p.SrcSet : null, p.Sizes,
            optimized ? "image/webp" : null, null)
        {
            Variants = [.. p.Variants.Select(static v => new BevelImageVariant(v.Url, v.Width))],
            AvifSrcSet = p.AvifVariants.Count > 0 ? p.AvifSrcSet : null,
            AvifVariants = [.. p.AvifVariants.Select(static v => new BevelImageVariant(v.Url, v.Width))],
        };
    }
}
