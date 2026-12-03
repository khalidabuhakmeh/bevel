using System.Buffers.Binary;
using System.Globalization;
using System.Text.RegularExpressions;
using Bevel.SocialCards.Internal;
using Microsoft.Extensions.DependencyInjection;

namespace Bevel.SocialCards.Tests;

public sealed partial class SocialCardStylesTests
{
    private static readonly string OutDir = "/private/var/folders/kc/zstn767j3sg48bbtr_4fbtww0000gn/T/opencode/social-card-task23";

    private static readonly SocialCardData Sample = new()
    {
        Title = "Shipping static sites with Bevel: a long title that wraps over several lines and clamps",
        Description = "Bevel renders Razor components to static HTML. This description wraps and is clamped after two lines of text.",
        SiteName = "Bevel",
        Date = new DateTimeOffset(2026, 3, 4, 0, 0, 0, TimeSpan.Zero),
        Tags = ["razor", "static", "dotnet"],
    };

    public static TheoryData<string> Names => new(SocialCardStyles.All.Select(s => s.Name));

    [GeneratedRegex(@"(--[a-z-]+)\s*:\s*([^;]+);")]
    private static partial Regex VarRegex();

    [GeneratedRegex(@"#[0-9a-fA-F]{6}\b")]
    private static partial Regex HexRegex();

    private static async Task<string> CssOf(string name, CancellationToken ct)
    {
        var a = await EmbeddedSocialCardAssetSource.Instance.TryGetAsync(SocialCardPackageAssetUrls.StyleCss(name), ct);
        Assert.NotNull(a);
        return System.Text.Encoding.UTF8.GetString(a.Bytes);
    }

    private static Dictionary<string, string> Vars(string css) =>
        VarRegex().Matches(css).ToDictionary(m => m.Groups[1].Value, m => m.Groups[2].Value.Trim());

