using System.Collections.Concurrent;

namespace Bevel.SocialCards;

/// <summary>
///     Knows which routes <c>MapSocialCards</c>/<c>MapSocialCard</c> generate. Used by <c>&lt;SocialCardMeta /&gt;</c>.
///     Paths returned here exclude the site path base and site URL.
/// </summary>
public sealed class SocialCardUrls
{
    internal sealed class ItemMapping(Type itemType, string pattern, Func<object, bool> included, Func<IReadOnlyList<object?>>? loadItems,
        Func<int, CancellationToken, Task<IReadOnlyList<object?>>>? sampleItems = null)
    {
        private static readonly TimeSpan s_refreshAfterMiss = TimeSpan.FromSeconds(1);
        private readonly Lock _gate = new();
        private HashSet<object>? _members;
        private long _loadedAt;

        public Type ItemType { get; } = itemType;
        public string Pattern { get; } = pattern;

        /// <summary>The core route binder (the one <c>MapStaticItems</c> exports with), so URLs equal exported routes.</summary>
        public BevelRouteTemplate Template { get; } = new(pattern);
        public string? Name { get; set; }

        /// <summary>The selector returns data for the item.</summary>
        public bool Included(object item) => included(item);

        /// <summary>
        ///     The item is in this mapping's items collection. The collection is loaded once and cached; a miss reloads it at most
        ///     once per second so data that changes while the app runs (dev server) is picked up without a load per call.
        /// </summary>
        public bool Contains(object item)
        {
            if (loadItems is null) return true;
            lock (_gate)
            {
                if (_members is { } m && m.Contains(item)) return true;
                var now = Environment.TickCount64;
                if (_members is not null && now - _loadedAt < s_refreshAfterMiss.TotalMilliseconds) return false;
                _members = new HashSet<object>(loadItems().Where(static i => i is not null)!);
                _loadedAt = now;
                return _members.Contains(item);
            }
        }

        /// <summary>The cached items of the mapping (loaded once), or empty when it has no items collection.</summary>
        public IReadOnlyList<object> Members()
        {
            if (loadItems is null) return [];
            lock (_gate)
            {
                if (_members is null)
                {
                    _members = new HashSet<object>(loadItems().Where(static i => i is not null)!);
                    _loadedAt = Environment.TickCount64;
                }

                return _members.ToList();
            }
        }

        /// <summary>
        ///     Dev tools: reads at most <paramref name="max" /> items straight from the source (lazy, honouring
        ///     <paramref name="ct" /> between items). Never reads or fills the membership cache. Falls back to an uncached
        ///     full load only when the mapping was registered without a bounded sampler.
        /// </summary>
        public async Task<IReadOnlyList<object?>> SampleAsync(int max, CancellationToken ct)
        {
            if (max <= 0) return [];
            if (sampleItems is not null) return await sampleItems(max, ct).ConfigureAwait(false);
            if (loadItems is null) return [];
            return loadItems().Take(max).ToList();
        }

        /// <summary>
        ///     Dev tools membership check. <c>true</c>: the item is in the mapping's items (or the mapping has no collection).
        ///     <c>false</c>: a scan of fewer than <paramref name="bound" /> items did not find it. <c>null</c>: the bound was
        ///     reached without finding it (unknown). An already-loaded membership cache is read; it is never loaded or filled
        ///     here, and a cold scan is bounded and cancellable.
        /// </summary>
        public async Task<bool?> ContainsForDevToolsAsync(object item, int bound, CancellationToken ct)
        {
            if (loadItems is null) return true;
            lock (_gate)
            {
                if (_members is { } m && m.Contains(item)) return true;
            }

            ct.ThrowIfCancellationRequested();
            var read = await SampleAsync(bound, ct).ConfigureAwait(false);
            foreach (var i in read)
            {
                ct.ThrowIfCancellationRequested();
                if (i is not null && EqualityComparer<object>.Default.Equals(i, item)) return true;
            }

            return read.Count >= bound ? null : false;
        }

        public bool Covers(object item, string? name) =>
            ItemType.IsInstanceOfType(item)
            && (name is null || string.Equals(Name, name, StringComparison.OrdinalIgnoreCase))
            && Contains(item);
    }

    private readonly ConcurrentQueue<ItemMapping> _items = new();
    private readonly ConcurrentDictionary<string, byte> _routes = new(StringComparer.OrdinalIgnoreCase);

    internal ItemMapping RegisterItems(Type itemType, string pattern, Func<object, bool> included, Func<IReadOnlyList<object?>>? loadItems = null,
        Func<int, CancellationToken, Task<IReadOnlyList<object?>>>? sampleItems = null)
    {
        var mapping = new ItemMapping(itemType, pattern, included, loadItems, sampleItems);
        _items.Enqueue(mapping);
        return mapping;
    }

    internal void RegisterRoute(string route) => _routes[route] = 0;

    /// <summary>Dev tools: registered item mappings (name, pattern, item type); no item data is loaded.</summary>
    internal IReadOnlyList<(string? Name, string Pattern, Type ItemType)> DescribeMappings() =>
        _items.Select(static m => (m.Name, m.Pattern, m.ItemType)).ToList();

    /// <summary>Dev tools: registered single card routes.</summary>
    internal IReadOnlyList<string> DescribeRoutes() => _routes.Keys.Order(StringComparer.Ordinal).ToList();

    /// <summary>Most items read from one mapping's source when the dev tools confirm an item is a member.</summary>
    internal const int DevToolsMembershipBound = 10_000;

    internal enum DevToolsBindStatus { Bound, NotCovered, Unknown }

