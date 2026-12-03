namespace Bevel.SocialCards;

/// <summary>A starter style preset: a variables-only stylesheet plus an optional background image, both embedded in the package.</summary>
/// <param name="Name">The preset name (also the folder under <c>/_card/bevel/styles/</c>).</param>
/// <param name="BackgroundResource">Loader path of the preset's background image, or <see langword="null"/> for CSS-only presets.</param>
/// <param name="CssResource">Loader path of the preset's stylesheet.</param>
public sealed record SocialCardStyle(string Name, string? BackgroundResource, string CssResource)
{
    /// <summary>Whether the preset relies on a background image (CSS-only presets do not).</summary>
    public bool IsImageBacked => BackgroundResource is not null;

    /// <summary>A style converts to its name, so <c>o.Style = SocialCardStyles.Gradient</c> works.</summary>
    [return: System.Diagnostics.CodeAnalysis.NotNullIfNotNull(nameof(style))]
    public static implicit operator string?(SocialCardStyle? style) => style?.Name;

    /// <inheritdoc />
    public override string ToString() => Name;
}

/// <summary>The starter style presets shipped with Bevel.SocialCards. The default style is <see cref="MinimalLight"/>.</summary>
public static class SocialCardStyles
{
    private static SocialCardStyle Css(string name) => new(name, null, $"/_card/bevel/styles/{name}/style.css");
    private static SocialCardStyle Image(string name) => new(name, $"/_card/bevel/styles/{name}/background.png", $"/_card/bevel/styles/{name}/style.css");

    /// <summary>White background, slate text, blue accent (CSS-only, the default look).</summary>
    public static SocialCardStyle MinimalLight { get; } = Css("minimal-light");

    /// <summary>Near-black navy background, light text (CSS-only).</summary>
    public static SocialCardStyle MinimalDark { get; } = Css("minimal-dark");

    /// <summary>Indigo-to-magenta diagonal gradient, white text (CSS-only, no image).</summary>
    public static SocialCardStyle Gradient { get; } = Css("gradient");

    /// <summary>Gradient-mesh background image.</summary>
    public static SocialCardStyle Mesh { get; } = Image("mesh");

    /// <summary>Blueprint grid background image.</summary>
    public static SocialCardStyle Blueprint { get; } = Image("blueprint");

    /// <summary>Bold geometric shapes in the card edges.</summary>
    public static SocialCardStyle Geometric { get; } = Image("geometric");

    /// <summary>Bevel brand look (Paper, Ink, Citrine).</summary>
    public static SocialCardStyle Bevel { get; } = Image("bevel");

    /// <summary>All presets, <see cref="MinimalLight"/> first.</summary>
    public static IReadOnlyList<SocialCardStyle> All { get; } = [MinimalLight, MinimalDark, Gradient, Mesh, Blueprint, Geometric, Bevel];

    /// <summary>Finds a preset by name (case-insensitive).</summary>
    public static SocialCardStyle? Find(string? name) =>
        name is null ? null : All.FirstOrDefault(s => string.Equals(s.Name, name, StringComparison.OrdinalIgnoreCase));
}
