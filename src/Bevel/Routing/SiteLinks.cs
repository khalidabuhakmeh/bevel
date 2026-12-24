using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Bevel;

/// <summary>
///     Builds URLs for Bevel pages from the mappings registered with <c>MapStatic*</c>.
///     Routes are declared only at the mapping site (e.g.
///     <c>app.MapStatic&lt;PostPage&gt;("/posts/{Slug}", (ISiteData d) =&gt; d.Posts)</c>);
///     links are derived from those mappings, so they cannot drift. Broken links throw, which fails the export.
/// </summary>
public interface ISiteLinks
{
    /// <summary>
    ///     URL of <paramref name="item" />, using the single collection mapping whose item type matches the item's runtime
    ///     type.
    /// </summary>
    string To(object item);

    /// <summary>
    ///     URL of the page rendered by <typeparamref name="TPage" />. <paramref name="itemOrRouteValues" /> is either an item
    ///     of the mapped collection (tokens read from its properties) or route values such as <c>new { Slug = "hello" }</c>
    ///     (validated against the pages the mapping actually produces).
    /// </summary>
    string To<TPage>(object itemOrRouteValues) where TPage : IComponent;

    /// <summary>URL of a single static page mapped with <c>MapStatic&lt;TPage&gt;(route)</c>.</summary>
    string To<TPage>() where TPage : IComponent;

    /// <summary>
    ///     URL of a static asset. Root-relative paths (<c>/css/site.css</c>) get the site's path base
    ///     (<see cref="BevelOptions.PathBase" />); absolute URLs (<c>https://…</c>, <c>//cdn…</c>) are returned unchanged.
    ///     Default implementation returns <paramref name="path" /> unchanged, so existing implementers keep compiling.
    /// </summary>
    string Asset(string path)
    {
        return path;
    }

    /// <summary>
    ///     URL of a route mapped without a page, such as <c>MapStatic("/calendar.ics", handler)</c>, or of any single-route
    ///     mapping, shaped like <see cref="To{TPage}()" /> (path base and output style applied). Throws when no such route
    ///     is mapped, which fails the export, so a broken link cannot ship. Mappings with route tokens are not matched;
    ///     link to those with <see cref="To(object)" />. Default implementation returns <paramref name="route" />
    ///     unchanged.
    /// </summary>
    string Route(string route)
    {
        return route;
    }

    /// <summary>
    ///     Absolute URL for <paramref name="url" />, a root-relative URL such as the result of <see cref="To(object)" />,
    ///     <see cref="Route" /> or <see cref="Asset" /> (it already carries the path base). Prepends
    ///     <see cref="BevelOptions.SiteUrl" />: <c>Links.AbsoluteUrl(Links.To(post))</c> is
    ///     <c>https://example.com/repo/posts/hello</c>. Absolute URLs are returned unchanged. Throws when
    ///     <c>SiteUrl</c> is not set. Default implementation returns <paramref name="url" /> unchanged.
    /// </summary>
    string AbsoluteUrl(string url)
    {
        return url;
    }

    /// <summary>
    ///     Applies the path base to root-relative <c>href</c>, <c>src</c> and <c>srcset</c> values in an HTML string, for
    ///     example Markdown rendered to a <c>MarkupString</c>. Same rules as
    ///     <see cref="BevelOptions.RewriteHtmlLinks" />; safe to call on already-rewritten HTML. Default implementation
    ///     returns <paramref name="html" /> unchanged.
    /// </summary>
    string RewriteHtmlLinks(string html)
    {
        return html;
    }
}

