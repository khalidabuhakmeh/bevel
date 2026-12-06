using Bevel.Images.Internal;
using Meziantou.Framework.Imaging;

namespace Bevel.Images.Tests;

public sealed class EncoderTests
{
    private static readonly MeziantouImageEncoder Encoder = new();

    private static string FixturePath(string name)
    {
        var dir = AppContext.BaseDirectory;
        while (dir is not null && !Directory.Exists(Path.Combine(dir, "tests", "Fixtures", "Images")))
        {
            dir = Path.GetDirectoryName(dir);
        }

        Assert.NotNull(dir);
        return Path.Combine(dir, "tests", "Fixtures", "Images", name);
    }

    private static byte[] Fixture(string name) => File.ReadAllBytes(FixturePath(name));

    private static async Task<(EncodeResult Result, byte[] Bytes)> EncodeAsync(byte[] src, int width,
        string? name = null, bool lossless = false, int quality = 80, IImageEncoder? encoder = null)
    {
        using var input = new MemoryStream(src);
        using var output = new MemoryStream();
        var r = await (encoder ?? Encoder).EncodeAsync(input, new VariantSpec(width, quality, lossless), output, name,
            TestContext.Current.CancellationToken);
        return (r, output.ToArray());
    }

    private static (int W, int H, Rgba32[] Px) Decode(byte[] webp)
    {
        using var img = Image.Load<Rgba32>(webp, new ImageDecodeOptions());
        var px = new Rgba32[img.Width * img.Height];
        img.Frames[0].CopyPixelDataTo(px, img.Width);
        return (img.Width, img.Height, px);
    }

    private static bool IsWebP(byte[] b) => b.Length > 12 && b[0] == 'R' && b[1] == 'I' && b[8] == 'W' && b[9] == 'E' &&
                                            b[10] == 'B' && b[11] == 'P';

    [Fact]
    public async Task Probe_reports_format_size_and_alpha()
    {
        await using var jpg = File.OpenRead(FixturePath("baseline.jpg"));
        var p = await Encoder.ProbeAsync(jpg, "baseline.jpg");
        Assert.Equal((SourceImageFormat.Jpeg, 640, 480, false), (p.Format, p.Width, p.Height, p.IsAnimated));
        Assert.False(p.HasAlpha);
        Assert.False(p.ShouldPassThrough);

        await using var png = File.OpenRead(FixturePath("alpha.png"));
        var a = await Encoder.ProbeAsync(png, "alpha.png");
        Assert.Equal(SourceImageFormat.Png, a.Format);
        Assert.True(a.HasAlpha);
    }

    [Theory]
    [InlineData("exif-orientation-6.jpg")]
    [InlineData("exif-orientation-8.jpg")]
    public async Task Probe_reports_oriented_dimensions(string name)
    {
        await using var s = File.OpenRead(FixturePath(name));
        var p = await Encoder.ProbeAsync(s, name);
        Assert.Equal((480, 640), (p.Width, p.Height));
    }

    [Fact]
    public async Task Probe_works_on_non_seekable_stream()
    {
        await using var s = new NonSeekableStream(Fixture("baseline.jpg"));
        var p = await Encoder.ProbeAsync(s, "baseline.jpg");
        Assert.Equal((640, 480), (p.Width, p.Height));
    }

    [Theory]
    [InlineData("exif-orientation-6.jpg")]
    [InlineData("exif-orientation-8.jpg")]
    public async Task Exif_orientation_is_applied(string name)
    {
        var (r, bytes) = await EncodeAsync(Fixture(name), 1600, name, lossless: true);
        Assert.True(r.Encoded);
        var (w, h, px) = Decode(bytes);
        Assert.Equal((480, 640), (w, h));
        Assert.Equal((480, 640), (r.Width, r.Height));
        // The stored image has a red marker in the top-left. Orientation 6 rotates it to the top-right, 8 to the bottom-left.
        var (mx, my) = name.Contains('6') ? (w - 20, 20) : (20, h - 20);
        var m = px[(my * w) + mx];
        Assert.True(m.R > 200 && m.G < 60 && m.B < 60, $"marker pixel {m.R},{m.G},{m.B}");
        var opposite = px[(name.Contains('6') ? (h - 20) * w + 20 : 20 * w + (w - 20))];
        Assert.False(opposite.R > 200 && opposite.G < 60 && opposite.B < 60);
    }

