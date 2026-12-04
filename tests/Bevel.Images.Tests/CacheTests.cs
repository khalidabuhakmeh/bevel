using Bevel.Images.Internal;

namespace Bevel.Images.Tests;

public sealed class CacheTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "bevel-cache-" + Guid.NewGuid().ToString("N"));

    public CacheTests() => Directory.CreateDirectory(_root);

    public void Dispose()
    {
        try
        {
            Directory.Delete(_root, true);
        }
        catch (IOException)
        {
        }
    }

    private sealed class FakeEncoder(string version = "v1", int outputSize = 10, bool fail = false, int delayMs = 0)
        : IImageEncoder
    {
        public int Encodes;
        public string EncoderVersion { get; } = version;

        public Task<ImageProbe> ProbeAsync(Stream source, string? fileName = null,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(ProbeFake(source, fileName));

        public async Task<EncodeResult> EncodeAsync(Stream source, VariantSpec spec, Stream output,
            string? fileName = null, CancellationToken cancellationToken = default)
        {
            Interlocked.Increment(ref Encodes);
            if (delayMs > 0) await Task.Delay(delayMs, cancellationToken);
            if (fail) throw new IOException("boom");
            await output.WriteAsync(FakeWebP(outputSize, spec.Width, spec.Width / 2), cancellationToken);
            return new EncodeResult(true, spec.Width, spec.Width / 2);
        }
    }

    internal static byte[] FakeWebP(int size, int w, int h)
    {
        var b = new byte[Math.Max(size, 8)];
        BitConverter.TryWriteBytes(b.AsSpan(0, 4), w);
        BitConverter.TryWriteBytes(b.AsSpan(4, 4), h);
        return b;
    }

    internal static ImageProbe ProbeFake(Stream source, string? fileName)
    {
        if (fileName?.EndsWith(".webp", StringComparison.OrdinalIgnoreCase) == true)
        {
            var h = new byte[8];
            source.ReadExactly(h);
            return new ImageProbe(SourceImageFormat.WebP, BitConverter.ToInt32(h, 0), BitConverter.ToInt32(h, 4), false,
                false,
                PassThroughReason.AlreadyWebP);
        }

        return new ImageProbe(SourceImageFormat.Jpeg, 100, 50, false, false);
    }

    private string Source(string name = "a.jpg", int size = 1000, byte fill = 1)
    {
        var p = Path.Combine(_root, name);
        File.WriteAllBytes(p, Enumerable.Repeat(fill, size).ToArray());
        return p;
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task SecondCall_DoesNotEncode_AndFileLivesUnderKeyPrefix()
    {
        var enc = new FakeEncoder();
        var cache = new ImageVariantCache(enc, _root);
        var src = Source();
        var a = await cache.GetOrCreateAsync(src, new VariantSpec(480, 80, false), Ct);
        var b = await new ImageVariantCache(enc, _root).GetOrCreateAsync(src, new VariantSpec(480, 80, false), Ct);
        Assert.Equal(1, enc.Encodes);
        Assert.True(a.Kept && b.Kept && b.CacheHit);
        Assert.Equal(a.Path, b.Path);
        Assert.Equal(Path.Combine(_root, "obj", "bevel-images", "v1", a.Key![..2], a.Key + ".webp"), a.Path);
        Assert.True(File.Exists(Path.ChangeExtension(a.Path, ".json")));
        Assert.True(ImageVariantCache.IsValidKey(a.Key));
        Assert.Empty(Directory.GetFiles(Path.GetDirectoryName(a.Path!)!, "*.tmp"));
    }

    [Fact]
    public async Task SourceQualityAndEncoderVersion_ChangeKey()
    {
        var src = Source();
        var spec = new VariantSpec(480, 80, false);
        var baseKey = (await new ImageVariantCache(new FakeEncoder(), _root).GetOrCreateAsync(src, spec, Ct)).Key;
        Assert.NotEqual(baseKey,
            (await new ImageVariantCache(new FakeEncoder(), _root).GetOrCreateAsync(src, spec with { Quality = 70 },
                Ct)).Key);
        Assert.NotEqual(baseKey,
            (await new ImageVariantCache(new FakeEncoder("v2"), _root).GetOrCreateAsync(src, spec, Ct)).Key);
        Assert.NotEqual(baseKey,
            (await new ImageVariantCache(new FakeEncoder(), _root).GetOrCreateAsync(src, spec with { Width = 960 }, Ct))
            .Key);
        var changed = Source(fill: 2);
        Assert.NotEqual(baseKey,
            (await new ImageVariantCache(new FakeEncoder(), _root).GetOrCreateAsync(changed, spec, Ct)).Key);
    }

    [Fact]
    public async Task Lossless_IgnoresQuality()
    {
        var enc = new FakeEncoder();
        var cache = new ImageVariantCache(enc, _root);
        var src = Source();
        var a = await cache.GetOrCreateAsync(src, new VariantSpec(480, 80, true), Ct);
        var b = await cache.GetOrCreateAsync(src, new VariantSpec(480, 50, true), Ct);
        Assert.Equal(a.Key, b.Key);
        Assert.Equal(1, enc.Encodes);
    }

    [Fact]
    public async Task ConcurrentSameKey_EncodesOnce()
    {
        var enc = new FakeEncoder(delayMs: 100);
        var cache = new ImageVariantCache(enc, _root);
        var src = Source();
        var results = await Task.WhenAll(Enumerable.Range(0, 16)
            .Select(_ => cache.GetOrCreateAsync(src, new VariantSpec(480, 80, false), Ct)));
        Assert.Equal(1, enc.Encodes);
        Assert.All(results, r => Assert.True(r.Kept));
    }

    [Fact]
    public async Task DroppedLarger_IsCached_AndWritesNoWebP()
    {
        var enc = new FakeEncoder(outputSize: 5000);
        var src = Source(size: 1000);
        var a = await new ImageVariantCache(enc, _root).GetOrCreateAsync(src, new VariantSpec(480, 80, false), Ct);
        var b = await new ImageVariantCache(enc, _root).GetOrCreateAsync(src, new VariantSpec(480, 80, false), Ct);
        Assert.Equal(VariantOutcome.DroppedLarger, a.Outcome);
        Assert.Equal(VariantOutcome.DroppedLarger, b.Outcome);
        Assert.True(b.CacheHit);
        Assert.Equal(1, enc.Encodes);
        Assert.Null(a.Path);
        Assert.Empty(Directory.GetFiles(Path.Combine(_root, "obj"), "*.webp", SearchOption.AllDirectories));
    }

    [Fact]
    public async Task EqualSize_IsDropped()
    {
        var r = await new ImageVariantCache(new FakeEncoder(outputSize: 1000), _root).GetOrCreateAsync(
            Source(size: 1000), new VariantSpec(480, 80, false), Ct);
        Assert.Equal(VariantOutcome.DroppedLarger, r.Outcome);
    }

    [Fact]
    public async Task EncoderFailure_LeavesNoFiles_AndRetries()
    {
        var src = Source();
        var spec = new VariantSpec(480, 80, false);
        var cache = new ImageVariantCache(new FakeEncoder(fail: true), _root);
        await Assert.ThrowsAsync<IOException>(() => cache.GetOrCreateAsync(src, spec, Ct));
        var dir = Path.Combine(_root, "obj");
        Assert.True(!Directory.Exists(dir) || Directory.GetFiles(dir, "*", SearchOption.AllDirectories).Length == 0);
        var ok = new FakeEncoder();
        Assert.True((await new ImageVariantCache(ok, _root).GetOrCreateAsync(src, spec, Ct)).Kept);
        Assert.Equal(1, ok.Encodes);
    }

    [Fact]
    public async Task MissingWebP_IsReencoded()
    {
        var enc = new FakeEncoder();
        var cache = new ImageVariantCache(enc, _root);
        var src = Source();
        var a = await cache.GetOrCreateAsync(src, new VariantSpec(480, 80, false), Ct);
        File.Delete(a.Path!);
        var b = await cache.GetOrCreateAsync(src, new VariantSpec(480, 80, false), Ct);
        Assert.True(b.Kept && File.Exists(b.Path));
        Assert.Equal(2, enc.Encodes);
    }

    private static string Sidecar(string webp) => Path.ChangeExtension(webp, ".json");

    private static string[] Leftovers(string root)
    {
        var tmp = Path.Combine(root, "obj", "bevel-images", "v1", "tmp");
        return Directory.Exists(tmp) ? Directory.GetFiles(tmp) : [];
    }

    [Theory]
    [InlineData("""{"Outcome":"Kept","Width":0,"Height":10,"Bytes":10}""")]
    [InlineData("""{"Outcome":"Kept","Width":10,"Height":-1,"Bytes":10}""")]
    [InlineData("""{"Outcome":"Kept","Width":10,"Height":10,"Bytes":11}""")]
    [InlineData("""{"Outcome":"Kept","Width":10,"Height":10,"Bytes":5000}""")]
    [InlineData("""{"Outcome":"Kept","Width":10,"Height":10,"Bytes":0}""")]
    [InlineData("""{"Outcome":"Bogus","Width":10,"Height":10,"Bytes":10}""")]
    [InlineData("""{}""")]
    [InlineData("not json")]
    public async Task InvalidKeptSidecar_IsMiss_AndRecovers(string bad)
    {
        var enc = new FakeEncoder();
        var src = Source();
        var spec = new VariantSpec(480, 80, false);
        var a = await new ImageVariantCache(enc, _root).GetOrCreateAsync(src, spec, Ct);
        File.WriteAllText(Sidecar(a.Path!), bad);
        var b = await new ImageVariantCache(enc, _root).GetOrCreateAsync(src, spec, Ct);
        Assert.True(b.Kept);
        Assert.False(b.CacheHit);
        Assert.Equal(2, enc.Encodes);
        var c = await new ImageVariantCache(enc, _root).GetOrCreateAsync(src, spec, Ct);
        Assert.True(c.CacheHit);
        Assert.Equal(2, enc.Encodes);
    }

    [Theory]
    [InlineData("""{"Outcome":"DroppedLarger","Width":0,"Height":10,"Bytes":5000}""")]
    [InlineData("""{"Outcome":"DroppedLarger","Width":10,"Height":0,"Bytes":5000}""")]
    [InlineData("""{"Outcome":"DroppedLarger","Width":10,"Height":10,"Bytes":-5}""")]
    [InlineData("""{"Outcome":"DroppedLarger","Width":10,"Height":10,"Bytes":0}""")]
    [InlineData("""{"Outcome":"DroppedLarger","Width":10,"Height":10,"Bytes":999}""")]
    [InlineData("""{"Outcome":"DroppedLarger"}""")]
    [InlineData("[1,2")]
    public async Task InvalidDroppedSidecar_IsMiss_AndRecovers(string bad)
    {
        var enc = new FakeEncoder(outputSize: 5000);
        var src = Source(size: 1000);
        var spec = new VariantSpec(480, 80, false);
        var a = await new ImageVariantCache(enc, _root).GetOrCreateAsync(src, spec, Ct);
        Assert.Equal(VariantOutcome.DroppedLarger, a.Outcome);
        File.WriteAllText(Sidecar(new ImageVariantCache(enc, _root).WebPPath(a.Key!)), bad);
        var b = await new ImageVariantCache(enc, _root).GetOrCreateAsync(src, spec, Ct);
        Assert.Equal(VariantOutcome.DroppedLarger, b.Outcome);
        Assert.False(b.CacheHit);
        Assert.Equal(2, enc.Encodes);
        Assert.True((await new ImageVariantCache(enc, _root).GetOrCreateAsync(src, spec, Ct)).CacheHit);
    }

    [Fact]
    public async Task ValidKeptSidecar_ButWebPTruncated_IsMiss()
    {
        var enc = new FakeEncoder();
        var src = Source();
        var spec = new VariantSpec(480, 80, false);
        var a = await new ImageVariantCache(enc, _root).GetOrCreateAsync(src, spec, Ct);
        File.WriteAllBytes(a.Path!, new byte[3]);
        Assert.False((await new ImageVariantCache(enc, _root).GetOrCreateAsync(src, spec, Ct)).CacheHit);
    }

    private sealed class MutatingEncoder(string path) : IImageEncoder
    {
        public byte[]? Seen;
        public string EncoderVersion => "m";

        public Task<ImageProbe> ProbeAsync(Stream source, string? fileName = null,
            CancellationToken cancellationToken = default)
        {
            // Source mutates after it was hashed.
            if (fileName?.EndsWith(".webp", StringComparison.OrdinalIgnoreCase) == true)
                return Task.FromResult(ProbeFake(source, fileName));
            File.WriteAllBytes(path, Enumerable.Repeat((byte)9, 2000).ToArray());
            return Task.FromResult(ProbeFake(source, fileName));
        }

        public async Task<EncodeResult> EncodeAsync(Stream source, VariantSpec spec, Stream output,
            string? fileName = null, CancellationToken cancellationToken = default)
        {
            using var ms = new MemoryStream();
            await source.CopyToAsync(ms, cancellationToken);
            Seen = ms.ToArray();
            await output.WriteAsync(FakeWebP(10, spec.Width, spec.Width / 2), cancellationToken);
            return new EncodeResult(true, spec.Width, spec.Width / 2);
        }
    }

    [Fact]
    public async Task SourceMutatedAfterHashing_EncodesHashedBytes_AndCleansSnapshot()
    {
        var src = Source(size: 1000, fill: 1);
        var enc = new MutatingEncoder(src);
        var r = await new ImageVariantCache(enc, _root).GetOrCreateAsync(src, new VariantSpec(480, 80, false), Ct);
        Assert.True(r.Kept);
        Assert.Equal(1000, enc.Seen!.Length);
        Assert.All(enc.Seen, b => Assert.Equal(1, b));
        Assert.Empty(Leftovers(_root));
    }

    [Fact]
    public async Task Snapshots_CleanedUp_OnHit_Failure_Cancellation_AndConcurrency()
    {
        var src = Source();
        var spec = new VariantSpec(480, 80, false);
        var ok = new ImageVariantCache(new FakeEncoder(delayMs: 50), _root);
        await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => ok.GetOrCreateAsync(src, spec, Ct)));
        await ok.GetOrCreateAsync(src, spec, Ct);
        Assert.Empty(Leftovers(_root));

        await Assert.ThrowsAsync<IOException>(() =>
            new ImageVariantCache(new FakeEncoder(fail: true), _root).GetOrCreateAsync(src, spec with { Width = 960 },
                Ct));
        Assert.Empty(Leftovers(_root));

        using var cts = new CancellationTokenSource();
        var slow = new ImageVariantCache(new FakeEncoder(delayMs: 300), _root);
        var t = slow.GetOrCreateAsync(src, spec with { Width = 320 }, cts.Token);
        cts.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => t);
        await Task.Delay(600, Ct);
        Assert.Empty(Leftovers(_root));
    }

    [Fact]
    public async Task KeptWebP_SameSizeCorruption_IsMiss()
    {
        var enc = new FakeEncoder();
        var src = Source();
        var spec = new VariantSpec(480, 80, false);
        var a = await new ImageVariantCache(enc, _root).GetOrCreateAsync(src, spec, Ct);
        var bytes = File.ReadAllBytes(a.Path!);
        bytes[9] ^= 0xFF; // same length, content differs
        File.WriteAllBytes(a.Path!, bytes);
        Assert.False((await new ImageVariantCache(enc, _root).GetOrCreateAsync(src, spec, Ct)).CacheHit);
        Assert.Equal(2, enc.Encodes);
    }

    [Fact]
    public async Task KeptWebP_DimensionMismatch_IsMiss()
    {
        var enc = new FakeEncoder();
        var src = Source();
        var spec = new VariantSpec(480, 80, false);
        var a = await new ImageVariantCache(enc, _root).GetOrCreateAsync(src, spec, Ct);
        var wrong = FakeWebP(10, 12, 12);
        File.WriteAllBytes(a.Path!, wrong);
        var sc = Sidecar(a.Path!);
        File.WriteAllText(sc,
            $$"""{"Outcome":"Kept","Width":{{a.Width}},"Height":{{a.Height}},"Bytes":10,"Sha256":"{{Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(wrong))}}"}""");
        Assert.False((await new ImageVariantCache(enc, _root).GetOrCreateAsync(src, spec, Ct)).CacheHit);
    }

    [Fact]
    public async Task KeptSidecar_MissingHash_IsMiss()
    {
        var enc = new FakeEncoder();
        var src = Source();
        var spec = new VariantSpec(480, 80, false);
        var a = await new ImageVariantCache(enc, _root).GetOrCreateAsync(src, spec, Ct);
        File.WriteAllText(Sidecar(a.Path!),
            $$"""{"Outcome":"Kept","Width":{{a.Width}},"Height":{{a.Height}},"Bytes":{{a.Bytes}}}""");
        Assert.False((await new ImageVariantCache(enc, _root).GetOrCreateAsync(src, spec, Ct)).CacheHit);
    }

    [Fact]
    public async Task OversizedSidecar_IsMiss_AndReplaced()
    {
        var enc = new FakeEncoder();
        var src = Source();
        var spec = new VariantSpec(480, 80, false);
        var a = await new ImageVariantCache(enc, _root).GetOrCreateAsync(src, spec, Ct);
        File.WriteAllText(Sidecar(a.Path!), new string(' ', 100_000));
        var b = await new ImageVariantCache(enc, _root).GetOrCreateAsync(src, spec, Ct);
        Assert.True(b.Kept && !b.CacheHit);
        Assert.True(new FileInfo(Sidecar(a.Path!)).Length <= ImageVariantCache.MaxSidecarBytes);
        Assert.True((await new ImageVariantCache(enc, _root).GetOrCreateAsync(src, spec, Ct)).CacheHit);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Svg_And_Jpg_WithIdenticalBytes_DoNotAlias(bool svgFirst)
    {
        var enc = new FakeEncoder();
        var jpg = Source("p.jpg");
        var svg = Source("p.svg");
        var cache = new ImageVariantCache(enc, _root);
        var spec = new VariantSpec(480, 80, false);
        ImageVariantResult j, s;
        if (svgFirst)
        {
            s = await cache.GetOrCreateAsync(svg, spec, Ct);
            j = await cache.GetOrCreateAsync(jpg, spec, Ct);
        }
        else
        {
            j = await cache.GetOrCreateAsync(jpg, spec, Ct);
            s = await cache.GetOrCreateAsync(svg, spec, Ct);
        }

        Assert.True(j.Kept);
        Assert.Equal(VariantOutcome.PassThrough, s.Outcome);
        Assert.Equal(PassThroughReason.Svg, s.PassThrough);
        Assert.Equal(1, enc.Encodes);
        Assert.Single(Directory.GetFiles(Path.Combine(_root, "obj"), "*.json", SearchOption.AllDirectories));
        Assert.Equal(VariantOutcome.PassThrough, (await cache.GetOrCreateAsync(Source("q.SVGZ"), spec, Ct)).Outcome);
    }

    [Fact]
    public async Task SourceOverCap_IsControlledPassThrough_WithCleanup()
    {
        var big = Path.Combine(_root, "big.jpg");
        await using (var fs = new FileStream(big, FileMode.Create, FileAccess.Write))
        {
            fs.SetLength(MeziantouImageEncoder.MaxSourceBytes + 1); // sparse
        }

        var enc = new FakeEncoder();
        var r = await new ImageVariantCache(enc, _root).GetOrCreateAsync(big, new VariantSpec(480, 80, false), Ct);
        Assert.Equal(VariantOutcome.PassThrough, r.Outcome);
        Assert.Equal(PassThroughReason.TooLarge, r.PassThrough);
        Assert.Equal(0, enc.Encodes);
        Assert.Empty(Leftovers(_root));
    }

    private sealed class GatedFailingEncoder : IImageEncoder
    {
        public readonly TaskCompletionSource Started = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public readonly TaskCompletionSource Release = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public int Encodes;
        public bool Fail = true;
        public string EncoderVersion => "g";

        public Task<ImageProbe> ProbeAsync(Stream source, string? fileName = null,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(ProbeFake(source, fileName));

        public async Task<EncodeResult> EncodeAsync(Stream source, VariantSpec spec, Stream output,
            string? fileName = null, CancellationToken cancellationToken = default)
        {
            Interlocked.Increment(ref Encodes);
            if (Fail)
            {
                Started.TrySetResult();
                await Release.Task;
                throw new IOException("late failure");
            }

            await output.WriteAsync(FakeWebP(10, spec.Width, spec.Width / 2), cancellationToken);
            return new EncodeResult(true, spec.Width, spec.Width / 2);
        }
    }

    [Fact]
    public async Task AllCallersCancelled_ThenSharedWorkFaults_LaterCallRetries()
    {
        var enc = new GatedFailingEncoder();
        var cache = new ImageVariantCache(enc, _root);
        var src = Source();
        var spec = new VariantSpec(480, 80, false);
        using var cts = new CancellationTokenSource();
        var t = cache.GetOrCreateAsync(src, spec, cts.Token);
        await enc.Started.Task.WaitAsync(TimeSpan.FromSeconds(10), Ct);
        cts.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => t);

        enc.Release.SetResult(); // shared work now faults with no waiter
        for (var i = 0; i < 100 && Leftovers(_root).Length > 0; i++) await Task.Delay(20, Ct);
        await Task.Delay(100, Ct);

        enc.Fail = false;
        var r = await cache.GetOrCreateAsync(src, spec, Ct); // must retry, not inherit the stale exception
        Assert.True(r.Kept);
        Assert.Equal(2, enc.Encodes);
        Assert.Empty(Leftovers(_root));
    }
}
