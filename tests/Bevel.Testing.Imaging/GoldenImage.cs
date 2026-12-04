using System.Buffers.Binary;
using System.IO.Compression;
using System.Security.Cryptography;
using Meziantou.Framework.Imaging;

namespace Bevel.Testing.Imaging;

/// <summary>Result of comparing a rendered image (PNG or WebP) to a golden.</summary>
public sealed record GoldenComparison(bool ExactMatch, bool WithinTolerance, int Width, int Height, int MaxChannelDelta, double DifferingPixelFraction, string Summary);

/// <summary>
/// Reusable golden-image comparer (also used for builder fidelity checks). Exact SHA-256 match first; otherwise a
/// per-pixel comparison (max channel delta and fraction of pixels above it). On failure writes actual/diff PNGs to
/// <c>golden-failures/</c> in the test output directory. Set <c>SOCIALCARD_UPDATE_GOLDENS=1</c> to regenerate goldens.
/// </summary>
public static class GoldenImage
{
    public const string UpdateEnvVar = "SOCIALCARD_UPDATE_GOLDENS";
    public const int DefaultMaxChannelDelta = 2;
    public const double DefaultMaxDifferingFraction = 0.001;

    public static string FailureDirectory => Path.Combine(AppContext.BaseDirectory, "golden-failures");

    /// <summary>Golden file path: <c>{repo}/{goldenDirectory}/{name}{extension}</c>. <paramref name="goldenDirectory"/> is repo-relative (e.g. <c>tests/Bevel.SocialCards.Tests/Goldens</c>).</summary>
    public static string GoldenPath(string goldenDirectory, string name, string extension = ".png") =>
        Path.Combine(RepoRoot, goldenDirectory, name + extension);

    private static readonly Lazy<string> RepoRootLazy = new(FindRepoRoot);
    public static string RepoRoot => RepoRootLazy.Value;

    private static string FindRepoRoot()
    {
        for (var d = new DirectoryInfo(AppContext.BaseDirectory); d is not null; d = d.Parent)
            if (File.Exists(Path.Combine(d.FullName, "Bevel.slnx"))) return d.FullName;
        throw new InvalidOperationException("Bevel.slnx not found above " + AppContext.BaseDirectory + "; tests need the repository checkout.");
    }

    /// <summary>Asserts <paramref name="actualPng"/> (PNG or WebP bytes) matches golden <paramref name="name"/>. Returns the comparison for reporting.</summary>
    public static GoldenComparison AssertMatches(string goldenDirectory, string name, byte[] actualPng, int maxChannelDelta = DefaultMaxChannelDelta, double maxDifferingFraction = DefaultMaxDifferingFraction, string extension = ".png")
    {
        var path = GoldenPath(goldenDirectory, name, extension);
        if (Environment.GetEnvironmentVariable(UpdateEnvVar) == "1")
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllBytes(path, actualPng);
            return new GoldenComparison(true, true, 0, 0, 0, 0, $"{name}: golden regenerated");
        }

        Assert.True(File.Exists(path), $"Golden '{path}' is missing. Run with {UpdateEnvVar}=1 to create it.");
        var expectedPng = File.ReadAllBytes(path);
        var result = Compare(expectedPng, actualPng, maxChannelDelta, maxDifferingFraction, name);
        if (!result.WithinTolerance)
        {
            Directory.CreateDirectory(FailureDirectory);
            File.WriteAllBytes(Path.Combine(FailureDirectory, name + ".actual" + extension), actualPng);
            File.WriteAllBytes(Path.Combine(FailureDirectory, name + ".expected" + extension), expectedPng);
            var diff = Diff(expectedPng, actualPng, maxChannelDelta);
            if (diff is not null) File.WriteAllBytes(Path.Combine(FailureDirectory, name + ".diff.png"), diff);
        }

