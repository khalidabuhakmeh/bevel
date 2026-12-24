using System.Collections.Concurrent;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Bevel;

/// <summary>
///     Represents a single concrete static output route discovered from a Bevel static endpoint.
/// </summary>
internal sealed record BevelStaticRouteEntry(
    string Route,
    Func<IServiceProvider, HttpContext, CancellationToken, Task<IResult>> ExecuteAsync,
    object? Item = null);

/// <summary>Marks a Bevel-created alias endpoint (<c>.html</c>, <c>/index.html</c>).</summary>
internal sealed class BevelAliasMarker;

/// <summary>Marks the extra first-page root endpoint of <c>MapStaticPaged(mapFirstPageAtRoot: true)</c>.</summary>
internal sealed class BevelPagedRootMarker;

/// <summary>
///     Represents a registered static endpoint definition capable of expanding into one or more concrete routes.
///     <see cref="Pattern" />/<see cref="Template" /> are the <em>full</em> routes: when the mapping lives in a route
///     group they include the group
///     prefix, derived from the built endpoint (so live URLs, export paths, links and the route table agree).
/// </summary>
internal sealed class BevelEndpointRegistration
{
    private readonly string _declaredPattern;
    private readonly BevelRouteTemplate? _declaredTemplate;
    private readonly Func<IServiceProvider, CancellationToken, Task<IReadOnlyList<BevelStaticRouteEntry>>> _expand;

    private Resolved? _resolved;

    /// <summary>
    ///     Optional bounded expansion (dev tools): produces at most <c>maxItems</c> entries and stops reading its source
    ///     there. Null means the mapping can only expand in full.
    /// </summary>
    internal Func<IServiceProvider, int, CancellationToken, Task<IReadOnlyList<BevelStaticRouteEntry>>>? ExpandLimited
    {
        get;
        init;
    }

    public BevelEndpointRegistration(
        string pattern,
        Func<IServiceProvider, CancellationToken, Task<IReadOnlyList<BevelStaticRouteEntry>>> expandAsync,
        Type? componentType = null,
        Type? itemType = null,
        BevelRouteTemplate? template = null)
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
    public BevelRouteTemplate? Template => Resolve(false).Template;

    /// <summary>The full route pattern (including any group prefix).</summary>
    public string Pattern => Resolve(false).Pattern;

    /// <summary>Full first-page root route for paged mappings with <c>mapFirstPageAtRoot</c>.</summary>
    internal string? RootRoute => Resolve(false).RootRoute;

    /// <summary>Declared first-page route (before any group prefix), for paged mappings.</summary>
    internal string? DeclaredRootRoute { get; set; }

    /// <summary>
    ///     True when the mapping was created on a <c>RouteGroupBuilder</c> (its prefix must be read from the built
    ///     endpoint).
    /// </summary>
    internal bool IsGrouped { get; set; }

    /// <summary>The registry that caches this registration's built endpoints (null for manually added registrations).</summary>
    internal BevelEndpointRegistry? Registry { get; set; }

    /// <summary>Supplies the application's root route builder (null when not yet known).</summary>
    internal Func<IEndpointRouteBuilder?>? RootAccessor { get; set; }

    /// <summary>
    ///     Route table provenance (e.g. <c>items: BlogPost</c>, <c>single page</c>, <c>handler</c>); null = derived from
    ///     the registration kind.
    /// </summary>
    internal string? Source { get; set; }

    /// <summary>
    ///     Returns the final built endpoints of this mapping (primary, aliases, paged root). Throws when a grouped
    ///     mapping's root is unknown.
    /// </summary>
    internal Func<IReadOnlyList<Endpoint>>? EndpointSource { get; set; }

    /// <summary>Overrides how an item/values object binds to a concrete route (paged mappings send page 1 to the root route).</summary>
    internal Func<object, string>? Binder { get; set; }

    /// <summary>True when a live endpoint of this mapping carries <c>ExcludeFromStaticExport()</c>.</summary>
    internal bool IsExcludedFromExport
        => EndpointSource?.Invoke().Any(static e => e.Metadata.GetOrderedMetadata<BevelExportMetadata>()
            .Any(static m => m.Behavior == BevelExportBehavior.Exclude)) ?? false;

    /// <summary>Fingerprint metadata attached to this mapping's endpoints, if any.</summary>
    internal BevelFingerprintAssetMetadata? FingerprintMetadata
        => EndpointSource?.Invoke()
            .SelectMany(static e => e.Metadata.GetOrderedMetadata<BevelFingerprintAssetMetadata>())
            .LastOrDefault();

