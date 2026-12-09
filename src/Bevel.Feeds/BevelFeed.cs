namespace Bevel;

/// <summary>
///     The data of a feed, written as RSS 2.0, Atom or JSON Feed 1.1 by <c>MapRssFeed</c>, <c>MapAtomFeed</c> or
///     <c>MapJsonFeed</c>. You own the order and the filtering (drafts, sorting); the package only applies
///     <see cref="MaxItems" />.
/// </summary>
/// <param name="Title">Feed title; required.</param>
/// <param name="Items">Entries in the order they should appear (usually newest first). Enumerated once.</param>
public sealed record BevelFeed(string Title, IEnumerable<BevelFeedItem> Items)
{
    /// <summary>Feed description. RSS requires one; defaults to <see cref="Title" />.</summary>
    public string? Description { get; init; }

    /// <summary>Home page of the site. Defaults to the site root (<c>links.Asset("/")</c>).</summary>
    public string? Link { get; init; }

    /// <summary>Language tag such as <c>en-US</c>.</summary>
    public string? Language { get; init; }

    /// <summary>Feed-level authors.</summary>
    public IReadOnlyList<BevelFeedAuthor> Authors { get; init; } = [];

    /// <summary>
    ///     When the feed last changed. Defaults to the latest item <c>Updated</c>/<c>Published</c>. If neither exists, RSS
    ///     and JSON Feed omit it and Atom (which requires it) fails.
    /// </summary>
    public DateTimeOffset? Updated { get; init; }

    /// <summary>Feed image (RSS <c>image</c>, Atom <c>logo</c>, JSON Feed <c>icon</c>): absolute http(s) or root-relative URL.</summary>
    public string? ImageUrl { get; init; }

    /// <summary>Atom feed id. Defaults to the absolute URL of the feed itself.</summary>
    public string? Id { get; init; }

    /// <summary>Takes the first N items after your ordering; <c>null</c> keeps all. Must be at least 1.</summary>
    public int? MaxItems { get; init; }
}
