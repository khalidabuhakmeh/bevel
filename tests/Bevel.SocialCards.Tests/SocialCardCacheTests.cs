using Bevel.SocialCards.Internal;

namespace Bevel.SocialCards.Tests;

public sealed class SocialCardCacheTests : IDisposable
{
    private static readonly SocialCardViewport Vp = new(1200, 630);
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "bevel-sc-cache-" + Guid.NewGuid().ToString("N"));
    private int _renders;
    private byte[] _font = [1, 2, 3];
    private byte[] _bg = [4, 5, 6];

    public void Dispose()
    {
        if (Directory.Exists(_dir)) Directory.Delete(_dir, true);
    }

    private SocialCardCache NewCache(bool enabled = true) => new(_dir, enabled);

    private InMemorySocialCardAssetSource Assets() =>
        new InMemorySocialCardAssetSource().Add("/_card/bevel/fonts/Inter.woff2", _font).Add("/_card/assets/bg.png", _bg);

    private ValueTask<SocialCardRenderOutput> Render(ISocialCardAssetSource src, CancellationToken ct)
    {
        Interlocked.Increment(ref _renders);
        var served = new[] { "/_card/assets/bg.png", "/_card/bevel/fonts/Inter.woff2" }
            .Select(u => new SocialCardServedAsset(u, src.TryGetAsync(u, ct).AsTask().Result!.Sha256)).ToArray();
        return ValueTask.FromResult(new SocialCardRenderOutput([9, 9, (byte)_renders], served, ["/_card/assets/none.png"]));
    }

    private async Task<bool> Run(SocialCardCache cache, string preKey)
    {
        var ct = TestContext.Current.CancellationToken;
        var src = Assets();
        return (await cache.GetOrRenderAsync(preKey, src, c => Render(src, c), ct)).Hit;
    }

    private static string Key(string html = "<h1>a</h1>", string version = "1.0", int w = 1200, string? template = null, string? style = "minimal-light", string renderer = "Html") =>
        SocialCardCacheKey.PreKey(html, version, new SocialCardViewport(w, 630), renderer, template, style);

    [Fact]
    public async Task Second_run_is_hit_with_zero_renders()
    {
        var c = NewCache();
        Assert.False(await Run(c, Key()));
        Assert.True(await Run(c, Key()));
        Assert.True(await Run(c, Key()));
        Assert.Equal(1, _renders);
    }

    [Fact]
    public async Task Persists_across_instances_after_flush()
    {
        var a = NewCache();
        await Run(a, Key());
        a.Flush();
        Assert.True(await Run(NewCache(), Key()));
        Assert.Equal(1, _renders);
    }

    [Fact]
    public async Task Pre_key_inputs_each_miss()
    {
        var c = NewCache();
        await Run(c, Key());
        Assert.True(await Run(c, Key()));
        Assert.False(await Run(c, Key(html: "<h1>b</h1>")));
        Assert.False(await Run(c, Key(version: "2.0")));
        Assert.False(await Run(c, Key(w: 1000)));
        Assert.False(await Run(c, Key(template: "LaunchCard")));
        Assert.False(await Run(c, Key(style: "gradient")));
        Assert.False(await Run(c, Key(renderer: "Custom")));
        Assert.Equal(7, _renders);
    }

    [Fact]
    public async Task Background_and_font_changes_miss_then_hit()
    {
        var c = NewCache();
        await Run(c, Key());
        _bg = [7, 7];
        Assert.False(await Run(c, Key()));
        Assert.True(await Run(c, Key()));
        _font = [8, 8];
        Assert.False(await Run(c, Key()));
        Assert.True(await Run(c, Key()));
        Assert.Equal(3, _renders);
    }

    [Fact]
    public async Task Previously_missing_asset_appearing_is_a_miss()
    {
        var c = NewCache();
        var ct = TestContext.Current.CancellationToken;
        var src = Assets();
        await c.GetOrRenderAsync(Key(), src, x => Render(src, x), ct);
        var withNone = Assets().Add("/_card/assets/none.png", [1]);
        var r = await c.GetOrRenderAsync(Key(), withNone, x => Render(withNone, x), ct);
        Assert.False(r.Hit);
    }

    [Fact]
    public async Task Corrupt_index_is_rebuilt()
    {
        var a = NewCache();
        await Run(a, Key());
        a.Flush();
        File.WriteAllText(Path.Combine(_dir, "index.json"), "{ not json");
        Assert.False(await Run(NewCache(), Key()));
        Assert.Equal(2, _renders);
        File.WriteAllText(Path.Combine(_dir, "index.json"), "{\"x\":{\"FullKey\":null}}");
        Assert.False(await Run(NewCache(), Key()));
    }

    [Fact]
    public async Task Missing_blob_is_a_miss()
    {
        var a = NewCache();
        await Run(a, Key());
        a.Flush();
        foreach (var f in Directory.GetFiles(Path.Combine(_dir, "blobs"))) File.Delete(f);
        Assert.False(await Run(NewCache(), Key()));
    }

    [Fact]
    public async Task Disabled_cache_always_renders_and_writes_nothing()
    {
        var c = NewCache(enabled: false);
        await Run(c, Key());
        await Run(c, Key());
        c.Flush();
        Assert.Equal(2, _renders);
        Assert.False(Directory.Exists(_dir));
    }

    [Fact]
    public async Task Concurrent_renders_and_flushes_are_safe()
    {
        var c = NewCache();
        await Task.WhenAll(Enumerable.Range(0, 32).Select(i => Task.Run(async () =>
        {
            await Run(c, Key(html: "<h1>" + i % 8 + "</h1>"));
            if (i % 4 == 0) c.Flush();
        }, TestContext.Current.CancellationToken)));
        c.Flush();
        var fresh = NewCache();
        for (var i = 0; i < 8; i++) Assert.True(await Run(fresh, Key(html: "<h1>" + i + "</h1>")));
        Assert.Empty(Directory.GetFiles(_dir, "*.tmp", SearchOption.AllDirectories));
    }

    [Fact]
    public async Task Prune_removes_unused_entries_and_blobs()
    {
        var a = NewCache();
        await Run(a, Key(html: "old"));
        await Run(a, Key(html: "keep"));
        a.Flush();
        var b = NewCache();
        await Run(b, Key(html: "keep"));
        b.Flush(prune: true);
        Assert.Single(Directory.GetFiles(Path.Combine(_dir, "blobs")));
        Assert.True(await Run(NewCache(), Key(html: "keep")));
        Assert.False(await Run(NewCache(), Key(html: "old")));
    }

    [Fact]
    public void Resolve_directory_is_relative_to_content_root()
    {
        var root = Path.GetFullPath(Path.Combine(_dir, "root"));
        Assert.Equal(Path.Combine(root, "obj", "bevel", "social-card-cache"), SocialCardCache.ResolveDirectory(null, root));
        Assert.Equal(Path.Combine(root, "c"), SocialCardCache.ResolveDirectory("c", root));
    }

    [Fact]
    public void Current_version_is_stable_and_nonempty() =>
        Assert.Equal(SocialCardCacheKey.CurrentVersion(), SocialCardCacheKey.CurrentVersion());

    [Fact]
    public async Task Tampered_index_keys_are_ignored_and_never_touch_files_outside_the_cache()
    {
        var parent = Path.Combine(Path.GetTempPath(), "bevel-sc-evil-" + Guid.NewGuid().ToString("N"));
        var cacheDir = Path.Combine(parent, "cache");
        Directory.CreateDirectory(Path.Combine(cacheDir, "blobs"));
        try
        {
            var victim = Path.Combine(parent, "evil.png");
            File.WriteAllBytes(victim, [1, 2, 3]);
            var abs = Path.Combine(parent, "evil");
            File.WriteAllBytes(abs + ".png", [1, 2, 3]);
            var good = Key();
            var entry = "{\"FullKey\":\"KEY\",\"Assets\":[],\"Misses\":[]}";
            string E(string k) => entry.Replace("KEY", k.Replace("\\", "\\\\"));
            File.WriteAllText(Path.Combine(cacheDir, "index.json"),
                "{" + string.Join(",",
                    $"\"{good}\":{E("../../evil")}",
                    $"\"../../evil\":{E(good)}",
                    $"\"/abs\":{E(abs.Replace("\\", "/"))}",
                    $"\"UPPER\":{E(new string('A', 64))}") + "}");

            var cache = new SocialCardCache(cacheDir);
            var ct = TestContext.Current.CancellationToken;
            Assert.Null(await cache.TryGetAsync(good, Assets(), ct));
            Assert.Null(await cache.TryGetAsync("../../evil", Assets(), ct));
            cache.Flush(prune: true);

            Assert.True(File.Exists(victim));
            Assert.True(File.Exists(abs + ".png"));
            Assert.Equal([1, 2, 3], File.ReadAllBytes(victim));
            Assert.DoesNotContain("evil", File.ReadAllText(Path.Combine(cacheDir, "index.json")));
        }
        finally
        {
            Directory.Delete(parent, true);
        }
    }
}
