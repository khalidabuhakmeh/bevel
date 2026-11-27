using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Strop;

/// <summary>
/// Represents a single concrete static output route discovered from a Strop static endpoint.
/// </summary>
internal sealed record StropStaticRouteEntry(
    string Route,
    Func<IServiceProvider, HttpContext, CancellationToken, Task<IResult>> ExecuteAsync);

/// <summary>Marks a Strop-created alias endpoint (<c>.html</c>, <c>/index.html</c>).</summary>
internal sealed class StropAliasMarker;

/// <summary>Marks the extra first-page root endpoint of <c>MapStaticPaged(mapFirstPageAtRoot: true)</c>.</summary>
internal sealed class StropPagedRootMarker;

/// <summary>
/// Represents a registered static endpoint definition capable of expanding into one or more concrete routes.
/// <see cref="Pattern"/>/<see cref="Template"/> are the <em>full</em> routes: when the mapping lives in a route group they include the group
/// prefix, derived from the built endpoint (so live URLs, export paths, links and the route table agree).
/// </summary>
internal sealed class StropEndpointRegistration
{
    private readonly string _declaredPattern;
    private readonly StropRouteTemplate? _declaredTemplate;
    private readonly Func<IServiceProvider, CancellationToken, Task<IReadOnlyList<StropStaticRouteEntry>>> _expand;
    private Resolved? _resolved;

    private sealed record Resolved(string Pattern, StropRouteTemplate? Template, string? RootRoute, string? Error);

    public StropEndpointRegistration(
        string pattern,
        Func<IServiceProvider, CancellationToken, Task<IReadOnlyList<StropStaticRouteEntry>>> expandAsync,
        Type? componentType = null,
        Type? itemType = null,
        StropRouteTemplate? template = null)
    {
        _declaredPattern = pattern;
        _expand = expandAsync;
        ComponentType = componentType;
        ItemType = itemType;
        _declaredTemplate = template;
    }

    /// <summary>Razor page component rendered by this mapping, when known.</summary>
    public Type? ComponentType { get; }

    /// <summary>Item (model) type for collection mappings (<c>MapStatic&lt;TPage&gt;(pattern, items)</c>), otherwise null.</summary>
    public Type? ItemType { get; }

    /// <summary>Parsed full route template (including any group prefix) for collection mappings.</summary>
    public StropRouteTemplate? Template => Resolve(strict: false).Template;

    /// <summary>The full route pattern (including any group prefix).</summary>
    public string Pattern => Resolve(strict: false).Pattern;

    /// <summary>Full first-page root route for paged mappings with <c>mapFirstPageAtRoot</c>.</summary>
    internal string? RootRoute => Resolve(strict: false).RootRoute;

    /// <summary>Declared first-page route (before any group prefix), for paged mappings.</summary>
    internal string? DeclaredRootRoute { get; set; }

    /// <summary>True when the mapping was created on a <c>RouteGroupBuilder</c> (its prefix must be read from the built endpoint).</summary>
    internal bool IsGrouped { get; set; }

    /// <summary>Supplies the application's root route builder (null when not yet known).</summary>
    internal Func<IEndpointRouteBuilder?>? RootAccessor { get; set; }

    /// <summary>Route table provenance (e.g. <c>items: BlogPost</c>, <c>single page</c>, <c>handler</c>); null = derived from the registration kind.</summary>
    internal string? Source { get; set; }

    private Func<IReadOnlyList<Endpoint>>? _endpointSource;

    /// <summary>Returns the final built endpoints of this mapping (primary, aliases, paged root). Throws when a grouped mapping's root is unknown.</summary>
    internal Func<IReadOnlyList<Endpoint>>? EndpointSource
    {
        get => _endpointSource;
        set => _endpointSource = value;
    }

    /// <summary>Overrides how an item/values object binds to a concrete route (paged mappings send page 1 to the root route).</summary>
    internal Func<object, string>? Binder { get; set; }

    /// <summary>Concrete route for <paramref name="itemOrValues"/> using this registration's template.</summary>
    internal string BindRoute(object itemOrValues) => Binder is not null ? Binder(itemOrValues) : Template!.Bind(itemOrValues);

    /// <summary>True when a live endpoint of this mapping carries <c>ExcludeFromStaticExport()</c>.</summary>
    internal bool IsExcludedFromExport
        => EndpointSource?.Invoke().Any(static e => e.Metadata.GetOrderedMetadata<Strop.StropExportMetadata>()
            .Any(static m => m.Behavior == Strop.StropExportBehavior.Exclude)) ?? false;

    /// <summary>Human readable page name for diagnostics.</summary>
    public string DisplayName => ComponentType?.Name ?? "(handler)";

    public Func<IServiceProvider, CancellationToken, Task<IReadOnlyList<StropStaticRouteEntry>>> ExpandAsync => (sp, ct) =>
    {
        var resolved = Resolve(strict: true);
        if (resolved.Error is not null)
        {
            throw new InvalidOperationException(resolved.Error);
        }
        return _expand(sp, ct);
    };

    /// <summary>Throws when a grouped mapping's full route cannot be determined yet (instead of silently using the unprefixed route).</summary>
    internal void EnsureResolved() => Resolve(strict: true);