    [Fact]
    public async Task Never_upscales()
    {
        var (r, bytes) = await EncodeAsync(Fixture("baseline.jpg"), 1600, "baseline.jpg");
        Assert.True(r.Encoded);
        Assert.True(IsWebP(bytes));
        var (w, h, _) = Decode(bytes);
        Assert.Equal((640, 480), (w, h));
    }

    [Fact]
    public async Task Downscales_by_width_keeping_aspect()
    {
        var (r, bytes) = await EncodeAsync(Fixture("baseline.jpg"), 320);
        Assert.True(r.Encoded);
        Assert.Equal((320, 240), Decode(bytes).W is var w ? (w, Decode(bytes).H) : default);
    }

    [Fact]
    public async Task Alpha_is_preserved_lossy_and_lossless()
    {
        foreach (var lossless in new[] { false, true })
        {
            var (r, bytes) = await EncodeAsync(Fixture("alpha.png"), 480, "alpha.png", lossless);
            Assert.True(r.Encoded);
            var (w, h, px) = Decode(bytes);
            var left = px[(h / 2 * w) + 5].A;
            var right = px[(h / 2 * w) + (w - 5)].A;
            Assert.True(left < 40, $"left alpha {left} lossless={lossless}");
            Assert.True(right > 215, $"right alpha {right} lossless={lossless}");
        }
    }

    [Fact]
    public async Task Cmyk_becomes_correct_rgb()
    {
        var (rb, bb) = await EncodeAsync(Fixture("baseline.jpg"), 640, lossless: true);
        var (rc, bc) = await EncodeAsync(Fixture("cmyk.jpg"), 640, lossless: true);
        Assert.True(rb.Encoded && rc.Encoded);
        var (_, _, a) = Decode(bb);
        var (w, _, b) = Decode(bc);
        // Red marker survives, and the CMYK result stays close to the RGB original on average.
        var m = b[20 * w + 20];
        Assert.True(m.R > 200 && m.G < 80 && m.B < 80, $"marker {m.R},{m.G},{m.B}");
        long diff = 0;
        for (var i = 0; i < a.Length; i += 97)
        {
            diff += Math.Abs(a[i].R - b[i].R) + Math.Abs(a[i].G - b[i].G) + Math.Abs(a[i].B - b[i].B);
        }

        var mean = diff / 3.0 / (a.Length / 97);
        Assert.True(mean < 25, $"mean channel difference {mean}");
    }

    [Theory]
    [InlineData("progressive.jpg")]
    [InlineData("icc-profile.jpg")]
    [InlineData("rgb8.png")]
    [InlineData("rgb16.png")]
    [InlineData("palette.png")]
    public async Task Common_fixtures_encode(string name)
    {
        var (r, bytes) = await EncodeAsync(Fixture(name), 480, name);
        Assert.True(r.Encoded, r.Message);
        Assert.True(IsWebP(bytes));
        Assert.Equal((480, 360), (Decode(bytes).W, Decode(bytes).H));
    }

    [Fact]
    public async Task Encoding_is_deterministic_in_process()
    {
        var a = await EncodeAsync(Fixture("baseline.jpg"), 480);
        var b = await EncodeAsync(Fixture("baseline.jpg"), 480);
        Assert.Equal(a.Bytes, b.Bytes);
    }

    [Fact]
    public async Task Existing_webp_passes_through()
    {
        var (_, webp) = await EncodeAsync(Fixture("baseline.jpg"), 480);
        var (r, bytes) = await EncodeAsync(webp, 480, "x.webp");
        Assert.False(r.Encoded);
        Assert.Equal(PassThroughReason.AlreadyWebP, r.PassThrough);
        Assert.Empty(bytes);
    }

