using Bevel.Images.Internal;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Logging;

namespace Bevel.Images.Tests;

/// <summary>
/// Content chooses the URL on the Markdown path: a variant-path conflict is a controlled warning (never a throw), an
/// image's variants are recorded all-or-nothing, and any number of URL spellings or sizes values for one file cost one
/// preparation per render scope.
/// </summary>
public sealed class MarkdownHardeningTests : IDisposable
{
    private readonly List<Rig> _rigs = [];

    public void Dispose()
    {
        foreach (var r in _rigs) r.Dispose();
    }

    private sealed class Links(string prefix) : ISiteLinks
    {
        public string To(object item) => throw new NotSupportedException();
        public string To<TPage>(object itemOrRouteValues) where TPage : IComponent => throw new NotSupportedException();
        public string To<TPage>() where TPage : IComponent => throw new NotSupportedException();
        public string Asset(string path) => path.StartsWith('/') && !path.StartsWith("//") ? prefix + path : path;
    }

    private sealed class Env(string root, string web) : IWebHostEnvironment
    {
        public string ApplicationName { get; set; } = "t";
        public IFileProvider WebRootFileProvider { get; set; } = new PhysicalFileProvider(web);
        public string WebRootPath { get; set; } = web;
        public string EnvironmentName { get; set; } = "Development";
        public string ContentRootPath { get; set; } = root;
        public IFileProvider ContentRootFileProvider { get; set; } = new PhysicalFileProvider(root);
    }

    internal sealed class ListLogger(List<string> sink) : ILoggerProvider, ILogger
    {
        public ILogger CreateLogger(string c) => this;
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel l) => true;
        public void Log<TState>(LogLevel l, EventId e, TState s, Exception? x, Func<TState, Exception?, string> f)
        {
            lock (sink) sink.Add(f(s, x));
        }

