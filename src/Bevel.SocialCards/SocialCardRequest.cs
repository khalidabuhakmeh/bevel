namespace Bevel.SocialCards;

/// <summary>What a renderer is asked to draw. All values are already resolved (merged); no engine types appear here.</summary>
/// <param name="RoutePath">The route path of the image being rendered, for example <c>/cards/hello.png</c>.</param>
/// <param name="Card">The resolved card data (card → mapping → site → built-in), preserving the derived type.</param>
/// <param name="Options">The resolved rendering settings.</param>
/// <param name="Services">The application services.</param>
public sealed record SocialCardRequest(string RoutePath, SocialCardData Card, SocialCardOptionsSnapshot Options, IServiceProvider Services);

/// <summary>Resolved settings for one image.</summary>
/// <param name="Width">Image width in pixels.</param>
/// <param name="Height">Image height in pixels.</param>
/// <param name="TemplateType">The resolved template component type (derives from <see cref="SocialCardComponent"/>); <c>null</c> means the built-in card.</param>
/// <param name="Layout">The fully merged layout.</param>
/// <param name="Dir">The resolved text direction.</param>
/// <param name="Style">The resolved style preset name, if any.</param>
/// <param name="Background">The resolved background path, if any.</param>
/// <param name="Stylesheets">Stylesheets in append order (package → style → site → mapping → card).</param>
public sealed record SocialCardOptionsSnapshot(
    int Width,
    int Height,
    Type? TemplateType,
    ResolvedSocialCardLayout Layout,
    string Dir,
    string? Style,
    string? Background,
    IReadOnlyList<string> Stylesheets)
{
    /// <summary>True when <see cref="Background"/> came from card data (untrusted: resolved inside the web root only).</summary>
    internal bool BackgroundFromCard { get; init; }

    /// <summary>Parallel to <see cref="Stylesheets"/>: true for entries that came from card data; null means none.</summary>
    internal IReadOnlyList<bool>? StylesheetsFromCard { get; init; }
}