    /// <summary>Human readable page name for diagnostics.</summary>
    public string DisplayName => ComponentType?.Name ?? "(handler)";

    public Func<IServiceProvider, CancellationToken, Task<IReadOnlyList<BevelStaticRouteEntry>>> ExpandAsync =>
        (sp, ct) =>
        {
            var resolved = Resolve(true);
            if (resolved.Error is not null) throw new InvalidOperationException(resolved.Error);
            return _expand(sp, ct);
        };

    /// <summary>
    ///     Expands to at most <paramref name="maxItems" /> entries, stopping the underlying enumeration early and honouring
    ///     cancellation. Callers that need every route use <see cref="ExpandAsync" />.
    /// </summary>
    internal async Task<IReadOnlyList<BevelStaticRouteEntry>> ExpandBoundedAsync(IServiceProvider sp, int maxItems,
        CancellationToken ct)
    {
        var resolved = Resolve(true);
        if (resolved.Error is not null) throw new InvalidOperationException(resolved.Error);
        if (ExpandLimited is not null) return await ExpandLimited(sp, maxItems, ct);
        var all = await _expand(sp, ct);
        return all.Count <= maxItems ? all : all.Take(maxItems).ToList();
    }

    /// <summary>Concrete route for <paramref name="itemOrValues" /> using this registration's template.</summary>
    internal string BindRoute(object itemOrValues)
    {
        return Binder is not null ? Binder(itemOrValues) : Template!.Bind(itemOrValues);
    }

    /// <summary>
    ///     Throws when a grouped mapping's full route cannot be determined yet (instead of silently using the unprefixed
    ///     route).
    /// </summary>
    internal void EnsureResolved()
    {
        Resolve(true);
    }

    private IReadOnlyList<Endpoint>? _uncachedEndpoints;

    /// <summary>
    ///     Only for registrations without a registry (created outside MapStatic; MapStatic always sets
    ///     <see cref="Registry" />). Reading <c>DataSources.Endpoints</c> rebuilds every Minimal API endpoint, so the
    ///     result is computed once and memoized.
    /// </summary>
    private IReadOnlyList<Endpoint> UncachedEndpoints(IEndpointRouteBuilder root)
    {
        return _uncachedEndpoints ??= root.DataSources.SelectMany(static d => d.Endpoints)
            .Where(e => ReferenceEquals(e.Metadata.GetMetadata<BevelEndpointMarker>()?.Registration, this)).ToList();
    }

    private Resolved Resolve(bool strict)
    {
        if (_resolved is not null) return _resolved;

        var declared = new Resolved(_declaredPattern, _declaredTemplate, DeclaredRootRoute, null);
        var accessor = RootAccessor;
        if (accessor is null) return _resolved = declared; // manually added registration: nothing to derive

        var root = accessor();
        if (root is null)
        {
            if (!IsGrouped) return declared;

            var message =
                $"Bevel could not determine the route group prefix of {DisplayName} ('{_declaredPattern}') because the application's endpoint builder is not available yet. " +
                "Start the host, or call ExportStaticSiteAsync() on the WebApplication.";
            if (strict) throw new InvalidOperationException(message);
            return declared;
        }

        var built = (Registry?.EndpointsOf(root, this) ?? UncachedEndpoints(root))
            .OfType<RouteEndpoint>().ToList();
        var primary = built.FirstOrDefault(static e =>
            e.Metadata.GetMetadata<BevelAliasMarker>() is null &&
            e.Metadata.GetMetadata<BevelPagedRootMarker>() is null);
        if (primary?.RoutePattern.RawText is not { } finalRaw)
        {
            if (!IsGrouped) return declared;
            var message =
                $"Bevel could not find the built endpoint for {DisplayName} ('{_declaredPattern}') to read its route group prefix.";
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
            var message =
                $"Bevel could not relate the built route '{finalRaw}' to the mapped pattern '{_declaredPattern}'.";
            if (strict) throw new InvalidOperationException(message);
            return declared;
        }

        var error = prefix.Contains('{')
            ? $"The route group prefix '{prefix}' of {DisplayName} contains route parameters, which cannot be exported statically. Use a fixed group prefix."
            : null;

        var full = live == "/" ? prefix.Length == 0 ? "/" : prefix : prefix + _declaredPattern;
        var fullTemplate = _declaredTemplate is null
            ? null
            : new BevelRouteTemplate(prefix + _declaredTemplate.Pattern);

        var rootRoute = DeclaredRootRoute;
        var pagedRoot = built.FirstOrDefault(static e => e.Metadata.GetMetadata<BevelPagedRootMarker>() is not null
                                                         && e.Metadata.GetMetadata<BevelAliasMarker>() is null);
        if (pagedRoot?.RoutePattern.RawText is { } rootRaw) rootRoute = BevelRouteTemplate.NormalizeRoute(rootRaw);

        return _resolved = new Resolved(full, fullTemplate, rootRoute, error);
    }

