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
        // Serial rendering is deterministic (one attempt); the racy parallel case keeps 5 attempts.
        for (var attempt = 0; attempt < (parallelism == 1 ? 1 : 5); attempt++)
        {
            await using var app = Build(a =>
            {
                for (var i = 0; i < 60; i++)
                {
                    var n = i;
                    a.MapStatic($"/p{n:D2}", async () =>
                    {
                        // Later pages fail sooner, so a first-failure-wins implementation would pick a high index.
                        await Task.Delay(n >= 10 && n % 5 == 0 ? 1 : 25);
                        if (n >= 10 && n % 5 == 0) throw new InvalidOperationException($"boom {n:D2}");
                        return Page($"page {n}");
                    });
                }
            }, parallelism);
            var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
                app.ExportStaticSiteAsync(cancellationToken: TestContext.Current.CancellationToken));
            Assert.Equal("boom 10", ex.Message);
            Assert.False(Directory.Exists(Path.Combine(_root, "out")));
            Assert.Empty(Directory.GetDirectories(_root, ".bevel-staging-*"));
        }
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