    private static double Lum(string hex)
    {
        double C(int i) { var v = int.Parse(hex.AsSpan(1 + i * 2, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture) / 255.0; return v <= 0.03928 ? v / 12.92 : Math.Pow((v + 0.055) / 1.055, 2.4); }
        return 0.2126 * C(0) + 0.7152 * C(1) + 0.0722 * C(2);
    }

    private static double Contrast(string a, string b)
    {
        var (x, y) = (Lum(a), Lum(b));
        return (Math.Max(x, y) + 0.05) / (Math.Min(x, y) + 0.05);
    }

    [Fact]
    public void Seven_styles_with_expected_names_and_kinds()
    {
        Assert.Equal(["minimal-light", "minimal-dark", "gradient", "mesh", "blueprint", "geometric", "bevel"], SocialCardStyles.All.Select(s => s.Name));
        Assert.False(SocialCardStyles.Gradient.IsImageBacked);
        Assert.True(SocialCardStyles.Mesh.IsImageBacked);
        string s = SocialCardStyles.Gradient;
        Assert.Equal("gradient", s);
        Assert.Same(SocialCardStyles.Bevel, SocialCardStyles.Find("BEVEL"));
        Assert.Null(SocialCardStyles.Find("nope"));
    }

    [Theory]
    [MemberData(nameof(Names))]
    public async Task Style_contrast_meets_wcag(string name)
    {
        var css = await CssOf(name, TestContext.Current.CancellationToken);
        var v = Vars(css);
        var bgs = v.TryGetValue("--card-bg-image", out var img) && img.Contains("gradient", StringComparison.Ordinal)
            ? HexRegex().Matches(img).Select(m => m.Value).ToList()
            : [v["--card-bg"]];
        foreach (var bg in bgs)
        {
            Assert.True(Contrast(v["--card-text"], bg) >= 4.5, $"{name}: title text vs {bg} = {Contrast(v["--card-text"], bg):F2}");
            Assert.True(Contrast(v["--card-muted"], bg) >= 4.5, $"{name}: muted vs {bg} = {Contrast(v["--card-muted"], bg):F2}");
        }

        Assert.True(Contrast(v["--card-chip-text"], v["--card-chip-bg"]) >= 4.5, $"{name}: chip contrast");
        Assert.True(Contrast(v["--card-accent"], bgs[0]) >= 1.5, $"{name}: accent visible");
    }

    private static readonly string[] ImageStyles = ["mesh", "blueprint", "geometric", "bevel"];

    public static TheoryData<string> ImageNames => new(ImageStyles);

    [Theory]
    [MemberData(nameof(ImageNames))]
    public async Task Image_style_embeds_small_1x_png_and_references_it(string name)
    {
        var ct = TestContext.Current.CancellationToken;
        var style = SocialCardStyles.Find(name)!;
        Assert.True(style.IsImageBacked);
        var a = await EmbeddedSocialCardAssetSource.Instance.TryGetAsync(style.BackgroundResource!, ct);
        Assert.NotNull(a);
        Assert.True(a.Bytes.Length < 200 * 1024, $"{name} background.png is {a.Bytes.Length} bytes");
        Assert.Equal(1200, BinaryPrimitives.ReadInt32BigEndian(a.Bytes.AsSpan(16)));
        Assert.Equal(630, BinaryPrimitives.ReadInt32BigEndian(a.Bytes.AsSpan(20)));
        Assert.Contains($"--card-bg-image: url(\"{style.BackgroundResource}\")", await CssOf(name, ct), StringComparison.Ordinal);
    }

    [Theory]
    [MemberData(nameof(ImageNames))]
    public async Task Image_style_text_band_contrast_worst_pixel(string name)
    {
        var ct = TestContext.Current.CancellationToken;
        var v = Vars(await CssOf(name, ct));
        var png = (await EmbeddedSocialCardAssetSource.Instance.TryGetAsync(SocialCardStyles.Find(name)!.BackgroundResource!, ct))!.Bytes;
        var img = TinyPng.Decode(png);
        double minL = double.MaxValue, maxL = double.MinValue;
        for (var y = 96; y < 576; y++)
            for (var x = 72; x < 1128; x++)
            {
                var (r, g, b) = img.Pixel(x, y);
                var l = Lum($"#{r:x2}{g:x2}{b:x2}");
                minL = Math.Min(minL, l);
                maxL = Math.Max(maxL, l);
            }

        double Ratio(string fg, double bgL) { var f = Lum(fg); return (Math.Max(f, bgL) + 0.05) / (Math.Min(f, bgL) + 0.05); }
        // worst pixel = whichever extreme is closest in luminance to the text color
        double Worst(string fg) => Math.Min(Ratio(fg, minL), Ratio(fg, maxL));
        Assert.True(Worst(v["--card-text"]) >= 4.5, $"{name}: title worst {Worst(v["--card-text"]):F2}");
        Assert.True(Worst(v["--card-muted"]) >= 3.0, $"{name}: muted worst {Worst(v["--card-muted"]):F2}");
    }

    [Theory]
    [MemberData(nameof(Names))]
    public async Task Style_renders_nonblank_1200x630_png(string name)
    {
        var ct = TestContext.Current.CancellationToken;
        var snap = new SocialCardOptionsSnapshot(1200, 630, null, SocialCardLayoutMerge.Resolve((SocialCardLayout?)null), "auto", SocialCardStyles.Find(name), null, []);
        var src = new CompositeSocialCardAssetSource(new InMemorySocialCardAssetSource(), EmbeddedSocialCardAssetSource.Instance);
        var html = await SocialCardDocumentBuilder.BuildAsync(Sample, snap, [], src, new ServiceCollection().AddLogging().BuildServiceProvider(), ct);
        var o = await new SocialCardHtmlEngine().RenderAsync(html, src, new SocialCardViewport(1200, 630), ct);
        var style = SocialCardStyles.Find(name)!;
        if (style.IsImageBacked)
            Assert.Contains(o.ServedAssets, s => s.Url == style.BackgroundResource && s.Sha256 is { Length: > 0 });
        Assert.Equal(1200, BinaryPrimitives.ReadInt32BigEndian(o.Png.AsSpan(16)));
        Assert.Equal(630, BinaryPrimitives.ReadInt32BigEndian(o.Png.AsSpan(20)));
        Assert.Empty(o.Misses);
        Assert.True(o.Png.Length > 15_000, $"png only {o.Png.Length} bytes");
        Directory.CreateDirectory(OutDir);
        await File.WriteAllBytesAsync(Path.Combine(OutDir, name + ".png"), o.Png, ct);
    }

    [Theory]
    [InlineData("blueprint")]
    [InlineData("geometric")]
    [InlineData("bevel")]
    public async Task Exported_svg_rasterises_like_the_png(string name)
    {
        var ct = TestContext.Current.CancellationToken;
        var dir = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../design/social-cards/backgrounds"));
        var svg = Path.Combine(dir, name + ".svg");
        if (!File.Exists(svg)) Assert.Skip("design/ assets not found next to the test binaries");
        var mem = new InMemorySocialCardAssetSource().Add("/_card/assets/bg.svg", await File.ReadAllBytesAsync(svg, ct));
        var src = new CompositeSocialCardAssetSource(mem, EmbeddedSocialCardAssetSource.Instance);
        const string html = "<!doctype html><html><body style=\"margin:0\"><img src=\"/_card/assets/bg.svg\" width=\"1200\" height=\"630\" style=\"display:block\"></body></html>";
        var o = await new SocialCardHtmlEngine().RenderAsync(html, src, new SocialCardViewport(1200, 630), ct);
        Directory.CreateDirectory(OutDir);
        await File.WriteAllBytesAsync(Path.Combine(OutDir, name + "-svg.png"), o.Png, ct);
        Assert.Empty(o.Misses);
        var a = TinyPng.Decode(o.Png);
        var b = TinyPng.Decode(await File.ReadAllBytesAsync(Path.Combine(dir, name + ".png"), ct));
        long sum = 0, n = 0;
        for (var y = 0; y < 630; y += 3)
            for (var x = 0; x < 1200; x += 3)
            {
                var (r1, g1, b1) = a.Pixel(x, y);
                var (r2, g2, b2) = b.Pixel(x, y);
                sum += Math.Abs(r1 - r2) + Math.Abs(g1 - g2) + Math.Abs(b1 - b2);
                n += 3;
            }

        Assert.True((double)sum / n < 1.0, $"{name}: svg vs png mean abs diff {(double)sum / n:F2}");
    }

    [Fact]
    public async Task Unknown_style_still_fails_with_file_not_found()
    {
        var ct = TestContext.Current.CancellationToken;
        var snap = new SocialCardOptionsSnapshot(1200, 630, null, SocialCardLayoutMerge.Resolve((SocialCardLayout?)null), "auto", "no-such-style", null, []);
        var src = new CompositeSocialCardAssetSource(new InMemorySocialCardAssetSource(), EmbeddedSocialCardAssetSource.Instance);
        var ex = await Assert.ThrowsAsync<BevelSocialCardException>(() =>
            SocialCardDocumentBuilder.BuildAsync(Sample, snap, [], src, new ServiceCollection().AddLogging().BuildServiceProvider(), ct));
        Assert.Contains("no-such-style", ex.Message);
    }
}

public sealed class SocialCardLogoSlotTests
{
    private static readonly string OutDir = "/private/var/folders/kc/zstn767j3sg48bbtr_4fbtww0000gn/T/opencode/social-card-task21";