internal sealed class SiteLinks(
    BevelEndpointRegistry registry,
    BevelExportState exportState,
    IOptions<BevelOptions> options,
    IServiceProvider services) : ISiteLinks
{
    public string Asset(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        if (!path.StartsWith('/') || path.StartsWith("//", StringComparison.Ordinal)) return path;
        var resolved = BevelAssetFingerprinter.ResolveUrl(path, EffectiveFingerprints());
        return BevelPathBase.Apply(EffectivePathBase(), resolved);
    }

    internal IReadOnlyDictionary<string, string>? EffectiveFingerprints()
    {
        if (!options.Value.Fingerprinting.Enabled) return null;
        if (exportState.Active) return exportState.Fingerprints;
        return services.GetService<BevelProductionFingerprintStore>()?.GetFingerprints();
    }

    /// <summary>
    ///     The configured <see cref="BevelOptions.PathBase" /> wins; otherwise, outside an export, the current request's
    ///     <c>PathBase</c>.
    /// </summary>
    internal string EffectivePathBase()
    {
        var configured = options.Value.PathBase;
        if (configured.Length > 0 || exportState.Active) return configured;
        return BevelPathBase.Effective(configured, exportState.Active, services.GetService<IHttpContextAccessor>()?.HttpContext);
    }

    public string RewriteHtmlLinks(string html)
    {
        ArgumentNullException.ThrowIfNull(html);
        return BevelHtmlLinkRewriter.Rewrite(html, EffectivePathBase(), EffectiveFingerprints());
    }

    public string AbsoluteUrl(string url)
    {
        ArgumentNullException.ThrowIfNull(url);
        if (Uri.TryCreate(url, UriKind.Absolute, out var abs) && abs.Scheme is "http" or "https") return url;
        var site = options.Value.SiteUrl ?? throw new InvalidOperationException(
            "Bevel: Links.AbsoluteUrl needs BevelOptions.SiteUrl (for example options.SiteUrl = \"https://example.com\").");
        if (url.StartsWith("//", StringComparison.Ordinal)) return new Uri(site).Scheme + ":" + url;
        if (!url.StartsWith('/'))
            throw new ArgumentException(
                $"Links.AbsoluteUrl expects a root-relative URL such as the result of Links.To(...) (got '{url}').",
                nameof(url));
        return site + url;
    }

    public string Route(string route)
    {
        ArgumentNullException.ThrowIfNull(route);
        var normalized = BevelRouteTemplate.NormalizeRoute(route);
        var snapshot = registry.Snapshot;
        foreach (var r in snapshot.Items)
        {
            if (r.Template is { HasTokens: true }) continue;
            if (!string.Equals(r.Pattern, normalized, StringComparison.OrdinalIgnoreCase)) continue;
            var shaped = BevelOutputPathResolver.ResolveLinkUrl(Guard(r).Pattern, options.Value.OutputStyle,
                options.Value.TrailingSlash);
            var resolved = BevelAssetFingerprinter.ResolveUrl(shaped, EffectiveFingerprints());
            return BevelPathBase.Apply(EffectivePathBase(), resolved);
        }

        var known = snapshot.Items.Where(static r => r.Template is not { HasTokens: true })
            .Select(static r => r.Pattern).Order(StringComparer.Ordinal).ToList();
        throw new InvalidOperationException(
            $"Bevel: no MapStatic route '{normalized}'. Links.Route links to single-route mappings such as MapStatic(\"/calendar.ics\", handler) or MapStatic<TPage>(\"/about\"); " +
            $"known routes: {(known.Count == 0 ? "(none)" : string.Join(", ", known))}.");
    }

    public string To(object item)
    {
        ArgumentNullException.ThrowIfNull(item);
        var itemType = item.GetType();
        var snapshot = registry.Snapshot;

        // Hot path: the unique mapping for this item type was resolved before (only successes are cached, so every
        // error below still goes through the slow path and keeps its message).
        if (snapshot.ItemTargets.TryGetValue(itemType, out var cached))
            return Format(BindItem(Guard(cached), item));

        var all = new List<BevelEndpointRegistration>();
        foreach (var r in snapshot.Items)
            if (r.ItemType is not null && r.Template is not null)
                all.Add(r);

        var candidates = new List<BevelEndpointRegistration>();
        foreach (var r in all)
            if (r.ItemType == itemType)
                candidates.Add(r);
        if (candidates.Count == 0)
            foreach (var r in all)
                if (r.ItemType!.IsAssignableFrom(itemType))
                    candidates.Add(r);

        if (candidates.Count == 0)
            throw new InvalidOperationException(
                $"Bevel cannot create a link for '{itemType.Name}': no MapStatic mapping renders that type. " +
                $"Map one with app.MapStatic<TPage>(\"/pattern/{{Token}}\", (IMyData d) => d.Items). " +
                $"Mapped item types: {Describe(all)}.");

        if (candidates.Count > 1)
            throw new InvalidOperationException(
                $"Bevel found {candidates.Count} mappings that render '{itemType.Name}': {Describe(candidates)}. " +
                "Use Links.To<TPage>(item) to choose one.");

        var url = Format(BindItem(Guard(candidates[0]), item));
        snapshot.ItemTargets[itemType] = candidates[0];
        return url;
    }

    public string To<TPage>(object itemOrRouteValues) where TPage : IComponent
    {
        ArgumentNullException.ThrowIfNull(itemOrRouteValues);
        var pages = PagesFor<TPage>(out var snapshot);
        var valuesType = itemOrRouteValues.GetType();

        if (snapshot.PageItemTargets.TryGetValue((typeof(TPage), valuesType), out var cached))
            return Format(BindItem(Guard(cached), itemOrRouteValues));

        BevelEndpointRegistration? only = null;
        var itemMatchCount = 0;
        foreach (var r in pages)
            if (r.ItemType is not null && r.Template is not null && r.ItemType.IsAssignableFrom(valuesType))
            {
                only = r;
                itemMatchCount++;
            }

        if (itemMatchCount > 1)
        {
            itemMatchCount = 0;
            foreach (var r in pages)
                if (r.ItemType is not null && r.Template is not null && r.ItemType.IsAssignableFrom(valuesType) &&
                    r.ItemType == valuesType)
                {
                    only = r;
                    itemMatchCount++;
                }
        }

        if (itemMatchCount == 1)
        {
            var url = Format(BindItem(Guard(only!), itemOrRouteValues));
            snapshot.PageItemTargets[(typeof(TPage), valuesType)] = only!;
            return url;
        }

        var templated = new List<BevelEndpointRegistration>();
        foreach (var r in pages)
            if (r.Template is { HasTokens: true })
                templated.Add(r);
        if (templated.Count == 0)
            throw new InvalidOperationException(
                $"Bevel: {typeof(TPage).Name} is mapped as {Describe(pages)} which has no route tokens; use Links.To<{typeof(TPage).Name}>().");

        // Route values (anonymous object / dictionary): bind and validate against the pages the mapping produces.
        var matched = new List<string>();
        var problems = new List<string>();
        foreach (var reg in templated)
        {
            var missing = reg.Template!.GetMissingTokens(itemOrRouteValues);
            if (missing.Count > 0)
            {
                problems.Add($"{reg.Pattern}: missing {string.Join(", ", missing.Select(m => $"'{m}'"))}");
                continue;
            }

            reg.EnsureResolved();
            var url = reg.BindRoute(itemOrRouteValues);
            var known = KnownRoutes(reg);
            if (known is null || known.Contains(url))
            {
                Guard(reg);
                matched.Add(url);
            }
            else
            {
                problems.Add($"No page '{url}' exists for {reg.Pattern}; known: {FormatKnown(known)}");
            }
        }

        if (matched.Count == 1) return Format(matched[0]);
        if (matched.Count > 1)
            throw new InvalidOperationException(
                $"Bevel: route values for {typeof(TPage).Name} match several mappings: {Describe(templated)}.");

        throw new InvalidOperationException(
            $"Bevel cannot create a link to {typeof(TPage).Name} from '{valuesType.Name}'. {string.Join(" | ", problems)}");
    }

    public string To<TPage>() where TPage : IComponent
    {
        var pages = PagesFor<TPage>(out _);
        var statics = new List<BevelEndpointRegistration>();
        foreach (var r in pages)
            if (r.Template is null)
                statics.Add(r);
        if (statics.Count == 1) return Format(Guard(statics[0]).Pattern);

        if (statics.Count == 0)
            throw new InvalidOperationException(
                $"Bevel: {typeof(TPage).Name} is mapped as a collection ({Describe(pages)}); pass an item or route values: Links.To<{typeof(TPage).Name}>(new {{ ... }}).");

        throw new InvalidOperationException(
            $"Bevel: {typeof(TPage).Name} is mapped at several static routes: {Describe(statics)}.");
    }

    /// <summary>Shapes a route as the URL of its exported file for the configured <see cref="BevelOptions.OutputStyle" />.</summary>
    internal string Format(string route)
    {
        return BevelPathBase.Apply(EffectivePathBase(),
            BevelOutputPathResolver.ResolveLinkUrl(route, options.Value.OutputStyle,
                options.Value.TrailingSlash));
    }

    private BevelEndpointRegistration[] PagesFor<TPage>(out BevelEndpointRegistry.RegistrationSnapshot snapshot)
    {
        snapshot = registry.Snapshot;
        if (snapshot.ByComponent.TryGetValue(typeof(TPage), out var cached)) return cached;

        var pages = new List<BevelEndpointRegistration>();
        foreach (var r in snapshot.Items)
            if (r.ComponentType == typeof(TPage))
                pages.Add(r);
        if (pages.Count == 0)
            throw new InvalidOperationException(
                $"Bevel: no MapStatic mapping renders page '{typeof(TPage).Name}'. " +
                $"Map it with app.MapStatic<{typeof(TPage).Name}>(\"/pattern/{{Token}}\", (IMyData d) => d.Items) or app.MapStatic<{typeof(TPage).Name}>(\"/route\"). " +
                $"Mapped pages: {Describe(snapshot.Items)}.");
        var array = pages.ToArray();
        snapshot.ByComponent[typeof(TPage)] = array;
        return array;
    }

    private static string BindItem(BevelEndpointRegistration reg, object item)
    {
        var template = reg.Template!;
        if (template.HasMissingTokens(item))
        {
            var missing = template.GetMissingTokens(item);
            throw new InvalidOperationException(
                $"Bevel cannot link '{item.GetType().Name}' to {reg.DisplayName} ({reg.Pattern}): " +
                $"route token(s) {string.Join(", ", missing.Select(m => $"'{{{m}}}'"))} not found on the item.");
        }

        return reg.BindRoute(item);
    }

    /// <summary>
    ///     Routes the mapping produces, as expanded by the exporter before rendering. Never blocks on async item delegates:
    ///     outside an export (live requests) nothing is precomputed, so route values are bound but not checked against real
    ///     pages.
    /// </summary>
    private HashSet<string>? KnownRoutes(BevelEndpointRegistration reg)
    {
        return exportState.KnownRoutes is not null && exportState.KnownRoutes.TryGetValue(reg, out var set)
            ? set
            : null;
    }

    /// <summary>
    ///     During an export, linking to a mapping excluded from the export would ship a broken link, so it fails the
    ///     export.
    /// </summary>
    private BevelEndpointRegistration Guard(BevelEndpointRegistration reg)
    {
        reg.EnsureResolved();
        if (exportState.Active && exportState.IsExcluded(reg))
            throw new InvalidOperationException(
                $"Bevel: this page links to {reg.DisplayName} ({reg.Pattern}), which is excluded from the static export with ExcludeFromStaticExport(); " +
                "the exported site would contain a broken link. Remove the link or stop excluding the route.");
        return reg;
    }

    private static string FormatKnown(HashSet<string>? known)
    {
        if (known is null) return "(unknown)";
        // Sorted first: the set is unordered, and diagnostics must read the same on every run.
        var list = known.Order(StringComparer.Ordinal).Take(8).ToList();
        return string.Join(", ", list) + (known.Count > list.Count ? $", … ({known.Count} total)" : "");
    }

    private static string Describe(IEnumerable<BevelEndpointRegistration> regs)
    {
        var parts = regs
            .Select(r => $"{r.DisplayName} {r.Pattern}" + (r.ItemType is null ? "" : $" [{r.ItemType.Name}]")).ToList();
        return parts.Count == 0 ? "(none)" : string.Join("; ", parts);
    }
}
