using System.Collections.Concurrent;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Bevel.Tests.Components;
using Xunit;

namespace Bevel.Tests;

public sealed class ParallelStore
{
    public IReadOnlyList<TestBlogArticle> Items { get; } =
        Enumerable.Range(0, 120).Select(i => new TestBlogArticle($"post-{i:D3}", $"Title {i}", $"Body {i}")).ToList();
}

/// <summary>Scoped test service: runs a callback when the page's request scope is disposed.</summary>
public sealed class ScopeDisposeSignal : IAsyncDisposable
{
    public Action? OnDispose { get; set; }

    public ValueTask DisposeAsync()
    {
        OnDispose?.Invoke();
        return ValueTask.CompletedTask;
    }
}

public sealed class ExportParallelismTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"bevel-par-{Guid.NewGuid():N}");

    public ExportParallelismTests()
    {
        Directory.CreateDirectory(Path.Combine(_root, "wwwroot"));
        File.WriteAllText(Path.Combine(_root, "wwwroot", "site.css"), "body{}");
    }

    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, true);
    }

    private WebApplication Build(Action<WebApplication> map, int? parallelism, string name = "out")
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
            { ContentRootPath = _root, WebRootPath = Path.Combine(_root, "wwwroot") });
        builder.Services.AddSingleton<ParallelStore>();
        builder.Services.AddScoped<ScopeDisposeSignal>();
        builder.Services.AddBevel(o =>
        {
            o.ExportOnStart = false;
            o.OutputPath = Path.Combine(_root, name);
            o.ExportParallelism = parallelism;
        });
        var app = builder.Build();
        map(app);
        return app;
    }

    private static IResult Page(string text) => Results.Text(text, "text/html");

    private static void MapSite(WebApplication app)
    {
        app.MapStatic<TestPostPage>("/posts/{Slug}", (ParallelStore s) => s.Items);
        app.MapStatic("/", async (ISiteLinks links, ParallelStore s) =>
        {
            await Task.Yield();
            return Page(string.Join("\n", s.Items.Select(i => $"<a href=\"{links.To(i)}\">{i.Title}</a>")));
        });
        for (var i = 0; i < 40; i++)
        {
            var n = i;
            app.MapStatic($"/slow/{n}", async (ISiteLinks links, ParallelStore s) =>
            {
                // Jumble completion order.
                await Task.Delay((n * 7919) % 15);
                return Page($"{n}: {links.To(s.Items[n])}");
            });
        }
    }

    private static Dictionary<string, byte[]> Snapshot(string dir) =>
        Directory.GetFiles(dir, "*", SearchOption.AllDirectories)
            .ToDictionary(f => Path.GetRelativePath(dir, f), File.ReadAllBytes);

    [Fact]
    public async Task Parallelism1And8_ProduceIdenticalOutput_IncludingManifest()
    {
        await using var sequential = Build(MapSite, 1, "seq");
        await using var parallel = Build(MapSite, 8, "par");
        var ct = TestContext.Current.CancellationToken;
        var a = await sequential.ExportStaticSiteAsync(cancellationToken: ct);
        var b = await parallel.ExportStaticSiteAsync(cancellationToken: ct);

        var seq = Snapshot(Path.Combine(_root, "seq"));
        var par = Snapshot(Path.Combine(_root, "par"));
        Assert.Contains(".bevel-output.json", seq.Keys);
        Assert.Equal(seq.Keys.OrderBy(k => k, StringComparer.Ordinal),
            par.Keys.OrderBy(k => k, StringComparer.Ordinal));
        foreach (var (key, bytes) in seq) Assert.True(bytes.AsSpan().SequenceEqual(par[key]), key);
        // The result lists pages in the same (entry) order.
        Assert.Equal(a.Files.Select(f => f.RelativePath), b.Files.Select(f => f.RelativePath));
        Assert.Equal(a.AssetsCopied, b.AssetsCopied);
    }

    [Fact]
    public async Task ReExport_WithParallelism_IsStable()
    {
        await using var app = Build(MapSite, 4);
        var ct = TestContext.Current.CancellationToken;
        await app.ExportStaticSiteAsync(cancellationToken: ct);
        var first = Snapshot(Path.Combine(_root, "out"));
        await app.ExportStaticSiteAsync(cancellationToken: ct);
        var second = Snapshot(Path.Combine(_root, "out"));
        Assert.Equal(first.Keys.Order(), second.Keys.Order());
        foreach (var (key, bytes) in first) Assert.True(bytes.AsSpan().SequenceEqual(second[key]), key);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(8)]
    public async Task SeveralFailingPages_SurfaceTheLowestIndexFailure(int parallelism)
    {
        // Ordering is forced by gates, not delays. Failing pages: 10 (the lowest) and every fifth page after it.
        // Parallelism 8 has 8 workers. Page 10 holds one and blocks; the 7 later failing pages 15..45 each take one
        // of the other 7 (pages in between finish at once, so dispatch reaches them all), and wait at a barrier until
        // all 7 are in flight. Then they throw, each signalling when its request scope is disposed during unwinding
        // (the latest point the test can observe). Page 10 is released
        // only after the last of them has signalled, so in time page 10 fails LAST. A first-failure-wins exporter would
        // surface "boom 15".."boom 45". (Pages 50/55 are not gated: the exporter may skip them once a failure is seen.)
        // Every wait is bounded so a scheduling change fails with a clear message instead of hanging.
        // Parallelism 1 is sequential: a gate on a later page would deadlock, so no gate; the first failure observed
        // is already the lowest index.
        const int laterGated = 7; // pages 15,20,...,45
        var arrived = 0;
        var thrown = 0;
        var allArrived = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var allThrown = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var gateTimeout = TimeSpan.FromSeconds(20);
        static async Task Wait(TaskCompletionSource gate, TimeSpan timeout, string what)
        {
            try { await gate.Task.WaitAsync(timeout); }
            catch (TimeoutException) { throw new InvalidOperationException($"gate timeout: {what}"); }
        }
        await using var app = Build(a =>
        {
            for (var i = 0; i < 60; i++)
            {
                var n = i;
                a.MapStatic($"/p{n:D2}", async (ScopeDisposeSignal signal) =>
                {
                    if (n < 10 || n % 5 != 0) return Page($"page {n}");
                    if (parallelism > 1 && n == 10)
                        await Wait(allThrown, gateTimeout,
                            "later failing pages never all failed while page 10 was in flight");
                    else if (parallelism > 1 && n <= 45)
                    {
                        if (Interlocked.Increment(ref arrived) == laterGated) allArrived.TrySetResult();
                        await Wait(allArrived, gateTimeout, "later failing pages never were all in flight together");
                        // The exporter exposes no hook for "failure recorded", so signal as late as the test can: when
                        // this page's request scope is disposed, which happens while the exception unwinds out of the
                        // page render, just before the exporter's catch records it.
                        signal.OnDispose = () =>
                        {
                            if (Interlocked.Increment(ref thrown) == laterGated) allThrown.TrySetResult();
                        };
                    }
                    throw new InvalidOperationException($"boom {n:D2}");
                });
            }
        }, parallelism);
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            app.ExportStaticSiteAsync(cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal("boom 10", ex.Message);
        if (parallelism > 1)
            Assert.True(allThrown.Task.IsCompleted, "all gated later pages must have failed before page 10");
        Assert.False(Directory.Exists(Path.Combine(_root, "out")));
        Assert.Empty(Directory.GetDirectories(_root, ".bevel-staging-*"));
    }

    [Fact]
    public async Task PathErrors_AreReportedBeforeAnyPageRenders()
    {
        var rendered = 0;
        await using var app = Build(a =>
        {
            a.MapStatic("/ok", () =>
            {
                Interlocked.Increment(ref rendered);
                return Page("ok");
            });
            a.MapStatic("/fail", () =>
            {
                Interlocked.Increment(ref rendered);
                throw new InvalidOperationException("render failure");
            });
            // Same output path as /ok (index style): a path error that comes later in entry order.
            a.MapStatic("/ok/", () => Page("dup"));
        }, 4);
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            app.ExportStaticSiteAsync(cancellationToken: TestContext.Current.CancellationToken));
        Assert.DoesNotContain("render failure", ex.Message);
        Assert.Equal(0, rendered);
    }

    [Fact]
    public async Task Cancellation_Propagates_AndLeavesNothingBehind()
    {
        using var cts = new CancellationTokenSource();
        await using var app = Build(a =>
        {
            for (var i = 0; i < 50; i++)
            {
                var n = i;
                a.MapStatic($"/c{n:D2}", async () =>
                {
                    if (n == 3) cts.Cancel();
                    await Task.Delay(20);
                    return Page($"c{n}");
                });
            }
        }, 4);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            app.ExportStaticSiteAsync(cancellationToken: cts.Token));
        Assert.False(Directory.Exists(Path.Combine(_root, "out")));
        Assert.Empty(Directory.GetDirectories(_root, ".bevel-staging-*"));
    }

    [Fact]
    public async Task ManyPagesCallingLinksTo_ConcurrentlyAreConsistent()
    {
        var seen = new ConcurrentDictionary<string, string>();
        await using var app = Build(a =>
        {
            a.MapStatic<TestPostPage>("/posts/{Slug}", (ParallelStore s) => s.Items);
            for (var i = 0; i < 300; i++)
            {
                var n = i;
                a.MapStatic($"/s{n:D3}", (ISiteLinks links, ParallelStore s) =>
                {
                    var html = new System.Text.StringBuilder();
                    for (var k = 0; k < 200; k++)
                    {
                        var item = s.Items[(n + k) % s.Items.Count];
                        var url = links.To(item);
                        Assert.Equal($"/posts/{item.Slug}", url);
                        Assert.Equal(url, links.To<TestPostPage>(item));
                        seen[item.Slug] = url;
                        html.Append(url).Append('\n');
                    }

                    return Page(html.ToString());
                });
            }
        }, 8);
        await app.ExportStaticSiteAsync(cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(120, seen.Count);
    }

    [Fact]
    public async Task InvalidParallelism_IsRejected()
    {
        foreach (var bad in new[] { 0, -1 })
        {
            await using var app = Build(a => a.MapStatic("/", () => Page("x")), bad);
            var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
                app.ExportStaticSiteAsync(cancellationToken: TestContext.Current.CancellationToken));
            Assert.Contains("ExportParallelism", ex.Message);
        }
    }

    [Fact]
    public void DefaultParallelism_IsHalfTheCores_ClampedToOneAndEight()
    {
        var expected = Math.Clamp(Environment.ProcessorCount / 2, 1, 8);
        Assert.Equal(expected, new BevelOptions().EffectiveExportParallelism());
        Assert.Equal(1, new BevelOptions { ExportParallelism = 1 }.EffectiveExportParallelism());
        Assert.Equal(32, new BevelOptions { ExportParallelism = 32 }.EffectiveExportParallelism());
    }
}