    [Theory]
    [InlineData("<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"10\" height=\"10\"/>", "logo.svg")]
    [InlineData("<svg xmlns=\"http://www.w3.org/2000/svg\"/>", null)]
    [InlineData("<?xml version=\"1.0\"?>\n<!-- c -->\n<svg xmlns=\"http://www.w3.org/2000/svg\"/>", "noext")]
    [InlineData("not even xml", "logo.SVG")]
    public async Task Svg_passes_through_without_decode(string content, string? name)
    {
        var (r, bytes) = await EncodeAsync(System.Text.Encoding.UTF8.GetBytes(content), 480, name);
        Assert.False(r.Encoded);
        Assert.Equal(PassThroughReason.Svg, r.PassThrough);
        Assert.Null(r.DiagnosticCode);
        Assert.Empty(bytes);
    }

    [Fact]
    public async Task Animated_gif_passes_through()
    {
        var gif = AnimatedGif();
        using var s = new MemoryStream(gif);
        var p = await Encoder.ProbeAsync(s, "a.gif");
        Assert.Equal(SourceImageFormat.Gif, p.Format);
        Assert.True(p.IsAnimated);
        var (r, bytes) = await EncodeAsync(gif, 480, "a.gif");
        Assert.False(r.Encoded);
        Assert.Equal(PassThroughReason.Animated, r.PassThrough);
        Assert.Empty(bytes);
    }

    [Fact]
    public async Task Animated_png_passes_through()
    {
        var apng = AnimatedPng();
        using var s = new MemoryStream(apng);
        var p = await Encoder.ProbeAsync(s, "a.png");
        Assert.True(p.IsAnimated);
        var (r, bytes) = await EncodeAsync(apng, 480, "a.png");
        Assert.False(r.Encoded);
        Assert.Equal(PassThroughReason.Animated, r.PassThrough);
        Assert.Empty(bytes);
    }

    [Fact]
    public async Task Source_over_max_pixels_passes_through_with_bevel132()
    {
        var small = new MeziantouImageEncoder(maxSourcePixels: 1000);
        var (r, bytes) = await EncodeAsync(Fixture("baseline.jpg"), 480, encoder: small);
        Assert.False(r.Encoded);
        Assert.Equal(PassThroughReason.TooLarge, r.PassThrough);
        Assert.Equal(Diagnostics.SourceTooLarge, r.DiagnosticCode);
        Assert.Empty(bytes);

        using var s = new MemoryStream(Fixture("baseline.jpg"));
        var p = await small.ProbeAsync(s, "baseline.jpg");
        Assert.Equal(Diagnostics.SourceTooLarge, p.DiagnosticCode); // size may be unknown: limits apply during identify
    }

    [Fact]
    public async Task Source_at_limit_is_encoded()
    {
        var exact = new MeziantouImageEncoder(maxSourcePixels: 640 * 480);
        var (r, _) = await EncodeAsync(Fixture("baseline.jpg"), 480, encoder: exact);
        Assert.True(r.Encoded);
    }

    [Fact]
    public async Task Large_source_within_default_limit_encodes()
    {
        var (r, bytes) = await EncodeAsync(Fixture("large-24mp.jpg"), 1600, "large-24mp.jpg");
        Assert.True(r.Encoded, r.Message);
        Assert.Equal((1600, 1067), (r.Width, r.Height));
        Assert.True(IsWebP(bytes));
    }