    private sealed record Resolved(string Pattern, BevelRouteTemplate? Template, string? RootRoute, string? Error);
}

/// <summary>
///     Registry of all static page and file builders registered on an ASP.NET Core application.
///     Can be injected into endpoints (such as <c>/sitemap.xml</c>) or driven by the static exporter.
/// </summary>
public sealed class BevelEndpointRegistry
{
    private readonly object _gate = new();
    private readonly List<BevelEndpointRegistration> _registrations = [];

    /// <summary>
    ///     The application's root endpoint route builder, captured from the first non-group mapping, the pipeline, or
    ///     <c>ExportStaticSiteAsync</c>.
    /// </summary>
    internal IEndpointRouteBuilder? RootRouteBuilder { get; set; }

    /// <summary>
    ///     The registrations as an immutable array, shared by every reader until the next <see cref="Add" />.
    /// </summary>
    internal IReadOnlyList<BevelEndpointRegistration> Registrations => Snapshot.Items;

    /// <summary>
    ///     The current registrations plus the link-resolution caches derived from exactly that set. A new snapshot (and so
    ///     empty caches) replaces it on every <see cref="Add" />, so a cache entry can never outlive the registrations it
    ///     was computed from. Safe for concurrent readers.
    /// </summary>
    internal RegistrationSnapshot Snapshot
    {
        get
        {
            var snap = Volatile.Read(ref _snapshot);
            if (snap is not null) return snap;
            lock (_gate)
            {
                return _snapshot ??= new RegistrationSnapshot(_registrations.ToArray());
            }
        }
    }

    private RegistrationSnapshot? _snapshot;

    internal sealed class RegistrationSnapshot(BevelEndpointRegistration[] items)
    {
        public BevelEndpointRegistration[] Items { get; } = items;

        /// <summary>Item runtime type to the single mapping <c>Links.To(item)</c> resolves to (only successes are cached).</summary>
        public ConcurrentDictionary<Type, BevelEndpointRegistration> ItemTargets { get; } = new();

        /// <summary>Page component type to its mappings (only non-empty results are cached).</summary>
        public ConcurrentDictionary<Type, BevelEndpointRegistration[]> ByComponent { get; } = new();

        /// <summary>(page, item/values type) to the single mapping that item binds to (only successes are cached).</summary>
        public ConcurrentDictionary<(Type Page, Type Item), BevelEndpointRegistration> PageItemTargets { get; } = new();
    }

    internal void Add(BevelEndpointRegistration registration)
    {
        ArgumentNullException.ThrowIfNull(registration);
        lock (_gate)
        {
            _registrations.Add(registration);
            Volatile.Write(ref _snapshot, null);
            _version++;
            _endpointCache = null;
        }
    }

    private int _version;
    private EndpointCache? _endpointCache;

    private sealed record EndpointCache(
        IEndpointRouteBuilder Root,
        EndpointDataSource[] Sources,
        int Version,
        Dictionary<BevelEndpointRegistration, List<Endpoint>> ByRegistration);

    /// <summary>
    ///     Final endpoints of <paramref name="registration" />. <c>RouteEndpointDataSource.Endpoints</c> rebuilds every
    ///     Minimal API endpoint (request delegate factory, expression compilation) on each read, so all Bevel endpoints
    ///     are read once and cached. The cache is dropped when a Bevel mapping is added or the application's data source
    ///     list changes.
    /// </summary>
    internal IReadOnlyList<Endpoint> EndpointsOf(IEndpointRouteBuilder root, BevelEndpointRegistration registration)
    {
        lock (_gate)
        {
            var sources = root.DataSources.ToArray();
            var cache = _endpointCache;
            if (cache is null || !ReferenceEquals(cache.Root, root) || cache.Version != _version ||
                !cache.Sources.AsSpan().SequenceEqual(sources))
            {
                var map = new Dictionary<BevelEndpointRegistration, List<Endpoint>>();
                foreach (var endpoint in sources.SelectMany(static d => d.Endpoints))
                {
                    if (endpoint.Metadata.GetMetadata<BevelEndpointMarker>()?.Registration is not { } owner) continue;
                    if (!map.TryGetValue(owner, out var list)) map[owner] = list = [];
                    list.Add(endpoint);
                }

                cache = _endpointCache = new EndpointCache(root, sources, _version, map);
            }

            return cache.ByRegistration.TryGetValue(registration, out var found) ? found : [];
        }
    }

