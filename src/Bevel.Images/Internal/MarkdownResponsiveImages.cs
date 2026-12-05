using Microsoft.Extensions.Options;

namespace Bevel.Images.Internal;

/// <summary>
///     Bevel.Images side of core's internal <see cref="IBevelResponsiveImages" /> seam: prepares images found in Markdown.
///     Content problems never throw (unresolvable files, SVG, animated, too large, undecodable): they log their warning once
///     and return <c>null</c>, so the Markdown renderer keeps its normal <c>&lt;img&gt;</c>. A non-null result means every
///     URL in its srcset was already recorded under the scope's export run (or registered for dev serving).
/// </summary>
internal sealed class MarkdownResponsiveImages(ResponsiveImagePreparer preparer, IOptions<BevelImagesOptions> options)
    : IBevelResponsiveImages
{
    public async ValueTask<BevelResponsiveImage?> PrepareAsync(BevelResponsiveImageRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!options.Value.ProcessMarkdownImages) return null;

        var p = await preparer.PrepareAsync(
            new PrepareRequest(request.Src, SizesOverride: request.Sizes, Markdown: true, Unresolved: UnresolvedPolicy.Warn), ct);
        if (p.Variants.Count == 0 || p.Width is not { } width || p.Height is not { } height) return null;
        return new BevelResponsiveImage(p.FallbackSrc, width, height, p.SrcSet, p.Sizes);
    }
}
