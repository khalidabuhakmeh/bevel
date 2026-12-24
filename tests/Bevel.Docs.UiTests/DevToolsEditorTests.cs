using Microsoft.Playwright;

namespace Bevel.Docs.UiTests;

/// <summary>
///     End-to-end Playwright verification of <c>Bevel.Editor</c> running against the live Development docs site:
///     toggling Edit mode, clicking nested <c>&lt;Editable&gt;</c> regions, opening the docked drawer, and persisting
///     Edit mode across reloads with zero console or page errors.
/// </summary>
[Collection(DevServerCollection.Name)]
[Trait("Category", "UI")]
public sealed class DevToolsEditorTests(DevServerFixture dev) : Microsoft.Playwright.Xunit.v3.PageTest
{
    public override async ValueTask InitializeAsync()
    {
        BrowserAvailability.EnsureOrSkip();
        await base.InitializeAsync();
    }

    public override BrowserNewContextOptions ContextOptions() => new()
    {
        ColorScheme = ColorScheme.Light,
        ViewportSize = new() { Width = 1400, Height = 900 },
        DeviceScaleFactor = string.IsNullOrEmpty(Environment.GetEnvironmentVariable("BEVEL_EDITOR_SHOTS")) ? 1 : 2
    };

    [Fact]
    public async Task Edit_mode_highlights_regions_opens_drawer_on_click_and_persists_across_reload()
    {
        var errors = new List<string>();
        Page.PageError += (_, e) => errors.Add("pageerror: " + e);
        Page.Console += (_, m) => { if (m.Type == "error") errors.Add("console: " + m.Text); };
        Page.RequestFailed += (_, r) =>
        {
            if (r.Url.EndsWith("/_bevel/live", StringComparison.OrdinalIgnoreCase) && r.Failure == "net::ERR_ABORTED") return;
            errors.Add("requestfailed: " + r.Url);
        };

        await Page.GotoAsync(dev.BaseUrl + "/");
        var editor = Page.Locator("bevel-editor");
        var devtools = Page.Locator("bevel-devtools");
        await Assertions.Expect(editor).ToHaveCountAsync(1);
        await Page.WaitForTimeoutAsync(800); // let dev bar panels & Edit action render
        await Assertions.Expect(editor).ToHaveAttributeAsync("data-pagefind-ignore", "");
        await Assertions.Expect(editor).ToHaveAttributeAsync("data-active", "false");
        await Assertions.Expect(editor).ToHaveAttributeAsync("data-drawer", "closed");
        await Assertions.Expect(devtools).ToHaveAttributeAsync("data-action-mode", "");

        // Home page has nested Testimonials list + individual Testimonial cards
        var regionCount = int.Parse((await editor.GetAttributeAsync("data-regions")) ?? "0");
        Assert.True(regionCount >= 2, $"Expected >= 2 editable regions on home page, found {regionCount}.");

        // Toggle Edit mode via Alt+Shift+E (same action state synced with the Bevel dev bar)
        await Page.Keyboard.PressAsync("Alt+Shift+E");
        await Assertions.Expect(editor).ToHaveAttributeAsync("data-active", "true");
        // No second persistent top bar in Edit mode; the bottom dock morphs in-place to show shortcuts
        await Assertions.Expect(editor).ToHaveAttributeAsync("data-toast", "hidden");
        await Assertions.Expect(devtools).ToHaveAttributeAsync("data-action-mode", "editor.toggle");

        var shotsDir = Environment.GetEnvironmentVariable("BEVEL_EDITOR_SHOTS");
        if (!string.IsNullOrEmpty(shotsDir)) Directory.CreateDirectory(shotsDir);

        // Scroll to testimonials, hover second card, capture pick-mode screenshot if requested
        var secondCard = Page.Locator("figure.testimonial").Nth(1);
        await secondCard.ScrollIntoViewIfNeededAsync();
        await secondCard.HoverAsync();
        await Page.WaitForTimeoutAsync(250);
        if (!string.IsNullOrEmpty(shotsDir))
        {
            await Page.ScreenshotAsync(new() { Path = Path.Combine(shotsDir, "01-pick-mode-testimonials.png") });
            await Page.EmulateMediaAsync(new() { ColorScheme = ColorScheme.Dark });
            await Page.EvaluateAsync("() => { document.documentElement.dataset.theme = 'dark'; }");
            await Page.WaitForTimeoutAsync(200);
            await Page.ScreenshotAsync(new() { Path = Path.Combine(shotsDir, "01-pick-mode-testimonials-dark.png") });
            await Page.EmulateMediaAsync(new() { ColorScheme = ColorScheme.Light });
            await Page.EvaluateAsync("() => { document.documentElement.dataset.theme = 'light'; }");
            await Page.WaitForTimeoutAsync(150);
        }

        // Click a testimonial card on the page -> opens the docked drawer and loads testimonials.yml
        await secondCard.ClickAsync();
        await Assertions.Expect(editor).ToHaveAttributeAsync("data-drawer", "open");
        await Assertions.Expect(editor).ToHaveAttributeAsync("data-file-state", "ready");
        await Page.WaitForTimeoutAsync(250);
        if (!string.IsNullOrEmpty(shotsDir))
            await Page.ScreenshotAsync(new() { Path = Path.Combine(shotsDir, "02-drawer-yaml-testimonial.png") });

        // First Escape closes drawer while staying in Edit mode
        await Page.Keyboard.PressAsync("Escape");
        await Assertions.Expect(editor).ToHaveAttributeAsync("data-drawer", "closed");
        await Assertions.Expect(editor).ToHaveAttributeAsync("data-active", "true");

        // Reload keeps Edit mode active (sessionStorage)
        await Page.ReloadAsync();
        await Assertions.Expect(editor).ToHaveAttributeAsync("data-active", "true");

        // Second Escape exits Edit mode and restores the normal DevTools dock
        await Page.Keyboard.PressAsync("Escape");
        await Assertions.Expect(editor).ToHaveAttributeAsync("data-active", "false");
        await Assertions.Expect(devtools).ToHaveAttributeAsync("data-action-mode", "");

        // Also check a doc article page (Markdown + SponsorCard)
        await Page.GotoAsync(dev.BaseUrl + "/get-started/local-development/");
        await Assertions.Expect(editor).ToHaveCountAsync(1);
        var docRegions = int.Parse((await editor.GetAttributeAsync("data-regions")) ?? "0");
        Assert.True(docRegions >= 2, $"Expected >= 2 editable regions (DocArticle + SponsorCard), found {docRegions}.");

        await Page.Keyboard.PressAsync("Alt+Shift+E");
        await Assertions.Expect(editor).ToHaveAttributeAsync("data-active", "true");

        // Vim-style j/k jump between edit zones on the page, Enter opens the focused zone in the drawer
        await Page.Keyboard.PressAsync("j");
        var firstFocused = await editor.GetAttributeAsync("data-focused-region");
        Assert.False(string.IsNullOrEmpty(firstFocused));
        await Assertions.Expect(editor).ToHaveAttributeAsync("data-toast", "hidden");
        await Page.Keyboard.PressAsync("j");
        var secondFocused = await editor.GetAttributeAsync("data-focused-region");
        Assert.NotEqual(firstFocused, secondFocused);
        await Assertions.Expect(editor).ToHaveAttributeAsync("data-toast", "hidden");
        await Page.Keyboard.PressAsync("k");
        await Assertions.Expect(editor).ToHaveAttributeAsync("data-focused-region", firstFocused!);
        await Page.Keyboard.PressAsync("Enter");
        await Assertions.Expect(editor).ToHaveAttributeAsync("data-drawer", "open");
        await Assertions.Expect(editor).ToHaveAttributeAsync("data-file-state", "ready");

        // Alt+J jumps to the next edit zone even while the drawer is open
        await Page.Keyboard.PressAsync("Alt+KeyJ");
        await Assertions.Expect(editor).ToHaveAttributeAsync("data-focused-region", secondFocused!);
        await Assertions.Expect(editor).ToHaveAttributeAsync("data-file-state", "ready");

        // Close and click prose to capture Markdown drawer shots if requested
        await Page.Keyboard.PressAsync("Escape");
        await Page.Locator(".prose").First.ClickAsync();
        await Assertions.Expect(editor).ToHaveAttributeAsync("data-drawer", "open");
        await Assertions.Expect(editor).ToHaveAttributeAsync("data-file-state", "ready");
        await Page.WaitForTimeoutAsync(250);
        if (!string.IsNullOrEmpty(shotsDir))
        {
            await Page.ScreenshotAsync(new() { Path = Path.Combine(shotsDir, "03-drawer-markdown-doc.png") });
            await Page.EmulateMediaAsync(new() { ColorScheme = ColorScheme.Dark });
            await Page.EvaluateAsync("() => { document.documentElement.dataset.theme = 'dark'; }");
            await Page.WaitForTimeoutAsync(250);
            await Page.ScreenshotAsync(new() { Path = Path.Combine(shotsDir, "04-drawer-markdown-dark.png") });
        }

        Assert.Empty(errors);
    }
}
