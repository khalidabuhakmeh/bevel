using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Microsoft.Playwright;

namespace Bevel.Docs.UiTests;

/// <summary>Shared helpers for builder tests: open sections, read the preview iframe, wait for it to update.</summary>
public abstract class BuilderUiTest(DocsSiteFixture site) : UiTest(site)
{
    protected BuilderPage Builder { get; private set; } = null!;

    protected async Task<BuilderPage> OpenAsync(string hash = "", bool openSections = true)
    {
        Builder = new BuilderPage(Page, Site.BuilderUrl);
        await Builder.GotoAsync(hash);
        await Assertions.Expect(Builder.App).ToBeVisibleAsync();
        if (openSections) await Page.EvaluateAsync("() => window.socialCardBuilder.openSections()");
        return Builder;
    }

    protected IFrameLocator Preview => Page.FrameLocator("iframe[title='Social card preview']");

    /// <summary>Waits until the preview document satisfies <paramref name="predicate"/> (JS arrow function over the iframe's document).</summary>
    /// <remarks>
    /// Every settings change reloads the iframe (srcdoc), so a poll can land on a half-parsed document where
    /// <c>.social-card</c> exists but its children do not yet. waitForFunction fails on a throw instead of retrying,
    /// so a throwing predicate counts as "not ready" and polling continues until the timeout.
    /// </remarks>
    protected Task WaitPreviewAsync(string predicate, object? arg = null) =>
        Page.WaitForFunctionAsync(
            "([fn, arg]) => { try { const d = document.querySelector('iframe[title=\"Social card preview\"]').contentDocument; return !!d && d.readyState !== 'loading' && !!d.querySelector('.social-card') && !!(0, eval)(fn)(d, arg); } catch { return false; } }",
            new object?[] { predicate, arg });

    protected Task WaitVarAsync(string name, string expected) =>
        WaitPreviewAsync("(d, a) => getComputedStyle(d.documentElement).getPropertyValue(a[0]).trim() === a[1]", new[] { name, expected });

    protected Task<string> PreviewEvalAsync(string expr) =>
        Page.EvaluateAsync<string>("async e => String(await (0, eval)(e)(document.querySelector('iframe[title=\"Social card preview\"]').contentDocument))", expr);

    protected async Task<string> HashNowAsync() => await Builder.HashAsync();

    protected async Task SelectTabAsync(string name) =>
        await Page.GetByRole(AriaRole.Tab, new() { Name = name, Exact = true }).ClickAsync();
}

/// <summary>Theme-independent builder tests (DOM state, generated text, hash codec, input validation). Run once, in the light scheme.</summary>
public abstract class BuilderControlsBase(DocsSiteFixture site) : BuilderUiTest(site)
{
    [Theory]
    [InlineData("Title and text color", "#ff0000", "--card-text")]
    [InlineData("Muted text color", "#00aa00", "--card-muted")]
    [InlineData("Accent color", "#123456", "--card-accent")]
    [InlineData("Background color", "#fedcba", "--card-bg")]
    [InlineData("Tag chip background", "#abcdef", "--card-chip-bg")]
    [InlineData("Tag chip text", "#111111", "--card-chip-text")]
    [InlineData("Tag chip border", "#222222", "--card-chip-border")]
    [InlineData("Title size (px)", "80", "--card-title-size", "80px")]
    [InlineData("Description size (px)", "36", "--card-desc-size", "36px")]
    [InlineData("Left/right padding (px, minimum 72)", "100", "--card-padding-inline", "100px")]
    [InlineData("Accent bar height (px)", "20", "--card-accent-bar", "20px")]
    public async Task Variable_control_updates_the_preview_css_variable_and_the_css_output(string label, string value, string variable, string? expected = null)
    {
        await OpenAsync();
        var before = await HashNowAsync();
        await Builder.Control(label).FillAsync(value);
        await WaitVarAsync(variable, expected ?? value);
        Assert.NotEqual(before, await HashNowAsync());
        await Assertions.Expect(Builder.Output("css")).ToContainTextAsync($"{variable}: {expected ?? value};");
    }

    [Fact]
    public async Task Title_weight_select_updates_the_variable()
    {
        await OpenAsync();
        await Builder.Control("Title weight").SelectOptionAsync("900");
        await WaitVarAsync("--card-font-weight-title", "900");
        await Assertions.Expect(Builder.Output("css")).ToContainTextAsync("--card-font-weight-title: 900;");
    }

    [Fact]
    public async Task Color_picker_and_text_field_stay_in_sync()
    {
        await OpenAsync();
        await Page.GetByLabel("Accent color (color picker)").FillAsync("#00ff00");
        await WaitVarAsync("--card-accent", "#00ff00");
        await Assertions.Expect(Builder.Control("Accent color")).ToHaveValueAsync("#00ff00");
        await Builder.Control("Accent color").FillAsync("#ff00ff");
        await Assertions.Expect(Page.GetByLabel("Accent color (color picker)")).ToHaveValueAsync("#ff00ff");
        // An invalid color is flagged and ignored.
        await Builder.Control("Accent color").FillAsync("not-a-color");
        await Assertions.Expect(Builder.Control("Accent color")).ToHaveAttributeAsync("aria-invalid", "true");
        await WaitVarAsync("--card-accent", "#ff00ff");
    }

    [Fact]
    public async Task Font_select_sets_the_font_family_stack_and_the_font_face_output()
    {
        await OpenAsync();
        await Builder.Control("Font").SelectOptionAsync("noto-sans-jp");
        await WaitPreviewAsync("d => /Noto Sans JP/.test(getComputedStyle(d.documentElement).getPropertyValue('--card-font-family'))");
        await SelectTabAsync("Fonts");
        await Assertions.Expect(Builder.Output("fontFace")).ToContainTextAsync("@font-face");
        await Assertions.Expect(Builder.Output("program")).ToContainTextAsync("o.Fonts.Add(new SocialCardFont(");
    }

