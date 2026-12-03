using System.Buffers.Binary;
using System.Security.Cryptography;
using Bevel.SocialCards.Internal;

namespace Bevel.SocialCards.Tests;

public sealed class SocialCardHtmlEngineTests
{
    private static readonly SocialCardViewport Vp = new(1200, 630);
    private static readonly byte[] PngSig = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    private static byte[] Font() => File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Assets", "InterVariable.woff2"));

    // Tiny 1x1 red PNG.
    private static byte[] Background() => Convert.FromBase64String(
        "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR4nGP4z8DwHwAFAAH/q842iQAAAABJRU5ErkJggg==");

    private static string Html(string extra = "") => """
        <html><head><style>
        @font-face { font-family: 'T'; src: url('/_card/assets/inter.woff2') format('woff2'); }
        body { margin:0; width:1200px; height:630px; background:#123 url('/_card/assets/bg.png'); font-family:'T',sans-serif; color:#fff; font-size:64px }
        </style></head><body><h1>Hello OG</h1>
        """ + extra + "</body></html>";

    private static InMemorySocialCardAssetSource Assets() =>
        new InMemorySocialCardAssetSource().Add("/_card/assets/inter.woff2", Font()).Add("/_card/assets/bg.png", Background());

    private static (int w, int h) Size(byte[] png) =>
        (BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(16)), BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(20)));

    [Fact]
    public async Task Renders_png_1200x630()
    {
        var o = await new SocialCardHtmlEngine().RenderAsync(Html(), Assets(), Vp, TestContext.Current.CancellationToken);
        Assert.True(o.Png.AsSpan(0, 8).SequenceEqual(PngSig));
        Assert.Equal((1200, 630), Size(o.Png));
    }

    [Fact]
    public async Task Served_assets_have_sha256_and_unknown_url_is_miss()
    {
        var html = Html("<img src='/_card/assets/missing.png'><img src='https://example.com/x.png'>");
        var o = await new SocialCardHtmlEngine().RenderAsync(html, Assets(), Vp, TestContext.Current.CancellationToken);
        var font = o.ServedAssets.Single(a => a.Url == "/_card/assets/inter.woff2");
        var bg = o.ServedAssets.Single(a => a.Url == "/_card/assets/bg.png");
        Assert.Equal(Convert.ToHexStringLower(SHA256.HashData(Font())), font.Sha256);
        Assert.Equal(Convert.ToHexStringLower(SHA256.HashData(Background())), bg.Sha256);
        Assert.Contains("/_card/assets/missing.png", o.Misses);
        Assert.Contains(o.Misses, m => m.StartsWith("https://example.com/"));
    }

    [Fact]
    public async Task Same_html_twice_is_byte_identical()
    {
        var engine = new SocialCardHtmlEngine();
        var a = await engine.RenderAsync(Html(), Assets(), Vp, TestContext.Current.CancellationToken);
        var b = await engine.RenderAsync(Html(), Assets(), Vp, TestContext.Current.CancellationToken);
        Assert.Equal(a.Png, b.Png);
    }

    [Fact]
    public async Task Concurrent_renders_respect_cap_and_match()
    {
        var engine = new SocialCardHtmlEngine(2);
        var all = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => engine.RenderAsync(Html(), Assets(), Vp).AsTask()));
        Assert.All(all, r => Assert.Equal(all[0].Png, r.Png));
    }

    [Fact]
    public async Task File_asset_source_caches_by_mtime()
    {
        var dir = Directory.CreateTempSubdirectory();
        try
        {
            var f = Path.Combine(dir.FullName, "a.png");
            File.WriteAllBytes(f, [1, 2, 3]);
            var src = new FileSocialCardAssetSource(null).Map("/_card/x/a.png", f);
            var a1 = await src.TryGetAsync("/_card/x/a.png", TestContext.Current.CancellationToken);
            var a2 = await src.TryGetAsync("/_card/x/a.png", TestContext.Current.CancellationToken);
            Assert.Same(a1, a2);
            File.WriteAllBytes(f, [9, 9, 9, 9]);
            var a3 = await src.TryGetAsync("/_card/x/a.png", TestContext.Current.CancellationToken);
            Assert.NotEqual(a1!.Sha256, a3!.Sha256);
            Assert.Null(await src.TryGetAsync("/_card/x/none.png", TestContext.Current.CancellationToken));
        }
        finally { dir.Delete(true); }
    }
}