    private static async Task<byte[]> RenderAsync(string dir, string? logoCss, CancellationToken ct)
    {
        var card = new SocialCardData
        {
            Title = dir == "rtl" ? "نشر المواقع الثابتة باستخدام بيفل" : "Shipping static sites with Bevel",
            Description = dir == "rtl" ? "وصف قصير للبطاقة" : "A short description.",
            SiteName = dir == "rtl" ? "بيفل" : "Bevel",
            Date = new DateTimeOffset(2026, 3, 4, 0, 0, 0, TimeSpan.Zero),
            Tags = ["razor", "static", "dotnet"],
            Dir = dir,
        };
        var layout = SocialCardLayoutMerge.Resolve(new SocialCardLayout { LogoPosition = SocialCardLogoPosition.BottomRight });
        var snap = new SocialCardOptionsSnapshot(1200, 630, null, layout, dir, null, null, ["/_card/assets/logo.css"]);
        var mem = new InMemorySocialCardAssetSource()
            .Add("/_card/assets/logo.css", System.Text.Encoding.UTF8.GetBytes(logoCss ?? ":root{--card-logo-image:none}"));
        var src = new CompositeSocialCardAssetSource(mem, EmbeddedSocialCardAssetSource.Instance);
        var html = await SocialCardDocumentBuilder.BuildAsync(card, snap, [], src, new ServiceCollection().AddLogging().BuildServiceProvider(), ct);
        return (await new SocialCardHtmlEngine().RenderAsync(html, src, new SocialCardViewport(1200, 630), ct)).Png;
    }

