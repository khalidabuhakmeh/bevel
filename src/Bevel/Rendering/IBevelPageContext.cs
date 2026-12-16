namespace Bevel;

/// <summary>
///     Scoped, per-page information about the Bevel page currently being rendered, available to pages and layouts
///     through dependency injection (<c>@inject IBevelPageContext Page</c>). It is populated before any layout or page
///     renders, in live requests and during export alike, so a layout can highlight the active navigation entry on its
///     first render without <c>StateHasChanged</c>.
/// </summary>
public interface IBevelPageContext
{
    /// <summary>
    ///     The canonical site-relative route of the page being rendered, without <see cref="BevelOptions.PathBase" />,
    ///     with any trailing slash removed (except for the root <c>/</c>) and <c>/index.html</c> aliases collapsed
    ///     (for example <c>/</c>, <c>/guides/intro</c>). During status-code re-execution it is the error page route
    ///     (for example <c>/404.html</c>). Empty when no page is being rendered.
    /// </summary>
    string Route { get; }

    /// <summary>
    ///     The absolute URL of the page (<see cref="BevelOptions.SiteUrl" /> + path base + the route shaped for the
    ///     configured output style and trailing-slash policy), or <c>null</c> when <see cref="BevelOptions.SiteUrl" />
    ///     is not set.
    /// </summary>
    string? AbsoluteUrl { get; }

    /// <summary>
    ///     The item the page was mapped from: the item for item mappings, the <see cref="BevelPagedResult{T}" /> slice
    ///     for paged mappings, otherwise <c>null</c> (single pages, custom handlers, error pages).
    /// </summary>
    object? Item { get; }

    /// <summary>The Razor component type being rendered as the page, or <c>null</c> when none is known.</summary>
    Type? PageType { get; }

    /// <summary>
    ///     Whether <paramref name="path" /> refers to the current page. <paramref name="path" /> may carry the path
    ///     base, a query or fragment, a trailing slash, an <c>.html</c> / <c>/index.html</c> alias, or be an absolute URL
    ///     on <see cref="BevelOptions.SiteUrl" /> (other origins never match). Comparison is case-insensitive.
    ///     The root <c>/</c> only ever matches the root page, even with <paramref name="prefix" />.
    /// </summary>
    /// <param name="path">The link target to test, e.g. <c>/guides</c> or the result of <c>Links.To(...)</c>.</param>
    /// <param name="prefix">
    ///     When <c>true</c>, pages beneath <paramref name="path" /> also match, on a segment boundary
    ///     (<c>/guides</c> matches <c>/guides/intro</c> but not <c>/guides-old</c>).
    /// </param>
    bool IsActive(string path, bool prefix = false);
}
