namespace Bevel;

/// <summary>One entry of a <see cref="BevelFeed" />.</summary>
/// <param name="Url">
///     Permalink: an absolute http(s) URL, or a root-relative URL that is the output of <c>links.To(...)</c> or
///     <c>links.Asset(...)</c> (the path base is already applied; only the site URL is prepended).
/// </param>
/// <param name="Title">Entry title; required.</param>
public sealed record BevelFeedItem(string Url, string Title)
{
    /// <summary>Stable unique id. Defaults to the absolute <see cref="Url" />. Must be unique within the feed.</summary>
    public string? Id { get; init; }

    /// <summary>Plain-text summary.</summary>
    public string? Summary { get; init; }

    /// <summary>Full content as an HTML string. Escaped by the writers; root-relative links inside it are not rewritten.</summary>
    public string? ContentHtml { get; init; }

    /// <summary>Publication date. Normalized to UTC.</summary>
    public DateTimeOffset? Published { get; init; }

    /// <summary>Last modification date. Normalized to UTC.</summary>
    public DateTimeOffset? Updated { get; init; }

    /// <summary>Entry authors.</summary>
    public IReadOnlyList<BevelFeedAuthor> Authors { get; init; } = [];

    /// <summary>Category or tag names.</summary>
    public IReadOnlyList<string> Categories { get; init; } = [];

    /// <summary>Lead image: an absolute http(s) URL or a root-relative URL. Used by JSON Feed only.</summary>
    public string? ImageUrl { get; init; }

    /// <summary>Attached file, if any.</summary>
    public BevelFeedEnclosure? Enclosure { get; init; }
}
