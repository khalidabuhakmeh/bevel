using Bevel.Images.Internal;

namespace Bevel.Images.Tests;

/// <summary>
/// Cross-OS determinism: each fixture is encoded with the production encoder (480w lossy q80, plus lossless for the
/// two lossless-relevant PNGs) and compared to committed goldens in <c>Golden/</c>: exact hash first, then the shared
/// tolerance fallback. Each result is appended to <c>golden-results.txt</c> in the test output so CI logs show which
/// comparison matched on that OS. Regenerate with <c>SOCIALCARD_UPDATE_GOLDENS=1</c> (shared helper variable).
/// </summary>
public sealed class ImagesGoldenTests
{
    public const string GoldenDirectory = "tests/Bevel.Images.Tests/Golden";
    private static readonly object ResultsLock = new();
    private static readonly MeziantouImageEncoder Encoder = new();

    private static string FixturePath(string name) => Path.Combine(GoldenImage.RepoRoot, "tests", "Fixtures", "Images", name);

    public static TheoryData<string, bool> Cases()
    {
        var data = new TheoryData<string, bool>();
        foreach (var f in new[]
                 {
                     "baseline.jpg", "progressive.jpg", "cmyk.jpg", "icc-profile.jpg", "exif-orientation-6.jpg",
                     "exif-orientation-8.jpg", "alpha.png", "palette.png", "rgb8.png", "rgb16.png",
                 })
            data.Add(f, false);
        data.Add("alpha.png", true);
        data.Add("palette.png", true);
        return data;
    }

    private static async Task<(byte[] Webp, ImageProbe Probe)> EncodeAsync(string fixture, bool lossless)
    {
        var ct = TestContext.Current.CancellationToken;
        var path = FixturePath(fixture);
        ImageProbe probe;
        await using (var s = File.OpenRead(path)) probe = await Encoder.ProbeAsync(s, path, ct);
        await using var input = File.OpenRead(path);
        using var output = new MemoryStream();
        var r = await Encoder.EncodeAsync(input, new VariantSpec(480, 80, lossless), output, path, ct);
        Assert.True(r.Encoded, r.Message);
        return (output.ToArray(), probe);
    }

    private static string GoldenName(string fixture, bool lossless) =>
        Path.GetFileNameWithoutExtension(fixture) + (lossless ? ".480w-lossless" : ".480w-q80");

    [Theory]
    [MemberData(nameof(Cases))]
    public async Task Variant_matches_golden(string fixture, bool lossless)
    {
        var (webp, probe) = await EncodeAsync(fixture, lossless);

        // Structure first: width, oriented height, alpha.
        var (w, h, rgba) = GoldenImage.Decode(webp);
        Assert.Equal(480, w);
        Assert.InRange(h, (int)Math.Round(480.0 * probe.Height / probe.Width) - 1, (int)Math.Round(480.0 * probe.Height / probe.Width) + 1);
        var hasTransparency = false;
        for (var i = 3; i < rgba.Length; i += 4)
            if (rgba[i] != 255) { hasTransparency = true; break; }
        Assert.Equal(fixture == "alpha.png", hasTransparency);

        var name = GoldenName(fixture, lossless);
        var r = GoldenImage.AssertMatches(GoldenDirectory, name, webp, extension: ".webp");
        var line = $"[golden] {name} on {System.Runtime.InteropServices.RuntimeInformation.OSDescription}/{System.Runtime.InteropServices.RuntimeInformation.OSArchitecture}: {r.Summary}";
        Console.WriteLine(line);
        lock (ResultsLock) File.AppendAllText(Path.Combine(AppContext.BaseDirectory, "golden-results.txt"), line + Environment.NewLine);
    }

    public static TheoryData<string, bool> AvifCases()
    {
        var data = new TheoryData<string, bool>();
        foreach (var f in new[]
                 {
                     "baseline.jpg", "progressive.jpg", "cmyk.jpg", "icc-profile.jpg", "exif-orientation-6.jpg",
                     "exif-orientation-8.jpg", "alpha.png", "palette.png", "rgb8.png", "rgb16.png",
                 })
            data.Add(f, false);
        data.Add("alpha.png", true);
        data.Add("palette.png", true);
        return data;
    }

    private static async Task<(byte[] Avif, ImageProbe Probe)> EncodeAvifAsync(string fixture, bool lossless, int quality = 60)
    {
        var ct = TestContext.Current.CancellationToken;
        var path = FixturePath(fixture);
        ImageProbe probe;
        await using (var s = File.OpenRead(path)) probe = await Encoder.ProbeAsync(s, path, ct);
        await using var input = File.OpenRead(path);
        using var output = new MemoryStream();
        var r = await Encoder.EncodeAsync(input, new VariantSpec(480, quality, lossless, OutputFormat.Avif), output, path, ct);
        Assert.True(r.Encoded, r.Message);
        return (output.ToArray(), probe);
    }

