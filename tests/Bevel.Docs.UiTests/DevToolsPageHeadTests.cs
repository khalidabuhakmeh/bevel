using System.Diagnostics;
using Microsoft.Playwright;

namespace Bevel.Docs.UiTests;

/// <summary>
/// The toolbar reads the open page's head in the browser. The shadow root is closed, so these tests observe it through the
/// network and the host's state attributes (<c>data-panel-open</c>, <c>data-head-tags</c>, <c>data-head-image</c>), which carry
/// ids, numbers and keywords only.
/// </summary>
[Collection(DevServerCollection.Name)]
[Trait("Category", "UI")]
public sealed class DevToolsPageHeadTests(DevServerFixture dev) : Microsoft.Playwright.Xunit.v3.PageTest
{
    public override async ValueTask InitializeAsync()
    {
        BrowserAvailability.EnsureOrSkip();
        await base.InitializeAsync();
    }

    public override BrowserNewContextOptions ContextOptions() => new() { ViewportSize = new() { Width = 1300, Height = 900 } };

    private ILocator Host => Page.Locator("bevel-devtools");

    private async Task OpenPanelAsync(string id)
    {
        await Assertions.Expect(Host).ToHaveCountAsync(1);
        await Page.WaitForTimeoutAsync(1500);
        await Page.EvaluateAsync("() => { document.body.focus(); }");
        var focused = false;
        for (var i = 0; i < 400 && !focused; i++)
        {
            await Page.Keyboard.PressAsync("Tab");
            focused = await Host.EvaluateAsync<bool>("e => e.matches(':focus-within')");
        }
        Assert.True(focused, "Could not tab into the toolbar.");
        await Page.Keyboard.PressAsync("Tab");
        for (var i = 0; i < 12; i++)
        {
            await Page.Keyboard.PressAsync("Enter");
            await Page.WaitForTimeoutAsync(150);
            if (await Host.GetAttributeAsync("data-panel-open") == id) return;
            await Page.Keyboard.PressAsync("Escape");
            await Page.Keyboard.PressAsync("Tab");
        }
        Assert.Fail("Panel " + id + " did not open.");
    }

    private (List<string> Requests, List<string> Errors) Watch()
    {
        var requests = new List<string>();
        var errors = new List<string>();
        Page.Request += (_, r) => requests.Add(r.Url);
        Page.PageError += (_, e) => errors.Add("pageerror: " + e);
        return (requests, errors);
    }

    private async Task<int> WaitHeadTagsAsync()
    {
        for (var i = 0; i < 40; i++)
        {
            if (int.TryParse(await Host.GetAttributeAsync("data-head-tags"), out var n)) return n;
            await Page.WaitForTimeoutAsync(50);
        }
        Assert.Fail("The toolbar did not read the page head.");
        return 0;
    }