        public void Dispose() { }
    }

    internal class CountingEncoder(long maxPixels = 40_000_000) : IImageEncoder
    {
        private readonly MeziantouImageEncoder _inner = new(maxPixels);
        private int _probes;
        protected virtual Task BeforeProbeAsync() => Task.CompletedTask;
        public int Probes => Volatile.Read(ref _probes);
        public string EncoderVersion => _inner.EncoderVersion;

        public async Task<ImageProbe> ProbeAsync(Stream source, string? fileName = null, CancellationToken cancellationToken = default)
        {
            Interlocked.Increment(ref _probes);
            await BeforeProbeAsync();
            return await _inner.ProbeAsync(source, fileName, cancellationToken);
        }

        public Task<EncodeResult> EncodeAsync(Stream source, VariantSpec spec, Stream output, string? fileName = null,
            CancellationToken cancellationToken = default) =>
            _inner.EncodeAsync(source, spec, output, fileName, cancellationToken);
    }

    /// <summary>A private content root with its own image cache, so cold/warm state never leaks between rigs.</summary>
    internal sealed class Rig : IDisposable
    {
        public readonly string Root = Path.Combine(Path.GetTempPath(), "bevel-imgh-" + Guid.NewGuid().ToString("N"));
        public readonly List<string> Log = [];
        public readonly CountingEncoder Encoder;
        public readonly ServiceProvider Sp;

        public Rig(string pathBase = "", Action<BevelImagesOptions>? configure = null, long maxPixels = 40_000_000,
            string[]? assetPrefixes = null, CountingEncoder? encoder = null)
        {
            Encoder = encoder ?? new CountingEncoder(maxPixels);
            var posts = Path.Combine(Root, "Data", "Posts");
            Directory.CreateDirectory(Path.Combine(posts, "a"));
            File.Copy(Path.Combine(GoldenImage.RepoRoot, "tests", "Fixtures", "Images", "baseline.jpg"), Path.Combine(posts, "a", "hero.jpg"));
            var web = Path.Combine(Root, "wwwroot");
            Directory.CreateDirectory(Path.Combine(web, "pics"));
            var fixtures = Path.Combine(GoldenImage.RepoRoot, "tests", "Fixtures", "Images");
            File.Copy(Path.Combine(fixtures, "baseline.jpg"), Path.Combine(web, "pics", "baseline.jpg"));
            File.Copy(Path.Combine(fixtures, "progressive.jpg"), Path.Combine(web, "pics", "other.jpg"));
            var s = new ServiceCollection();
            s.AddLogging(b => b.AddProvider(new ListLogger(Log)));
            s.Configure<BevelOptions>(o =>
            {
                o.PathBase = pathBase;
                foreach (var prefix in assetPrefixes ?? []) o.AssetFolders.Add(new BevelAssetFolder(posts, prefix, "**/*.jpg"));
            });
            s.AddSingleton<ISiteLinks>(new Links(pathBase));
            s.AddSingleton<IWebHostEnvironment>(new Env(Root, web));
            s.AddSingleton<IImageEncoder>(Encoder);
            s.AddBevelImages(configure);
            Sp = s.BuildServiceProvider();
            // The served directories were written just now; age them so listings are trusted from their timestamps (the steady
            // state of a real site), as SourceFileIdentity's racy-entry rule requires.
            var old = DateTime.UtcNow.AddHours(-1);
            foreach (var d in new[] { web, Path.Combine(web, "pics"), Path.Combine(Root, "Data"), posts, Path.Combine(posts, "a") })
                Directory.SetLastWriteTimeUtc(d, old);
        }

        public Scope NewScope(bool export = true) => new(this, export);

        public ImageRequirementCollector Collector => Sp.GetRequiredService<ImageRequirementCollector>();
        public ImageVariantCache Cache => Sp.GetRequiredService<ImageVariantCache>();
        public int CacheCalls => Cache.HitCount + Cache.EncodeCount;

        public void Dispose()
        {
            Sp.Dispose();
            try { Directory.Delete(Root, true); } catch (IOException) { }
        }
    }

    internal sealed class Scope : IDisposable
    {
        private readonly IServiceScope _scope;
        public readonly object? Run;
        public readonly ResponsiveImagePreparer Preparer;
        public readonly IBevelResponsiveImages Seam;

        public Scope(Rig rig, bool export)
        {
            _scope = rig.Sp.CreateScope();
            if (export)
            {
                Run = new object();
                _scope.ServiceProvider.GetRequiredService<BevelExportState>()
                    .Activate(new Dictionary<BevelEndpointRegistration, HashSet<string>>(), run: Run);
            }

            Preparer = _scope.ServiceProvider.GetRequiredService<ResponsiveImagePreparer>();
            Seam = _scope.ServiceProvider.GetRequiredService<IBevelResponsiveImages>();
        }

        public ValueTask<BevelResponsiveImage?> Md(string url, string? sizes = null) =>
            Seam.PrepareAsync(new BevelResponsiveImageRequest(url, sizes), TestContext.Current.CancellationToken);

        public void Dispose() => _scope.Dispose();
    }

    private Rig NewRig(string pathBase = "", Action<BevelImagesOptions>? configure = null, long maxPixels = 40_000_000,
        string[]? assetPrefixes = null, CountingEncoder? encoder = null)
    {
        var r = new Rig(pathBase, configure, maxPixels, assetPrefixes, encoder);
        _rigs.Add(r);
        return r;
    }

    // ---- memoization: URL spellings and sizes values never multiply the work ----

    [Fact]
    public async Task Many_url_spellings_and_sizes_values_for_one_file_cost_one_preparation()
    {
        var spellings = new List<string>
        {
            "/pics/baseline.jpg", "/sub/pics/baseline.jpg", "/pics/baseline.jpg#frag", "/pics/%62aseline.jpg",
            "/sub/pics/%62aseline.jpg?x=%20", "/pics/baseline.jpg?v=1#a",
        };
        spellings.AddRange(Enumerable.Range(0, 50).Select(i => $"/pics/baseline.jpg?n={i}"));

        // Baseline: what exactly one request costs.
        var one = NewRig("/sub");
        using (var s = one.NewScope()) Assert.NotNull(await s.Md("/pics/baseline.jpg"));
        var probes1 = one.Encoder.Probes;
        var calls1 = one.CacheCalls;
        Assert.Equal(2, calls1); // 480 and 640

        var many = NewRig("/sub");
        using var scope = many.NewScope();
        var results = new List<BevelResponsiveImage>();
        for (var i = 0; i < spellings.Count; i++)
            results.Add((await scope.Md(spellings[i], i % 2 == 0 ? $"{i}vw" : null))!);

        Assert.Equal(probes1, many.Encoder.Probes);
        Assert.Equal(calls1, many.CacheCalls);
        Assert.Equal(2, many.Cache.EncodeCount);
        Assert.Single(results.Select(r => r.SrcSet).Distinct());
        Assert.Single(results.Select(r => r.FallbackSrc).Distinct());
        Assert.Equal("/sub/pics/baseline.jpg", results[0].FallbackSrc);
        for (var i = 0; i < results.Count; i++) Assert.Equal(i % 2 == 0 ? $"{i}vw" : "100vw", results[i].Sizes); // each request keeps its own sizes
        Assert.Equal(2, many.Collector.Snapshot(scope.Run).Count);
        Assert.Equal(2, many.Collector.TotalCount);
    }

    [Fact]
    public async Task A_new_scope_prepares_again()
    {
        var rig = NewRig();
        using (var a = rig.NewScope()) Assert.NotNull(await a.Md("/pics/baseline.jpg"));
        var calls = rig.CacheCalls;
        using (var b = rig.NewScope()) Assert.NotNull(await b.Md("/pics/baseline.jpg?again=1"));
        Assert.Equal(calls * 2, rig.CacheCalls);
    }

    [Fact]
    public async Task Different_encode_settings_are_not_shared()
    {
        var rig = NewRig(configure: o => o.Rules.Add("pics/other.jpg", r => r.Quality = 50));
        using var s = rig.NewScope();
        var a = await s.Md("/pics/baseline.jpg");
        var b = await s.Md("/pics/other.jpg");
        Assert.NotEqual(a!.SrcSet, b!.SrcSet);
        Assert.Equal(4, rig.CacheCalls);
    }

    [Fact]
    public async Task Warnings_are_logged_once_per_scope_not_once_per_reference()
    {
        var rig = NewRig(configure: o => o.MaxSourcePixels = 1000, maxPixels: 1000);
        using (var s = rig.NewScope())
        {
            for (var i = 0; i < 20; i++)
            {
                Assert.Null(await s.Md($"/pics/baseline.jpg?n={i}", $"{i}vw")); // oversized: BEVEL132
                Assert.Null(await s.Md($"/pics/missing.jpg?n={i}")); // unresolvable: BEVEL131
            }
        }

        Assert.Single(rig.Log, m => m.StartsWith("warning BEVEL132:", StringComparison.Ordinal));
        Assert.Single(rig.Log, m => m.StartsWith("warning BEVEL131:", StringComparison.Ordinal));

        using (var again = rig.NewScope())
        {
            Assert.Null(await again.Md("/pics/baseline.jpg"));
            Assert.Null(await again.Md("/pics/missing.jpg"));
        }

        Assert.Equal(2, rig.Log.Count(m => m.StartsWith("warning BEVEL132:", StringComparison.Ordinal)));
        Assert.Equal(2, rig.Log.Count(m => m.StartsWith("warning BEVEL131:", StringComparison.Ordinal)));
    }

    [Fact]
    public async Task Component_and_markdown_preparations_are_kept_apart_but_record_the_same_set()
    {
        var rig = NewRig();
        using var s = rig.NewScope();
        var component = await s.Preparer.PrepareAsync(new PrepareRequest("/pics/baseline.jpg"), TestContext.Current.CancellationToken);
        var markdown = await s.Md("/pics/baseline.jpg");
        Assert.Equal(component.SrcSet, markdown!.SrcSet);
        Assert.Equal(4, rig.CacheCalls); // not shared: the policies differ on failure (throw versus warn)
        Assert.Equal(2, rig.Collector.Snapshot(s.Run).Count); // but recording is idempotent: one set
    }

    [Fact]
    public async Task A_failed_preparation_is_not_remembered()
    {
        var rig = NewRig();
        using var s = rig.NewScope();
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
            await s.Seam.PrepareAsync(new BevelResponsiveImageRequest("/pics/baseline.jpg", null), cts.Token));
        Assert.NotNull(await s.Md("/pics/baseline.jpg")); // a later request is not poisoned by the cancelled one
    }

    // ---- BEVEL134 is a controlled result for content, and recording is all-or-nothing ----

    /// <summary>Pre-records, under <paramref name="scope"/>'s run, the 480w variant of baseline.jpg with the path in another casing and another key.</summary>
    private static async Task<string> PoisonAsync(Rig rig, Scope scope)
    {
        string rel;
        using (var probe = rig.NewScope())
        {
            await probe.Md("/pics/baseline.jpg");
            rel = probe.Run is null ? "" : rig.Collector.Snapshot(probe.Run).Single(e => e.Key.Contains(".480w.")).Key;
        }

        var cased = rel.Replace("baseline", "BASELINE", StringComparison.Ordinal);
        Assert.NotEqual(rel, cased);
        rig.Collector.Record(cased, Path.Combine(rig.Root, "poison.webp"), "poisoned-key", 0, scope.Run);
        return cased;
    }

    [Fact]
    public async Task Markdown_path_conflict_warns_BEVEL134_returns_null_and_records_nothing_for_that_image()
    {
        var rig = NewRig();
        using var s = rig.NewScope();
        Assert.NotNull(await s.Md("/pics/other.jpg")); // an earlier, healthy image in the same run
        var before = rig.Collector.Snapshot(s.Run).Select(e => e.Key).ToArray();
        Assert.Equal(2, before.Length);
        var cased = await PoisonAsync(rig, s);

        var result = await s.Md("/pics/baseline.jpg");

        Assert.Null(result);
        var m = Assert.Single(rig.Log, x => x.Contains("BEVEL134"));
        Assert.StartsWith("warning BEVEL134:", m);
        Assert.Contains("/bevel/reference/diagnostics/bevel134/", m);
        Assert.Contains(cased, m);
        Assert.Contains("baseline.480w.", m); // both paths are named
        var after = rig.Collector.Snapshot(s.Run).Select(e => e.Key).ToArray();
        Assert.Equal(before.Append(cased).Order(StringComparer.Ordinal), after.Order(StringComparer.Ordinal)); // no 640w orphan, earlier image untouched
    }

    [Fact]
    public async Task Component_path_still_throws_BEVEL134_and_leaves_no_partial_record()
    {
        var rig = NewRig();
        using var s = rig.NewScope();
        await PoisonAsync(rig, s);
        var before = rig.Collector.Snapshot(s.Run).Count;

        var ex = await Assert.ThrowsAsync<ImageDiagnosticException>(async () =>
            await s.Preparer.PrepareAsync(new PrepareRequest("/pics/baseline.jpg"), TestContext.Current.CancellationToken));

        Assert.Equal("BEVEL134", ex.Code);
        Assert.Equal(before, rig.Collector.Snapshot(s.Run).Count); // the 640w variant was not recorded on its own
        Assert.DoesNotContain(rig.Collector.Snapshot(s.Run), e => e.Key.Contains(".640w."));
    }

    [Fact]
    public void RecordAll_is_all_or_nothing_within_a_run_and_independent_across_runs()
    {
        var c = new ImageRequirementCollector(() => true);
        object a = new(), b = new();
        c.Record("img/x.480w.abcdef01.webp", "/c/1", "k1", 0, a);

        var ex = Assert.Throws<ImageDiagnosticException>(() => c.RecordAll(
            [("img/new.480w.11111111.webp", "/c/n", "kn"), ("IMG/x.480w.abcdef01.webp", "/c/2", "k2")], 0, a));
        Assert.Equal("BEVEL134", ex.Code);
        Assert.Contains("IMG/x.480w.abcdef01.webp", ex.Detail);
        Assert.Contains("img/x.480w.abcdef01.webp", ex.Detail);
        Assert.Equal(["img/x.480w.abcdef01.webp"], c.Snapshot(a).Select(e => e.Key)); // the first entry of the batch was not inserted

        Assert.True(c.RecordAll([("img/new.480w.11111111.webp", "/c/n", "kn"), ("img/x.480w.abcdef01.webp", "/c/1", "k1")], 5, a)); // idempotent for the same key
        Assert.Equal(2, c.Snapshot(a).Count);
        Assert.True(c.RecordAll([("IMG/x.480w.abcdef01.webp", "/c/2", "k2")], 0, b)); // another run: no conflict
        Assert.Single(c.Snapshot(b));
        Assert.Throws<ArgumentException>(() => c.RecordAll([("ok/a.webp", "/c", "k"), ("../b.webp", "/c", "k")], 0, b));
        Assert.Single(c.Snapshot(b)); // validation also happens before any insert
    }

    [Fact]
    public async Task Dev_registry_registers_after_the_final_list_and_cannot_conflict()
    {
        var rig = NewRig();
        using var s = rig.NewScope(export: false);
        Assert.NotNull(await s.Md("/pics/baseline.jpg"));
        Assert.NotNull(await s.Md("/pics/baseline.jpg?n=2"));
        Assert.Equal(2, rig.Sp.GetRequiredService<DevVariantRegistry>().Count);
        Assert.Equal(0, rig.Collector.TotalCount);
    }

    private sealed class GatedProbeEncoder : CountingEncoder
    {
        public readonly TaskCompletionSource Entered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public readonly TaskCompletionSource Release = new(TaskCreationOptions.RunContinuationsAsynchronously);

        protected override Task BeforeProbeAsync()
        {
            Entered.TrySetResult();
            return Release.Task;
        }
    }

    // ---- the memo shares file work, never URL-dependent values ----

    [Fact]
    public async Task One_file_under_two_asset_prefixes_shares_the_encode_work_but_not_the_urls()
    {
        var one = NewRig(assetPrefixes: ["/posts"]);
        using (var s1 = one.NewScope()) Assert.NotNull(await s1.Md("/posts/a/hero.jpg"));
        var probes1 = one.Encoder.Probes;
        var calls1 = one.CacheCalls;

        var rig = NewRig(assetPrefixes: ["/posts", "/articles"]);
        using var s = rig.NewScope();
        var posts = await s.Md("/posts/a/hero.jpg");
        var articles = await s.Md("/articles/a/hero.jpg", "40vw");
        var postsAgain = await s.Md("/posts/a/hero.jpg?x=1", "10vw");

        Assert.Equal(probes1, rig.Encoder.Probes); // one probe, one set of cache calls for the one file
        Assert.Equal(calls1, rig.CacheCalls);
        Assert.Equal("/posts/a/hero.jpg", posts!.FallbackSrc);
        Assert.Equal("/articles/a/hero.jpg", articles!.FallbackSrc);
        Assert.StartsWith("/posts/a/hero.480w.", posts.SrcSet);
        Assert.StartsWith("/articles/a/hero.480w.", articles.SrcSet);
        Assert.DoesNotContain("/articles/", posts.SrcSet);
        Assert.DoesNotContain("/posts/", articles.SrcSet);
        Assert.Equal(posts.SrcSet, postsAgain!.SrcSet);
        Assert.Equal("40vw", articles.Sizes);
        // Each URL's variants are recorded under its own paths: two sets.
        var keys = rig.Collector.Snapshot(s.Run).Select(e => e.Key).ToArray();
        Assert.Equal(4, keys.Length);
        Assert.Equal(2, keys.Count(k => k.StartsWith("posts/a/hero.", StringComparison.Ordinal)));
        Assert.Equal(2, keys.Count(k => k.StartsWith("articles/a/hero.", StringComparison.Ordinal)));
        // The component policy gets its own correct URLs too.
        var comp = await s.Preparer.PrepareAsync(new PrepareRequest("/articles/a/hero.jpg"), TestContext.Current.CancellationToken);
        Assert.Equal("/articles/a/hero.jpg", comp.FallbackSrc);
        Assert.Equal(articles.SrcSet, comp.SrcSet);
    }

    [Fact]
    public async Task A_conflict_on_one_site_path_does_not_affect_the_other_site_path_of_the_same_file()
    {
        var rig = NewRig(assetPrefixes: ["/posts", "/articles"]);
        using var s = rig.NewScope();
        // Poison only the /posts 480w path (another casing, another key).
        string rel;
        using (var probe = rig.NewScope())
        {
            await probe.Md("/posts/a/hero.jpg");
            rel = rig.Collector.Snapshot(probe.Run).Single(e => e.Key.Contains(".480w.")).Key;
        }

        rig.Collector.Record(rel.Replace("hero", "HERO", StringComparison.Ordinal), Path.Combine(rig.Root, "poison.webp"), "poisoned", 0, s.Run);

        Assert.Null(await s.Md("/posts/a/hero.jpg")); // judged by its own conflict check: warns, plain
        Assert.Single(rig.Log, m => m.StartsWith("warning BEVEL134:", StringComparison.Ordinal));
        var articles = await s.Md("/articles/a/hero.jpg"); // the other prefix has other paths: fine
        Assert.NotNull(articles);
        Assert.Equal(3, rig.Collector.Snapshot(s.Run).Count); // the poison entry + the two /articles variants
        Assert.Null(await s.Md("/posts/a/hero.jpg?again")); // memoized: no second warning
        Assert.Single(rig.Log, m => m.StartsWith("warning BEVEL134:", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Dev_registers_each_prefixs_urls_for_one_file()
    {
        var rig = NewRig(assetPrefixes: ["/posts", "/articles"]);
        using var s = rig.NewScope(export: false);
        var a = await s.Md("/posts/a/hero.jpg");
        var b = await s.Md("/articles/a/hero.jpg");
        var reg = rig.Sp.GetRequiredService<DevVariantRegistry>();
        Assert.Equal(4, reg.Count);
        foreach (var (r, prefix) in new[] { (a!, "posts"), (b!, "articles") })
            foreach (var c in r.SrcSet.Split(", "))
            {
                var v = reg.TryGet(c.Split(' ')[0]);
                Assert.NotNull(v);
                Assert.Equal($"/{prefix}/a/hero.jpg", v.SourceUrl); // the dev redirect target is that URL's own original
            }
    }

    // ---- cancellation of one caller never fails another ----

    [Fact]
    public async Task A_cancelling_caller_stops_waiting_without_failing_the_other_and_the_work_runs_once()
    {
        var baseline = NewRig();
        using (var one = baseline.NewScope()) Assert.NotNull(await one.Md("/pics/baseline.jpg"));

        var gate = new GatedProbeEncoder();
        var rig = NewRig(encoder: gate);
        using var s = rig.NewScope();
        using var ctsA = new CancellationTokenSource();

        var a = s.Seam.PrepareAsync(new BevelResponsiveImageRequest("/pics/baseline.jpg", null), ctsA.Token).AsTask();
        await gate.Entered.Task.WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);
        var b = s.Seam.PrepareAsync(new BevelResponsiveImageRequest("/pics/baseline.jpg?b=1", "5vw"), TestContext.Current.CancellationToken).AsTask();

        await ctsA.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => a);
        Assert.False(b.IsCompleted); // still waiting on the shared work

        gate.Release.SetResult();
        var result = await b;
        Assert.NotNull(result);
        Assert.Equal("5vw", result.Sizes);
        Assert.Equal(baseline.Encoder.Probes, rig.Encoder.Probes); // exactly what one preparation costs
        Assert.Equal(2, rig.Cache.EncodeCount);
        Assert.Equal(2, rig.Collector.Snapshot(s.Run).Count);
    }

    // ---- RecordAll checks the batch against itself ----

    [Fact]
    public void RecordAll_rejects_an_internally_conflicting_batch_on_an_empty_run_and_on_a_run_with_entries()
    {
        var c = new ImageRequirementCollector(() => true);
        object empty = new(), busy = new();
        c.Record("img/existing.480w.00000000.webp", "/c/e", "ke", 0, busy);

        foreach (var run in new[] { empty, busy })
        {
            var same = Assert.Throws<ImageDiagnosticException>(() => c.RecordAll(
                [("img/a.480w.aaaaaaaa.webp", "/c/1", "k1"), ("img/a.480w.aaaaaaaa.webp", "/c/2", "k2")], 0, run));
            Assert.Equal("BEVEL134", same.Code);
            var cased = Assert.Throws<ImageDiagnosticException>(() => c.RecordAll(
                [("img/ok.480w.bbbbbbbb.webp", "/c/3", "k3"), ("img/B.480w.cccccccc.webp", "/c/4", "k4"), ("IMG/b.480w.cccccccc.webp", "/c/5", "k5")], 0, run));
            Assert.Equal("BEVEL134", cased.Code);
            var sameKeyOtherCasing = Assert.Throws<ImageDiagnosticException>(() => c.RecordAll(
                [("img/x.480w.dddddddd.webp", "/c/6", "k6"), ("IMG/x.480w.dddddddd.webp", "/c/6", "k6")], 0, run));
            Assert.Equal("BEVEL134", sameKeyOtherCasing.Code);
        }

        Assert.Empty(c.Snapshot(empty)); // nothing of any rejected batch was inserted
        Assert.Equal(["img/existing.480w.00000000.webp"], c.Snapshot(busy).Select(e => e.Key));
    }

    [Fact]
    public void RecordAll_accepts_a_consistent_duplicate_as_one_entry()
    {
        var c = new ImageRequirementCollector(() => true);
        object run = new();
        Assert.True(c.RecordAll([("img/a.480w.aaaaaaaa.webp", "/c/1", "k1"), ("img/a.480w.aaaaaaaa.webp", "/c/1", "k1")], 3, run));
        Assert.Single(c.Snapshot(run));
        Assert.True(c.RecordAll([("img/a.480w.aaaaaaaa.webp", "/c/1", "k1")], 3, run)); // idempotent with the existing entry
        Assert.Single(c.Snapshot(run));
    }
}
