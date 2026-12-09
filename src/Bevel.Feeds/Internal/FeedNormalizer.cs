namespace Bevel.Feeds.Internal;

/// <summary>Resolves a <see cref="BevelFeed" /> to absolute URLs, UTC dates and defaults, and validates it.</summary>
internal static class FeedNormalizer
{
    public static string NormalizeRoute(string route)
    {
        var trimmed = route.Trim();
        if (!trimmed.StartsWith('/')) trimmed = "/" + trimmed;
        while (trimmed.Length > 1 && trimmed.EndsWith('/')) trimmed = trimmed[..^1];
        return trimmed;
    }

    public static ResolvedFeed Normalize(BevelFeed feed, string route, ISiteLinks links, BevelOptions options)
    {
        ArgumentNullException.ThrowIfNull(feed);
        ArgumentNullException.ThrowIfNull(links);
        ArgumentNullException.ThrowIfNull(options);
        route = NormalizeRoute(route);

        InvalidOperationException Fail(string message)
        {
            return new InvalidOperationException($"Feed '{route}': {message}");
        }

        if (options.SiteUrl is null)
            throw Fail("BevelOptions.SiteUrl must be set (for example options.SiteUrl = \"https://example.com\"); feeds need absolute URLs.");
        // Validate after the same control-character stripping the writers apply, so "\u0001" is empty.
        var feedTitle = XmlOutput.Clean(feed.Title ?? string.Empty);
        if (string.IsNullOrWhiteSpace(feedTitle)) throw Fail("the feed Title is empty.");
        if (feed.MaxItems is < 1) throw Fail($"MaxItems must be at least 1 (got {feed.MaxItems}).");
        if (feed.Items is null) throw Fail("Items is null.");

        string Resolve(string url, string what)
        {
            if (string.IsNullOrWhiteSpace(url)) throw Fail($"{what} is empty.");
            // A leading '/' is root-relative (on Unix such a string also parses as an absolute file: URI).
            if (url.StartsWith('/'))
            {
                if (!url.StartsWith("//", StringComparison.Ordinal)) return links.AbsoluteUrl(url);
            }
            else if (Uri.TryCreate(url, UriKind.Absolute, out var abs) && abs.Scheme is "http" or "https")
            {
                return url;
            }

            throw Fail($"{what} '{url}' must be an absolute http(s) URL or a root-relative URL.");
        }

        string? ResolveOptional(string? url, string what)
        {
            return string.IsNullOrWhiteSpace(url) ? null : Resolve(url, what);
        }

        IReadOnlyList<ResolvedAuthor> Authors(IReadOnlyList<BevelFeedAuthor>? authors, string what)
        {
            if (authors is null || authors.Count == 0) return [];
            var list = new List<ResolvedAuthor>(authors.Count);
            foreach (var a in authors)
            {
                if (a is null || string.IsNullOrWhiteSpace(a.Name)) throw Fail($"{what} has an author with an empty Name.");
                list.Add(new ResolvedAuthor(a.Name, Blank(a.Email), ResolveOptional(a.Url, $"{what} author Url")));
            }

            return list;
        }

        var self = links.AbsoluteUrl(links.Asset(route));
        var items = new List<ResolvedItem>();
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var item in feed.Items)
        {
            if (feed.MaxItems is { } max && items.Count >= max) break;
            if (item is null) throw Fail("Items contains a null item.");
            if (string.IsNullOrWhiteSpace(item.Url)) throw Fail($"item #{items.Count + 1} has an empty Url.");
            var itemTitle = XmlOutput.Clean(item.Title ?? string.Empty);
            if (string.IsNullOrWhiteSpace(itemTitle)) throw Fail($"item '{item.Url}' has an empty Title.");
            var what = $"item '{item.Url}'";
            var url = Resolve(item.Url, $"{what} Url");
            var id = Blank(item.Id) ?? url;
            if (!ids.Add(id)) throw Fail($"duplicate item id '{id}'.");

            ResolvedEnclosure? enclosure = null;
            if (item.Enclosure is { } e)
            {
                if (string.IsNullOrWhiteSpace(e.MediaType)) throw Fail($"{what} enclosure MediaType is empty.");
                if (e.Length < 0) throw Fail($"{what} enclosure Length must not be negative.");
                enclosure = new ResolvedEnclosure(Resolve(e.Url, $"{what} enclosure Url"), e.MediaType, e.Length);
            }

            items.Add(new ResolvedItem(
                id,
                id == url,
                url,
                itemTitle,
                Blank(item.Summary),
                Blank(item.ContentHtml),
                item.Published is { } p ? FeedDates.Normalize(p) : null,
                item.Updated is { } u ? FeedDates.Normalize(u) : null,
                Authors(item.Authors, what),
                (item.Categories ?? []).Where(static c => !string.IsNullOrWhiteSpace(c)).ToArray(),
                ResolveOptional(item.ImageUrl, $"{what} ImageUrl"),
                enclosure));
        }

        DateTimeOffset? updated = feed.Updated is { } fu ? FeedDates.Normalize(fu) : null;
        if (updated is null)
        {
            DateTimeOffset? latest = null;
            foreach (var i in items)
                if ((i.Updated ?? i.Published) is { } d && (latest is null || d > latest))
                    latest = d;
            updated = latest;
        }

        return new ResolvedFeed(
            route,
            Blank(feed.Id) ?? self,
            feedTitle,
            Blank(feed.Description) ?? feedTitle,
            ResolveOptional(feed.Link, "Link") ?? links.AbsoluteUrl(links.Asset("/")),
            self,
            Blank(feed.Language),
            Authors(feed.Authors, "the feed"),
            updated,
            ResolveOptional(feed.ImageUrl, "ImageUrl"),
            items);
    }

    private static string? Blank(string? value)
    {
        return string.IsNullOrWhiteSpace(value) ? null : value;
    }
}