    // logo slot painted solid magenta (a data-less gradient avoids needing an image asset); any other ink inside the rect = intrusion.
    private const string MagentaLogo = ":root{--card-logo-image:linear-gradient(#ff00ff,#ff00ff)}";

    [Theory]
    [InlineData("ltr", 1080, "logo-bottom-right")]
    [InlineData("rtl", 72, "logo-bottom-right-rtl")]
    public async Task Bottom_right_logo_slot_is_reserved_in_footer(string dir, int slotX, string file)
    {
        var ct = TestContext.Current.CancellationToken;
        var png = await RenderAsync(dir, MagentaLogo, ct);
        Directory.CreateDirectory(OutDir);
        await File.WriteAllBytesAsync(Path.Combine(OutDir, file + ".png"), png, ct);

        var img = TinyPng.Decode(png);
        int magenta = 0, other = 0;
        for (var y = 542; y < 590; y++)
            for (var x = slotX; x < slotX + 48; x++)
            {
                var (r, g, b) = img.Pixel(x, y);
                if (r > 240 && g < 20 && b > 240) magenta++; else other++;
            }

        Assert.True(magenta > 48 * 48 * 0.95, $"logo not painted in its slot ({magenta} magenta px, {other} other)");
        Assert.True(other < 48 * 48 * 0.05, $"{other} non-logo px inside the logo rect ({dir})");
    }
}

/// <summary>Minimal 8-bit non-interlaced RGB/RGBA PNG decoder for pixel assertions.</summary>
internal sealed class TinyPng
{
    private readonly byte[] _px;
    private readonly int _w, _bpp;

    private TinyPng(byte[] px, int w, int bpp) => (_px, _w, _bpp) = (px, w, bpp);

    public (int R, int G, int B) Pixel(int x, int y)
    {
        var i = (y * _w + x) * _bpp;
        return (_px[i], _px[i + 1], _px[i + 2]);
    }

    public static TinyPng Decode(byte[] png)
    {
        var w = System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(16));
        var h = System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(20));
        Assert.Equal(8, png[24]);
        var bpp = png[25] switch { 2 => 3, 6 => 4, var t => throw new NotSupportedException($"PNG color type {t}") };
        using var idat = new MemoryStream();
        for (var pos = 8; pos < png.Length;)
        {
            var len = System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(pos));
            if (System.Text.Encoding.ASCII.GetString(png, pos + 4, 4) == "IDAT") idat.Write(png, pos + 8, len);
            pos += 12 + len;
        }

        idat.Position = 0;
        using var z = new System.IO.Compression.ZLibStream(idat, System.IO.Compression.CompressionMode.Decompress);
        var raw = new MemoryStream();
        z.CopyTo(raw);
        var data = raw.ToArray();
        var stride = w * bpp;
        var px = new byte[h * stride];
        for (var y = 0; y < h; y++)
        {
            var f = data[y * (stride + 1)];
            for (var i = 0; i < stride; i++)
            {
                int x = data[y * (stride + 1) + 1 + i];
                int a = i >= bpp ? px[y * stride + i - bpp] : 0, b = y > 0 ? px[(y - 1) * stride + i] : 0, c = i >= bpp && y > 0 ? px[(y - 1) * stride + i - bpp] : 0;
                int pr = f switch
                {
                    0 => 0, 1 => a, 2 => b, 3 => (a + b) / 2,
                    _ => Paeth(a, b, c),
                };
                px[y * stride + i] = (byte)(x + pr);
            }
        }

        return new TinyPng(px, w, bpp);
    }

    private static int Paeth(int a, int b, int c)
    {
        var p = a + b - c;
        int pa = Math.Abs(p - a), pb = Math.Abs(p - b), pc = Math.Abs(p - c);
        return pa <= pb && pa <= pc ? a : pb <= pc ? b : c;
    }
}
