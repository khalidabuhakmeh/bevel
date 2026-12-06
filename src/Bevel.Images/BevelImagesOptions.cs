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
