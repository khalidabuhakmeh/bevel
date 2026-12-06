namespace Bevel.Images;

/// <summary>What to do when <see cref="BevelImageRequest.Src" /> is not a file Bevel serves (BEVEL131).</summary>
public enum BevelImageFailureMode
{
    /// <summary>Log BEVEL131 as a warning and return the image unoptimized. Never fails an export.</summary>
    Warn,

    /// <summary>Fail the export with BEVEL131. In development it warns and returns the image unoptimized.</summary>
    Throw,
}

/// <summary>One image to prepare through <see cref="IBevelImages" />. Unset values use the options and matching rules.</summary>
/// <param name="Src">Site-relative source such as <c>/images/hero.jpg</c>.</param>
public sealed record BevelImageRequest(string Src)
{
    /// <summary>Overrides the candidate widths (and any matching rule).</summary>
    public IReadOnlyList<int>? Widths { get; init; }

    /// <summary>Overrides the WebP quality (1-100).</summary>
    public int? Quality { get; init; }

    /// <summary>Overrides lossless encoding.</summary>
    public bool? Lossless { get; init; }

    /// <summary>Overrides whether AVIF variants are also encoded (see <see cref="BevelImagesOptions.Avif" />).</summary>
    public bool? Avif { get; init; }

    /// <summary>Overrides the AVIF quality (1-100).</summary>
    public int? AvifQuality { get; init; }

    /// <summary>Overrides the <c>sizes</c> attribute.</summary>
    public string? Sizes { get; init; }

    /// <summary>Optional dark variant of the image, prepared with the same settings and returned as <see cref="BevelPreparedImage.Dark" />.</summary>
    public string? DarkSrc { get; init; }

    /// <summary>What to do when a source cannot be resolved. Default <see cref="BevelImageFailureMode.Warn" />.</summary>
    public BevelImageFailureMode OnUnresolved { get; init; } = BevelImageFailureMode.Warn;

    /// <summary>Content images (Markdown) use the Markdown sizes default and tolerate blank sizes.</summary>
    internal bool Markdown { get; init; }
}