    [Fact]
    public async Task Custom_font_fields_appear_and_feed_the_generated_code()
    {
        await OpenAsync();
        await Assertions.Expect(Builder.Control("Font family name")).ToBeHiddenAsync();
        await Builder.Control("Font").SelectOptionAsync("custom");
        await Builder.Control("Font family name").FillAsync("Noto Sans Thai");
        await Builder.Control("File name in wwwroot/fonts/").FillAsync("NotoSansThai.woff2");
        await Assertions.Expect(Builder.Output("program")).ToContainTextAsync("\"Noto Sans Thai\"");
        await Assertions.Expect(Builder.Output("program")).ToContainTextAsync("wwwroot/fonts/NotoSansThai.woff2");
    }

    [Theory]
    [InlineData("TopRight", "social-card--logo-top-right")]
    [InlineData("BottomRight", "social-card--logo-bottom-right")]
    [InlineData("None", "social-card--logo-none")]
    public async Task Logo_position_updates_preview_class_and_code(string option, string cssClass)
    {
        await OpenAsync();
        await Builder.Control("Logo position").SelectOptionAsync(option);
        await WaitPreviewAsync("(d, c) => d.querySelector('.social-card').classList.contains(c)", cssClass);
        await Assertions.Expect(Builder.Output("program")).ToContainTextAsync($"LogoPosition = SocialCardLogoPosition.{option}");
        await Assertions.Expect(Builder.Output("yaml")).ToContainTextAsync("logoPosition: " + char.ToLowerInvariant(option[0]) + option[1..]);
    }

    [Theory]
    [InlineData("Show footer", ".social-card__footer", "showFooter: false")]
    [InlineData("Show tags", ".social-card__tags", "showTags: false")]
    [InlineData("Show date", ".social-card__date", "showDate: false")]
    public async Task Layout_checkbox_removes_the_element_and_writes_the_override(string label, string selector, string yaml)
    {
        await OpenAsync();
        await WaitPreviewAsync("(d, s) => !!d.querySelector(s)", selector);
        await Builder.Control(label).UncheckAsync();
        await WaitPreviewAsync("(d, s) => !d.querySelector(s)", selector);
        await Assertions.Expect(Builder.Output("yaml")).ToContainTextAsync(yaml);
        await Builder.Control(label).CheckAsync();
        await WaitPreviewAsync("(d, s) => !!d.querySelector(s)", selector);
        await Assertions.Expect(Builder.Output("yaml")).Not.ToContainTextAsync(yaml);
    }

    [Theory]
    [InlineData("Title lines", "1", "--card-title-lines:1", "titleMaxLines = 1")]
    [InlineData("Description lines", "4", "--card-desc-lines:4", "DescriptionMaxLines = 4")]
    public async Task Max_lines_update_the_clamp_variables_and_the_layout_code(string label, string value, string style, string code)
    {
        await OpenAsync();
        await Builder.Control(label).SelectOptionAsync(value);
        await WaitPreviewAsync("(d, s) => d.querySelector('.social-card').getAttribute('style').includes(s)", style);
        await Assertions.Expect(Builder.Output("program")).ToContainTextAsync(char.ToUpperInvariant(code[0]) + code[1..]);
    }

    [Fact]
    public async Task Text_fields_update_the_preview_and_the_mapping()
    {
        await OpenAsync();
        await Builder.Control("Title").FillAsync("A brand new title");
        await WaitPreviewAsync("d => d.querySelector('.social-card__title').textContent === 'A brand new title'");
        await Builder.Control("Description").FillAsync("Some words");
        await WaitPreviewAsync("d => d.querySelector('.social-card__description').textContent === 'Some words'");
        await Builder.Control("Site name").FillAsync("My site");
        await WaitPreviewAsync("d => d.querySelector('.social-card__site').textContent === 'My site'");
        await Builder.Control("Date").FillAsync("2025-01-02");
        await WaitPreviewAsync("d => d.querySelector('.social-card__date').textContent === 'Jan 2, 2025'");
        await Builder.Control("Tags (comma separated)").FillAsync("alpha, beta, gamma");
        await WaitPreviewAsync("d => d.querySelectorAll('.social-card__tag').length === 3");
        await SelectTabAsync("Mapping");
        var mapping = await Builder.OutputTextAsync("mapping");
        Assert.Contains("Title = \"A brand new title\"", mapping);
        Assert.Contains("Tags = [\"alpha\", \"beta\", \"gamma\"]", mapping);
        Assert.Contains("new DateTimeOffset(2025, 1, 2, 0, 0, 0, TimeSpan.Zero)", mapping);
    }

    [Fact]
    public async Task User_text_is_escaped_in_the_preview_and_in_generated_code()
    {
        await OpenAsync();
        await Builder.Control("Title").FillAsync("<img src=x onerror=alert(1)> & \"q\"");
        await WaitPreviewAsync("d => d.querySelector('.social-card__title').textContent.startsWith('<img')");
        Assert.Equal("0", await PreviewEvalAsync("d => d.querySelectorAll('img.x, img[src=x]').length"));
        Assert.Contains("Title = \"<img src=x onerror=alert(1)> & \\\"q\\\"\"", await Builder.OutputTextAsync("mapping"));
    }

    [Fact]
    public async Task Text_direction_rtl_sets_dir_on_the_card_and_in_the_code()
    {
        await OpenAsync();
        await Builder.Control("Text direction (Dir)").SelectOptionAsync("rtl");
        await WaitPreviewAsync("d => d.querySelector('.social-card').getAttribute('dir') === 'rtl' && d.querySelector('.social-card__title').getAttribute('dir') === 'rtl'");
        await Assertions.Expect(Builder.Output("mapping")).ToContainTextAsync("Dir = \"rtl\"");
        await Assertions.Expect(Builder.Output("yaml")).ToContainTextAsync("dir: rtl");
    }