    /// <summary>AVIF goldens: pinned effort and chroma, exact hash first, then the shared tolerance fallback (same as WebP).</summary>
    [Theory]
    [MemberData(nameof(AvifCases))]
    public async Task Avif_variant_matches_golden(string fixture, bool lossless)
    {
        var (avif, probe) = await EncodeAvifAsync(fixture, lossless);

        var (w, h, rgba) = GoldenImage.Decode(avif);
        Assert.Equal(480, w);
        Assert.InRange(h, (int)Math.Round(480.0 * probe.Height / probe.Width) - 1, (int)Math.Round(480.0 * probe.Height / probe.Width) + 1);
        var hasTransparency = false;
        for (var i = 3; i < rgba.Length; i += 4)
            if (rgba[i] != 255) { hasTransparency = true; break; }
        Assert.Equal(fixture == "alpha.png", hasTransparency);

        var name = Path.GetFileNameWithoutExtension(fixture) + (lossless ? ".480w-lossless" : ".480w-q60");
        var r = GoldenImage.AssertMatches(GoldenDirectory, name, avif, extension: ".avif");
        var line = $"[golden] {name}.avif on {System.Runtime.InteropServices.RuntimeInformation.OSDescription}/{System.Runtime.InteropServices.RuntimeInformation.OSArchitecture}: {r.Summary}";
        Console.WriteLine(line);
        lock (ResultsLock) File.AppendAllText(Path.Combine(AppContext.BaseDirectory, "golden-results.txt"), line + Environment.NewLine);
    }

    [Fact]
    public async Task Avif_encoding_is_deterministic_within_a_process()
    {
        var (a, _) = await EncodeAvifAsync("baseline.jpg", false);
        var (b, _) = await EncodeAvifAsync("baseline.jpg", false);
        Assert.Equal(a, b);
    }

    [Fact]
    public async Task Avif_quality_changes_size_and_webp_default_is_unchanged()
    {
        var (low, _) = await EncodeAvifAsync("baseline.jpg", false, 30);
        var (high, _) = await EncodeAvifAsync("baseline.jpg", false, 90);
        Assert.True(low.Length < high.Length);
        // Default (WebP) specs are unchanged: no AVIF prefix in the key, .webp extension.
        var webp = new VariantSpec(480, 80, false);
        Assert.Equal("w480-q80", webp.CacheKey);
        Assert.Equal(".webp", webp.Extension);
        Assert.Equal("avif-w480-q60", new VariantSpec(480, 60, false, OutputFormat.Avif).CacheKey);
    }

    [Fact]
    public async Task Helper_reports_a_mismatch_for_a_different_webp_instead_of_a_decode_error()
    {
        var golden = await File.ReadAllBytesAsync(GoldenImage.GoldenPath(GoldenDirectory, "baseline.480w-q80", ".webp"), TestContext.Current.CancellationToken);
        var (other, _) = await EncodeAsync("rgb8.png", false); // same 480x360 size, different pixels
        var (otherSize, _) = await EncodeAsync("exif-orientation-6.jpg", false); // different height

        var same = GoldenImage.Compare(golden, golden);
        Assert.True(same.ExactMatch);

        var diff = GoldenImage.Compare(golden, other);
        Assert.False(diff.ExactMatch);
        Assert.False(diff.WithinTolerance);
        Assert.Contains("FAIL", diff.Summary);
        Assert.NotNull(GoldenImage.Diff(golden, other, GoldenImage.DefaultMaxChannelDelta));

        var size = GoldenImage.Compare(golden, otherSize);
        Assert.False(size.WithinTolerance);
        Assert.Contains("size mismatch", size.Summary);
        Assert.Null(GoldenImage.Diff(golden, otherSize, 2));
    }

    [Fact]
    public async Task Helper_tolerance_path_accepts_a_tiny_webp_difference()
    {
        var (a, _) = await EncodeAsync("baseline.jpg", false);
        // Same pixels re-encoded at slightly different quality are not byte-identical but close; the helper decodes both.
        await using var input = File.OpenRead(FixturePath("baseline.jpg"));
        using var output = new MemoryStream();
        var r = await Encoder.EncodeAsync(input, new VariantSpec(480, 82, false), output, FixturePath("baseline.jpg"), TestContext.Current.CancellationToken);
        Assert.True(r.Encoded);
        var cmp = GoldenImage.Compare(a, output.ToArray(), maxChannelDelta: 40, maxDifferingFraction: 0.05);
        Assert.False(cmp.ExactMatch);
        Assert.True(cmp.WithinTolerance, cmp.Summary);
    }
}
