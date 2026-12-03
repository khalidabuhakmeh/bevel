using System.Diagnostics;
using Bevel.SocialCards.Internal;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Bevel.SocialCards.Tests;

public sealed class GlyphCoverageTests : IDisposable
{
    private static readonly string Assets = Path.Combine(AppContext.BaseDirectory, "Assets");
    private readonly string _root = Path.Combine(Path.GetTempPath(), "bevel-sc-glyph-" + Guid.NewGuid().ToString("N"));
    private readonly LogSink _logs = new();

    public GlyphCoverageTests()
    {
        Directory.CreateDirectory(Path.Combine(_root, "wwwroot"));
        File.Copy(Path.Combine(Assets, "NotoSansJP-test-subset.woff2"), Path.Combine(_root, "jp.woff2"));
        File.Copy(Path.Combine(Assets, "Twemoji-test-subset.woff2"), Path.Combine(_root, "emoji.woff2"));
    }

    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, true);
    }

    private static string Doc(string body, string css = "") =>
        $"<!DOCTYPE html><html><head><style>@font-face{{font-family:Inter;src:url(/_card/bevel/fonts/Inter.woff2) format(\"woff2\")}}</style><style>{css}</style></head><body>{body}</body></html>";

    private static InMemorySocialCardAssetSource Source() => new InMemorySocialCardAssetSource()
        .Add("/_card/bevel/fonts/Inter.woff2", File.ReadAllBytes(Path.Combine(Assets, "InterVariable.woff2")))
        .Add("/f/jp.woff2", File.ReadAllBytes(Path.Combine(Assets, "NotoSansJP-test-subset.woff2")))
        .Add("/f/emoji.woff2", File.ReadAllBytes(Path.Combine(Assets, "Twemoji-test-subset.woff2")));

    private static Task<IReadOnlyList<int>> Missing(string doc) => new GlyphCoverage().FindMissingAsync(doc, Source(), TestContext.Current.CancellationToken);

    [Fact]
    public async Task Latin_only_has_no_missing_glyphs() =>
        Assert.Empty(await Missing(Doc("<h1>Hello, wörld — “quoted” Привет Ελλάδα</h1><p>€ 5 &amp; more</p>")));

    [Fact]
    public async Task Japanese_without_a_cjk_font_is_missing_and_with_one_is_covered()
    {
        var body = "<h1>日本語</h1>";
        Assert.Equal([0x65E5, 0x672C, 0x8A9E], await Missing(Doc(body)));
        Assert.Empty(await Missing(Doc(body, "@font-face{font-family:'Noto Sans JP';src:url('/f/jp.woff2') format('woff2')}")));
    }

    [Fact]
    public async Task Emoji_needs_an_emoji_font_and_sequences_check_the_base_only()
    {
        const string body = "<p>Launch 🚀 \U0001F600\uFE0F 🚀\U0001F3FD\u200D🚀 ✌\uFE0F</p>";
        Assert.Contains(0x1F680, await Missing(Doc(body)));
        var covered = await Missing(Doc("<p>🚀 😀\uFE0F</p>", "@font-face{font-family:E;src:url('/f/emoji.woff2')}"));
        Assert.Empty(covered);
    }

    [Fact]
    public async Task Invisible_characters_and_style_content_are_ignored() =>
        Assert.Empty(await Missing(Doc("<p>a\u200Bb\u200Ec\u202Ad\u00A0e\uFEFF<!-- 日 --></p><script>var s='日'</script>", "/* 日 */ .x::after{content:'日'}")));

    [Fact]
    public async Task Unicode_range_limits_a_font()
    {
        var css = "@font-face{font-family:'N';src:url('/f/jp.woff2');unicode-range:U+65E5}";
        Assert.Equal([0x672C, 0x8A9E], await Missing(Doc("<p>日本語</p>", css)));
    }

    private int Warnings => _logs.Lines.Count(l => l.Contains("BEVEL104", StringComparison.Ordinal));

    private WebApplication BuildWith(string title, Action<BevelSocialCardOptions>? options = null)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { ContentRootPath = _root, WebRootPath = Path.Combine(_root, "wwwroot") });
        builder.WebHost.UseTestServer();
        builder.Logging.ClearProviders();
        builder.Logging.SetMinimumLevel(LogLevel.Debug);
        builder.Logging.AddProvider(_logs);
        builder.Services.AddSingleton(new Posts { Items = [new Post("a", title)] });
        builder.Services.AddBevel(o =>
        {
            o.ExportOnStart = false;
            o.OutputPath = Path.Combine(_root, "out");
        });
        builder.Services.AddBevelSocialCards(o =>
        {
            o.MaxParallelism = 2;
            options?.Invoke(o);
        });
        var app = builder.Build();
        app.MapSocialCards<Post>("/cards/{Slug}.png", (Posts p) => p.Items, p => new SocialCardData { Title = p.Title });
        return app;
    }

    [Fact]
    public async Task Missing_cjk_warns_with_code_route_and_characters_and_fonts_option_silences_it()
    {
        var ct = TestContext.Current.CancellationToken;
        await using (var app = BuildWith("日本語ブログ"))
        {
            await app.StartAsync(ct);
            using var client = app.GetTestClient();
            using var res = await client.GetAsync("/cards/a.png", ct);
            Assert.True(res.IsSuccessStatusCode);
        }

        var line = Assert.Single(_logs.Lines, l => l.Contains("BEVEL104", StringComparison.Ordinal));
        Assert.Contains("/cards/a.png", line);
        Assert.Contains("U+65E5 (日)", line);

        var before = Warnings;
        await using var ok = BuildWith("日本語", o => o.Fonts.Add(new SocialCardFont("Noto Sans JP", "jp.woff2")));
        await ok.StartAsync(ct);
        using var c2 = ok.GetTestClient();
        using var r2 = await c2.GetAsync("/cards/a.png", ct);
        Assert.True(r2.IsSuccessStatusCode);
        Assert.Equal(before, Warnings);
    }

    [Fact]
    public async Task Emoji_warns_without_font_and_not_with_twemoji()
    {
        var ct = TestContext.Current.CancellationToken;
        await using (var app = BuildWith("Launch 🚀"))
        {
            await app.StartAsync(ct);
            using var res = await app.GetTestClient().GetAsync("/cards/a.png", ct);
            Assert.True(res.IsSuccessStatusCode);
        }

        Assert.Equal(1, Warnings);
        await using var ok = BuildWith("Launch 🚀", o => o.Fonts.Add(new SocialCardFont("Twemoji", "emoji.woff2")));
        await ok.StartAsync(ct);
        using var r2 = await ok.GetTestClient().GetAsync("/cards/a.png", ct);
        Assert.True(r2.IsSuccessStatusCode);
        Assert.Equal(1, Warnings);
    }

    [Fact]
    public async Task Warning_is_logged_once_per_card_and_checked_again_on_cache_hits()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var app = BuildWith("日");
        await app.StartAsync(ct);
        using var client = app.GetTestClient();
        for (var i = 0; i < 3; i++)
        {
            using var res = await client.GetAsync("/cards/a.png", ct);
            Assert.True(res.IsSuccessStatusCode);
        }

        Assert.Equal(1, Warnings);
        Assert.Equal(1, _logs.Generated);
        Assert.Equal(2, _logs.Skipped);
    }

    [Fact]
    public async Task FailOnMissingGlyphs_fails_even_when_the_card_is_cached()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var warm = BuildWith("日");
        await warm.StartAsync(ct);
        using (var r = await warm.GetTestClient().GetAsync("/cards/a.png", ct)) Assert.True(r.IsSuccessStatusCode);

        await using var app = BuildWith("日", o => o.FailOnMissingGlyphs = true);
        var ex = await Assert.ThrowsAsync<BevelSocialCardException>(async () => await app.ExportStaticSiteAsync(cancellationToken: ct));
        Assert.Equal("BEVEL104", ex.Code);
        Assert.Contains("U+65E5", ex.Message);
    }

    [Fact]
    public async Task Checking_100_cards_adds_little_time()
    {
        var checker = new GlyphCoverage();
        var source = Source();
        var doc = Doc("<h1>Hello world, a fairly typical card title with a subtitle</h1><p>日本語 and more text here</p>", "@font-face{font-family:N;src:url('/f/jp.woff2')}");
        await checker.FindMissingAsync(doc, source, TestContext.Current.CancellationToken); // warm: font load
        var sw = Stopwatch.StartNew();
        for (var i = 0; i < 100; i++) await checker.FindMissingAsync(doc + i, source, TestContext.Current.CancellationToken);
        sw.Stop();
        Console.Error.WriteLine($"100 glyph checks: {sw.Elapsed.TotalMilliseconds} ms");
        Assert.True(sw.ElapsedMilliseconds < 500, $"{sw.ElapsedMilliseconds} ms");
    }
}