    [Fact]
    public async Task Template_name_and_mapping_toggle_switch_the_snippets()
    {
        await OpenAsync();
        await Assertions.Expect(Builder.Output("program")).ToContainTextAsync("o.UseTemplate<SocialCard>();");
        await Assertions.Expect(Builder.Output("mapping")).ToContainTextAsync("app.MapSocialCard(\"/cards/home.png\"");
        await Assertions.Expect(Builder.Output("meta")).ToContainTextAsync("<SocialCardMeta Route=\"/cards/home.png\" />");

        await Builder.Control("Template name (optional)").FillAsync("launch");
        await Assertions.Expect(Builder.Output("program")).ToContainTextAsync("o.AddTemplate<LaunchCard>(\"launch\");");
        await Assertions.Expect(Builder.Output("mapping")).ToContainTextAsync(".UseTemplate<LaunchCard>();");
        await Assertions.Expect(Builder.Output("yaml")).ToContainTextAsync("template: launch");
        await Assertions.Expect(Page.Locator("[data-out=razor] .scb__file")).ToHaveTextAsync("Components/LaunchCard.razor");

        await Builder.Control("Template class (optional)").FillAsync("PromoCard");
        await Assertions.Expect(Builder.Output("program")).ToContainTextAsync("AddTemplate<PromoCard>");

        await Builder.Mapping.SelectOptionAsync("collection");
        await Assertions.Expect(Builder.Output("mapping")).ToContainTextAsync("app.MapSocialCards<Post>(");
        await Assertions.Expect(Builder.Output("mapping")).ToContainTextAsync(".UseTemplate<PromoCard>();");
        await Assertions.Expect(Builder.Output("meta")).ToContainTextAsync("<SocialCardMeta Item=\"post\" />");

        // Invalid names are flagged and not applied.
        await Builder.Control("Template name (optional)").FillAsync("Bad Name!");
        await Assertions.Expect(Builder.Control("Template name (optional)")).ToHaveAttributeAsync("aria-invalid", "true");
        await Assertions.Expect(Builder.Output("program")).ToContainTextAsync("AddTemplate<PromoCard>(\"launch\")");
    }

    [Fact]
    public async Task Reset_all_restores_defaults()
    {
        await OpenAsync();
        await Builder.Control("Style").SelectOptionAsync("mesh");
        await Builder.Control("Title").FillAsync("changed");
        await Page.GetByRole(AriaRole.Button, new() { Name = "Reset all" }).ClickAsync();
        await Assertions.Expect(Builder.Control("Style")).ToHaveValueAsync("minimal-light");
        await WaitPreviewAsync("d => d.querySelector('.social-card__title').textContent.startsWith('Shipping static sites')");
        Assert.Equal("#v=1&s=e30", await HashNowAsync());
        await Assertions.Expect(Builder.Status).ToContainTextAsync("Reset");
    }

    // ---- sample text presets

    [Fact]
    public async Task Preset_long_title_is_clamped_to_the_chosen_lines()
    {
        await OpenAsync();
        var group = Page.GetByRole(AriaRole.Group, new() { Name = "Sample text presets" });
        await group.Locator("[data-preset=long-title]").ClickAsync();
        await WaitPreviewAsync("d => d.querySelector('.social-card__title').textContent.length > 100");
        // 3 lines max at 68px * 1.12: the rendered height stays within that.
        Assert.Equal("true", await PreviewEvalAsync("d => d.querySelector('.social-card__title').getBoundingClientRect().height <= 3 * 68 * 1.12 + 2"));
        await Builder.Control("Title lines").SelectOptionAsync("1");
        await WaitPreviewAsync("d => d.querySelector('.social-card__title').getBoundingClientRect().height <= 68 * 1.12 + 2");
    }

    [Fact]
    public async Task Preset_arabic_sets_rtl_and_the_arabic_font()
    {
        await OpenAsync();
        await Page.Locator("[data-preset=arabic]").ClickAsync();
        await WaitPreviewAsync("d => d.querySelector('.social-card').getAttribute('dir') === 'rtl'");
        await Assertions.Expect(Builder.Control("Font")).ToHaveValueAsync("noto-sans-arabic");
        await Assertions.Expect(Builder.Control("Text direction (Dir)")).ToHaveValueAsync("rtl");
        await Assertions.Expect(Builder.Status).ToContainTextAsync("Noto Sans Arabic");
        await WaitPreviewAsync("d => /Noto Sans Arabic/.test(getComputedStyle(d.documentElement).getPropertyValue('--card-font-family'))");
        Assert.Equal("true", await PreviewEvalAsync("async d => { await d.fonts.ready; return d.fonts.check('16px \"Noto Sans Arabic\"', 'نشر'); }"));
    }

    [Fact]
    public async Task Preset_japanese_and_emoji_load_text_and_fonts()
    {
        await OpenAsync();
        await Page.Locator("[data-preset=japanese]").ClickAsync();
        await WaitPreviewAsync("d => d.querySelector('.social-card__title').textContent.includes('静的サイト')");
        await Assertions.Expect(Builder.Control("Font")).ToHaveValueAsync("noto-sans-jp");
        await Assertions.Expect(Builder.Control("Text direction (Dir)")).ToHaveValueAsync("ltr");

        await Page.Locator("[data-preset=emoji]").ClickAsync();
        await WaitPreviewAsync("d => d.querySelector('.social-card__title').textContent.includes('🚀')");
        await Assertions.Expect(Builder.Control("Font")).ToHaveValueAsync("twemoji");
        await SelectTabAsync("Fonts");
        await Assertions.Expect(Builder.Output("fontFace")).ToContainTextAsync("@font-face");
    }

    // ---- outputs: tabs, copy, download

    public static readonly TheoryData<string, string, string, string, string> OutputCases = new()
    {
        { "razor", "Razor", "Razor template", "SocialCard.razor", "@inherits SocialCardComponent" },
        { "css", "CSS", "Stylesheet", "social-card.css", "--card-text" },
        { "fontFace", "Fonts", "@font-face block", "fonts.css", "@font-face" },
        { "program", "Program.cs", "Program.cs", "Program.cs", "AddBevelSocialCards" },
        { "mapping", "Mapping", "Card mapping", "Mapping.cs", "MapSocialCard" },
        { "meta", "Head", "Page head", "Head.razor", "SocialCardMeta" },
        { "yaml", "Front matter", "Front matter (optional)", "front-matter.yml", "card:" },
    };

