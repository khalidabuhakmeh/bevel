namespace Bevel;

/// <summary>
///     Internal seam between a package that renders images found in content (Bevel.Markdown) and a package that
///     produces responsive variants for them (Bevel.Images). Neither package references the other; both see this
///     interface through <c>InternalsVisibleTo</c>. It is internal on purpose, so it can still change.
/// </summary>
/// <remarks>
///     <para>Implementations are registered <b>scoped</b>: they need the export state of the render scope.</para>
///     <para>
///         Implementations never throw for a content problem (a missing file, an external URL, an image that cannot
///         be decoded). They return <c>null</c>, which means "leave the image alone", and log a warning where one is
///         due. Cancellation still propagates.
///     </para>
///     <para>
///         A non-null result means the variants were already recorded for the running export, or registered for
///         development serving. The caller must emit <see cref="BevelResponsiveImage.SrcSet" /> exactly as given,
///         so the HTML and the written files always agree.
///     </para>
///     <para>Implementations are safe to call from several render scopes at the same time.</para>
/// </remarks>
internal interface IBevelResponsiveImages
{
    /// <summary>Prepares the variants of one image. <c>null</c>: not processed, the caller emits its normal <c>&lt;img&gt;</c> unchanged.</summary>
    ValueTask<BevelResponsiveImage?> PrepareAsync(BevelResponsiveImageRequest request, CancellationToken ct);

    /// <summary>
    ///     Rewrites <c>&lt;img data-bevel-image&gt;</c> tags in finished HTML. Returns <paramref name="html"/> itself when
    ///     nothing is rewritten or marked-HTML processing is off. Never throws for a content problem.
    /// </summary>
    /// <param name="html">Final HTML, already past the Markdown image pass.</param>
    /// <param name="sizes">A caller-chosen <c>sizes</c> default for markers that carry none, or <c>null</c>.</param>
    /// <param name="ct">Cancellation.</param>
    ValueTask<string> RewriteMarkedHtmlAsync(string html, string? sizes, CancellationToken ct);
}

/// <summary>One image to prepare.</summary>
/// <param name="Src">The image URL as it appears in the content, after any asset base was applied. It may include the path base.</param>
/// <param name="Sizes">A <c>sizes</c> value chosen by the caller for this content, or <c>null</c> for the configured default.</param>
internal sealed record BevelResponsiveImageRequest(string Src, string? Sizes);

/// <summary>The markup values for one prepared image.</summary>
/// <param name="FallbackSrc">The final <c>&lt;img src&gt;</c>: the original file, already through <c>ISiteLinks.Asset</c>.</param>
/// <param name="Width">Intrinsic width of the oriented source, in pixels.</param>
/// <param name="Height">Intrinsic height of the oriented source, in pixels.</param>
/// <param name="SrcSet">Never empty. Every URL in it is a kept variant that was recorded or registered.</param>
/// <param name="Sizes">The final <c>sizes</c> value.</param>
internal sealed record BevelResponsiveImage(string FallbackSrc, int Width, int Height, string SrcSet, string Sizes);
