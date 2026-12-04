using Bevel.SocialCards.Internal;

namespace Bevel.SocialCards.Tests;

/// <summary>
/// Cross-OS determinism: four fixed cards (Latin, Arabic, Japanese, emoji) rendered with the real engine are compared
/// to committed goldens (exact hash first, then a small per-pixel tolerance). Each result is written to the test
/// output so CI logs record whether exact or tolerance matching was needed on that OS.
/// </summary>
public sealed class SocialCardGoldenTests
{
    private static readonly object ResultsLock = new();
    private static readonly SocialCardViewport Vp = new(1200, 630);
    private static string Asset(string n) => Path.Combine(AppContext.BaseDirectory, "Assets", n);

    private static InMemorySocialCardAssetSource Assets() => new InMemorySocialCardAssetSource()
        .Add("/_card/assets/inter.woff2", File.ReadAllBytes(Asset("InterVariable.woff2")))
        .Add("/_card/assets/ar.woff2", File.ReadAllBytes(Asset("NotoSansArabic-test-subset.woff2")))
        .Add("/_card/assets/jp.woff2", File.ReadAllBytes(Asset("NotoSansJP-test-subset.woff2")))
        .Add("/_card/assets/emoji.woff2", File.ReadAllBytes(Asset("Twemoji-test-subset.woff2")));

    private static string Html(string body, string family, string dir = "ltr") => $$"""
        <html><head><meta charset="utf-8"><style>
        @font-face { font-family: 'Inter'; src: url('/_card/assets/inter.woff2') format('woff2'); }
        @font-face { font-family: 'Noto Sans Arabic'; src: url('/_card/assets/ar.woff2') format('woff2'); }
        @font-face { font-family: 'Noto Sans JP'; src: url('/_card/assets/jp.woff2') format('woff2'); }
        @font-face { font-family: 'Twemoji'; src: url('/_card/assets/emoji.woff2') format('woff2'); }
        body { margin:0; width:1200px; height:630px; box-sizing:border-box; padding:80px; background:#1e293b; color:#fff; font-family:{{family}}; }
        h1 { font-size:88px; line-height:1.15; margin:0 0 24px; font-weight:700 }
        p { font-size:36px; margin:0; color:#cbd5e1 }
        </style></head><body dir="{{dir}}"><h1>{{body}}</h1><p>bevel.dev &middot; social cards</p></body></html>
        """;

    public static TheoryData<string, string> Cards => new()
    {
        { "latin", Html("Shipping static sites, beautifully", "'Inter',sans-serif") },
        { "arabic", Html("مرحبا بالعالم", "'Noto Sans Arabic','Inter',sans-serif", "rtl") },
        { "japanese", Html("日本語", "'Noto Sans JP','Inter',sans-serif") },
        { "emoji", Html("Launch 🚀", "'Twemoji','Inter',sans-serif") },
    };

    [Theory]
    [MemberData(nameof(Cards))]
    public async Task Card_matches_golden(string name, string html)
    {
        var ct = TestContext.Current.CancellationToken;
        var o = await new SocialCardHtmlEngine().RenderAsync(html, Assets(), Vp, ct);
        Assert.Empty(o.Misses);
        var r = GoldenImage.AssertMatches(RepoPaths.GoldensDirectory, "card-" + name, o.Png);
        var line = $"[golden] {name} on {System.Runtime.InteropServices.RuntimeInformation.OSDescription}/{System.Runtime.InteropServices.RuntimeInformation.OSArchitecture}: {r.Summary}";
        Console.WriteLine(line);
        lock (ResultsLock) File.AppendAllText(Path.Combine(AppContext.BaseDirectory, "golden-results.txt"), line + Environment.NewLine);
    }
}
