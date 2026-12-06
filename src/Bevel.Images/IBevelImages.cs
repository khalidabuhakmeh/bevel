namespace Bevel.Images;

/// <summary>
///     Prepares responsive image variants for any code that renders markup. Registered by <c>AddBevelImages</c> as a
///     <b>scoped</b> service: variants are recorded for the export run of the current render scope (or registered for development
///     serving), so resolve it per render or per request, never capture it in a singleton. Using it outside such a scope throws
///     <see cref="InvalidOperationException" />.
/// </summary>
/// <remarks>
///     A returned <see cref="BevelPreparedImage.SrcSet" /> must be emitted verbatim: its files are recorded for this export and
///     nothing else is. Content problems (a missing file, SVG, animated, too large, undecodable) never throw under
///     <see cref="BevelImageFailureMode.Warn" />; they log a diagnostic and return the image unoptimized.
/// </remarks>
public interface IBevelImages
{
    /// <summary>Prepares one image (and its optional dark pair).</summary>
    ValueTask<BevelPreparedImage> PrepareAsync(BevelImageRequest request, CancellationToken cancellationToken = default);

    /// <summary>
    ///     Rewrites <c>&lt;img data-bevel-image&gt;</c> tags in <paramref name="html" /> into optimized markup. Not implemented yet.
    /// </summary>
    ValueTask<string> RewriteHtmlAsync(string html, BevelHtmlRewriteOptions? options = null, CancellationToken cancellationToken = default);
}