    /// <summary>Drops cached endpoints so the next lookup reads the real, current endpoints (called at export start).</summary>
    internal void InvalidateEndpointCache()
    {
        lock (_gate)
        {
            _endpointCache = null;
        }
    }

    /// <summary>Registrations excluded from export, evaluated once (one endpoint read for all of them).</summary>
    internal HashSet<BevelEndpointRegistration> ExcludedRegistrations()
    {
        return Registrations.Where(static r => r.IsExcludedFromExport).ToHashSet();
    }

    /// <summary>
    ///     Materializes every concrete route across all registered static endpoints.
    /// </summary>
    internal async Task<IReadOnlyList<BevelStaticRouteEntry>> ResolveEntriesAsync(
        IServiceProvider services,
        CancellationToken cancellationToken = default)
    {
        var results = new List<BevelStaticRouteEntry>();
        var excluded = ExcludedRegistrations();
        foreach (var registration in Registrations)
        {
            if (excluded.Contains(registration)) continue;

            var entries = await registration.ExpandAsync(services, cancellationToken);
            results.AddRange(entries);
        }

        return results;
    }

    /// <summary>
    ///     Returns all concrete exported route paths (useful for generating <c>sitemap.xml</c>). For per-route details,
    ///     including excluded routes, use <see cref="GetRoutesAsync" />.
    /// </summary>
    public async Task<IReadOnlyList<string>> GetAllRoutesAsync(
        IServiceProvider services,
        CancellationToken cancellationToken = default)
    {
        var entries = await ResolveEntriesAsync(services, cancellationToken);
        return entries.Select(static e => e.Route).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }

    /// <summary>
    ///     Returns metadata for every concrete route, including routes excluded from export
    ///     (<see cref="BevelRouteInfo.IsExported" /> is false). Alias endpoints are not listed. The 404 page is a normal
    ///     page route; add-ons such as sitemaps should skip it themselves.
    /// </summary>
    public async Task<IReadOnlyList<BevelRouteInfo>> GetRoutesAsync(
        IServiceProvider services,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(services);
        var results = new List<BevelRouteInfo>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var excluded = ExcludedRegistrations();
        foreach (var registration in Registrations)
        {
            var exported = !excluded.Contains(registration);
            var isPage = registration.ComponentType is not null;
            var entries = await registration.ExpandAsync(services, cancellationToken);
            foreach (var entry in entries)
            {
                if (exported && !seen.Add(entry.Route)) continue;
                var contentType = isPage ? "text/html" : InferContentType(entry.Route);
                var itemType = registration.ItemType;
                results.Add(new BevelRouteInfo(entry.Route, isPage, contentType, exported,
                    registration.ComponentType, itemType, entry.Item));
            }
        }

        return results;
    }

    private static readonly Microsoft.AspNetCore.StaticFiles.FileExtensionContentTypeProvider ContentTypes = new();

    private static string? InferContentType(string route)
    {
        return ContentTypes.TryGetContentType(route, out var type) ? type : null;
    }
}

/// <summary>
///     Describes one concrete route known to a <see cref="BevelEndpointRegistry" />.
/// </summary>
/// <param name="Path">The route path, e.g. <c>/posts/hello/</c>.</param>
/// <param name="IsPage">True for Razor page routes (<c>MapStatic&lt;TPage&gt;</c>, <c>MapStaticPaged</c>).</param>
/// <param name="ContentType"><c>text/html</c> for pages; for handler routes inferred from the file extension, else null.</param>
/// <param name="IsExported">False when the mapping is excluded with <c>ExcludeFromStaticExport()</c>.</param>
/// <param name="PageType">The Razor component type, or null for handler routes.</param>
/// <param name="ItemType">Item type of collection mappings (the paged result type for paged mappings), else null.</param>
/// <param name="Item">The item (or page slice) this route renders, else null.</param>
public sealed record BevelRouteInfo(
    string Path,
    bool IsPage,
    string? ContentType,
    bool IsExported,
    Type? PageType,
    Type? ItemType,
    object? Item);

/// <summary>
///     Represents a single page slice when using <c>MapStaticPaged</c>.
/// </summary>
public sealed record BevelPagedResult<T>(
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
