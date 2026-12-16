using System.Security;
using System.Text;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Bevel;

/// <summary>Endpoint metadata that keeps a route out of the sitemap. Add it with <c>ExcludeFromSitemap()</c>.</summary>
internal sealed record BevelSitemapMetadata(bool Include);

/// <summary>
///     Search-engine helpers: a sitemap and a <c>robots.txt</c> built from the routes you mapped, with absolute URLs from
///     <see cref="BevelOptions.SiteUrl" /> and <see cref="BevelOptions.PathBase" />.
/// </summary>
public static class BevelSeoExtensions
{
    /// <summary>
    ///     Maps a sitemap (default <c>/sitemap.xml</c>) listing every HTML route Bevel exports or serves: extensionless
    ///     routes and <c>.html</c> routes, shaped like <see cref="ISiteLinks" /> links
    ///     (<see cref="BevelOptions.OutputStyle" /> and <see cref="BevelOptions.PathBase" /> applied) and made absolute with
    ///     <see cref="BevelOptions.SiteUrl" />, which must be set. Routes with other extensions (<c>/rss.xml</c>,
    ///     <c>/calendar.ics</c>), <c>/404.html</c>, routes excluded from the export
    ///     (<c>ExcludeFromStaticExport()</c>) and routes marked <see cref="ExcludeFromSitemap{TBuilder}" /> are left out.
    ///     <paramref name="lastModified" /> optionally supplies <c>&lt;lastmod&gt;</c> from the route's item (<c>null</c>
    ///     item for single pages); return <c>null</c> for no date. <paramref name="trailingSlash" /> <c>null</c> (default)
    ///     follows <see cref="BevelOptions.TrailingSlash" />. <c>true</c> forces extensionless URLs to end in <c>/</c> for
    ///     <see cref="BevelOutputStyle.DirectoryIndex" /> (ignored for <see cref="BevelOutputStyle.FlatHtml" />, whose URLs
    ///     end in <c>.html</c>); <c>false</c> forces no slash even when the option is <see cref="BevelTrailingSlash.Always" />.
    /// </summary>
    public static RouteHandlerBuilder MapSitemap(
        this IEndpointRouteBuilder endpoints,
        string route = "/sitemap.xml",
        Func<object?, DateTimeOffset?>? lastModified = null,
        bool? trailingSlash = null)
    {
        ArgumentNullException.ThrowIfNull(endpoints);
        return endpoints.MapStatic(route,
            async (IServiceProvider services, CancellationToken ct) =>
                BevelResults.Xml(await BuildSitemapAsync(services, lastModified, trailingSlash, ct)));
    }

    /// <summary>
    ///     Maps <c>robots.txt</c> (default <c>/robots.txt</c>): <c>User-agent: *</c>, one <c>Disallow</c> line per entry in
    ///     <paramref name="disallow" /> (none means everything is allowed), and, when <see cref="BevelOptions.SiteUrl" />
    ///     and <paramref name="sitemapRoute" /> are set, a <c>Sitemap:</c> line with the absolute sitemap URL. Pass
    ///     <c>null</c> for <paramref name="sitemapRoute" /> to omit it. Disallow paths are site-relative and get the path
    ///     base.
    /// </summary>
    public static RouteHandlerBuilder MapRobots(
        this IEndpointRouteBuilder endpoints,
        string route = "/robots.txt",
        string? sitemapRoute = "/sitemap.xml",
        IEnumerable<string>? disallow = null)
    {
        ArgumentNullException.ThrowIfNull(endpoints);
        var disallowed = disallow?.ToArray() ?? [];
        return endpoints.MapStatic(route, (ISiteLinks links, IOptions<BevelOptions> options) =>
        {
            var sb = new StringBuilder("User-agent: *\n");
            if (disallowed.Length == 0) sb.Append("Disallow:\n");
            foreach (var path in disallowed) sb.Append("Disallow: ").Append(links.Asset(path)).Append('\n');
            if (sitemapRoute is not null && options.Value.SiteUrl is not null)
                sb.Append("\nSitemap: ")
                    .Append(links.AbsoluteUrl(links.Asset(BevelRouteTemplate.NormalizeRoute(sitemapRoute))))
                    .Append('\n');
            return BevelResults.Text(sb.ToString());
        });
    }

