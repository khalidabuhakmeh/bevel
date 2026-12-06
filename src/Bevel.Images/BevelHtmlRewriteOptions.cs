namespace Bevel.Images;

/// <summary>Defaults for <see cref="IBevelImages.RewriteHtmlAsync" /> that apply to marked images that do not set their own.</summary>
public sealed record BevelHtmlRewriteOptions
{
    /// <summary>Default <c>sizes</c> for marked images without <c>data-bevel-sizes</c>. <c>null</c> uses the configured options.</summary>
    public string? Sizes { get; init; }

    /// <summary>Default light and dark pair mode for marked images without <c>data-bevel-theme</c>.</summary>
    public BevelImageTheme Theme { get; init; } = BevelImageTheme.Media;
}
