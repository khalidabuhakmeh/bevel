using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Bevel.Tests.DevTools;

/// <summary>Round 4 (loom) D1 to D3: bounded panel execution, bounded requests, bounded route work.</summary>
public sealed class DevToolsLimitsTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static string Text(DevToolsPanelResult r) => r.Summary ?? "";

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (!condition())
        {
            Assert.True(DateTime.UtcNow < deadline, "condition not met in time");
            await Task.Delay(10, Ct);
        }
    }

    /// <summary>A panel that blocks on a gate and ignores cancellation.</summary>
    private static LambdaPanel Blocking(string id, TaskCompletionSource gate, Action started) =>
        new(id, get: async (_, _) =>
        {
            started();
            await gate.Task; // deliberately ignores the cancellation token
            return DevToolsPanelResult.Ok("done " + id);
        });

    [Fact]
    public async Task Never_completing_panel_runs_once_and_capacity_returns_after_it_finishes()
    {
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var executions = 0;
        await using var host = await DevToolsTestHost.StartAsync(
            o => o.DevTools.PanelTimeout = TimeSpan.FromMilliseconds(150),
            panels: [Blocking("test.hang", gate, () => Interlocked.Increment(ref executions))]);
        var runner = host.Services.GetRequiredService<DevToolsRunner>();

        // Many concurrent runs, then repeated ones after the timeout elapsed.
        var runs = await Task.WhenAll(Enumerable.Range(0, 20).Select(_ =>
            runner.RunAsync(static p => p.Id == "test.hang", null, null, Ct)));
        for (var i = 0; i < 5; i++) await runner.RunAsync(static p => p.Id == "test.hang", null, null, Ct);
        var http = await host.SendAsync("/_bevel/api/v1/panels/test.hang");

        Assert.Equal(1, Volatile.Read(ref executions));
        Assert.Contains(runs, static r => r.Panels[0].Result.Status == DevToolsPanelStatus.Error); // R10: the one that ran
        Assert.Contains(runs, static r => Text(r.Panels[0].Result) == DevToolsRunner.StillRunningMessage);
        Assert.Equal("Panel still running from an earlier request", DevToolsRunner.StillRunningMessage);
        Assert.Contains("Panel still running from an earlier request", http.Body);
        Assert.Equal(1, host.Logs.Entries.Count(static e => e.Message.Contains("BEVEL129")));

        gate.SetResult();
        await WaitUntilAsync(() =>
        {
            var r = runner.RunAsync(static p => p.Id == "test.hang", null, null, Ct).GetAwaiter().GetResult();
            return r.Panels[0].Result.Status == DevToolsPanelStatus.Ok;
        });
        Assert.Equal(2, Volatile.Read(ref executions));
    }

    [Fact]
    public async Task Ninth_concurrent_panel_is_refused_as_busy_not_queued()
    {
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var started = 0;
        var panels = Enumerable.Range(1, 9)
            .Select(i => (IBevelDevToolsPanel)Blocking($"test.p{i}", gate, () => Interlocked.Increment(ref started)))
            .ToList();
        await using var host = await DevToolsTestHost.StartAsync(
            o => o.DevTools.PanelTimeout = TimeSpan.FromSeconds(30), panels: panels);
        var runner = host.Services.GetRequiredService<DevToolsRunner>();

        var eight = runner.RunAsync(static p => p.Id != "test.p9", null, null, Ct);
        await WaitUntilAsync(() => Volatile.Read(ref started) == 8);
        var ninth = await runner.RunAsync(static p => p.Id == "test.p9", null, null, Ct);

        Assert.Equal(DevToolsPanelStatus.Unavailable, ninth.Panels[0].Result.Status);
        Assert.Equal("Dev tools are busy", Text(ninth.Panels[0].Result));
        Assert.Equal(8, Volatile.Read(ref started));

        gate.SetResult();
        await eight;
        // Capacity is back: the refused panel now runs.
        var again = await runner.RunAsync(static p => p.Id == "test.p9", null, null, Ct);
        Assert.Equal(DevToolsPanelStatus.Ok, again.Panels[0].Result.Status);
    }

    [Fact]
    public async Task Diagnostics_does_not_deadlock_or_clash_with_the_panels_it_summarises()
    {
        var panels = new List<IBevelDevToolsPanel>();
        for (var i = 0; i < 8; i++) panels.Add(new LambdaPanel($"test.p{i}"));
        await using var host = await DevToolsTestHost.StartAsync(panels: panels, corePanels: true);
        var r = await host.SendAsync("/_bevel/api/v1/site");
        var diag = r.Json.GetProperty("panels").EnumerateArray()
            .Single(static p => p.GetProperty("id").GetString() == "bevel.diagnostics");
        Assert.Equal("Ok", diag.GetProperty("status").GetString(), ignoreCase: true);
        Assert.DoesNotContain("still running", r.Body);
        Assert.DoesNotContain("busy", r.Body);
    }

    [Fact]
    public async Task Fifth_concurrent_request_gets_503_with_retry_after_and_security_headers()
    {
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var started = 0;
        var panels = Enumerable.Range(1, 4)
            .Select(i => (IBevelDevToolsPanel)Blocking($"test.p{i}", gate, () => Interlocked.Increment(ref started)))
            .Append(new LambdaPanel("test.fresh"))
            .ToList();
        await using var host = await DevToolsTestHost.StartAsync(
            o => o.DevTools.PanelTimeout = TimeSpan.FromSeconds(30), panels: panels);

        var inFlight = Enumerable.Range(1, 4).Select(i => host.SendAsync($"/_bevel/api/v1/panels/test.p{i}")).ToList();
        await WaitUntilAsync(() => Volatile.Read(ref started) == 4);

        var fifth = await host.SendAsync("/_bevel/api/v1/panels/test.fresh");
        var page = await host.SendAsync("/_bevel/");
        Assert.Equal(503, fifth.Status);
        Assert.Equal("1", fifth.Headers.RetryAfter.ToString());
        Assert.Equal("no-store", fifth.Headers.CacheControl.ToString());
        Assert.Equal("nosniff", fifth.Headers.XContentTypeOptions.ToString());
        Assert.Equal("no-referrer", fifth.Headers["Referrer-Policy"].ToString());
        Assert.Equal("DENY", fifth.Headers.XFrameOptions.ToString());
        Assert.Equal("", fifth.Body);
        Assert.Equal(503, page.Status); // the page shares the limit
        Assert.Equal(4, Volatile.Read(ref started)); // no panel ran for the refused requests

        // Not dev tools requests, assets and the host's own routes are unaffected.
        Assert.Equal(200, (await host.SendAsync("/api/ping", devToolsHeader: false)).Status);
        Assert.Equal(200, (await host.SendAsync("/_bevel/assets/devtools.css")).Status);

        gate.SetResult();
        await Task.WhenAll(inFlight);
        Assert.Equal(200, (await host.SendAsync("/_bevel/api/v1/panels/test.fresh")).Status);
    }

    private sealed class ManualClock : TimeProvider
    {
        private long _ticks;
        public override long TimestampFrequency => 1000;
        public override long GetTimestamp() => Interlocked.Read(ref _ticks);
        public void Advance(TimeSpan by) => Interlocked.Add(ref _ticks, (long)by.TotalMilliseconds);
    }

    private static DevToolsRouteRow Row(int i) =>
        new("/r/" + i, "/r/{id}", true, null, null, "test", "text/html", true);

    [Fact]
    public async Task Route_source_with_a_million_items_is_enumerated_to_at_most_5001()
    {
        var produced = 0;
        async IAsyncEnumerable<DevToolsRouteRow> Source([System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken ct)
        {
            for (var i = 0; i < 1_000_000; i++)
            {
                Interlocked.Increment(ref produced);
                yield return Row(i);
                await Task.Yield();
            }
        }

        var snap = new DevToolsRouteSnapshot(Source, () => TimeSpan.FromSeconds(30));
        var data = await snap.GetAsync(Ct);
        Assert.Equal(DevToolsRouteSnapshot.MaxRows, data.Rows.Count);
        Assert.True(data.Truncated);
        Assert.InRange(Volatile.Read(ref produced), DevToolsRouteSnapshot.MaxRows, DevToolsRouteSnapshot.MaxRows + 1);
    }

    [Fact]
    public async Task Route_snapshot_honours_its_timeout()
    {
        async IAsyncEnumerable<DevToolsRouteRow> Source([System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken ct)
        {
            for (var i = 0; ; i++)
            {
                await Task.Delay(5, ct);
                yield return Row(i);
            }
        }

        var snap = new DevToolsRouteSnapshot(Source, () => TimeSpan.FromMilliseconds(100));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => snap.GetAsync(Ct));
    }

    [Fact]
    public async Task Route_snapshot_is_reused_within_the_ttl_and_shared_by_concurrent_callers()
    {
        var computations = 0;
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        async IAsyncEnumerable<DevToolsRouteRow> Source([System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken ct)
        {
            Interlocked.Increment(ref computations);
            await release.Task;
            yield return Row(1);
        }

        var clock = new ManualClock();
        var snap = new DevToolsRouteSnapshot(Source, () => TimeSpan.FromSeconds(30), clock);
        var concurrent = Enumerable.Range(0, 10).Select(_ => snap.GetAsync(Ct)).ToList();
        release.SetResult();
        var results = await Task.WhenAll(concurrent);
        Assert.Equal(1, computations);
        Assert.All(results, r => Assert.Same(results[0], r));

        clock.Advance(TimeSpan.FromMilliseconds(1900));
        Assert.Same(results[0], await snap.GetAsync(Ct));
        Assert.Equal(1, computations);

        clock.Advance(TimeSpan.FromMilliseconds(200));
        var fresh = await snap.GetAsync(Ct);
        Assert.NotSame(results[0], fresh);
        Assert.Equal(2, computations);
    }

    [Fact]
    public async Task Route_snapshot_with_an_instantly_completing_source_recomputes_after_the_ttl()
    {
        var computations = 0;
        async IAsyncEnumerable<DevToolsRouteRow> Source([System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken ct)
        {
            Interlocked.Increment(ref computations);
            yield return Row(1);
            await Task.CompletedTask;
        }

        var clock = new ManualClock();
        var snap = new DevToolsRouteSnapshot(Source, () => TimeSpan.FromSeconds(30), clock);
        for (var round = 1; round <= 20; round++)
        {
            var a = await snap.GetAsync(Ct);
            Assert.Same(a, await snap.GetAsync(Ct)); // still inside the TTL: cached
            Assert.Equal(round, computations);
            clock.Advance(DevToolsRouteSnapshot.Ttl + TimeSpan.FromMilliseconds(1));
        }
    }

    [Fact]
    public async Task Page_panel_reports_the_exported_route_when_an_excluded_one_shares_the_path()
    {
        await using var host = await DevToolsTestHost.StartAsync(corePanels: true, pipeline: app =>
        {
            app.MapStatic<Components.TestHomePage>("/dup").ExcludeFromStaticExport();
            app.MapStatic<Components.TestHomePage>("/dup");
        });
        var r = await host.SendAsync("/_bevel/api/v1/page?path=/dup");
        var routes = r.Json.GetProperty("panels").EnumerateArray()
            .Single(static p => p.GetProperty("id").GetString() == "bevel.routes");
        Assert.Equal("included", routes.GetProperty("summary").GetString());
    }

    [Fact]
    public async Task Routes_panel_and_matcher_share_the_runner_snapshot()
    {
        await using var host = await DevToolsTestHost.StartAsync(corePanels: true);
        var runner = host.Services.GetRequiredService<DevToolsRunner>();
        var first = await runner.Routes.GetAsync(Ct);
        var page = await host.SendAsync("/_bevel/api/v1/page?path=/posts/hello");
        Assert.Equal(200, page.Status);
        Assert.Same(first, await runner.Routes.GetAsync(Ct));
        Assert.Contains("Static export", (await host.SendAsync("/_bevel/api/v1/site")).Body);
    }
}

/// <summary>Real registrations: the snapshot bounds the enumeration of the actual route sources.</summary>
public sealed class DevToolsRealSourceBoundTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    internal sealed class Counter
    {
        public int Count;

        // False during host startup (route table log, stats): sources yield a small finite sequence so startup
        // does not walk 1M items. Set true right before the dev tools snapshot, when sources yield the huge one.
        public volatile bool Armed;

        public int Size => Armed ? 1_000_000 : 10;
    }

    private static async Task<(DevToolsRouteSnapshotData Data, DevToolsTestHost Host)> SnapshotAsync(
        Action<Microsoft.AspNetCore.Builder.WebApplication> map, Counter counter)
    {
        // These tests assert how much of a source is enumerated, not how fast. The default 2 s panel timeout
        // cancels the snapshot on a loaded machine (parallel test projects, CI runners), so give it room.
        var host = await DevToolsTestHost.StartAsync(o => o.DevTools.PanelTimeout = TimeSpan.FromSeconds(60),
            pipeline: map, configureServices: s => s.AddSingleton(counter));
        var runner = host.Services.GetRequiredService<DevToolsRunner>();
        // Startup enumerated only the small unarmed source; arm the 1M source and count only the snapshot.
        counter.Count = 0;
        counter.Armed = true;
        return (await runner.Routes.GetAsync(Ct), host);
    }

    private static IEnumerable<TestBlogArticle> Lazy(Counter c)
    {
        for (var i = 0; i < c.Size; i++)
        {
            Interlocked.Increment(ref c.Count);
            yield return new TestBlogArticle("s" + i, "t", "b");
        }
    }

    [Fact]
    public async Task MapStatic_collection_is_enumerated_up_to_the_cap_only()
    {
        var counter = new Counter();
        var (data, host) = await SnapshotAsync(
            app => app.MapStatic<Components.TestPostPage>("/big/{Slug}", (Counter c) => Lazy(c)), counter);
        await using var _ = host;
        Assert.True(data.Truncated);
        Assert.Equal(DevToolsRouteSnapshot.MaxRows, data.Rows.Count);
        Assert.InRange(counter.Count, 1, DevToolsRouteSnapshot.MaxRows + 1);
    }

    [Fact]
    public async Task MapStaticItems_collection_is_enumerated_up_to_the_cap_only()
    {
        var counter = new Counter();
        var (data, host) = await SnapshotAsync(
            app => app.MapStaticItems<TestBlogArticle>("/res/{Slug}.txt", (Counter c) => Lazy(c),
                (i, _, _) => Task.FromResult(Microsoft.AspNetCore.Http.Results.Text("x"))), counter);
        await using var _ = host;
        Assert.True(data.Truncated);
        Assert.InRange(counter.Count, 1, DevToolsRouteSnapshot.MaxRows + 1);
    }

    [Fact]
    public async Task Async_source_is_bounded_and_cancellation_is_honoured()
    {
        var counter = new Counter();
        var (data, host) = await SnapshotAsync(
            app => app.MapStatic<Components.TestPostPage>("/a/{Slug}", (Counter c) => Async(c, default)), counter);
        await using var _ = host;
        Assert.True(data.Truncated);
        Assert.InRange(counter.Count, 1, DevToolsRouteSnapshot.MaxRows + 1);

        var sp = host.Services;
        var registry = sp.GetRequiredService<BevelEndpointRegistry>();
        var reg = registry.Registrations.Single(r => r.Pattern.StartsWith("/a/"));
        using var cts = new CancellationTokenSource();
        counter.Count = 0;
        cts.CancelAfter(50);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
        {
            await using var scope = sp.CreateAsyncScope();
            await reg.ExpandBoundedAsync(scope.ServiceProvider, int.MaxValue, cts.Token);
        });
        Assert.True(counter.Count < counter.Size, "source must be unfinished when cancellation fires");
    }

    private static async IAsyncEnumerable<TestBlogArticle> Async(Counter c,
        [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken ct)
    {
        for (var i = 0; i < c.Size; i++)
        {
            ct.ThrowIfCancellationRequested();
            Interlocked.Increment(ref c.Count);
            yield return new TestBlogArticle("s" + i, "t", "b");
            if (i % 100 == 0) await Task.Delay(1, ct);
        }
    }

    [Fact]
    public async Task Paged_registration_produces_at_most_the_cap_of_page_routes()
    {
        var counter = new Counter();
        var (data, host) = await SnapshotAsync(
            app => app.MapStaticPaged<Components.TestPagedPage>("/p/page/{PageNumber}", (Counter c) => Lazy(c), 2),
            counter);
        await using var _ = host;
        Assert.True(data.Truncated);
        Assert.Equal(DevToolsRouteSnapshot.MaxRows, data.Rows.Count);
        Assert.InRange(counter.Count, 1, DevToolsRouteSnapshot.MaxRows * 2 + 2);
    }
}
