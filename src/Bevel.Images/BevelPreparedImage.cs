namespace Bevel.Images;

/// <summary>One kept WebP or AVIF variant, as listed in <c>srcset</c>.</summary>
/// <param name="Url">Site URL (PathBase applied).</param>
/// <param name="Width">Pixel width.</param>
public sealed record BevelImageVariant(string Url, int Width);

/// <summary>
///     The result of <see cref="IBevelImages.PrepareAsync" />. When <see cref="IsOptimized" /> every URL in <see cref="SrcSet" /> is
///     already recorded for the export (or registered for development), so emit <see cref="SrcSet" /> exactly as given.
/// </summary>
/// <param name="Src">The <c>&lt;img&gt;</c> fallback: the original, with PathBase applied.</param>
/// <param name="Width">Intrinsic width when known (raster header, SVG size), else <c>null</c>.</param>
/// <param name="Height">Intrinsic height when known, else <c>null</c>.</param>
/// <param name="SrcSet">The <c>srcset</c>, or <c>null</c> when the image is served as-is.</param>
/// <param name="Sizes">The <c>sizes</c> attribute value.</param>
/// <param name="Type">MIME type of the <see cref="SrcSet" /> files (<c>image/webp</c>), or <c>null</c> when not optimized.</param>
/// <param name="Dark">The prepared <see cref="BevelImageRequest.DarkSrc" />, or <c>null</c>.</param>
public sealed record BevelPreparedImage(
    string Src,
    int? Width,
    int? Height,
    string? SrcSet,
    string Sizes,
    string? Type,
    BevelPreparedImage? Dark)
{
    /// <summary>The variants listed in <see cref="SrcSet" />, for custom markup.</summary>
    public IReadOnlyList<BevelImageVariant> Variants { get; init; } = [];

    /// <summary>
    ///     The <c>srcset</c> of the AVIF variants (<c>image/avif</c>), or <c>null</c> when AVIF is off or no AVIF variant was smaller
    ///     than the original. Emit a <c>&lt;source type="image/avif" srcset=...&gt;</c> before the WebP one. Every URL is already
    ///     recorded or registered, like <see cref="SrcSet" />.
    /// </summary>
    public string? AvifSrcSet { get; init; }

    /// <summary>The variants listed in <see cref="AvifSrcSet" />, for custom markup. Empty when there is none.</summary>
    public IReadOnlyList<BevelImageVariant> AvifVariants { get; init; } = [];

    /// <summary>True when <see cref="SrcSet" /> has variants.</summary>
    public bool IsOptimized => SrcSet is not null;
}
