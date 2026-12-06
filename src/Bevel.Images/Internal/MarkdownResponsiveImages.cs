using Microsoft.Extensions.Options;

namespace Bevel.Images.Internal;

/// <summary>
///     Bevel.Images side of core's internal <see cref="IBevelResponsiveImages" /> seam: prepares images found in Markdown.
///     Content problems never throw (unresolvable files, SVG, animated, too large, undecodable): they log their warning once
///     and return <c>null</c>, so the Markdown renderer keeps its normal <c>&lt;img&gt;</c>. A non-null result means every
///     URL in its srcset was already recorded under the scope's export run (or registered for dev serving).
/// </summary>
internal sealed class MarkdownResponsiveImages(IBevelImages images, IOptions<BevelImagesOptions> options)
    : IBevelResponsiveImages
{
    public async ValueTask<BevelResponsiveImage?> PrepareAsync(BevelResponsiveImageRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!options.Value.ProcessMarkdownImages) return null;

        var p = await images.PrepareAsync(
            new BevelImageRequest(request.Src) { Sizes = request.Sizes, OnUnresolved = BevelImageFailureMode.Warn, Markdown = true }, ct);
        if (p.SrcSet is not { } srcset || p.Width is not { } width || p.Height is not { } height) return null;
        return new BevelResponsiveImage(p.Src, width, height, srcset, p.Sizes);
    }

    public async ValueTask<string> RewriteMarkedHtmlAsync(string html, string? sizes, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(html);
        var o = options.Value;
        if (!o.ProcessMarkdownImages || !o.ProcessMarkedHtmlImages) return html;
        return await images.RewriteHtmlAsync(html, new BevelHtmlRewriteOptions { Sizes = sizes }, ct);
    }
}
