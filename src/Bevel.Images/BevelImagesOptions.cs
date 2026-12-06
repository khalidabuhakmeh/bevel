namespace Bevel.Images;

/// <summary>Options for Bevel.Images. Invalid values fail at startup with BEVEL130.</summary>
public sealed class BevelImagesOptions
{
    /// <summary>Variant widths in pixels. Default 480, 960, 1600. Sorted and de-duplicated internally.</summary>
    public IList<int> Widths { get; set; } = [480, 960, 1600];

    /// <summary>WebP quality, 1 to 100. Default 80.</summary>
    public int Quality { get; set; } = 80;

    /// <summary>Encode lossless WebP. Default <c>false</c>.</summary>
    public bool Lossless { get; set; }

    /// <summary>
    ///     Also encode AVIF variants and list them in a <c>&lt;source type="image/avif"&gt;</c> before the WebP one. Default
    ///     <c>false</c>: output is WebP only and unchanged. AVIF is typically 20 to 30 percent smaller than WebP at similar quality
    ///     but encodes several times slower (about 5x at the pinned effort); results are cached by content hash, so the cost is paid
    ///     once per image and setting. Variants that are not smaller than the original are dropped, as for WebP. Overridable per rule
    ///     (<see cref="BevelImageRule.Avif" />) and per image (<see cref="BevelImageRequest.Avif" />).
    /// </summary>
    public bool Avif { get; set; }

    /// <summary>
    ///     AVIF quality, 1 to 100. Default 60, which looks similar to WebP at <see cref="Quality" /> 80. AVIF quality is not
    ///     comparable number for number with WebP quality. Ignored when <see cref="Lossless" /> (lossless AVIF is encoded, which is
    ///     large and slow; prefer WebP lossless or PNG for such images).
    /// </summary>
    public int AvifQuality { get; set; } = 60;

    /// <summary>Default <c>sizes</c> attribute. Default <c>100vw</c>.</summary>
    public string Sizes { get; set; } = "100vw";

    /// <summary>
    ///     Optimize <c>![alt](url)</c> images rendered by <c>&lt;MarkdownContent&gt;</c> when Bevel.Markdown is registered.
    ///     Default <c>true</c>.
    /// </summary>
    public bool ProcessMarkdownImages { get; set; } = true;

    /// <summary>
    ///     Optimize <c>&lt;img data-bevel-image&gt;</c> tags found in the final HTML that Bevel.Markdown renders (raw HTML
    ///     blocks and extension output). Only applies while <see cref="ProcessMarkdownImages" /> is <c>true</c>. Default
    ///     <c>true</c>. When <c>false</c>, the marker attributes stay in the output unchanged.
    /// </summary>
    public bool ProcessMarkedHtmlImages { get; set; } = true;

    /// <summary>
    ///     <c>sizes</c> attribute for Markdown images. Default <c>null</c>: use <see cref="Sizes" />. A matching rule's
    ///     <see cref="BevelImageRule.Sizes" /> and the <c>ImageSizes</c> parameter of <c>&lt;MarkdownContent&gt;</c> win over it.
    /// </summary>
    public string? MarkdownSizes { get; set; }

    /// <summary>Sources with more pixels than this are passed through unoptimized. Default 40,000,000.</summary>
    public long MaxSourcePixels { get; set; } = 40_000_000;

    /// <summary>Glob rules that override settings or skip images. There is no include list.</summary>
    public BevelImageRuleCollection Rules { get; } = new();
}
