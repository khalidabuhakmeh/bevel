namespace Bevel.Markdown;

/// <summary>Per-call settings for <see cref="IBevelMarkdownRenderer.RenderAsync"/>.</summary>
public sealed record BevelMarkdownRenderOptions
{
    /// <summary>Prefix for relative link and image URLs (applied on the AST), as in <see cref="IBevelMarkdown.Render"/>.</summary>
    public string? AssetBase { get; init; }

    /// <summary>
    ///     <c>false</c> turns off responsive image markup for this call. <c>null</c> follows the site default.
    ///     <c>true</c> cannot enable it when no image package is registered.
    /// </summary>
    public bool? OptimizeImages { get; init; }

    /// <summary>
    ///     Default <c>sizes</c> attribute for images in this content. A per-image <c>{sizes="..."}</c> attribute or a
    ///     <c>data-bevel-sizes</c> marker wins over it. Ignored when images are not optimized.
    /// </summary>
    public string? ImageSizes { get; init; }
}
