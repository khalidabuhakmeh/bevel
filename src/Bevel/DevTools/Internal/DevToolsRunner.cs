using System.Collections.Concurrent;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Bevel;

internal sealed record DevToolsPanelRun(IBevelDevToolsPanel Panel, DevToolsPanelResult Result);

internal sealed record DevToolsRun(
    string? Path, DevToolsRouteSummary? Route, bool RouteMatched, IReadOnlyList<DevToolsPanelRun> Panels);

/// <summary>
///     Resolves <see cref="IBevelDevToolsPanel" />s in a request scope, runs the selected ones concurrently, each
///     under <see cref="BevelDevToolsOptions.PanelTimeout" />, and turns any failure into an error result (R10).
/// </summary>
internal sealed class DevToolsRunner(
    IServiceScopeFactory scopes,
    IOptions<BevelOptions> options,
    BevelEndpointRegistry registry,
    IHostEnvironment environment,
    ILogger<DevToolsRunner> logger)
{
    /// <summary>Maximum panel executions at once (D1). Panels run in the thread pool, so this also bounds that work.</summary>
    internal const int MaxConcurrentPanels = 8;

    /// <summary>Maximum dev tools requests (page, routes view, API) at once (D2). Assets are not counted.</summary>
    internal const int MaxConcurrentRequests = 4;

    internal static readonly TimeSpan SlotWait = TimeSpan.FromMilliseconds(250);
    internal const string StillRunningMessage = "Panel still running from an earlier request";
    internal const string BusyMessage = "Dev tools are busy";

    // One runner per app (singleton), so these limits are process-wide for the running app.
    private readonly SemaphoreSlim _slots = new(MaxConcurrentPanels, MaxConcurrentPanels);
    private readonly ConcurrentDictionary<string, byte> _running = new(StringComparer.Ordinal);
    private int _requests;

    /// <summary>Panel results handed to the diagnostics panel, keyed by the request scope's provider.</summary>
    private readonly System.Runtime.CompilerServices.ConditionalWeakTable<IServiceProvider, IReadOnlyList<DevToolsPanelRun>>
        _siblings = new();

    private DevToolsRouteSnapshot? _routes;
    private readonly ConcurrentDictionary<string, byte> _loggedPanels = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, byte> _loggedInvalid = new(StringComparer.Ordinal);

    public string EnvironmentName => environment.EnvironmentName;

    /// <summary>The shared, memoized route snapshot used by the routes panel and the route matcher (D3).</summary>
    public DevToolsRouteSnapshot Routes => LazyInitializer.EnsureInitialized(ref _routes, () =>
        new DevToolsRouteSnapshot(ct => DevToolsRouteSnapshot.ProduceAsyncScoped(scopes, registry, ct),
            () => options.Value.DevTools.PanelTimeout));

    /// <summary>Takes a request slot (D2); false when the limit is reached. Dispose the lease when the request ends.</summary>
    public bool TryEnterRequest(out IDisposable lease)
    {
        if (Interlocked.Increment(ref _requests) > MaxConcurrentRequests)
        {
            Interlocked.Decrement(ref _requests);
            lease = null!;
            return false;
        }

        lease = new RequestLease(this);
        return true;
    }

    private sealed class RequestLease(DevToolsRunner owner) : IDisposable
    {
        private int _done;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _done, 1) == 0) Interlocked.Decrement(ref owner._requests);
        }
    }

    /// <summary>
    ///     The results of the other panels, computed by <see cref="RunAsync" /> for the diagnostics panel running in
    ///     <paramref name="services" />' scope. Diagnostics never runs panels itself, so it holds no slot while waiting for
    ///     another one (no nested slot waits, no clash with the single-flight of a panel the same request also runs).
    /// </summary>
    internal IReadOnlyList<DevToolsPanelRun> SiblingResults(IServiceProvider services)
    {
        return _siblings.TryGetValue(services, out var runs) ? runs : [];
    }
    /// <summary>The valid, de-duplicated, ordered panels (metadata only).</summary>
    public IReadOnlyList<IBevelDevToolsPanel> ListPanels()
    {
        using var scope = scopes.CreateScope();
        return Resolve(scope.ServiceProvider).ToList();
    }

    /// <summary>The valid, de-duplicated, ordered toolbar actions (metadata only).</summary>
    public IReadOnlyList<DevToolsActionEntry> ListActions()
    {
        using var scope = scopes.CreateScope();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var entries = new List<DevToolsActionEntry>();
        foreach (var action in scope.ServiceProvider.GetServices<IBevelDevToolsAction>())
        {
            string? id;
            try { id = action.Id; } catch { id = null; }
            if (!DevToolsPanelId.IsValid(id) || !seen.Add(id!)) continue;
            string title;
            int order;
            string icon;
            DevToolsActionKind kind;
            string? hint;
            try { title = DevToolsText.Safe(action.Title, 60); } catch { title = id!; }
            order = Safe(() => action.Order);
            try { icon = DevToolsText.Safe(action.Icon, 24); } catch { icon = "edit"; }
            try { kind = action.Kind; } catch { kind = DevToolsActionKind.Toggle; }
            try { hint = action.Hint is { Length: > 0 } h ? DevToolsText.Safe(h, 80) : null; } catch { hint = null; }
            entries.Add(new DevToolsActionEntry(id!, title, order, icon, kind, hint));
        }

        entries.Sort(static (a, b) =>
        {
            var cmp = a.Order.CompareTo(b.Order);
            return cmp != 0 ? cmp : string.CompareOrdinal(a.Id, b.Id);
        });
        return entries;
    }

    /// <param name="select">Which panels to run.</param>
    /// <param name="rawPath">The requested page path (already length-checked), or null for a site request.</param>
    /// <param name="requestPathBase">The request's PathBase, stripped from <paramref name="rawPath" /> too.</param>
    /// <param name="cancellationToken">Cancelled when the client goes away.</param>
    public async Task<DevToolsRun> RunAsync(Func<IBevelDevToolsPanel, bool> select, string? rawPath,
        string? requestPathBase, CancellationToken cancellationToken)
    {
        var o = options.Value;
        await using var scope = scopes.CreateAsyncScope();
        var sp = scope.ServiceProvider;

        string? path = null;
        DevToolsRouteSummary? route = null;
        object? item = null;
        var matched = false;
        if (rawPath is not null)
        {
            path = DevToolsRouteMatcher.Normalize(rawPath, o.PathBase, requestPathBase);
            if (path is not null)
            {
                // A lookup in the shared snapshot (D3); never an expansion of its own. A slow or failing source means no match.
                DevToolsRouteSnapshotData? snapshot = null;
                try
                {
                    snapshot = await Routes.GetAsync(cancellationToken).WaitAsync(o.DevTools.PanelTimeout, cancellationToken);
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    throw;
                }
                catch (Exception)
                {
                    // Treated as "not a Bevel route"; the routes panel reports the failure itself.
                }

                if (snapshot is not null && DevToolsRouteMatcher.Match(snapshot, path, o.OutputStyle) is { } hit)
                {
                    route = DevToolsRouteMatcher.Summarize(hit);
                    item = ItemOf(snapshot, hit);
                    path = DevToolsText.Safe(hit.Path, 512);
                    matched = true;
                }
            }
        }

        var context = new DevToolsContext
        {
            PagePath = path, Route = route, Item = item, Services = sp, EnvironmentName = environment.EnvironmentName
        };
        var timeout = o.DevTools.PanelTimeout;
        var all = Resolve(sp).ToList();
        var selected = all.Where(select).ToList();
        var results = new Dictionary<IBevelDevToolsPanel, DevToolsPanelResult>();

        // Diagnostics is computed from the other panels' results, after them, so it never needs a slot while waiting
        // for one. Panels it needs that this request did not select run here, under the same limits.
        var diagnostics = selected.FirstOrDefault(static p => p.Id == DiagnosticsPanel.PanelId);
        var first = selected.Where(p => p != diagnostics).ToList();
        if (diagnostics is not null)
        {
            var site = path is null;
            foreach (var p in all)
                if (p.Id != DiagnosticsPanel.PanelId && !first.Contains(p) &&
                    (ScopeOf(p) == DevToolsPanelScope.Both ||
                     ScopeOf(p) == (site ? DevToolsPanelScope.Site : DevToolsPanelScope.Page)))
                    first.Add(p);
        }

        var firstResults = await Task.WhenAll(first.Select(p => RunOneAsync(p, context, timeout, cancellationToken)));
        for (var i = 0; i < first.Count; i++) results[first[i]] = firstResults[i];

        if (diagnostics is not null)
        {
            var others = first.Select(p => new DevToolsPanelRun(p, results[p])).ToList();
            _siblings.AddOrUpdate(sp, others);
            results[diagnostics] = await RunOneAsync(diagnostics, context, timeout, cancellationToken);
        }

        return new DevToolsRun(path, route, matched,
            selected.Select(p => new DevToolsPanelRun(p, results[p])).ToList());
    }

    /// <summary>The in-memory item of the single matched route (infos and rows share the same order); never serialized.</summary>
    private static object? ItemOf(DevToolsRouteSnapshotData snapshot, BevelRouteInfo hit)
    {
        for (var i = 0; i < snapshot.Infos.Count && i < snapshot.Rows.Count; i++)
            if (ReferenceEquals(snapshot.Infos[i], hit))
                return snapshot.Rows[i].Item;
        return null;
    }

    private static DevToolsPanelScope ScopeOf(IBevelDevToolsPanel p)
    {
        try
        {
            return p.Scope;
        }
        catch
        {
            return DevToolsPanelScope.Site;
        }
    }

    private IEnumerable<IBevelDevToolsPanel> Resolve(IServiceProvider sp)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var ok = new List<IBevelDevToolsPanel>();
        foreach (var panel in sp.GetServices<IBevelDevToolsPanel>())
        {
            string? id;
            try
            {
                id = panel.Id;
            }
            catch
            {
                id = null;
            }

            if (!DevToolsPanelId.IsValid(id))
            {
                WarnOnce(id ?? panel.GetType().Name, "has an invalid id (expected a namespaced id such as 'mypackage.panel')");
                continue;
            }

            if (!seen.Add(id!))
            {
                WarnOnce(id!, "is registered more than once; the first registration is used");
                continue;
            }

            ok.Add(panel);
        }

        return ok.OrderBy(static p => Safe(() => p.Order)).ThenBy(static p => p.Id, StringComparer.Ordinal);
    }

    private static int Safe(Func<int> f)
    {
        try
        {
            return f();
        }
        catch
        {
            return int.MaxValue;
        }
    }

    private void WarnOnce(string key, string what)
    {
        if (_loggedInvalid.TryAdd(key, 0))
            logger.LogWarning("Dev tools panel {Panel} {Problem}.", DevToolsText.Safe(key, 100), what);
    }

    private async Task<DevToolsPanelResult> RunOneAsync(IBevelDevToolsPanel panel, DevToolsContext context,
        TimeSpan timeout, CancellationToken requestToken)
    {
        var id = panel.Id;
        // Single-flight per panel id: an earlier execution, even one that timed out, must finish first (D1).
        if (!_running.TryAdd(id, 0)) return DevToolsPanelResult.Unavailable(StillRunningMessage);

        var started = false;
        try
        {
            // Never queued: no slot within SlotWait means busy.
            if (!await _slots.WaitAsync(SlotWait, requestToken))
                return DevToolsPanelResult.Unavailable(BusyMessage);

            using var cts = CancellationTokenSource.CreateLinkedTokenSource(requestToken);
            cts.CancelAfter(timeout);
            Task<DevToolsPanelResult> task;
            try
            {
                // Task.Run so a panel that blocks synchronously is also covered by the timeout. The token is read here,
                // not inside the lambda: on a busy thread pool the lambda can start after the timeout, when this method
                // has already returned and disposed cts, and reading cts.Token then would throw instead of running the panel.
                var panelToken = cts.Token;
                task = Task.Run(async () => await panel.GetAsync(context, panelToken), CancellationToken.None);
            }
            catch
            {
                _slots.Release();
                throw;
            }

            started = true;
            // The slot and the single-flight flag are released only when the panel's own task ends, never on timeout.
            // This continuation also observes a late failure so it never goes unobserved.
            _ = task.ContinueWith(t =>
            {
                _ = t.Exception;
                _running.TryRemove(id, out _);
                _slots.Release();
            }, CancellationToken.None, TaskContinuationOptions.None, TaskScheduler.Default);

            try
            {
                var result = await task.WaitAsync(timeout, requestToken);
                return DevToolsResultSanitizer.Sanitize(result);
            }
            catch (OperationCanceledException) when (requestToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                cts.Cancel();
                LogFailureOnce(id, ex);
                return new DevToolsPanelResult
                {
                    Status = DevToolsPanelStatus.Error, Freshness = DevToolsFreshness.Unknown,
                    Summary = DevToolsDiagnostics.PanelFailedSummary,
                    Blocks = [new DevToolsTextBlock(DevToolsDiagnostics.PanelFailedSummary)]
                };
            }
        }
        finally
        {
            if (!started) _running.TryRemove(id, out _);
        }
    }

    private void LogFailureOnce(string id, Exception ex)
    {
        if (!_loggedPanels.TryAdd(id, 0)) return;
        var reason = ex is TimeoutException
            ? "timed out"
            : $"{DevToolsText.Safe(ex.GetType().Name, 100)}: {DevToolsText.Safe(ex.Message, 300)}";
        // Structured argument only; the exception object is deliberately not attached (no stack text with user data).
        logger.LogWarning("{Message}", DevToolsDiagnostics.PanelFailedMessage(DevToolsText.Safe(id, 100), reason));
    }
}
