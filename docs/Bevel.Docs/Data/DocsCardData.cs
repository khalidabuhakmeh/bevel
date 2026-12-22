using Bevel.SocialCards;

namespace Bevel.Docs.Data;

/// <summary>
///     Extra metadata for the docs site's High-Vis social card template (<see cref="Components.DocsCard" />).
///     Inherits <see cref="SocialCardData" /> so it works anywhere a standard card does and survives defaults merging.
/// </summary>
public sealed record DocsCardData : SocialCardData
{
    /// <summary>Short uppercase badge next to the Bevel wordmark in the dark header strip (e.g. <c>DOCS</c> or <c>BLOG</c>).</summary>
    public string? Kind { get; init; }

    /// <summary>Section eyebrow shown after <c>//</c> in the dark header strip (e.g. <c>GET STARTED</c>, <c>EXTENSIONS</c>).</summary>
    public string? Section { get; init; }

    /// <summary>Right-aligned Mint status badge in the dark header strip (e.g. <c>TUTORIAL</c>, <c>SINCE 0.12</c>, <c>BUILD-TIME HTML</c>).</summary>
    public string? StatusBadge { get; init; }

    /// <summary>Bottom-left Ink slab text (e.g. route path, package install hint, or post publish date).</summary>
    public string? FooterSlab { get; init; }

    /// <summary>Bottom-right label beside the Citrine swatch square (defaults to <c>SiteName</c>).</summary>
    public string? FooterLabel { get; init; }
}
