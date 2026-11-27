using System.Collections.Concurrent;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace Strop;

/// <summary>
/// Builds URLs for Strop pages from the mappings registered with <c>MapStatic*</c>.
/// Routes are declared only at the mapping site (e.g. <c>app.MapStatic&lt;PostPage&gt;("/posts/{Slug}", (ISiteData d) =&gt; d.Posts)</c>);
/// links are derived from those mappings, so they cannot drift. Broken links throw, which fails the export.
/// </summary>
public interface ISiteLinks
{
    /// <summary>
    /// URL of <paramref name="item"/>, using the single collection mapping whose item type matches the item's runtime type.
    /// </summary>
    string To(object item);

    /// <summary>
    /// URL of the page rendered by <typeparamref name="TPage"/>. <paramref name="itemOrRouteValues"/> is either an item
    /// of the mapped collection (tokens read from its properties) or route values such as <c>new { Slug = "hello" }</c>
    /// (validated against the pages the mapping actually produces).
    /// </summary>
    string To<TPage>(object itemOrRouteValues) where TPage : IComponent;

    /// <summary>URL of a single static page mapped with <c>MapStatic&lt;TPage&gt;(route)</c>.</summary>
    string To<TPage>() where TPage : IComponent;
}

internal sealed class SiteLinks(
    StropEndpointRegistry registry,
    Strop.StropExportState exportState,
    Microsoft.Extensions.Options.IOptions<StropOptions> options) : ISiteLinks
{
    public string To(object item)
    {
        ArgumentNullException.ThrowIfNull(item);
        var itemType = item.GetType();
        var all = registry.Registrations.Where(static r => r.ItemType is not null && r.Template is not null).ToList();

        var exact = all.Where(r => r.ItemType == itemType).ToList();
        var candidates = exact.Count > 0 ? exact : all.Where(r => r.ItemType!.IsAssignableFrom(itemType)).ToList();

        if (candidates.Count == 0)
        {
            throw new InvalidOperationException(
                $"Strop cannot create a link for '{itemType.Name}': no MapStatic mapping renders that type. " +
                $"Map one with app.MapStatic<TPage>(\"/pattern/{{Token}}\", (IMyData d) => d.Items). " +
                $"Mapped item types: {Describe(all)}.");
        }

        if (candidates.Count > 1)
        {
            throw new InvalidOperationException(
                $"Strop found {candidates.Count} mappings that render '{itemType.Name}': {Describe(candidates)}. " +
                "Use Links.To<TPage>(item) to choose one.");
        }

        return Format(BindItem(Guard(candidates[0]), item));
    }

    public string To<TPage>(object itemOrRouteValues) where TPage : IComponent
    {
        ArgumentNullException.ThrowIfNull(itemOrRouteValues);
        var pages = PagesFor<TPage>();
        var valuesType = itemOrRouteValues.GetType();

        var itemMatches = pages.Where(r => r.ItemType is not null && r.Template is not null && r.ItemType.IsAssignableFrom(valuesType)).ToList();
        if (itemMatches.Count > 1)
        {
            itemMatches = itemMatches.Where(r => r.ItemType == valuesType).ToList();
        }

        if (itemMatches.Count == 1)
        {
            return Format(BindItem(Guard(itemMatches[0]), itemOrRouteValues));
        }

        var templated = pages.Where(static r => r.Template is { HasTokens: true }).ToList();
        if (templated.Count == 0)
        {
            throw new InvalidOperationException(
                $"Strop: {typeof(TPage).Name} is mapped as {Describe(pages)} which has no route tokens; use Links.To<{typeof(TPage).Name}>().");
        }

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
        {
            throw new InvalidOperationException(
                $"Strop: route values for {typeof(TPage).Name} match several mappings: {Describe(templated)}.");
        }

        throw new InvalidOperationException(
            $"Strop cannot create a link to {typeof(TPage).Name} from '{valuesType.Name}'. {string.Join(" | ", problems)}");
    }

    public string To<TPage>() where TPage : IComponent
    {
        var pages = PagesFor<TPage>();
        var statics = pages.Where(static r => r.Template is null).ToList();
        if (statics.Count == 1) return Format(Guard(statics[0]).Pattern);

        if (statics.Count == 0)
        {
            throw new InvalidOperationException(
                $"Strop: {typeof(TPage).Name} is mapped as a collection ({Describe(pages)}); pass an item or route values: Links.To<{typeof(TPage).Name}>(new {{ ... }}).");
        }

        throw new InvalidOperationException(
            $"Strop: {typeof(TPage).Name} is mapped at several static routes: {Describe(statics)}.");
    }

    /// <summary>Shapes a route as the URL of its exported file for the configured <see cref="StropOptions.OutputStyle"/>.</summary>
    private string Format(string route)
        => Strop.StropOutputPathResolver.ResolveLinkUrl(route, options.Value.OutputStyle);

    private List<StropEndpointRegistration> PagesFor<TPage>()
    {
        var pages = registry.Registrations.Where(static r => r.ComponentType == typeof(TPage)).ToList();
        if (pages.Count == 0)
        {
            throw new InvalidOperationException(
                $"Strop: no MapStatic mapping renders page '{typeof(TPage).Name}'. " +
                $"Map it with app.MapStatic<{typeof(TPage).Name}>(\"/pattern/{{Token}}\", (IMyData d) => d.Items) or app.MapStatic<{typeof(TPage).Name}>(\"/route\"). " +
                $"Mapped pages: {Describe(registry.Registrations)}.");
        }
        return pages;
    }

    private static string BindItem(StropEndpointRegistration reg, object item)
    {
        var missing = reg.Template!.GetMissingTokens(item);
        if (missing.Count > 0)
        {
            throw new InvalidOperationException(
                $"Strop cannot link '{item.GetType().Name}' to {reg.DisplayName} ({reg.Pattern}): " +
                $"route token(s) {string.Join(", ", missing.Select(m => $"'{{{m}}}'"))} not found on the item.");
        }
        return reg.BindRoute(item);
    }

    /// <summary>
    /// Routes the mapping produces, as expanded by the exporter before rendering. Never blocks on async item delegates:
    /// outside an export (live requests) nothing is precomputed, so route values are bound but not checked against real pages.
    /// </summary>
    private HashSet<string>? KnownRoutes(StropEndpointRegistration reg)
        => exportState.KnownRoutes is not null && exportState.KnownRoutes.TryGetValue(reg, out var set) ? set : null;

    /// <summary>During an export, linking to a mapping excluded from the export would ship a broken link, so it fails the export.</summary>
    private StropEndpointRegistration Guard(StropEndpointRegistration reg)
    {
        reg.EnsureResolved();
        if (exportState.Active && reg.IsExcludedFromExport)
        {
            throw new InvalidOperationException(
                $"Strop: this page links to {reg.DisplayName} ({reg.Pattern}), which is excluded from the static export with ExcludeFromStaticExport(); " +
                "the exported site would contain a broken link. Remove the link or stop excluding the route.");
        }
        return reg;
    }

    private static string FormatKnown(HashSet<string>? known)
    {
        if (known is null) return "(unknown)";
        var list = known.Take(8).ToList();
        return string.Join(", ", list) + (known.Count > list.Count ? $", … ({known.Count} total)" : "");
    }

    private static string Describe(IEnumerable<StropEndpointRegistration> regs)
    {
        var parts = regs.Select(r => $"{r.DisplayName} {r.Pattern}" + (r.ItemType is null ? "" : $" [{r.ItemType.Name}]")).ToList();
        return parts.Count == 0 ? "(none)" : string.Join("; ", parts);
    }
}
