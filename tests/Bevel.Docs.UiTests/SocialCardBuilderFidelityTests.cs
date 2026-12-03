using System.Globalization;
using Bevel.SocialCards.Tests;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Playwright;

namespace Bevel.Docs.UiTests;

/// <summary>
/// Browser preview vs the managed engine, pixel for pixel, using GoldenImage tolerance mode (fraction of pixels whose max channel
/// delta exceeds the threshold). Thresholds are TUNABLE (calibrated against macOS/Chromium + the engine; see README):
/// Latin/Arabic: delta &lt;= 4/255 on at most 3% of pixels (measured 1.5-2.1%, the gap is text anti-aliasing); everything else (CJK, emoji, extreme colors): delta &lt;= 8/255 on at most 6%.
/// </summary>
public sealed class SocialCardBuilderFidelityTests(EmittedFixtureSet fixture, DocsSiteFixture site) : EmittedTestBase(fixture, site)
{
    // ---- tunable thresholds
    public const int LatinMaxDelta = 4;
    // Calibrated on macOS; Linux/Windows Chromium anti-aliases text differently (CI Linux measured 3.2-4.3% on Latin cards), so those get headroom.
    public static readonly double LatinMaxFraction = OperatingSystem.IsMacOS() ? 0.03 : 0.055;
    public const int GlobalMaxDelta = 8;
    public static readonly double GlobalMaxFraction = OperatingSystem.IsMacOS() ? 0.06 : 0.09;

    [Theory]
    [MemberData(nameof(BuilderConfigs.Ids), MemberType = typeof(BuilderConfigs))]
    public async Task Preview_matches_the_engine_render(string id)
    {
        var set = await Fixture.GetAsync();
        var c = set.Configs[id];
        Assert.True(c.EnginePng is not null, "no engine render: " + c.Error);
        var (delta, fraction) = c.Config.Fidelity == FidelityClass.Latin ? (LatinMaxDelta, LatinMaxFraction) : (GlobalMaxDelta, GlobalMaxFraction);

        var result = GoldenImage.Compare(c.EnginePng!, c.BrowserPng, delta, fraction, id);
        var meanDelta = MeanDelta(c.EnginePng!, c.BrowserPng);
        var line = $"fidelity {id}: max channel delta {result.MaxChannelDelta}; {result.DifferingPixelFraction:P3} of pixels > {delta} (allowed {fraction:P1}); mean abs diff {meanDelta:F3}/255";
        Console.WriteLine(line);
        File.AppendAllText(Path.Combine(DocsSiteFixture.RepoRoot, "artifacts", "builder-fixtures", "fidelity.txt"), line + "\n");
        if (!result.WithinTolerance)
        {
            var dir = Path.Combine(DocsSiteFixture.RepoRoot, "artifacts", "ui-test-results", "fidelity");
            Directory.CreateDirectory(dir);
            await File.WriteAllBytesAsync(Path.Combine(dir, id + ".engine.png"), c.EnginePng!, TestContext.Current.CancellationToken);
            await File.WriteAllBytesAsync(Path.Combine(dir, id + ".browser.png"), c.BrowserPng, TestContext.Current.CancellationToken);
            var diff = GoldenImage.Diff(c.EnginePng!, c.BrowserPng, delta);
            if (diff is not null) await File.WriteAllBytesAsync(Path.Combine(dir, id + ".diff.png"), diff, TestContext.Current.CancellationToken);
        }

        Assert.True(result.WithinTolerance, line + " => FAIL (diff images in artifacts/ui-test-results/fidelity)");
    }

    private static double MeanDelta(byte[] a, byte[] b)
    {
        var (aw, ah, x) = GoldenImage.Decode(a);
        var (bw, bh, y) = GoldenImage.Decode(b);
        if (aw != bw || ah != bh) return double.NaN;
        long sum = 0;
        for (var i = 0; i < x.Length; i++) sum += Math.Abs(x[i] - y[i]);
        return sum / (double)x.Length;
    }
}