    /// <summary>Result of <see cref="TryBindForDevTools" />: the bound URL and the mapping chosen (both only when <c>Bound</c>).</summary>
    internal readonly record struct DevToolsBindResult(DevToolsBindStatus Status, string? Url = null, string? MappingName = null, string? Pattern = null);

    /// <summary>
    ///     Dev tools: the card route for a page's item. Mappings are matched by item type and include predicate, then
    ///     membership is confirmed with a bounded (<see cref="DevToolsMembershipBound" /> items), cancellable scan that never
    ///     fills the membership cache (an already-filled cache is used without enumerating). Throws BEVEL109 when several
    ///     member mappings match, like <see cref="ForItem" />. <c>Unknown</c> means no mapping was confirmed and at least one
    ///     hit the bound.
    /// </summary>
    internal async Task<DevToolsBindResult> TryBindForDevTools(object item, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(item);
        ItemMapping? found = null;
        List<ItemMapping>? all = null;
        var unknown = false;
        foreach (var m in _items)
        {
            if (!m.ItemType.IsInstanceOfType(item) || !m.Included(item)) continue;
            switch (await m.ContainsForDevToolsAsync(item, DevToolsMembershipBound, ct).ConfigureAwait(false))
            {
                case true:
                    if (found is null) found = m;
                    else (all ??= [found]).Add(m);
                    break;
                case null:
                    unknown = true;
                    break;
            }
        }

        if (all is not null) throw Ambiguous(item, all);
        if (found is not null) return new(DevToolsBindStatus.Bound, found.Template.Bind(item), found.Name, found.Pattern);
        return new(unknown ? DevToolsBindStatus.Unknown : DevToolsBindStatus.NotCovered);
    }

    /// <summary>
    ///     Dev tools: up to <paramref name="max" /> concrete card routes (single routes first, then mapped items) and whether
    ///     more exist. Item sources are enumerated lazily, stopping once <c>max + 1</c> routes are known; the membership
    ///     cache is neither read nor filled. Cancellation is checked between items and surfaces as
    ///     <see cref="OperationCanceledException" />. Items skipped by a mapping's include predicate count toward the read
    ///     bound; when a source hits its bound without proving a surplus, <c>HasMore</c> is conservatively <c>true</c>.
    /// </summary>
    internal (IReadOnlyList<string> Routes, bool HasMore) SampleCards(int max, CancellationToken ct)
    {
        var routes = new List<string>();
        var hasMore = false;
        foreach (var r in DescribeRoutes())
        {
            ct.ThrowIfCancellationRequested();
            if (routes.Count > max) break;
            routes.Add(r);
        }

        foreach (var m in _items)
        {
            if (routes.Count > max) break;
            ct.ThrowIfCancellationRequested();
            var bound = max + 1 - routes.Count;
            var read = m.SampleAsync(bound, ct).GetAwaiter().GetResult();
            foreach (var item in read)
            {
                ct.ThrowIfCancellationRequested();
                if (item is not null && m.Included(item) && m.Template.Bind(item) is { Length: > 0 } route)
                    routes.Add(route);
            }

            if (read.Count >= bound) hasMore = true;
        }

        if (routes.Count > max)
        {
            routes.RemoveRange(max, routes.Count - max);
            hasMore = true;
        }

        return (routes, hasMore);
    }

    private static BevelSocialCardException Ambiguous(object item, List<ItemMapping> all) =>
        new(Internal.Diagnostics.AmbiguousMapping,
            $"{item.GetType().Name} is generated by {all.Count} MapSocialCards mappings ({string.Join(", ", all.Select(static m => m.Name is { } n ? $"'{n}' {m.Pattern}" : m.Pattern))}). " +
            "Name the mappings with WithName(\"...\") and pass the name (<SocialCardMeta Mapping=\"...\" /> or ForItem(item, name)).");

    /// <summary>
    ///     The route of the card generated for <paramref name="item"/> (for example <c>/cards/hello.png</c>), or <c>null</c>
    ///     when the item is skipped (its selector returned <c>null</c>) or is not covered by any mapping. Only mappings whose
    ///     items include the item are considered. When several mappings generate a card for it, pass
    ///     <paramref name="mapping"/> (a name set with <c>WithName</c>); otherwise this throws BEVEL109.
    /// </summary>
    /// <param name="item">The item.</param>
    /// <param name="mapping">Optional mapping name that selects between mappings covering the same item.</param>
    public string? ForItem(object item, string? mapping = null)
    {
        ArgumentNullException.ThrowIfNull(item);
        ItemMapping? found = null;
        List<ItemMapping>? all = null;
        foreach (var m in _items)
        {
            if (!m.Covers(item, mapping) || !m.Included(item)) continue;
            if (found is null) { found = m; continue; }
            (all ??= [found]).Add(m);
        }

        if (all is not null) throw Ambiguous(item, all);
        return found is null ? null : found.Template.Bind(item);
    }

    /// <summary><c>true</c> when the item is covered by a mapping whose selector returned <c>null</c> for it (skipped), and by no mapping that generates it.</summary>
    public bool IsSkipped(object item)
    {
        ArgumentNullException.ThrowIfNull(item);
        var covered = false;
        foreach (var m in _items)
        {
            if (!m.Covers(item, null)) continue;
            covered = true;
            if (m.Included(item)) return false;
        }

        return covered;
    }

    /// <summary><c>true</c> when <paramref name="routePath"/> was mapped with <c>MapSocialCard</c> (single route).</summary>
    public bool IsGeneratedRoute(string routePath)
    {
        ArgumentNullException.ThrowIfNull(routePath);
        return _routes.ContainsKey(routePath.StartsWith('/') ? routePath : "/" + routePath);
    }
}