        Assert.True(result.WithinTolerance, result.Summary);
        return result;
    }

    public static GoldenComparison Compare(byte[] expectedPng, byte[] actualPng, int maxChannelDelta = DefaultMaxChannelDelta, double maxDifferingFraction = DefaultMaxDifferingFraction, string name = "image")
    {
        if (SHA256.HashData(expectedPng).AsSpan().SequenceEqual(SHA256.HashData(actualPng)))
            return new GoldenComparison(true, true, 0, 0, 0, 0, $"{name}: exact SHA-256 match");

        var (ew, eh, e) = Decode(expectedPng);
        var (aw, ah, a) = Decode(actualPng);
        if (ew != aw || eh != ah)
            return new GoldenComparison(false, false, aw, ah, 255, 1, $"{name}: size mismatch, expected {ew}x{eh}, actual {aw}x{ah}");

        var maxDelta = 0;
        long over = 0;
        for (var i = 0; i < e.Length; i += 4)
        {
            var px = 0;
            for (var c = 0; c < 4; c++) px = Math.Max(px, Math.Abs(e[i + c] - a[i + c]));
            if (px > maxDelta) maxDelta = px;
            if (px > maxChannelDelta) over++;
        }

        var fraction = over / (double)(ew * eh);
        var ok = fraction <= maxDifferingFraction;
        return new GoldenComparison(false, ok, ew, eh, maxDelta, fraction,
            $"{name}: not byte-identical; max channel delta {maxDelta}; {fraction:P4} of pixels exceed delta {maxChannelDelta} (allowed {maxDifferingFraction:P4}) => {(ok ? "within tolerance" : "FAIL")}");
    }

    /// <summary>Decodes a PNG or WebP (format sniffed) to RGBA bytes using Meziantou.Framework.Imaging.</summary>
    public static (int Width, int Height, byte[] Rgba) Decode(byte[] encoded)
    {
        using var image = Image.Load<Rgba32>(encoded);
        var frame = image.Frames[0];
        var buffer = new byte[frame.Width * frame.Height * 4];
        frame.CopyPixelBytesTo(buffer, frame.Width * 4);
        return (frame.Width, frame.Height, buffer);
    }

    /// <summary>Builds a diff PNG: grayscale of the actual image, with differing pixels in red (brighter = bigger delta).</summary>
    public static byte[]? Diff(byte[] expectedPng, byte[] actualPng, int threshold)
    {
        var (ew, eh, e) = Decode(expectedPng);
        var (aw, ah, a) = Decode(actualPng);
        if (ew != aw || eh != ah) return null;
        var o = new byte[e.Length];
        for (var i = 0; i < e.Length; i += 4)
        {
            var d = 0;
            for (var c = 0; c < 4; c++) d = Math.Max(d, Math.Abs(e[i + c] - a[i + c]));
            if (d > threshold)
            {
                o[i] = (byte)Math.Min(255, 128 + d); o[i + 1] = 0; o[i + 2] = 0;
            }
            else
            {
                var g = (byte)((a[i] + a[i + 1] + a[i + 2]) / 3 / 2 + 64);
                o[i] = o[i + 1] = o[i + 2] = g;
            }
            o[i + 3] = 255;
        }
        return EncodePng(ew, eh, o);
    }

    private static byte[] EncodePng(int w, int h, byte[] rgba)
    {
        using var raw = new MemoryStream();
        for (var y = 0; y < h; y++) { raw.WriteByte(0); raw.Write(rgba, y * w * 4, w * 4); }
        using var z = new MemoryStream();
        using (var zs = new ZLibStream(z, CompressionLevel.Optimal, true)) zs.Write(raw.GetBuffer(), 0, (int)raw.Length);
        using var ms = new MemoryStream();
        ms.Write([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]);
        var ihdr = new byte[13];
        BinaryPrimitives.WriteInt32BigEndian(ihdr, w); BinaryPrimitives.WriteInt32BigEndian(ihdr.AsSpan(4), h);
        ihdr[8] = 8; ihdr[9] = 6;
        Chunk(ms, "IHDR", ihdr); Chunk(ms, "IDAT", z.ToArray()); Chunk(ms, "IEND", []);
        return ms.ToArray();
    }

    private static void Chunk(Stream s, string type, byte[] data)
    {
        Span<byte> len = stackalloc byte[4];
        BinaryPrimitives.WriteInt32BigEndian(len, data.Length);
        s.Write(len);
        var td = new byte[4 + data.Length];
        System.Text.Encoding.ASCII.GetBytes(type, td);
        data.CopyTo(td, 4);
        s.Write(td);
        BinaryPrimitives.WriteUInt32BigEndian(len, System.IO.Hashing.Crc32.HashToUInt32(td));
        s.Write(len);
    }
}