    [Theory]
    [InlineData("garbage")]
    [InlineData("truncated")]
    [InlineData("empty")]
    public async Task Decode_failure_passes_through_with_bevel133_and_does_not_throw(string kind)
    {
        var src = kind switch
        {
            "garbage" => new byte[2000].Select((_, i) => (byte)(i * 31 + 7)).ToArray(),
            "truncated" => Fixture("baseline.jpg").AsSpan(0, 3000).ToArray(),
            _ => [],
        };
        var (r, bytes) = await EncodeAsync(src, 480, "x.jpg");
        Assert.False(r.Encoded);
        Assert.Equal(PassThroughReason.Unreadable, r.PassThrough);
        Assert.Equal(Diagnostics.EncodeFailed, r.DiagnosticCode);
        Assert.Empty(bytes);

        using var s = new MemoryStream(src);
        var p = await Encoder.ProbeAsync(s, "x.jpg");
        Assert.Equal(Diagnostics.EncodeFailed, p.DiagnosticCode);
    }

    [Fact]
    public async Task Cancellation_throws_operation_canceled()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        using var input = new MemoryStream(Fixture("baseline.jpg"));
        using var output = new MemoryStream();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            Encoder.EncodeAsync(input, new VariantSpec(480, 80, false), output, null, cts.Token));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Encoder.ProbeAsync(input, null, cts.Token));
    }

    [Fact]
    public async Task Non_seekable_source_is_supported_and_not_disposed()
    {
        await using var input = new NonSeekableStream(Fixture("baseline.jpg"));
        using var output = new MemoryStream();
        var r = await Encoder.EncodeAsync(input, new VariantSpec(480, 80, false), output, "b.jpg",
            TestContext.Current.CancellationToken);
        Assert.True(r.Encoded);
        Assert.False(input.Disposed);
        Assert.True(output.Length > 0);
    }

    [Fact]
    public void Encoder_version_is_stable_and_descriptive()
    {
        var a = new MeziantouImageEncoder().EncoderVersion;
        var b = new MeziantouImageEncoder(1234).EncoderVersion;
        Assert.Equal(a, b); // MaxSourcePixels is policy, not output-affecting
        Assert.Contains("meziantou-imaging/", a);
        Assert.Contains("cmyk=default", a);
        Assert.Contains("Bicubic", a);
    }

    [Fact]
    public void Imaging_library_is_at_least_1_2_24()
    {
        // 1.2.23 DeflateInflater (PNG decode) wrote up to 10 bytes past its output span with AVX2 CopyMatch stores,
        // corrupting the heap on x64. Fixed upstream in e12c965 (shipped in 1.2.24); never downgrade below it.
        // https://github.com/meziantou/Meziantou.Framework/commit/e12c965
        var version = typeof(Meziantou.Framework.Imaging.Image).Assembly.GetName().Version!;
        Assert.True(version >= new Version(1, 2, 24), $"Meziantou.Framework.Imaging {version} < 1.2.24");
        Assert.Contains("meziantou-imaging/" + version.ToString(3), new MeziantouImageEncoder().EncoderVersion);
    }

    [Fact]
    public void VariantSpec_cache_key_ignores_quality_when_lossless()
    {
        Assert.Equal(new VariantSpec(480, 80, true).CacheKey, new VariantSpec(480, 50, true).CacheKey);
        Assert.NotEqual(new VariantSpec(480, 80, false).CacheKey, new VariantSpec(480, 81, false).CacheKey);
    }

    [Fact]
    public async Task Seekable_source_is_read_from_its_current_position()
    {
        var jpg = Fixture("baseline.jpg");
        var data = new byte[100].Concat(jpg).ToArray();
        using var input = new MemoryStream(data) { Position = 100 };
        var p = await Encoder.ProbeAsync(input, "x.jpg", TestContext.Current.CancellationToken);
        Assert.Equal((SourceImageFormat.Jpeg, 640, 480), (p.Format, p.Width, p.Height));
        Assert.Equal(100, input.Position);

        using var output = new MemoryStream();
        var r = await Encoder.EncodeAsync(input, new VariantSpec(480, 80, false), output, "x.jpg",
            TestContext.Current.CancellationToken);
        Assert.True(r.Encoded, r.Message);
        Assert.Equal((480, 360), (Decode(output.ToArray()).W, Decode(output.ToArray()).H));
    }

    [Fact]
    public async Task Output_write_failure_propagates_instead_of_passing_through()
    {
        using var input = new MemoryStream(Fixture("baseline.jpg"));
        await using var output = new FailingStream();
        await Assert.ThrowsAsync<IOException>(() =>
            Encoder.EncodeAsync(input, new VariantSpec(480, 80, false), output, "b.jpg",
                TestContext.Current.CancellationToken));
        Assert.True(output.WriteAttempts > 0);
    }

    [Fact]
    public async Task Decode_failure_leaves_output_untouched()
    {
        using var input = new MemoryStream(Fixture("baseline.jpg").AsSpan(0, 3000).ToArray());
        await using var output = new FailingStream();
        var r = await Encoder.EncodeAsync(input, new VariantSpec(480, 80, false), output, "b.jpg",
            TestContext.Current.CancellationToken);
        Assert.False(r.Encoded);
        Assert.Equal(0, output.WriteAttempts);
    }

    [Fact]
    public async Task Cancellation_during_non_seekable_buffering_stops_reading()
    {
        using var cts = new CancellationTokenSource();
        var endless = new EndlessStream(afterReads: 3, cts);
        using var output = new MemoryStream();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            Encoder.EncodeAsync(endless, new VariantSpec(480, 80, false), output, "b.jpg", cts.Token));
        Assert.True(endless.Reads < 50, $"reads {endless.Reads}");
        Assert.False(endless.Disposed);

        using var cts2 = new CancellationTokenSource();
        var endless2 = new EndlessStream(afterReads: 3, cts2);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            Encoder.ProbeAsync(endless2, "b.jpg", cts2.Token));
        Assert.True(endless2.Reads < 50);
    }

    [Fact]
    public async Task Non_seekable_source_over_byte_cap_passes_through_with_bevel132()
    {
        var endless = new EndlessStream(afterReads: int.MaxValue, null);
        using var output = new MemoryStream();
        var r = await Encoder.EncodeAsync(endless, new VariantSpec(480, 80, false), output, "b.jpg",
            TestContext.Current.CancellationToken);
        Assert.False(r.Encoded);
        Assert.Equal(PassThroughReason.TooLarge, r.PassThrough);
        Assert.Equal(Diagnostics.SourceTooLarge, r.DiagnosticCode);
        Assert.Equal(0, output.Length);
        Assert.False(endless.Disposed);
        Assert.True(endless.BytesRead <= MeziantouImageEncoder.MaxSourceBytes + 81920);

        var p = await Encoder.ProbeAsync(new EndlessStream(int.MaxValue, null), "b.jpg",
            TestContext.Current.CancellationToken);
        Assert.Equal(Diagnostics.SourceTooLarge, p.DiagnosticCode);
    }

    [Fact]
    public async Task Animated_source_over_pixel_limit_is_too_large_not_animated()
    {
        var small = new MeziantouImageEncoder(maxSourcePixels: 1000);
        var gif = AnimatedGif(frames: 2, canvas: 100); // 100x100 canvas
        using var s = new MemoryStream(gif);
        var p = await small.ProbeAsync(s, "a.gif", TestContext.Current.CancellationToken);
        Assert.Equal(PassThroughReason.TooLarge, p.PassThrough);
        var (r, bytes) = await EncodeAsync(gif, 480, "a.gif", encoder: small);
        Assert.Equal(PassThroughReason.TooLarge, r.PassThrough);
        Assert.Empty(bytes);
    }

    [Fact]
    public async Task Animation_with_too_many_frames_hits_resource_limit_before_work()
    {
        var one = new MeziantouImageEncoder(maxSourcePixels: 1);
        var gif = AnimatedGif(frames: MeziantouImageEncoder.MaxFrames + 50);
        var (r, bytes) = await EncodeAsync(gif, 480, "a.gif", encoder: one);
        Assert.False(r.Encoded);
        Assert.Equal(PassThroughReason.TooLarge, r.PassThrough);
        Assert.Equal(Diagnostics.SourceTooLarge, r.DiagnosticCode);
        Assert.Empty(bytes);
    }

    [Fact]
    public async Task Resource_limit_exception_maps_to_too_large_probe()
    {
        // 1 pixel limit: baseline's 640x480 canvas exceeds the configured frame-pixel limit during identify.
        var tiny = new MeziantouImageEncoder(maxSourcePixels: 1);
        using var s = new MemoryStream(Fixture("large-24mp.jpg"));
        var p = await tiny.ProbeAsync(s, "l.jpg", TestContext.Current.CancellationToken);
        Assert.Equal(PassThroughReason.TooLarge, p.PassThrough);
    }

    [Fact]
    public async Task Oversized_svg_by_extension_is_silent_pass_through_without_reading()
    {
        var endless = new EndlessStream(int.MaxValue, null);
        var p = await Encoder.ProbeAsync(endless, "huge.svg", TestContext.Current.CancellationToken);
        Assert.Equal(PassThroughReason.Svg, p.PassThrough);
        Assert.Null(p.DiagnosticCode);

        using var output = new MemoryStream();
        var r = await Encoder.EncodeAsync(endless, new VariantSpec(480, 80, false), output, "huge.svg",
            TestContext.Current.CancellationToken);
        Assert.Equal(PassThroughReason.Svg, r.PassThrough);
        Assert.Null(r.DiagnosticCode);
        Assert.Equal(0, endless.BytesRead);
    }

    [Fact]
    public async Task Cancellation_is_observed_after_a_read_that_ignores_the_token()
    {
        // Data read returns after cancellation; the stream never looks at the token.
        using var cts = new CancellationTokenSource();
        var data = new TokenIgnoringStream(Fixture("baseline.jpg"), cts);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Encoder.ProbeAsync(data, "a.jpg", cts.Token));

        // EOF read returns after cancellation.
        using var cts2 = new CancellationTokenSource();
        var eof = new TokenIgnoringStream([], cts2);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Encoder.ProbeAsync(eof, "a.jpg", cts2.Token));
        using var output = new MemoryStream();
        using var cts3 = new CancellationTokenSource();
        var eof3 = new TokenIgnoringStream([], cts3);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            Encoder.EncodeAsync(eof3, new VariantSpec(480, 80, false), output, "a.jpg", cts3.Token));
        Assert.Equal(0, output.Length);
    }

    [Fact]
    public async Task Cancellation_wins_over_byte_cap_result()
    {
        // Cancel on the read that would cross the cap: it must throw, not report BEVEL132.
        using var cts = new CancellationTokenSource();
        var limit = (int)(MeziantouImageEncoder.MaxSourceBytes / 81920) + 1;
        var endless = new EndlessStream(afterReads: limit, cts);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Encoder.ProbeAsync(endless, "b.jpg", cts.Token));
    }

    [Fact]
    public async Task Huge_max_source_pixels_does_not_overflow_limits()
    {
        var huge = new MeziantouImageEncoder(long.MaxValue);
        var (r, bytes) = await EncodeAsync(Fixture("baseline.jpg"), 480, "b.jpg", encoder: huge);
        Assert.True(r.Encoded, r.Message);
        Assert.True(IsWebP(bytes));
        using var s = new MemoryStream(AnimatedGif());
        var p = await huge.ProbeAsync(s, "a.gif", TestContext.Current.CancellationToken);
        Assert.Equal(PassThroughReason.Animated, p.PassThrough);
    }

    private sealed class TokenIgnoringStream(byte[] data, CancellationTokenSource cts) : Stream
    {
        private readonly MemoryStream _inner = new(data);
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override void Flush()
        {
        }

        public override int Read(byte[] buffer, int offset, int count) => _inner.Read(buffer, offset, count);

        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            cts.Cancel();
            return ValueTask.FromResult(_inner.Read(buffer.Span));
        }

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }

    private sealed class FailingStream : Stream
    {
        public int WriteAttempts { get; private set; }
        public override bool CanRead => false;
        public override bool CanSeek => false;
        public override bool CanWrite => true;
        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override void Flush()
        {
        }

        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count)
        {
            WriteAttempts++;
            throw new IOException("disk full");
        }

        public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
        {
            WriteAttempts++;
            throw new IOException("disk full");
        }
    }

    private sealed class EndlessStream(int afterReads, CancellationTokenSource? cts) : Stream
    {
        public int Reads { get; private set; }
        public long BytesRead { get; private set; }
        public bool Disposed { get; private set; }
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override void Flush()
        {
        }

        private int Fill(int count)
        {
            if (++Reads == afterReads)
            {
                cts?.Cancel();
            }

            BytesRead += count;
            return count;
        }

        public override int Read(byte[] buffer, int offset, int count) => Fill(count);

        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return ValueTask.FromResult(Fill(buffer.Length));
        }

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        protected override void Dispose(bool disposing)
        {
            Disposed = true;
            base.Dispose(disposing);
        }
    }

    private static byte[] AnimatedGif(int frames = 2, byte canvas = 1)
    {
        var b = new List<byte>("GIF89a"u8.ToArray());
        b.AddRange([canvas, 0, canvas, 0, 0x80, 0, 0, 0, 0, 0, 255, 255, 255]);
        b.AddRange([0x21, 0xFF, 0x0B, .. "NETSCAPE2.0"u8.ToArray(), 3, 1, 0, 0, 0]);
        for (var i = 0; i < frames; i++)
        {
            b.AddRange([0x21, 0xF9, 4, 0, 10, 0, 0, 0]);
            b.AddRange([0x2C, 0, 0, 0, 0, 1, 0, 1, 0, 0]);
            b.AddRange([2, 2, 0x44, 0x01, 0]);
        }

        b.Add(0x3B);
        return [.. b];
    }

    private static byte[] AnimatedPng()
    {
        var o = new List<byte>([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]);
        static byte[] Be(uint v) => [(byte)(v >> 24), (byte)(v >> 16), (byte)(v >> 8), (byte)v];

        void Chunk(string type, byte[] data)
        {
            var t = System.Text.Encoding.ASCII.GetBytes(type);
            o.AddRange(Be((uint)data.Length));
            o.AddRange(t);
            o.AddRange(data);
            o.AddRange(Be(Crc([.. t, .. data])));
        }

        byte[] Fctl(uint seq) => [.. Be(seq), .. Be(1), .. Be(1), .. Be(0), .. Be(0), 0, 10, 0, 100, 0, 0];

        byte[] Idat()
        {
            using var ms = new MemoryStream();
            using (var z = new System.IO.Compression.ZLibStream(ms,
                       System.IO.Compression.CompressionLevel.NoCompression, true))
            {
                z.Write([0, 255, 0, 0, 255]);
            }

            return ms.ToArray();
        }

        Chunk("IHDR", [.. Be(1), .. Be(1), 8, 6, 0, 0, 0]);
        Chunk("acTL", [.. Be(2), .. Be(0)]);
        Chunk("fcTL", Fctl(0));
        Chunk("IDAT", Idat());
        Chunk("fcTL", Fctl(1));
        Chunk("fdAT", [.. Be(2), .. Idat()]);
        Chunk("IEND", []);
        return [.. o];
    }

    private static uint Crc(byte[] data)
    {
        var crc = 0xFFFFFFFFu;
        foreach (var x in data)
        {
            crc ^= x;
            for (var k = 0; k < 8; k++)
            {
                crc = (crc & 1) != 0 ? 0xEDB88320u ^ (crc >> 1) : crc >> 1;
            }
        }

        return ~crc;
    }

    private sealed class NonSeekableStream(byte[] data) : Stream
    {
        private readonly MemoryStream _inner = new(data);
        public bool Disposed { get; private set; }
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override void Flush()
        {
        }

        public override int Read(byte[] buffer, int offset, int count) => _inner.Read(buffer, offset, count);
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        protected override void Dispose(bool disposing)
        {
            Disposed = true;
            base.Dispose(disposing);
        }
    }
}
