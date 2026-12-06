namespace Bevel.Images;

/// <summary>
///     Per-image overrides applied when a rule's glob matches the image's site-relative URL path. Only the properties you
///     set override anything; unset properties keep the value from the defaults or from an earlier matching rule.
/// </summary>
public sealed class BevelImageRule
{
    /// <summary>When <c>true</c>, matching images are not optimized and are emitted as a plain <c>&lt;img&gt;</c>.</summary>
    public bool? Skip { get; set; }

    /// <summary>Overrides <see cref="BevelImagesOptions.Lossless" />.</summary>
    public bool? Lossless { get; set; }

    /// <summary>Overrides <see cref="BevelImagesOptions.Quality" /> (1 to 100).</summary>
    public int? Quality { get; set; }

    /// <summary>Overrides <see cref="BevelImagesOptions.Avif" />.</summary>
    public bool? Avif { get; set; }

    /// <summary>Overrides <see cref="BevelImagesOptions.AvifQuality" /> (1 to 100).</summary>
    public int? AvifQuality { get; set; }

    /// <summary>Overrides <see cref="BevelImagesOptions.Widths" />.</summary>
    public IList<int>? Widths { get; set; }

    /// <summary>
    ///     Overrides the <c>sizes</c> attribute (<see cref="BevelImagesOptions.Sizes" /> or
    ///     <see cref="BevelImagesOptions.MarkdownSizes" />). The <c>Sizes</c> parameter of <c>&lt;BevelImage&gt;</c> and
    ///     the <c>ImageSizes</c> parameter of <c>&lt;MarkdownContent&gt;</c> still win.
    /// </summary>
    public string? Sizes { get; set; }
}

/// <summary>A glob and the rule it applies. Created by <see cref="BevelImageRuleCollection.Add" />.</summary>
public sealed record BevelImageRuleEntry(string Glob, BevelImageRule Rule);