    private Resolved Resolve(bool strict)
    {
        if (_resolved is not null)
        {
            return _resolved;
        }

        var declared = new Resolved(_declaredPattern, _declaredTemplate, DeclaredRootRoute, null);
        var accessor = RootAccessor;
        if (accessor is null)
        {
            return _resolved = declared; // manually added registration: nothing to derive
        }

        var root = accessor();
        if (root is null)
        {
            if (!IsGrouped)
            {
                return declared;
            }

            var message = $"Strop could not determine the route group prefix of {DisplayName} ('{_declaredPattern}') because the application's endpoint builder is not available yet. " +
                          "Start the host, or call ExportStaticSiteAsync() on the WebApplication.";
            if (strict) throw new InvalidOperationException(message);
            return declared;
        }

        var built = root.DataSources.SelectMany(static d => d.Endpoints).OfType<RouteEndpoint>()
            .Where(e => ReferenceEquals(e.Metadata.GetMetadata<StropEndpointMarker>()?.Registration, this)).ToList();
        var primary = built.FirstOrDefault(static e =>
            e.Metadata.GetMetadata<StropAliasMarker>() is null && e.Metadata.GetMetadata<StropPagedRootMarker>() is null);
        if (primary?.RoutePattern.RawText is not { } finalRaw)
        {
            if (!IsGrouped) return declared;
            var message = $"Strop could not find the built endpoint for {DisplayName} ('{_declaredPattern}') to read its route group prefix.";
            if (strict) throw new InvalidOperationException(message);
            return declared;
        }

        var live = _declaredTemplate?.LiveRoutePattern ?? _declaredPattern;
        string prefix;
        if (live == "/")
        {
            prefix = finalRaw == "/" ? "" : finalRaw.TrimEnd('/');
        }
        else if (finalRaw.EndsWith(live, StringComparison.OrdinalIgnoreCase))
        {
            prefix = finalRaw[..^live.Length];
        }
        else
        {
            var message = $"Strop could not relate the built route '{finalRaw}' to the mapped pattern '{_declaredPattern}'.";
            if (strict) throw new InvalidOperationException(message);
            return declared;
        }

        string? error = prefix.Contains('{')
            ? $"The route group prefix '{prefix}' of {DisplayName} contains route parameters, which cannot be exported statically. Use a fixed group prefix."
            : null;

        var full = live == "/" ? (prefix.Length == 0 ? "/" : prefix) : prefix + _declaredPattern;
        var fullTemplate = _declaredTemplate is null ? null : new StropRouteTemplate(prefix + _declaredTemplate.Pattern);

        string? rootRoute = DeclaredRootRoute;
        var pagedRoot = built.FirstOrDefault(static e => e.Metadata.GetMetadata<StropPagedRootMarker>() is not null
                                                          && e.Metadata.GetMetadata<StropAliasMarker>() is null);
        if (pagedRoot?.RoutePattern.RawText is { } rootRaw)
        {
            rootRoute = StropRouteTemplate.NormalizeRoute(rootRaw);
        }

        return _resolved = new Resolved(full, fullTemplate, rootRoute, error);
    }
}

/// <summary>
/// Registry of all static page and file builders registered on an ASP.NET Core application.
/// Can be injected into endpoints (such as <c>/sitemap.xml</c>) or driven by the static exporter.
/// </summary>
public sealed class StropEndpointRegistry
{
    private readonly List<StropEndpointRegistration> _registrations = [];
    private readonly object _gate = new();

    /// <summary>The application's root endpoint route builder, captured from the first non-group mapping, the pipeline, or <c>ExportStaticSiteAsync</c>.</summary>
    internal IEndpointRouteBuilder? RootRouteBuilder { get; set; }

    internal IReadOnlyList<StropEndpointRegistration> Registrations
    {
        get
        {
            lock (_gate)
            {
                return _registrations.ToList();
            }
        }
    }

    internal void Add(StropEndpointRegistration registration)
    {
        ArgumentNullException.ThrowIfNull(registration);
        lock (_gate)
        {
            _registrations.Add(registration);
        }
    }

    /// <summary>
    /// Materializes every concrete route across all registered static endpoints.
    /// </summary>
    internal async Task<IReadOnlyList<StropStaticRouteEntry>> ResolveEntriesAsync(
        IServiceProvider services,
        CancellationToken cancellationToken = default)
    {
        var results = new List<StropStaticRouteEntry>();
        foreach (var registration in Registrations)
        {
            if (registration.IsExcludedFromExport)
            {
                continue;
            }

            var entries = await registration.ExpandAsync(services, cancellationToken);
            results.AddRange(entries);
        }
        return results;
    }

    /// <summary>
    /// Returns all concrete route paths (useful for generating <c>sitemap.xml</c>).
    /// </summary>
    public async Task<IReadOnlyList<string>> GetAllRoutesAsync(
        IServiceProvider services,
        CancellationToken cancellationToken = default)
    {
        var entries = await ResolveEntriesAsync(services, cancellationToken);
        return entries.Select(static e => e.Route).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }
}

/// <summary>
/// Represents a single page slice when using <c>MapStaticPaged</c>.
/// </summary>
public sealed record StropPagedResult<T>(
    IReadOnlyList<T> Items,
    int PageNumber,
    int PageSize,
    int TotalItems,
    int TotalPages)
{
    /// <summary>True when a previous page exists.</summary>
    public bool HasPrevious => PageNumber > 1;
    /// <summary>True when a next page exists.</summary>
    public bool HasNext => PageNumber < TotalPages;
    /// <summary>The previous page number, or null on the first page.</summary>
    public int? PreviousPage => HasPrevious ? PageNumber - 1 : null;
    /// <summary>The next page number, or null on the last page.</summary>
    public int? NextPage => HasNext ? PageNumber + 1 : null;
}