    /// <summary>
    ///     Maps <c>robots.txt</c> from a fluent <see cref="RobotsBuilder" />: several user agents, allow/disallow rules,
    ///     crawl delay, comments and sitemaps. <paramref name="configure" /> runs once, when the route is mapped.
    /// </summary>
    public static RouteHandlerBuilder MapRobots(
        this IEndpointRouteBuilder endpoints,
        Action<RobotsBuilder> configure,
        string route = "/robots.txt")
    {
        ArgumentNullException.ThrowIfNull(endpoints);
        ArgumentNullException.ThrowIfNull(configure);
        var builder = new RobotsBuilder();
        configure(builder);
        return endpoints.MapStatic(route, (ISiteLinks links, IOptions<BevelOptions> options) =>
            BevelResults.Text(builder.Build(links, options.Value)));
    }

    /// <summary>Keeps the route out of the sitemap built by <see cref="MapSitemap" /> (it is still exported and served).</summary>
    public static TBuilder ExcludeFromSitemap<TBuilder>(this TBuilder builder)
        where TBuilder : IEndpointConventionBuilder
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.WithMetadata(new BevelSitemapMetadata(false));
        return builder;
    }

    private static async Task<string> BuildSitemapAsync(IServiceProvider services,
        Func<object?, DateTimeOffset?>? lastModified, bool? trailingSlash, CancellationToken ct)
    {
        var registry = services.GetRequiredService<BevelEndpointRegistry>();
        var state = services.GetRequiredService<BevelExportState>();
        var links = services.GetRequiredService<ISiteLinks>();
        var opts = services.GetRequiredService<IOptions<BevelOptions>>().Value;
        var style = opts.OutputStyle;

        var urls = new SortedDictionary<string, DateTimeOffset?>(StringComparer.Ordinal);
        foreach (var registration in registry.Registrations)
        {
            if (state.Active ? state.IsExcluded(registration) : registration.IsExcludedFromExport) continue;
            if (registration.EndpointSource?.Invoke().Any(static e => e.Metadata
                    .GetOrderedMetadata<BevelSitemapMetadata>()
                    .Any(static m => !m.Include)) == true) continue;

            foreach (var entry in await registration.ExpandAsync(services, ct))
            {
                if (!IsHtmlRoute(entry.Route)) continue;
                string link;
                if (trailingSlash is null)
                {
                    link = BevelOutputPathResolver.ResolveLinkUrl(entry.Route, style, opts.TrailingSlash);
                }
                else
                {
                    link = BevelOutputPathResolver.ResolveLinkUrl(entry.Route, style);
                    if (trailingSlash == true && style == BevelOutputStyle.DirectoryIndex && !link.EndsWith('/') &&
                        !BevelOutputPathResolver.HasFileExtension(
                            Uri.UnescapeDataString(link[(link.LastIndexOf('/') + 1)..])))
                        link += "/";
                }
                var url = links.AbsoluteUrl(links.Asset(link));
                urls.TryAdd(url, lastModified?.Invoke(entry.Item));
            }
        }

        var sb = new StringBuilder("<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n")
            .Append("<urlset xmlns=\"http://www.sitemaps.org/schemas/sitemap/0.9\">\n");
        foreach (var (url, modified) in urls)
        {
            sb.Append("  <url><loc>").Append(SecurityElement.Escape(url)).Append("</loc>");
            if (modified is { } m)
                sb.Append("<lastmod>").Append(m.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'")).Append("</lastmod>");
            sb.Append("</url>\n");
        }

        return sb.Append("</urlset>\n").ToString();
    }

    /// <summary>HTML routes have no file extension (exported as a page) or end in <c>.html</c>; <c>/404.html</c> is not indexable.</summary>
    private static bool IsHtmlRoute(string route)
    {
        if (route.Equals("/404.html", StringComparison.OrdinalIgnoreCase)) return false;
        var last = route[(route.LastIndexOf('/') + 1)..];
        return !last.Contains('.') || last.EndsWith(".html", StringComparison.OrdinalIgnoreCase);
    }
}