    [Theory]
    [InlineData("/", "/cards/home.png")]
    [InlineData("/extensions/", "/cards/docs.png")]
    [InlineData("/help/dev-tools/", "/cards/help-dev-tools.png")]
    public async Task Social_cards_panel_shows_the_card_the_page_emits(string path, string card)
    {
        var (requests, errors) = Watch();
        var loaded = new TaskCompletionSource<int>();
        Page.Response += (_, r) => { if (r.Url.EndsWith(card, StringComparison.Ordinal)) loaded.TrySetResult(r.Status); };
        await Page.GotoAsync(dev.BaseUrl + path);
        // The page itself does not request the card (only meta tags); only the toolbar's inline image does.
        Assert.DoesNotContain(requests, u => u.EndsWith(card, StringComparison.Ordinal));
        await OpenPanelAsync("socialcards.card");
        Assert.Equal(200, await loaded.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken));
        await Assertions.Expect(Host).ToHaveAttributeAsync("data-head-image", "img");
        Assert.Empty(errors);
    }

    [Fact]
    public async Task Structured_data_panel_reads_the_head_tags_of_a_doc_page()
    {
        var (_, errors) = Watch();
        await Page.GotoAsync(dev.BaseUrl + "/help/dev-tools/");
        await OpenPanelAsync("structureddata.report");
        Assert.True(await WaitHeadTagsAsync() > 5);
        Assert.Empty(errors);
    }

    [Fact]
    public async Task Page_head_values_are_never_sent_to_the_api()
    {
        var api = new List<string>();
        Page.Request += (_, r) => { if (r.Url.Contains("/_bevel/api/")) api.Add(r.Url + "|" + r.PostData); };
        await Page.GotoAsync(dev.BaseUrl + "/help/dev-tools/");
        await OpenPanelAsync("socialcards.card");
        Assert.All(api, a => Assert.DoesNotContain("og:", a));
        Assert.All(api, a => Assert.DoesNotContain("khalidabuhakmeh.github.io", a));
    }

    private async Task GotoWithHeadAsync(string headHtml)
    {
        await Page.RouteAsync("**/*", async route =>
        {
            if (route.Request.ResourceType != "document" || !route.Request.Url.TrimEnd('/').EndsWith(dev.BaseUrl.TrimEnd('/'), StringComparison.Ordinal))
            {
                await route.ContinueAsync();
                return;
            }
            var response = await route.FetchAsync();
            var body = await response.TextAsync();
            body = System.Text.RegularExpressions.Regex.Replace(body, "<meta property=\"og:image\"[^>]*>", "");
            await route.FulfillAsync(new() { Response = response, Body = body.Replace("</head>", headHtml + "</head>") });
        });
        await Page.GotoAsync(dev.BaseUrl + "/");
    }

    [Theory]
    [InlineData("https://khalidabuhakmeh.github.io.evil.com/cards/x.png")]
    [InlineData("https://evil.com/cards/home.png")]
    [InlineData("/cards/%2e%2e/x.png")]
    [InlineData("/cards/%2E%2e/x.png")]
    [InlineData("/cards/../x.png")]
    [InlineData("https://user:pw@khalidabuhakmeh.github.io/cards/home.png?token=SECRET")]
    [InlineData("//evil.com/x.png")]
    [InlineData("javascript:alert(1)")]
    [InlineData("https://khalidabuhakmeh.github.io/cards\\x.png")]
    public async Task Hostile_og_image_values_cause_no_image_request(string og)
    {
        var (requests, errors) = Watch();
        await GotoWithHeadAsync($"<meta property=\"og:image\" content=\"{System.Net.WebUtility.HtmlEncode(og)}\">");
        var before = requests.Count;
        await OpenPanelAsync("socialcards.card");
        await WaitHeadTagsAsync();
        var after = requests.Skip(before).ToList();
        Assert.DoesNotContain(after, u => u.Contains("evil.com") || u.Contains("SECRET") || u.Contains("x.png") || u.Contains("%2e", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(after, u => u.EndsWith("/cards/home.png"));
        Assert.Empty(errors);
    }

    [Fact]
    public async Task Og_image_query_and_fragment_are_stripped_and_only_the_own_origin_is_loaded()
    {
        var (requests, errors) = Watch();
        await GotoWithHeadAsync("<meta property=\"og:image\" content=\"https://khalidabuhakmeh.github.io/cards/home.png?token=SECRET#frag\">");
        await OpenPanelAsync("socialcards.card");
        await WaitHeadTagsAsync();
        await Page.WaitForTimeoutAsync(500);
        Assert.Contains(requests, u => u == dev.BaseUrl + "/cards/home.png");
        Assert.DoesNotContain(requests, u => u.Contains("SECRET"));
        Assert.All(requests.Where(u => u.Contains("/cards/")), u => Assert.StartsWith(dev.BaseUrl, u));
        Assert.Empty(errors);
    }

    [Fact]
    public async Task Hostile_head_content_is_bounded_and_never_throws_or_hangs()
    {
        var (requests, errors) = Watch();
        await Page.GotoAsync(dev.BaseUrl + "/");
        await Page.EvaluateAsync(@"() => {
          const add = (text) => { const s = document.createElement('script'); s.type = 'application/ld+json'; s.textContent = text; document.head.append(s); };
          add('{""a"":""' + 'x'.repeat(1024 * 1024) + '""}');                       // 1 MB
          let deep = '1'; for (let i = 0; i < 100; i++) deep = '[' + deep + ']'; add(deep);  // depth 100
          add('{""__proto__"":{""polluted"":true},""@type"":""Article"",""constructor"":{""prototype"":{""x"":1}}}');
          add('{""name"":""a\u202eb\u200f"",""s"":""</script><img src=x onerror=alert(1)>""}');
          add('{not json');
          for (let i = 0; i < 12; i++) add('{""@type"":""Thing""}');                     // more than the script limit
          const t = document.createElement('meta'); t.name = 'description'; t.content = 'bidi \u202e text ' + 'y'.repeat(5000); document.head.append(t);
          for (let i = 0; i < 400; i++) { const m = document.createElement('meta'); m.name = 'x' + i; m.content = 'v'; document.head.append(m); }
        }");
        var sw = Stopwatch.StartNew();
        await OpenPanelAsync("structureddata.report");
        var inspected = await WaitHeadTagsAsync();
        // Opening the card must not hang on the hostile head; the work done to read it is bounded (300 elements).
        Assert.True(inspected <= 300, $"inspected {inspected}");
        Assert.True(await Page.EvaluateAsync<bool>("() => ({}).polluted === undefined && ({}).x === undefined"));
        Assert.True(await Page.EvaluateAsync<bool>("() => document.querySelectorAll('img[src=x]').length === 0"));
        Assert.Empty(errors);
        Assert.DoesNotContain(requests, u => u.EndsWith("/x"));
        Assert.True(sw.Elapsed < TimeSpan.FromSeconds(15), $"took {sw.Elapsed}"); // includes the keyboard navigation to the badge
    }

    [Fact]
    public async Task A_production_url_with_no_known_site_path_is_loaded_only_when_it_is_a_generated_card_route()
    {
        var (requests, errors) = Watch();
        await GotoWithHeadAsync("<meta property=\"og:image\" content=\"https://khalidabuhakmeh.github.io/anything/x.png\">");
        await OpenPanelAsync("socialcards.card");
        await WaitHeadTagsAsync();
        await Page.WaitForTimeoutAsync(500);
        Assert.DoesNotContain(requests, u => u.Contains("/anything/"));
        await Assertions.Expect(Host).ToHaveAttributeAsync("data-head-image", "text");
        Assert.Empty(errors);
    }

    private async Task<System.Text.Json.JsonElement> HelpersAsync(string body)
    {
        await Page.GotoAsync(dev.BaseUrl + "/");
        await Page.WaitForTimeoutAsync(1000);
        return await Page.EvaluateAsync<System.Text.Json.JsonElement>("async () => { const m = await import('/_bevel/assets/toolbar.js'); " + body + " }");
    }

    [Fact]
    public async Task Display_helpers_escape_controls_and_bidi_and_reduce_urls()
    {
        var r = await HelpersAsync(@"
          const e = m.escapeVisible('a\u202Eb\u0000c\u200Fd');
          const u1 = m.reduceUrl('https://user:pass@x.example/p?token=abc#f');
          const u2 = m.reduceUrl('/a/b?token=abc');
          const u3 = m.reduceUrl('plain text');
          const j = m.formatJson({ url: 'https://user:pass@x.example/p?token=abc#f', rel: '/p?secret=1', bidi: 'x\u202Ey', ctl: 'n\u0000n', ['k\u202E']: 1, '__proto__': { polluted: true } });
          const big = m.formatJson(Array.from({ length: 50000 }, () => 'bidi\u202E https://u:p@h.example/p?t=1'));
          return { e, u1, u2, u3, j, bigLen: big.length, bigTail: big.slice(-30) };");
        var e = r.GetProperty("e").GetString()!;
        Assert.Contains("\u27e8U+202E\u27e9", e);
        Assert.Contains("\u27e8U+0000\u27e9", e);
        Assert.DoesNotContain('\u202E', e);
        Assert.DoesNotContain('\0', e);
        Assert.Equal("https://x.example/p?\u2026", r.GetProperty("u1").GetString());
        Assert.Equal("/a/b?\u2026", r.GetProperty("u2").GetString());
        Assert.Equal(System.Text.Json.JsonValueKind.Null, r.GetProperty("u3").ValueKind);
        var j = r.GetProperty("j").GetString()!;
        Assert.DoesNotContain("token=abc", j);
        Assert.DoesNotContain("user:pass", j);
        Assert.DoesNotContain("secret=1", j);
        Assert.DoesNotContain('\u202E', j);
        Assert.Contains("\u27e8U+202E\u27e9", j);
        Assert.Contains("https://x.example/p", j);
        Assert.True(r.GetProperty("bigLen").GetInt32() <= 32 * 1024 + 40);
        Assert.Contains("truncated", r.GetProperty("bigTail").GetString());
    }

    [Fact]
    public async Task Urls_embedded_in_prose_are_reduced_in_meta_values_and_json_ld()
    {
        var r = await HelpersAsync(@"
          const prose = 'See https://u:p@example.com/p?token=SECRET#f and ftp://a:b@files.example/x?k=v for more.';
          return { meta: m.reduceText(prose, 500), ld: m.formatJson({ description: prose }) };");
        foreach (var name in new[] { "meta", "ld" })
        {
            var v = r.GetProperty(name).GetString()!;
            Assert.DoesNotContain("SECRET", v);
            Assert.DoesNotContain("u:p@", v);
            Assert.DoesNotContain("a:b@", v);
            Assert.DoesNotContain("k=v", v);
            Assert.Contains("https://example.com/p?\u2026", v);
            Assert.Contains("ftp://\u2026", v);
            Assert.Contains("for more.", v);
        }
    }

    [Fact]
    public async Task Urls_in_json_ld_types_and_property_names_are_reduced()
    {
        // @type summaries go through showText (the same path as every other page-derived label); keys through formatJson.
        var r = await HelpersAsync(@"
          const bad = 'https://u:p@example.com/T?token=SECRET#f';
          const o = {}; o[bad] = 1; o['@type'] = bad;
          return { type: m.showText(bad, 40), json: m.formatJson(o) };");
        foreach (var name in new[] { "type", "json" })
        {
            var v = r.GetProperty(name).GetString()!;
            Assert.DoesNotContain("SECRET", v);
            Assert.DoesNotContain("u:p@", v);
        }
    }

    [Fact]
    public async Task Image_classifier_follows_the_remap_rules()
    {
        var r = await HelpersAsync(@"
          const c = (u, a) => m.classifyImage(u, a).kind;
          const so = 'https://khalidabuhakmeh.github.io';
          return {
            anything: c(so + '/anything/x.png', []),
            anythingNoList: c(so + '/anything/x.png'),
            listed: c(so + '/cards/home.png', ['/cards/home.png']),
            listedWithQuery: m.classifyImage(so + '/cards/home.png?t=SECRET#f', ['/cards/home.png']).display,
            lookalike: c('https://khalidabuhakmeh.github.io.evil.com/cards/home.png', ['/cards/home.png']),
            other: c('https://evil.example/cards/home.png', ['/cards/home.png']),
            traversal: c('/cards/%2e%2e/x.png', ['/cards/home.png']),
            creds: c('https://u:p@khalidabuhakmeh.github.io/cards/home.png', ['/cards/home.png']),
            local: c('/cards/home.png', []),
            protoRel: c('//evil.example/x.png', []),
          };");
        Assert.Equal("production", r.GetProperty("anything").GetString());
        Assert.Equal("production", r.GetProperty("anythingNoList").GetString());
        Assert.Equal("own", r.GetProperty("listed").GetString());
        Assert.DoesNotContain("SECRET", r.GetProperty("listedWithQuery").GetString());
        Assert.Equal("remote", r.GetProperty("lookalike").GetString());
        Assert.Equal("remote", r.GetProperty("other").GetString());
        Assert.Equal("bad", r.GetProperty("traversal").GetString());
        Assert.Equal("bad", r.GetProperty("creds").GetString());
        Assert.Equal("own", r.GetProperty("local").GetString());
        Assert.Equal("bad", r.GetProperty("protoRel").GetString());
    }
}