/// <summary>
/// Sync test for the JS port of DefaultSocialCard.razor: the real component (HtmlRenderer) and renderCardHtml() must produce the
/// same element structure, classes, attributes and text for a range of layouts.
/// </summary>
public sealed class DefaultCardStructureTests(DocsSiteFixture site) : UiTest(site)
{
    public static IEnumerable<TheoryDataRow<string>> Cases =>
    [
        new("{}"),
        new("""{"layout":{"logoPosition":"TopRight","showTags":false}}"""),
        new("""{"layout":{"logoPosition":"None","showFooter":false,"titleMaxLines":1}}"""),
        new("""{"layout":{"logoPosition":"BottomRight","showDate":false,"descriptionMaxLines":4}}"""),
        new("""{"data":{"title":"Tom & <Jerry> \"quotes\" 🚀","description":"","siteName":"","date":"","tags":[]}}"""),
        new("""{"data":{"dir":"rtl","title":"عنوان","description":"وصف","tags":["دليل"]}}"""),
        new("""{"data":{"date":"2024-02-29","tags":["a","b","c"],"siteName":"My site"}}"""),
    ];

    [Theory]
    [MemberData(nameof(Cases))]
    public async Task Js_renderCardHtml_matches_DefaultSocialCard_markup(string settingsJson)
    {
        var builder = new BuilderPage(Page, Site.BuilderUrl);
        await builder.GotoAsync();
        // Normalized settings from the page's own normalizer (so defaults fill in like in the UI).
        var json = await Page.EvaluateAsync<string>("s => JSON.stringify(window.socialCardBuilder.normalize(JSON.parse(s)))", settingsJson);
        using var doc = System.Text.Json.JsonDocument.Parse(json);
        var root = doc.RootElement;
        var layout = root.GetProperty("layout");
        var data = root.GetProperty("data");
        var card = new Bevel.SocialCards.SocialCardData
        {
            Title = data.GetProperty("title").GetString()!,
            Description = data.GetProperty("description").GetString(),
            SiteName = data.GetProperty("siteName").GetString(),
            Date = DateTimeOffset.TryParseExact(data.GetProperty("date").GetString(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var d) ? d : null,
            Tags = data.GetProperty("tags").EnumerateArray().Select(t => t.GetString()!).ToArray(),
            Dir = data.GetProperty("dir").GetString(),
            Layout = new Bevel.SocialCards.SocialCardLayout
            {
                LogoPosition = Enum.Parse<Bevel.SocialCards.SocialCardLogoPosition>(layout.GetProperty("logoPosition").GetString()!),
                ShowFooter = layout.GetProperty("showFooter").GetBoolean(),
                ShowTags = layout.GetProperty("showTags").GetBoolean(),
                ShowDate = layout.GetProperty("showDate").GetBoolean(),
                TitleMaxLines = layout.GetProperty("titleMaxLines").GetInt32(),
                DescriptionMaxLines = layout.GetProperty("descriptionMaxLines").GetInt32(),
            },
        };

        await using var sp = new ServiceCollection().AddLogging().BuildServiceProvider();
        await using var renderer = new HtmlRenderer(sp, NullLoggerFactory.Instance);
        var razorHtml = await renderer.Dispatcher.InvokeAsync(async () =>
            (await renderer.RenderComponentAsync<Bevel.SocialCards.DefaultSocialCard>(ParameterView.FromDictionary(new Dictionary<string, object?> { ["Card"] = card }))).ToHtmlString());

        var result = await Page.EvaluateAsync<string[]>(
            """
            async ([razor, settings]) => {
              const core = await import(new URL('js/social-card-builder-core.js', location.origin + document.querySelector('[data-base]').dataset.base.replace(/\/?$/, '/')).href);
              const norm = (html) => {
                const doc = new DOMParser().parseFromString('<body>' + html + '</body>', 'text/html');
                const walk = (n, depth) => {
                  if (n.nodeType === 3) { const t = n.textContent.trim(); return t ? '  '.repeat(depth) + '"' + t + '"\n' : ''; }
                  if (n.nodeType !== 1) return '';
                  const attrs = [...n.attributes].map(a => a.name + '=' + (a.name === 'class' ? a.value.split(/\s+/).filter(Boolean).sort().join(' ') : a.value.replace(/\s+/g, ''))).sort().join(' ');
                  return '  '.repeat(depth) + '<' + n.localName + ' ' + attrs + '>\n' + [...n.childNodes].map(c => walk(c, depth + 1)).join('');
                };
                return [...doc.body.childNodes].map(c => walk(c, 0)).join('');
              };
              return [norm(razor), norm(core.renderCardHtml(JSON.parse(settings)))];
            }
            """, new object[] { razorHtml, json });
        Assert.Equal(result[0], result[1]);
    }
}
