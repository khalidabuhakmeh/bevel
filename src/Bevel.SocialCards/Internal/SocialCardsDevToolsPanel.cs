using System.Globalization;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace Bevel.SocialCards.Internal;

/// <summary>
///     Dev tools panel: social card mappings and the current page's card. The page's card URL comes from the matched route's
///     item (in-process only, never serialized). Image sources and links carry <see cref="BevelOptions.PathBase" /> so they
///     resolve on sites served under a sub-path; the displayed URL text stays site-relative.
/// </summary>
internal sealed class SocialCardsDevToolsPanel(
    SocialCardUrls urls,
    IOptions<BevelSocialCardOptions> options,
    IHostEnvironment environment,
    IOptions<BevelOptions> bevelOptions) : IBevelDevToolsPanel
{
    /// <summary>Prefixes a sanitized site-relative path with the configured path base, for browser-facing src/href values.</summary>
    private string Href(string sitePath)
    {
        var pathBase = bevelOptions.Value.PathBase?.TrimEnd('/') ?? "";
        return string.IsNullOrEmpty(pathBase) ? sitePath : pathBase + sitePath;
    }

    public string Id => "socialcards.card";
    public string Title => "Social cards";
    public int Order => 500;
    public DevToolsPanelScope Scope => DevToolsPanelScope.Both;

    public async ValueTask<DevToolsPanelResult> GetAsync(DevToolsContext context, CancellationToken cancellationToken)
    {
        return context.PagePath is { } path ? await ForPage(context, path, cancellationToken).ConfigureAwait(false) : ForSite(cancellationToken);
    }

    private (string Width, string Height) Size => (options.Value.Width.ToString(CultureInfo.InvariantCulture), options.Value.Height.ToString(CultureInfo.InvariantCulture));

    private const int MaxThumbnails = 24;

    /// <summary>Shown under the site grid when there are more cards than it lists. A sentence, not "+ more", so it is not mistaken for a control.</summary>
    internal const string MoreCardsNote = "Showing the first 24 cards. Your site has more; open any page to see its card in the toolbar.";

    private async ValueTask<DevToolsPanelResult> ForPage(DevToolsContext context, string pagePath, CancellationToken ct)
    {
        var (w, h) = Size;
        if (context.Item is { } item) return await ForItem(item, w, h, ct).ConfigureAwait(false);
        var safe = DevToolsUrl.SanitizePath(pagePath);
        if (safe is not null && urls.IsGeneratedRoute(safe))
        {
            return new DevToolsPanelResult
            {
                Status = DevToolsPanelStatus.Ok, Freshness = DevToolsFreshness.Live, Summary = $"{w}×{h}", Count = 1,
                Blocks =
                [
                    new DevToolsKeyValueBlock(
                    [
                        new("Card route", DevToolsText.Safe(safe, 300), Href(safe)),
                        new("Dimensions", $"{w} × {h} px")
                    ]),
                    new DevToolsLinkListBlock([new DevToolsLink("Open card image", Href(safe))])
                ]
            };
        }

        var itemType = context.Route?.ItemType;
        var mapping = itemType is null ? null : urls.DescribeMappings()
            .Where(m => m.ItemType.Name == itemType || m.ItemType.FullName == itemType).Cast<(string? Name, string Pattern, Type ItemType)?>().FirstOrDefault();
        if (mapping is { } m2)
        {
            return PageResult(DevToolsPanelStatus.Info, "From the page", null,
                new DevToolsKeyValueBlock(
                [
                    new("Mapping", DevToolsText.Safe(m2.Name ?? m2.ItemType.Name, 100)),
                    new("Route pattern", DevToolsText.Safe(m2.Pattern, 300)),
                    new("Dimensions", $"{w} × {h} px")
                ], "Mapping"),
                new DevToolsTextBlock("This page's item type has a card mapping; the concrete card URL depends on the item."));
        }

        // No mapping: the toolbar still shows the card the page emits (a single card route, an image you set, or none).
        return PageResult(DevToolsPanelStatus.Info, "From the page", null);
    }

    /// <summary>
    ///     A page-scope result. The first block asks the toolbar to show the card the page actually emits (read from the page's
    ///     head in the browser, never sent to the server); the server's mapping details follow as secondary information.
    /// </summary>
    private DevToolsPanelResult PageResult(DevToolsPanelStatus status, string summary, string? mappingUrl, params DevToolsBlock[] details)
    {
        // Server configuration only (never read from the page): the card routes this site generates. The toolbar may load
        // a production-URL og:image locally only when it is exactly one of these.
        var local = urls.DescribeRoutes().ToList();
        if (mappingUrl is not null) local.Add(mappingUrl);
        List<DevToolsBlock> blocks = [new DevToolsPageHeadBlock(DevToolsPageHeadVariant.SocialImage, local)];
        blocks.AddRange(details);
        return new DevToolsPanelResult { Status = status, Freshness = DevToolsFreshness.Live, Summary = summary, Blocks = blocks };
    }

    /// <summary>
    ///     The page renders an item: its mapping details (the item itself is never put in the result). Membership in the
    ///     mapping's items is confirmed with a bounded scan.
    /// </summary>
    private async ValueTask<DevToolsPanelResult> ForItem(object item, string w, string h, CancellationToken ct)
    {
        SocialCardUrls.DevToolsBindResult bind;
        try
        {
            bind = await urls.TryBindForDevTools(item, ct).ConfigureAwait(false);
        }
        catch (BevelSocialCardException)
        {
            return PageResult(DevToolsPanelStatus.Warning, "Several mappings", null,
                new DevToolsTextBlock("This page's item is covered by several card mappings; name them to pick one."));
        }

        if (bind.Status == SocialCardUrls.DevToolsBindStatus.Unknown)
            return PageResult(DevToolsPanelStatus.Info, "From the page", null,
                new DevToolsTextBlock("Could not confirm this page's mapping: it has more than 10,000 items."));
        var safe = DevToolsUrl.SanitizePath(bind.Url);
        if (bind.Status != SocialCardUrls.DevToolsBindStatus.Bound || safe is null)
            return PageResult(DevToolsPanelStatus.Info, "From the page", null);

        return PageResult(DevToolsPanelStatus.Ok, $"{w}×{h}", safe,
            new DevToolsKeyValueBlock(
            [
                new("Mapping", DevToolsText.Safe(bind.MappingName ?? item.GetType().Name, 100)),
                new("Route pattern", DevToolsText.Safe(bind.Pattern ?? "", 300)),
                new("Card URL", DevToolsText.Safe(safe, 300), Href(safe)),
                new("Dimensions", $"{w} × {h} px")
            ], "Mapping"));
    }

    private DevToolsPanelResult ForSite(CancellationToken ct)
    {
        var (w, h) = Size;
        var mappings = urls.DescribeMappings();
        var routes = urls.DescribeRoutes();
        var rows = new List<DevToolsKeyValueRow>
        {
            new("Mapped collections", mappings.Count.ToString(CultureInfo.InvariantCulture)),
            new("Single card routes", routes.Count.ToString(CultureInfo.InvariantCulture)),
            new("Dimensions", $"{w} × {h} px"),
            new("Cache", options.Value.CacheEnabled ? "enabled" : "disabled"),
            new("Cache directory", DevToolsText.Safe(CacheRelative(), 200))
        };
        var blocks = new List<DevToolsBlock> { new DevToolsKeyValueBlock(rows) };
        if (mappings.Count > 0)
            blocks.Add(new DevToolsTableBlock(["Mapping", "Item type", "Route pattern"],
                mappings.Take(50).Select(static m => (IReadOnlyList<DevToolsCell>)
                [
                    DevToolsCell.Plain(DevToolsText.Safe(m.Name ?? "(unnamed)", 100)),
                    DevToolsCell.Mono(DevToolsText.Safe(m.ItemType.Name, 100)),
                    DevToolsCell.Mono(DevToolsText.Safe(m.Pattern, 300))
                ]).ToList(), "Mappings"));
        if (routes.Count > 0)
            blocks.Add(new DevToolsLinkListBlock(
                routes.Select(static r => (r, DevToolsUrl.SanitizePath(r))).Where(static t => t.Item2 is not null).Take(50)
                    .Select(t => new DevToolsLink(DevToolsText.Safe(t.r, 300), Href(t.Item2!))).ToList(), "Card routes"));
        if (mappings.Count + routes.Count > 0)
        {
            var (sample, hasMore) = urls.SampleCards(MaxThumbnails, ct);
            blocks.Add(new DevToolsImageGridBlock(
                sample.Select(r => new DevToolsImage(Href(r), "Social card " + r, options.Value.Width, options.Value.Height, r))
                    .ToList(), "Cards"));
            if (hasMore)
                blocks.Add(new DevToolsTextBlock(MoreCardsNote));
        }

        if (mappings.Count + routes.Count == 0) blocks.Add(new DevToolsTextBlock("No social card routes are mapped."));

        return new DevToolsPanelResult
        {
            Status = mappings.Count + routes.Count == 0 ? DevToolsPanelStatus.Info : DevToolsPanelStatus.Ok,
            Freshness = DevToolsFreshness.Live, Count = mappings.Count + routes.Count,
            Summary = $"{mappings.Count} mapping(s), {routes.Count} route(s)", Blocks = blocks
        };
    }

    private string CacheRelative()
    {
        var root = environment.ContentRootPath;
        string full;
        try
        {
            full = SocialCardCache.ResolveDirectory(options.Value.CachePath, root);
        }
        catch (ArgumentException)
        {
            return "(unavailable)"; // content root not fully qualified on this OS; never let a display value fail the panel
        }
        var rel = Path.GetRelativePath(root, full).Replace('\\', '/');
        // Outside the content root (or on another drive) the relative path would reveal parents; show only the folder name.
        return rel.StartsWith("..", StringComparison.Ordinal) || Path.IsPathRooted(rel) ? "(outside content root)" : rel;
    }
}
