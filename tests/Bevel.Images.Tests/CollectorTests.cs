using Bevel.Images.Internal;
using Microsoft.Extensions.DependencyInjection;

namespace Bevel.Images.Tests;

public sealed class CollectorTests
{
    private static ImageRequirementCollector Active() => new(() => true);

    [Fact]
    public void InactiveRecordsNothing()
    {
        var c = new ImageRequirementCollector(() => false);
        Assert.False(c.Record("a.480w.abcdef01.webp", "/c/a", "k1"));
        Assert.Empty(c.Snapshot());
    }

    [Fact]
    public void SameRecordIsIdempotent()
    {
        var c = Active();
        Assert.True(c.Record("a.480w.abcdef01.webp", "/c/a", "k1"));
        Assert.True(c.Record("a.480w.abcdef01.webp", "/c/a", "k1"));
        Assert.Single(c.Snapshot());
    }

    [Fact]
    public void ConflictingKeyRaisesBevel134()
    {
        var c = Active();
        c.Record("a.480w.abcdef01.webp", "/c/a", "k1");
        var ex = Assert.Throws<ImageDiagnosticException>(() => c.Record("a.480w.abcdef01.webp", "/c/b", "k2"));
        Assert.Equal("BEVEL134", ex.Code);
        Assert.Throws<ImageDiagnosticException>(() => c.Record("A.480w.abcdef01.webp", "/c/a", "k1"));
    }

    [Theory]
    [InlineData("/a.webp")]
    [InlineData("../a.webp")]
    [InlineData("a/../b.webp")]
    [InlineData("a\\b.webp")]
    public void UnsafePathsAreRejected(string path) =>
        Assert.Throws<ArgumentException>(() => Active().Record(path, "/c", "k"));

    [Fact]
    public void ParallelRecordsAreDeterministic()
    {
        var items = Enumerable.Range(0, 64).Select(i => ($"img/p{i:D2}.480w.abcdef01.webp", $"/c/{i}", $"k{i}")).ToArray();
        var c = Active();
        Parallel.For(0, 64 * 4, new ParallelOptions { MaxDegreeOfParallelism = 16 }, n =>
        {
            var (p, cache, key) = items[(n * 7) % 64];
            c.Record(p, cache, key);
        });
        foreach (var (p, cache, key) in items) c.Record(p, cache, key);

        var snap = c.Snapshot();
        Assert.Equal(items.Select(i => i.Item1).Order(StringComparer.Ordinal), snap.Select(s => s.Key));
        Assert.Equal(64, snap.Count);
        c.Reset();
        Assert.Empty(c.Snapshot());
    }
}

public sealed class CollectorRunIsolationTests
{
    private static ImageRequirementCollector Active() => new(() => true);

    [Fact]
    public void RunsDoNotSeeOrRemoveEachOthersEntries()
    {
        var c = Active();
        object a = new(), b = new();
        c.Record("img/a.480w.aaaaaaaa.webp", "/c/a", "ka", 10, a);
        c.Record("img/b.480w.bbbbbbbb.webp", "/c/b", "kb", 20, b);

        Assert.Equal(["img/a.480w.aaaaaaaa.webp"], c.Snapshot(a).Select(e => e.Key));
        Assert.Equal(["img/b.480w.bbbbbbbb.webp"], c.Snapshot(b).Select(e => e.Key));
        Assert.Empty(c.Snapshot()); // the default run is a run of its own
        Assert.Equal(1, c.Count(a));
        Assert.Equal(2, c.TotalCount);

        c.Reset(a);
        Assert.Empty(c.Snapshot(a));
        Assert.Single(c.Snapshot(b)); // untouched
        Assert.Equal(1, c.TotalCount);
    }

    [Fact]
    public void Bevel134AppliesWithinARunAndNotAcrossRuns()
    {
        var c = Active();
        object a = new(), b = new();
        c.Record("img/x.480w.abcdef01.webp", "/c/1", "k1", 0, a);
        Assert.True(c.Record("img/x.480w.abcdef01.webp", "/c/1", "k1", 0, a)); // idempotent
        var ex = Assert.Throws<ImageDiagnosticException>(() => c.Record("IMG/x.480w.abcdef01.webp", "/c/2", "k2", 0, a));
        Assert.Equal("BEVEL134", ex.Code);
        Assert.True(c.Record("img/x.480w.abcdef01.webp", "/c/2", "k2", 0, b)); // same path, other run: no conflict
        Assert.Equal("k1", c.Snapshot(a).Single().Value.CacheKey);
        Assert.Equal("k2", c.Snapshot(b).Single().Value.CacheKey);
    }

    [Fact]
    public void ParallelRecordsInTwoRunsStayPartitioned()
    {
        var c = Active();
        object a = new(), b = new();
        Parallel.For(0, 400, new ParallelOptions { MaxDegreeOfParallelism = 16 }, n =>
        {
            var (run, tag) = n % 2 == 0 ? (a, "a") : (b, "b");
            c.Record($"img/{tag}{n / 2 % 50:D2}.480w.abcdef01.webp", "/c", tag, 0, run);
        });
        Assert.Equal(50, c.Snapshot(a).Count);
        Assert.Equal(50, c.Snapshot(b).Count);
        Assert.All(c.Snapshot(a), e => Assert.StartsWith("img/a", e.Key));
        Assert.All(c.Snapshot(b), e => Assert.StartsWith("img/b", e.Key));
    }

    [Fact]
    public void AnUnresetRunIsReleasedWhenItsTokenIsDropped()
    {
        var c = Active();
        static WeakReference Fill(ImageRequirementCollector c)
        {
            object run = new();
            c.Record("img/x.480w.abcdef01.webp", "/c", "k", 0, run);
            return new WeakReference(run);
        }

        var weak = Fill(c);
        for (var i = 0; i < 5 && weak.IsAlive; i++)
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
        }

        Assert.False(weak.IsAlive);
        Assert.Equal(0, c.TotalCount);
    }
}

public sealed class CollectorProductionLifecycleTests
{
    [Fact]
    public void ResolvedFromDiAlwaysRecordsBecauseTheComponentGatesOnExportState()
    {
        var services = new ServiceCollection();
        services.AddSingleton<ImageRequirementCollector>();
        var c = services.BuildServiceProvider().GetRequiredService<ImageRequirementCollector>();
        Assert.True(c.Record("a.480w.abcdef01.webp", "/c/a", "k"));
        Assert.Single(c.Snapshot());
    }
}
