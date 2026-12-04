using System.Runtime.CompilerServices;
using Microsoft.Extensions.DependencyInjection;

namespace Bevel;

/// <summary>
///     One concrete route as the dev tools show it. <see cref="Item" /> is held in memory only (it lives as long as the
///     snapshot, <see cref="DevToolsRouteSnapshot.Ttl" />, at most <see cref="DevToolsRouteSnapshot.MaxRows" /> rows) so the
///     matched route's item can be handed to panels in process; it is never serialized, rendered or logged.
/// </summary>
internal sealed record DevToolsRouteRow(
    string Path, string Pattern, bool IsPage, Type? ComponentType, Type? ItemType, string Source,
    string? ContentType, bool IsExported, object? Item = null)
{
    public string? ComponentName => ComponentType?.Name;
    public string? ItemTypeName => ItemType?.Name;

    public BevelRouteInfo ToInfo() => new(Path, IsPage, ContentType, IsExported, ComponentType, ItemType, null);
}

internal sealed record DevToolsRouteSnapshotData(
    IReadOnlyList<DevToolsRouteRow> Rows, IReadOnlyList<BevelRouteInfo> Infos, bool Truncated);

/// <summary>
///     The route list shared by <see cref="RoutesPanel" /> and <see cref="DevToolsRouteMatcher" /> (D3). It is computed
///     once and reused for <see cref="Ttl" />; concurrent callers share one in-flight computation (single-flight), which
///     runs under its own timeout and is not cancelled by any one caller. Enumeration stops once
///     <see cref="MaxRows" /> + 1 rows are produced (the extra one only detects truncation), so at most
///     <see cref="MaxRows" /> rows are kept and matched. A failed computation is not cached.
/// </summary>
internal sealed class DevToolsRouteSnapshot(
    Func<CancellationToken, IAsyncEnumerable<DevToolsRouteRow>> source,
    Func<TimeSpan> timeout,
    TimeProvider? clock = null)
{
    public const int MaxRows = 5000;
    public static readonly TimeSpan Ttl = TimeSpan.FromSeconds(2);

    private readonly TimeProvider _clock = clock ?? TimeProvider.System;
    private readonly object _gate = new();
    private DevToolsRouteSnapshotData? _value;
    private long _expires;
    private Task<DevToolsRouteSnapshotData>? _inflight;

    public Task<DevToolsRouteSnapshotData> GetAsync(CancellationToken cancellationToken)
    {
        Task<DevToolsRouteSnapshotData> task;
        lock (_gate)
        {
            if (_value is not null && _clock.GetTimestamp() < _expires) return Task.FromResult(_value);
            task = _inflight ??= StartCompute();
        }

        return task.WaitAsync(cancellationToken);
    }

    private Task<DevToolsRouteSnapshotData> StartCompute()
    {
        // Called under _gate. The computation's own lock acquisitions wait for the caller to release the gate, so
        // _inflight is always assigned before it can be cleared. Success stores the value with its own expiry and
        // clears _inflight in one step; freshness is judged only from that expiry, never from _inflight.
        var cts = new CancellationTokenSource(timeout());
        var task = Task.Run(async () =>
        {
            try
            {
                var data = await BuildAsync(cts.Token);
                lock (_gate)
                {
                    _value = data;
                    _expires = _clock.GetTimestamp() + (long)(Ttl.TotalSeconds * _clock.TimestampFrequency);
                    _inflight = null;
                }

                return data;
            }
            catch
            {
                lock (_gate)
                {
                    _inflight = null;
                }

                throw;
            }
            finally
            {
                cts.Dispose();
            }
        }, CancellationToken.None);
        // Observe a failure nobody is waiting for any more.
        task.ContinueWith(static t => _ = t.Exception, CancellationToken.None, TaskContinuationOptions.OnlyOnFaulted,
            TaskScheduler.Default);
        return task;
    }

    private async Task<DevToolsRouteSnapshotData> BuildAsync(CancellationToken ct)
    {
        var rows = new List<DevToolsRouteRow>();
        var truncated = false;
        await foreach (var row in source(ct).WithCancellation(ct))
        {
            if (rows.Count >= MaxRows)
            {
                truncated = true;
                break; // stop producing: the source is not enumerated any further
            }

            rows.Add(row);
        }

        return new DevToolsRouteSnapshotData(rows, rows.Select(static r => r.ToInfo()).ToList(), truncated);
    }

    /// <summary>Runs <see cref="ProduceAsync" /> in a scope of its own, so the shared computation outlives any request.</summary>
    internal static async IAsyncEnumerable<DevToolsRouteRow> ProduceAsyncScoped(IServiceScopeFactory scopes,
        BevelEndpointRegistry registry, [EnumeratorCancellation] CancellationToken ct)
    {
        await using var scope = scopes.CreateAsyncScope();
        await foreach (var row in ProduceAsync(registry, scope.ServiceProvider, ct).WithCancellation(ct))
            yield return row;
    }

    private static readonly Microsoft.AspNetCore.StaticFiles.FileExtensionContentTypeProvider ContentTypes = new();

    /// <summary>
    ///     Produces rows lazily with the same dedup and exported rules as <see cref="BevelEndpointRegistry.GetRoutesAsync" />;
    ///     keeps the template; <c>entry.Item</c> is only carried on the row for in-process use.
    /// </summary>
    internal static async IAsyncEnumerable<DevToolsRouteRow> ProduceAsync(BevelEndpointRegistry registry,
        IServiceProvider services, [EnumeratorCancellation] CancellationToken ct)
    {
        var excluded = registry.ExcludedRegistrations();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var produced = 0;
        foreach (var reg in registry.Registrations)
        {
            // Remaining budget: MaxRows + 1 rows in total (the extra one detects truncation). The registration stops
            // reading its source there and honours the token between items.
            var budget = MaxRows + 1 - produced;
            if (budget <= 0) yield break;
            var exported = !excluded.Contains(reg);
            var isPage = reg.ComponentType is not null;
            var source = reg.Source ?? (reg.ItemType is not null ? "items: " + reg.ItemType.Name
                : isPage ? "single page" : "handler");
            foreach (var entry in await reg.ExpandBoundedAsync(services, budget, ct))
            {
                ct.ThrowIfCancellationRequested();
                if (exported && !seen.Add(entry.Route)) continue;
                var contentType = isPage ? "text/html"
                    : ContentTypes.TryGetContentType(entry.Route, out var t) ? t : null;
                produced++;
                yield return new DevToolsRouteRow(DevToolsText.Safe(entry.Route, 512),
                    DevToolsText.Safe(reg.Pattern, 512), isPage, reg.ComponentType, reg.ItemType,
                    DevToolsText.Safe(source, 120), contentType, exported, entry.Item);
            }
        }
    }
}
