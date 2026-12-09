using Bevel.Feeds.Internal;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Options;

namespace Bevel;

/// <summary>
///     Maps RSS 2.0, Atom and JSON Feed 1.1 endpoints built on <c>MapStatic</c>, so they are served live and exported
///     like any other route. <see cref="BevelOptions.SiteUrl" /> must be set (feeds need absolute URLs). Prefer routes
///     with a file extension (<c>/rss.xml</c>, <c>/atom.xml</c>, <c>/feed.json</c>) so the export writes a file with that
///     name.
/// </summary>
public static class BevelFeedEndpointExtensions
{
    /// <summary>Maps an RSS 2.0 feed (<c>application/rss+xml</c>) at <paramref name="route" />.</summary>
    /// <param name="endpoints">The endpoint route builder.</param>
    /// <param name="route">Route such as <c>/rss.xml</c>.</param>
    /// <param name="feed">Builds the feed from services (for example <c>ISiteData</c> and <c>ISiteLinks</c>) at request or export time.</param>
    public static RouteHandlerBuilder MapRssFeed(this IEndpointRouteBuilder endpoints, string route,
        Func<IServiceProvider, BevelFeed> feed)
    {
        return Map(endpoints, route, feed, "application/rss+xml; charset=utf-8", RssWriter.Write);
    }

    /// <summary>
    ///     Maps an Atom 1.0 feed (<c>application/atom+xml</c>) at <paramref name="route" />. Atom requires an updated date:
    ///     set <see cref="BevelFeed.Updated" /> or date at least one item, otherwise the request or export fails.
    /// </summary>
    /// <param name="endpoints">The endpoint route builder.</param>
    /// <param name="route">Route such as <c>/atom.xml</c>.</param>
    /// <param name="feed">Builds the feed from services at request or export time.</param>
    public static RouteHandlerBuilder MapAtomFeed(this IEndpointRouteBuilder endpoints, string route,
        Func<IServiceProvider, BevelFeed> feed)
    {
        return Map(endpoints, route, feed, "application/atom+xml; charset=utf-8", AtomWriter.Write);
    }

    /// <summary>Maps a JSON Feed 1.1 (<c>application/feed+json</c>) at <paramref name="route" />.</summary>
    /// <param name="endpoints">The endpoint route builder.</param>
    /// <param name="route">Route such as <c>/feed.json</c>.</param>
    /// <param name="feed">Builds the feed from services at request or export time.</param>
    public static RouteHandlerBuilder MapJsonFeed(this IEndpointRouteBuilder endpoints, string route,
        Func<IServiceProvider, BevelFeed> feed)
    {
        return Map(endpoints, route, feed, "application/feed+json; charset=utf-8", JsonFeedWriter.Write);
    }

    private static RouteHandlerBuilder Map(IEndpointRouteBuilder endpoints, string route,
        Func<IServiceProvider, BevelFeed> feed, string contentType, Func<ResolvedFeed, string> write)
    {
        ArgumentNullException.ThrowIfNull(endpoints);
        ArgumentException.ThrowIfNullOrWhiteSpace(route);
        ArgumentNullException.ThrowIfNull(feed);
        return endpoints.MapStatic(route, (IServiceProvider services, ISiteLinks links, IOptions<BevelOptions> options) =>
        {
            var resolved = FeedNormalizer.Normalize(feed(services), route, links, options.Value);
            return BevelResults.Text(write(resolved), contentType);
        });
    }
}