    [Theory]
    [MemberData(nameof(OutputCases))]
    public async Task Copy_and_download_each_output(string key, string tab, string ariaTitle, string fileName, string contains)
    {
        await OpenAsync();
        // Fonts output needs a font that writes an @font-face.
        await Builder.Control("Font").SelectOptionAsync("noto-sans-jp");
        await SelectTabAsync(tab);
        var panel = Page.Locator($"[data-out={key}]");
        await Assertions.Expect(panel).ToBeVisibleAsync();
        var text = await Builder.OutputTextAsync(key);
        Assert.Contains(contains, text);

        var copy = Page.GetByRole(AriaRole.Button, new() { Name = "Copy " + ariaTitle, Exact = true });
        await copy.ClickAsync();
        await Assertions.Expect(copy).ToHaveTextAsync("Copied");
        Assert.Equal(text, await Page.EvaluateAsync<string>("() => navigator.clipboard.readText()"));

        var download = await Page.RunAndWaitForDownloadAsync(() =>
            Page.GetByRole(AriaRole.Button, new() { Name = "Download " + ariaTitle, Exact = true }).ClickAsync());
        Assert.Equal(fileName, download.SuggestedFilename);
        var path = await download.PathAsync();
        Assert.Equal(text, await File.ReadAllTextAsync(path!, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Share_link_button_copies_the_current_url()
    {
        await OpenAsync();
        await Builder.Control("Style").SelectOptionAsync("blueprint");
        await Page.GetByRole(AriaRole.Button, new() { NameRegex = new Regex("^(Copy share link|Link copied|Copy failed)$") }).ClickAsync();
        await Assertions.Expect(Page.GetByRole(AriaRole.Button, new() { NameRegex = new Regex("^(Copy share link|Link copied|Copy failed)$") })).ToHaveTextAsync("Link copied");
        var clip = await Page.EvaluateAsync<string>("() => navigator.clipboard.readText()");
        Assert.Equal(Page.Url, clip);
        Assert.Contains("#v=1&s=", clip);
    }

    [Fact]
    public async Task Download_filename_follows_the_template_class()
    {
        await OpenAsync();
        await Builder.Control("Template name (optional)").FillAsync("launch");
        var download = await Page.RunAndWaitForDownloadAsync(() =>
            Page.GetByRole(AriaRole.Button, new() { Name = "Download Razor template", Exact = true }).ClickAsync());
        Assert.Equal("LaunchCard.razor", download.SuggestedFilename);
    }

    // ---- share hash

    [Fact]
    public async Task Hash_round_trips_state_through_a_reload()
    {
        await OpenAsync();
        await Builder.Control("Style").SelectOptionAsync("blueprint");
        await Builder.Control("Accent color").FillAsync("#ff8800");
        await Builder.Control("Title size (px)").FillAsync("76");
        await Builder.Control("Logo position").SelectOptionAsync("BottomRight");
        await Builder.Control("Show tags").UncheckAsync();
        await Builder.Control("Title").FillAsync("Round trip 🚀");
        await Builder.Control("Template name (optional)").FillAsync("launch");
        await Builder.Mapping.SelectOptionAsync("collection");
        await Builder.Control("Font").SelectOptionAsync("noto-sans-sc");
        await Assertions.Expect(Builder.Output("mapping")).ToContainTextAsync("MapSocialCards<Post>");

        var hash = await HashNowAsync();
        var settings = await Builder.SettingsJsonAsync();
        var outputs = new Dictionary<string, string>();
        foreach (var key in new[] { "razor", "css", "fontFace", "program", "mapping", "meta", "yaml" }) outputs[key] = await Builder.OutputTextAsync(key);

        await Page.GotoAsync("about:blank");
        await Page.GotoAsync(Site.BuilderUrl + hash);
        await Builder.Frame.WaitForAsync();
        Assert.Equal(settings, await Builder.SettingsJsonAsync());
        Assert.Equal(hash, await HashNowAsync());
        foreach (var (key, text) in outputs) Assert.Equal(text, await Builder.OutputTextAsync(key));
        await Page.EvaluateAsync("() => window.socialCardBuilder.openSections()");
        await Assertions.Expect(Builder.Control("Style")).ToHaveValueAsync("blueprint");
        await Assertions.Expect(Builder.Mapping).ToHaveValueAsync("collection");
        await Assertions.Expect(Builder.Control("Show tags")).Not.ToBeCheckedAsync();
        await Assertions.Expect(Builder.Control("Template name (optional)")).ToHaveValueAsync("launch");
        await WaitVarAsync("--card-accent", "#ff8800");
    }

    [Fact]
    public async Task Changing_the_hash_in_place_updates_the_builder()
    {
        await OpenAsync();
        await Page.EvaluateAsync("h => { location.hash = h; }", BuilderPage.EncodeHash(new { style = "bevel" }));
        await Assertions.Expect(Builder.Control("Style")).ToHaveValueAsync("bevel");
    }

    public static IEnumerable<TheoryDataRow<string>> HashFixtures =>
        Directory.EnumerateFiles(Path.Combine(DocsSiteFixture.RepoRoot, "tests", "Bevel.Docs.UiTests", "Fixtures"), "hash-v1-*.txt")
            .Order(StringComparer.Ordinal).Select(f => new TheoryDataRow<string>(Path.GetFileNameWithoutExtension(f)));

    /// <summary>v=1 links must keep decoding to the same settings forever. The fixtures were produced by the encoder when they were committed.</summary>
    [Theory]
    [MemberData(nameof(HashFixtures))]
    public async Task V1_hash_fixtures_decode_to_the_expected_settings_forever(string name)
    {
        var dir = Path.Combine(DocsSiteFixture.RepoRoot, "tests", "Bevel.Docs.UiTests", "Fixtures");
        var hash = (await File.ReadAllTextAsync(Path.Combine(dir, name + ".txt"), TestContext.Current.CancellationToken)).Trim();
        var expected = JsonNode.Parse(await File.ReadAllTextAsync(Path.Combine(dir, name + ".expected.json"), TestContext.Current.CancellationToken))!;
        Assert.StartsWith("#v=1&s=", hash);

        await OpenAsync(hash, openSections: false);
        var live = JsonNode.Parse(await Builder.SettingsJsonAsync())!.AsObject();
        live.Remove("bgName");
        Assert.True(JsonNode.DeepEquals(expected, live), $"{name}: decoded settings changed.\nexpected: {expected.ToJsonString()}\nactual:   {live.ToJsonString()}");

        // The pure decoder agrees, with and without the leading '#'.
        var decoded = JsonNode.Parse(await Page.EvaluateAsync<string>("h => JSON.stringify(window.socialCardBuilder.decodeHash(h))", hash))!.AsObject();
        decoded.Remove("bgName");
        Assert.True(JsonNode.DeepEquals(expected, decoded));
        var decoded2 = JsonNode.Parse(await Page.EvaluateAsync<string>("h => JSON.stringify(window.socialCardBuilder.decodeHash(h))", hash[1..]))!.AsObject();
        decoded2.Remove("bgName");
        Assert.True(JsonNode.DeepEquals(expected, decoded2));
    }

    [Fact]
    public async Task Unknown_keys_are_ignored_and_bad_values_fall_back_per_field()
    {
        await OpenAsync(BuilderPage.EncodeHash(new
        {
            style = "mesh", futureKey = new { a = 1 }, vars = new Dictionary<string, string> { ["--card-accent"] = "red; } body { x: y", ["--card-text"] = "#abcdef", ["--nope"] = "#fff" },
            layout = new { titleMaxLines = 99, showTags = false }, font = "nonexistent", template = "Bad Name", bgName = "evil.png",
        }), openSections: false);
        var s = JsonNode.Parse(await Builder.SettingsJsonAsync())!;
        Assert.Equal("mesh", (string?)s["style"]);
        Assert.Equal("#abcdef", (string?)s["vars"]!["--card-text"]);
        Assert.Null(s["vars"]!["--card-accent"]);
        Assert.Null(s["vars"]!["--nope"]);
        Assert.Equal(3, (int?)s["layout"]!["titleMaxLines"]);
        Assert.False((bool?)s["layout"]!["showTags"]);
        Assert.Equal("", (string?)s["font"]);
        Assert.Equal("", (string?)s["template"]);
        Assert.Equal("", (string?)s["bgName"]); // never from the hash
    }

    [Theory]
    [InlineData("#v=1&s=%%%not-base64")]
    [InlineData("#v=1&s=bm90IGpzb24")] // "not json"
    [InlineData("#v=2&s=e30")]
    [InlineData("#v=1")]
    [InlineData("#garbage")]
    [InlineData("#v=1&s=W10")] // []
    public async Task Malformed_hash_falls_back_to_the_defaults_without_errors(string hash)
    {
        var errors = new List<string>();
        Page.PageError += (_, e) => errors.Add(e);
        await OpenAsync(hash, openSections: false);
        var settings = JsonNode.Parse(await Builder.SettingsJsonAsync())!;
        Assert.Equal("minimal-light", (string?)settings["style"]);
        Assert.Empty(settings["vars"]!.AsObject());
        await Assertions.Expect(Builder.App).ToBeVisibleAsync();
        Assert.Empty(errors);
    }

    // ---- uploaded background stays local

    [Fact]
    public async Task Uploaded_background_never_leaves_the_browser_and_is_not_in_the_hash()
    {
        const string fileName = "my-secret-background.png";
        var png = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR4nGP4z8DwHwAFAAH/q842iQAAAABJRU5ErkJggg==");
        var origin = new Uri(Site.BaseUrl).GetLeftPart(UriPartial.Authority);
        var seen = new List<string>();
        var blocked = new List<string>();
        await Page.RouteAsync("**/*", async route =>
        {
            var url = route.Request.Url;
            if (url.StartsWith("https://www.googletagmanager.com/", StringComparison.Ordinal))
            {
                await route.FulfillAsync(new() { Status = 200, ContentType = "application/javascript", Body = "" });
                return;
            }
            seen.Add(url);
            if (!url.StartsWith(origin, StringComparison.Ordinal) || url.Contains("my-secret", StringComparison.OrdinalIgnoreCase) || url.Contains("secret-background", StringComparison.OrdinalIgnoreCase))
            {
                blocked.Add(url);
                await route.AbortAsync();
            }
            else await route.ContinueAsync();
        });
        Page.Request += (_, r) => seen.Add(r.Url);
        Page.WebSocket += (_, w) => blocked.Add("websocket " + w.Url);

        await OpenAsync();
        await Builder.Control("Custom background image").SetInputFilesAsync(new FilePayload { Name = fileName, MimeType = "image/png", Buffer = png });
        await WaitPreviewAsync("d => /blob:/.test(d.querySelector('style').textContent)");
        await Assertions.Expect(Page.GetByRole(AriaRole.Button, new() { Name = "Remove background" })).ToBeVisibleAsync();
        await Assertions.Expect(Builder.Output("program")).ToContainTextAsync("o.Background = \"cards/" + fileName + "\";");
        await Assertions.Expect(Page.Locator(".scb__contrast[data-contrast=title]")).ToHaveAttributeAsync("data-ratio", new Regex(@"^\d"));
        await Page.WaitForTimeoutAsync(300);

        Assert.Empty(blocked);
        Assert.DoesNotContain(seen, u => u.Contains("secret", StringComparison.OrdinalIgnoreCase));
        Assert.All(seen, u => Assert.True(u.StartsWith(origin, StringComparison.Ordinal) || u.StartsWith("https://www.googletagmanager.com/", StringComparison.Ordinal) || u.StartsWith("blob:", StringComparison.Ordinal) || u.StartsWith("data:", StringComparison.Ordinal), "unexpected request: " + u));

        var hash = await HashNowAsync();
        Assert.DoesNotContain("secret", hash);
        Assert.DoesNotContain("secret", BuilderPage.DecodeHashJson(hash));
        Assert.Equal("blob", new Uri(await Page.EvaluateAsync<string>("() => document.querySelector('iframe[title=\"Social card preview\"]').srcdoc.match(/url\\(\"(blob:[^\"]+)\"\\)/)[1]")).Scheme);

        await Page.GetByRole(AriaRole.Button, new() { Name = "Remove background" }).ClickAsync();
        await Assertions.Expect(Builder.Output("program")).Not.ToContainTextAsync("o.Background");
    }

    [Fact]
    public async Task Open_in_builder_links_on_the_design_page_open_the_right_preset()
    {
        await Page.GotoAsync(Site.BaseUrl + "/extensions/bevel-socialcards/design/");
        var hrefs = await Page.Locator("a[href*='builder/#v=1']").EvaluateAllAsync<string[]>("els => els.map(e => e.href)");
        Assert.True(hrefs.Length >= BuilderConfigs.Styles.Length, $"expected a link per style, found {hrefs.Length}");
        var styles = new HashSet<string>();
        foreach (var href in hrefs)
        {
            var hash = href[href.IndexOf('#')..];
            var expected = (string?)JsonNode.Parse(BuilderPage.DecodeHashJson(hash))!["style"];
            await Page.GotoAsync("about:blank");
            await Page.GotoAsync(href);
            await Builder_FrameAsync();
            var settings = JsonNode.Parse(await new BuilderPage(Page, Site.BuilderUrl).SettingsJsonAsync())!;
            Assert.Equal(expected, (string?)settings["style"]);
            Assert.Equal(expected, await Page.GetByLabel("Style", new() { Exact = true }).InputValueAsync());
            styles.Add(expected!);
        }

        Assert.Equal(BuilderConfigs.Styles.Order().ToArray(), styles.Order().ToArray());
    }

    private Task Builder_FrameAsync() => new BuilderPage(Page, Site.BuilderUrl).Frame.WaitForAsync();
}

/// <summary>Theme-dependent builder tests (colours, contrast, focus, safe-area overlay, theme toggle) plus a small functional smoke. Run in both light and dark.</summary>
public abstract class BuilderControlsThemeBase(DocsSiteFixture site) : BuilderUiTest(site)
{
    [Fact]
    public async Task Style_select_changes_the_preview_hash_and_outputs()
    {
        await OpenAsync();
        var before = await HashNowAsync();
        await Builder.Control("Style").SelectOptionAsync("gradient");
        await WaitPreviewAsync("d => /gradient/.test(getComputedStyle(d.querySelector('.social-card')).backgroundImage)");
        Assert.NotEqual(before, await HashNowAsync());
        await Assertions.Expect(Builder.Output("program")).ToContainTextAsync("SocialCardStyles.Gradient");
        await Assertions.Expect(Builder.Output("css")).ToContainTextAsync("style \"gradient\"");
    }

    // ---- contrast readout

    /// <summary>Waits until the badge's full sentence (aria-label when the visible text is short, else its text) matches.</summary>
    private Task ContrastAsync(string kind, string pattern) =>
        Page.WaitForFunctionAsync("([k, re]) => { const e = document.querySelector(`.scb__contrast[data-contrast=${k}]`); return !!e && new RegExp(re).test(e.getAttribute('aria-label') || e.textContent); }",
            new object[] { kind, pattern });

    [Fact]
    public async Task Contrast_readout_shows_the_known_ratios_for_the_default_colors()
    {
        await OpenAsync();
        var title = Page.Locator(".scb__contrast[data-contrast=title]");
        var muted = Page.Locator(".scb__contrast[data-contrast=muted]");
        // The visible badge text may be short; the accessible name carries the full sentence.
        await ContrastAsync("title", @"17\.9:1.*passes");
        await ContrastAsync("muted", @"7\.6:1.*passes");
        await Assertions.Expect(title).ToHaveAttributeAsync("data-ratio", new Regex(@"^17\.8\d$|^17\.9\d$"));
        await Assertions.Expect(title).ToHaveAttributeAsync("data-pass", "true");
    }

    [Fact]
    public async Task Contrast_readout_says_fails_in_words_for_a_low_contrast_pair()
    {
        await OpenAsync();
        await Builder.Control("Title and text color").FillAsync("#eeeeee");
        var title = Page.Locator(".scb__contrast[data-contrast=title]");
        await ContrastAsync("title", @"1\.2:1.*fails"); // #eeeeee on white: failure is in words, not color alone
        await Assertions.Expect(title).ToHaveAttributeAsync("data-pass", "false");
        await Builder.Control("Title and text color").FillAsync("#767676");
        await ContrastAsync("title", @"4\.5:1.*passes");
    }

    [Fact]
    public async Task Contrast_readout_samples_the_image_for_image_backed_styles()
    {
        await OpenAsync();
        await Builder.Control("Style").SelectOptionAsync("mesh");
        var title = Page.Locator(".scb__contrast[data-contrast=title]");
        await Assertions.Expect(title).ToHaveAttributeAsync("title", new Regex("Worst 1% of pixels"));
        var ratio = double.Parse(await title.GetAttributeAsync("data-ratio") ?? "0", System.Globalization.CultureInfo.InvariantCulture);
        Assert.InRange(ratio, 1.0, 21.0);
        await ContrastAsync("title", Regex.Escape(ratio.ToString("F1", System.Globalization.CultureInfo.InvariantCulture)) + ":1");
    }

    [Fact]
    public async Task Safe_area_toggle_shows_and_hides_the_overlay()
    {
        await OpenAsync();
        var overlay = Page.Locator("img.scb__overlay");
        await Assertions.Expect(overlay).ToBeHiddenAsync();
        await Builder.Control("Show safe areas").CheckAsync();
        await Assertions.Expect(overlay).ToBeVisibleAsync();
        Assert.True(await overlay.EvaluateAsync<bool>("i => i.complete && i.naturalWidth > 0"));
        await Builder.Control("Show safe areas").UncheckAsync();
        await Assertions.Expect(overlay).ToBeHiddenAsync();
    }

    // ---- keyboard

    [Fact]
    public async Task Tab_order_runs_through_the_strip_then_settings_then_the_output_tabs_with_visible_focus()
    {
        await OpenAsync(openSections: false);
        await Builder.Control("Show safe areas").FocusAsync();
        var seen = new List<string>();
        var notVisible = new List<string>();
        for (var i = 0; i < 40; i++)
        {
            var info = await Page.EvaluateAsync<string[]>(
                """
                () => {
                  const e = document.activeElement, cs = getComputedStyle(e);
                  const outline = cs.outlineStyle !== 'none' && parseFloat(cs.outlineWidth) > 0;
                  const shadow = cs.boxShadow !== 'none';
                  const name = e.getAttribute('data-preset') ? 'preset:' + e.getAttribute('data-preset') : e.hasAttribute('data-share') ? 'share'
                    : e.getAttribute('role') === 'tab' ? 'tab:' + e.textContent : e.tagName === 'SUMMARY' ? 'summary:' + e.textContent
                    : e.tagName === 'BUTTON' ? 'button:' + e.textContent.trim() : e.tagName.toLowerCase() + ':' + (e.labels && e.labels[0] ? e.labels[0].textContent.trim() : e.id);
                  return [name, (outline || shadow) ? 'ok' : 'none'];
                }
                """);
            seen.Add(info[0]);
            if (info[1] == "none") notVisible.Add(info[0]);
            if (info[0] == "tab:Razor") break;
            await Page.Keyboard.PressAsync("Tab");
        }

        var order = seen.ToList();
        int At(string n) => order.IndexOf(n);
        Assert.Contains("tab:Razor", order);
        Assert.True(At("input:Show safe areas") < At("preset:long-title"), string.Join(" > ", order));
        Assert.True(At("preset:long-title") < At("preset:arabic") && At("preset:arabic") < At("preset:japanese") && At("preset:japanese") < At("preset:emoji"));
        // Reset all and Copy share link live in the strip or the settings action bar, always before the sections.
        Assert.True(At("input:Show safe areas") < At("button:Reset all") && At("button:Reset all") < At("summary:Style and background"), string.Join(" > ", order));
        Assert.True(At("input:Show safe areas") < At("share") && At("share") < At("summary:Style and background"), string.Join(" > ", order));
        Assert.True(At("summary:Style and background") < At("select:Style"), string.Join(" > ", order));
        Assert.True(At("select:Style") < At("summary:Font") && At("summary:Font") < At("summary:Colors") && At("summary:Colors") < At("summary:Type"));
        Assert.True(At("summary:Template and mapping") < At("tab:Razor"), string.Join(" > ", order));
        Assert.Empty(notVisible);
    }

    [Fact]
    public async Task Collapsed_sections_are_skipped_and_opening_one_with_the_keyboard_reaches_its_controls()
    {
        await OpenAsync(openSections: false);
        await Assertions.Expect(Builder.Control("Title and text color")).ToBeHiddenAsync();
        await Page.Locator("summary", new() { HasTextString = "Colors" }).FocusAsync();
        await Page.Keyboard.PressAsync("Enter");
        await Assertions.Expect(Builder.Control("Title and text color")).ToBeVisibleAsync();
        await Page.Keyboard.PressAsync("Tab");
        Assert.Equal("Title and text color (color picker)", await Page.EvaluateAsync<string>("() => document.activeElement.getAttribute('aria-label')"));
        await Page.Keyboard.PressAsync("Tab");
        Assert.Equal("Title and text color", await Page.EvaluateAsync<string>("() => document.activeElement.labels[0].textContent"));
    }

    [Fact]
    public async Task Arrow_keys_move_between_output_tabs_with_roving_tabindex()
    {
        await OpenAsync(openSections: false);
        var razor = Page.GetByRole(AriaRole.Tab, new() { Name = "Razor", Exact = true });
        await razor.FocusAsync();
        await Page.Keyboard.PressAsync("ArrowRight");
        await Assertions.Expect(Page.GetByRole(AriaRole.Tab, new() { Name = "CSS", Exact = true })).ToBeFocusedAsync();
        await Assertions.Expect(Page.GetByRole(AriaRole.Tab, new() { Name = "CSS", Exact = true })).ToHaveAttributeAsync("aria-selected", "true");
        await Assertions.Expect(Page.Locator("[data-out=css]")).ToBeVisibleAsync();
        await Assertions.Expect(Page.Locator("[data-out=razor]")).ToBeHiddenAsync();
        await Assertions.Expect(razor).ToHaveAttributeAsync("tabindex", "-1");
        await Page.Keyboard.PressAsync("End");
        await Assertions.Expect(Page.GetByRole(AriaRole.Tab, new() { Name = "Front matter", Exact = true })).ToBeFocusedAsync();
        await Page.Keyboard.PressAsync("ArrowRight"); // wraps
        await Assertions.Expect(razor).ToBeFocusedAsync();
        await Page.Keyboard.PressAsync("ArrowLeft"); // wraps back
        await Assertions.Expect(Page.GetByRole(AriaRole.Tab, new() { Name = "Front matter", Exact = true })).ToBeFocusedAsync();
        await Page.Keyboard.PressAsync("Home");
        await Assertions.Expect(razor).ToBeFocusedAsync();
        // A tab's panel is labelled by the tab.
        var panelLabel = await Page.EvaluateAsync<string>("() => { const p = document.querySelector('[data-out=razor]'); return document.getElementById(p.getAttribute('aria-labelledby')).textContent; }");
        Assert.Equal("Razor", panelLabel);
    }

    [Fact]
    public async Task Selects_checkboxes_and_buttons_work_by_keyboard_alone()
    {
        await OpenAsync();
        await Builder.Control("Style").FocusAsync();
        await Page.Keyboard.TypeAsync("g"); // type-ahead picks "gradient" without opening the popup
        await Assertions.Expect(Builder.Control("Style")).ToHaveValueAsync("gradient");
        await WaitPreviewAsync("d => true");
        Assert.Contains("\"style\":\"gradient\"", await Builder.SettingsJsonAsync());

        await Builder.Control("Show tags").FocusAsync();
        await Page.Keyboard.PressAsync("Space");
        await Assertions.Expect(Builder.Control("Show tags")).Not.ToBeCheckedAsync();
        await WaitPreviewAsync("d => !d.querySelector('.social-card__tags')");

        await Page.Locator("[data-preset=japanese]").FocusAsync();
        await Page.Keyboard.PressAsync("Enter");
        await Assertions.Expect(Builder.Control("Font")).ToHaveValueAsync("noto-sans-jp");

        await Page.GetByRole(AriaRole.Button, new() { Name = "Reset all" }).FocusAsync();
        await Page.Keyboard.PressAsync("Space");
        await Assertions.Expect(Builder.Control("Style")).ToHaveValueAsync("minimal-light");
    }

    [Fact]
    public async Task Header_tab_order_walks_search_rss_sponsor_and_theme_toggle()
    {
        await OpenAsync(openSections: false);
        var search = Page.Locator("header .search-trigger[data-search]");
        var rss = Page.GetByRole(AriaRole.Link, new() { Name = "Blog RSS feed" }).First;
        var sponsor = Page.GetByRole(AriaRole.Link, new() { Name = "Sponsor Bevel on GitHub" }).First;
        var theme = Page.Locator("header .theme-toggle");
        await Assertions.Expect(rss).ToHaveAttributeAsync("href", new Regex("/blog/rss\\.xml$"));
        await Assertions.Expect(sponsor).ToHaveAttributeAsync("href", "https://github.com/sponsors/khalidabuhakmeh");
        await search.FocusAsync();
        await Page.Keyboard.PressAsync("Tab");
        await Assertions.Expect(rss).ToBeFocusedAsync();
        await Page.Keyboard.PressAsync("Tab");
        await Assertions.Expect(sponsor).ToBeFocusedAsync();
        await Page.Keyboard.PressAsync("Tab");
        await Assertions.Expect(theme).ToBeFocusedAsync();
    }

    // ---- themes

    [Fact]
    public async Task Theme_toggle_flips_the_chrome_colors_and_the_builder_keeps_working()
    {
        await OpenAsync(openSections: false);
        var (bg1, fg1) = await ChromeColorsAsync();
        await Page.Locator("header .theme-toggle").ClickAsync();
        var theme1 = await Page.EvaluateAsync<string>("() => document.documentElement.getAttribute('data-theme')");
        var (bg2, fg2) = await ChromeColorsAsync();
        Assert.NotEqual(bg1, bg2);
        Assert.NotEqual(fg1, fg2);
        Assert.Contains(theme1, new[] { "dark", "light" });
        await Builder.Control("Style").SelectOptionAsync("mesh");
        await WaitPreviewAsync("d => true");
        await Assertions.Expect(Builder.Output("program")).ToContainTextAsync("SocialCardStyles.Mesh");
        // Chrome text contrast against the page background stays readable in both themes.
        Assert.True(await ContrastOfChromeAsync() >= 4.5);
        await Page.Locator("header .theme-toggle").ClickAsync();
        Assert.True(await ContrastOfChromeAsync() >= 4.5);
    }

    private async Task<(string Bg, string Fg)> ChromeColorsAsync()
    {
        var r = await Page.EvaluateAsync<string[]>("() => { const c = getComputedStyle(document.querySelector('.scb__out-note')); return [getComputedStyle(document.body).backgroundColor, c.color]; }");
        return (r[0], r[1]);
    }

    private async Task<double> ContrastOfChromeAsync() => await Page.EvaluateAsync<double>(
        """
        async () => {
          const core = await import(new URL('js/social-card-builder-core.js', location.origin + document.querySelector('[data-base]').dataset.base.replace(/\/?$/, '/')).href);
          const bg = core.parseColor(getComputedStyle(document.body).backgroundColor), fg = core.parseColor(getComputedStyle(document.querySelector('.scb__out-note')).color);
          return core.contrastRatio(fg.slice(0, 3), bg.slice(0, 3));
        }
        """);
}

public sealed class BuilderControlsLight(DocsSiteFixture site) : BuilderControlsBase(site);

public sealed class BuilderControlsThemeLight(DocsSiteFixture site) : BuilderControlsThemeBase(site);

public sealed class BuilderControlsThemeDark(DocsSiteFixture site) : BuilderControlsThemeBase(site)
{
    public override ColorScheme Scheme => ColorScheme.Dark;
}

public abstract class BuilderFullPageA11yBase(DocsSiteFixture site) : BuilderUiTest(site)
{
    [Fact]
    public async Task Whole_page_has_no_serious_a11y_violations()
    {
        await OpenAsync();
        await AssertNoSeriousA11yViolationsAsync(fullPage: true);
    }

    [Fact]
    public async Task Whole_page_has_no_serious_a11y_violations_with_the_open_state_changed()
    {
        await OpenAsync(BuilderPage.EncodeHash(new { style = "mesh", data = new { dir = "rtl" } }));
        await Builder.Control("Title and text color").FillAsync("#eeeeee"); // the failing-contrast readout state
        await Builder.Control("Show safe areas").CheckAsync();
        await AssertNoSeriousA11yViolationsAsync(fullPage: true);
    }
}

public sealed class BuilderFullPageA11yLight(DocsSiteFixture site) : BuilderFullPageA11yBase(site);

public sealed class BuilderFullPageA11yDark(DocsSiteFixture site) : BuilderFullPageA11yBase(site)
{
    public override ColorScheme Scheme => ColorScheme.Dark;
}

/// <summary>The no-JS fallback (JavaScript disabled in the browser context): copyable code blocks, preview image, the plain-CSS note.</summary>
public sealed class BuilderNoJsContent(DocsSiteFixture site) : UiTest(site)
{
    public override bool JavaScript => false;

    [Fact]
    public async Task Fallback_shows_the_default_files_as_code_blocks_and_the_preview_image()
    {
        await Page.GotoAsync(Site.BuilderUrl);
        var fallback = Page.Locator("[data-scb-fallback]");
        await Assertions.Expect(fallback).ToBeVisibleAsync();
        await Assertions.Expect(fallback.Locator("img[alt^='The default social card']")).ToBeVisibleAsync();
        foreach (var title in new[] { "Components/SocialCard.razor", "wwwroot/cards/social-card.css", "wwwroot/cards/fonts.css", "Program.cs", "Content/post.md" })
            await Assertions.Expect(fallback.Locator(".code-block__title", new() { HasTextString = title })).ToBeVisibleAsync();
        await Assertions.Expect(fallback.Locator("code.language-razor")).ToContainTextAsync("@inherits SocialCardComponent");
        await Assertions.Expect(fallback.Locator("code.language-csharp")).ToContainTextAsync("o.UseTemplate<SocialCard>()");
        await Assertions.Expect(fallback.Locator("code.language-yaml")).ToContainTextAsync("card:");
        await Assertions.Expect(Page.GetByText(".razor.css", new() { Exact = false }).First).ToBeAttachedAsync();
        await Assertions.Expect(Page.Locator("iframe[title='Social card preview']")).ToHaveCountAsync(0);
    }
}
