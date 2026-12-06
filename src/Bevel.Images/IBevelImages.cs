namespace Bevel.Images;

/// <summary>
///     Prepares responsive image variants for any code that renders markup. Registered by <c>AddBevelImages</c> as a
///     <b>scoped</b> service; resolve it per render or per request, never capture it in a singleton.
///     <para>
///         <b>Scope contract.</b> (1) In an export render scope the variants are recorded for that export run. (2) While a static export is
///         running, a scope that is neither part of the run nor the request scope of a live HTTP request (the root provider, a singleton,
///         an unrelated or captured scope) throws <see cref="InvalidOperationException" />: its variants would never be exported. A live
///         request scope registers development variants, as in dev serving. The scope an <c>IBevelExportFileContributor</c> runs in also
///         throws: it runs after pages render, so prepare images in the page or component instead. (3) With no export running (development
///         serving, unit tests) variants are registered for the development middleware to serve; nothing is recorded for export.
///     </para>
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
    ///     Rewrites <c>&lt;img data-bevel-image&gt;</c> tags (see <see cref="BevelImageMarkers" />) in <paramref name="html" /> into optimized
    ///     markup. Only marked tags are touched; every other byte is copied verbatim, and the same string instance is returned when there is
    ///     no marker. Content inside comments, <c>script</c>, <c>style</c>, <c>pre</c>, <c>code</c> and <c>textarea</c> is never rewritten.
    ///     Marked tags are processed one by one in document order. External, <c>data:</c> and protocol-relative sources keep their
    ///     <c>src</c> and only lose the <c>data-bevel-*</c> attributes. Same-site sources that cannot be resolved log BEVEL131 and keep
    ///     their tag; a malformed marker (no <c>src</c>, bad <c>data-bevel-widths</c> or <c>data-bevel-theme</c>) logs BEVEL136 and is kept
    ///     exactly as authored. This method never throws for content problems; cancellation propagates.
    /// </summary>
    /// <param name="html">The HTML to rewrite.</param>
    /// <param name="options">Defaults for markers that do not set their own <c>sizes</c> or theme.</param>
    /// <param name="cancellationToken">Cancellation.</param>
    ValueTask<string> RewriteHtmlAsync(string html, BevelHtmlRewriteOptions? options = null, CancellationToken cancellationToken = default);
}
