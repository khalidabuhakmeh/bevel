using Microsoft.Playwright;

namespace Bevel.Docs.UiTests;

public abstract class HomeHeroA11yBase(DocsSiteFixture site) : UiTest(site)
{
    [Fact]
    public async Task Loads_without_errors_and_has_no_serious_a11y_violations()
    {
        var errors = new List<string>();
        Page.PageError += (_, e) => errors.Add("pageerror: " + e);
        Page.Console += (_, m) =>
        {
            if (m.Type == "error") errors.Add("console: " + m.Text);
        };
        Page.RequestFailed += (_, r) => errors.Add("requestfailed: " + r.Url);

        await Page.GotoAsync(Site.BaseUrl + "/");
        await Assertions.Expect(Page.Locator("[data-hero-workbench]")).ToBeVisibleAsync();
        await Assertions.Expect(Page.Locator("#hh-panel-razor")).ToBeVisibleAsync();
        await Assertions.Expect(Page.Locator("#hh-panel-preview")).ToBeVisibleAsync();
        Assert.Empty(errors);
        await AssertNoSeriousA11yViolationsAsync(fullPage: true);
    }
}

public sealed class HomeHeroLightTests(DocsSiteFixture site) : HomeHeroA11yBase(site);

public sealed class HomeHeroDarkTests(DocsSiteFixture site) : HomeHeroA11yBase(site)
{
    public override ColorScheme Scheme => ColorScheme.Dark;
}

public sealed class HomeHeroInteractionAndResponsiveTests(DocsSiteFixture site) : UiTest(site)
{
    [Fact]
    public async Task Source_tabs_and_output_toggle_switch_panels_via_click_and_keyboard()
    {
        await Page.GotoAsync(Site.BaseUrl + "/");

        var razorTab = Page.Locator("#hh-tab-razor");
        var mdTab = Page.Locator("#hh-tab-md");
        var csTab = Page.Locator("#hh-tab-cs");
        await mdTab.ClickAsync();
        await Assertions.Expect(mdTab).ToHaveAttributeAsync("aria-selected", "true");
        await Assertions.Expect(razorTab).ToHaveAttributeAsync("aria-selected", "false");
        await Assertions.Expect(Page.Locator("#hh-panel-md")).ToBeVisibleAsync();
        await Assertions.Expect(Page.Locator("#hh-panel-razor")).ToBeHiddenAsync();

        await mdTab.PressAsync("ArrowRight");
        await Assertions.Expect(csTab).ToHaveAttributeAsync("aria-selected", "true");
        await Assertions.Expect(Page.Locator("#hh-panel-cs")).ToBeVisibleAsync();
        await Assertions.Expect(Page.Locator("#hh-panel-md")).ToBeHiddenAsync();

        await csTab.PressAsync("ArrowRight");
        await Assertions.Expect(razorTab).ToHaveAttributeAsync("aria-selected", "true");
        await Assertions.Expect(Page.Locator("#hh-panel-razor")).ToBeVisibleAsync();

        var previewBtn = Page.Locator("#hh-out-preview");
        var htmlBtn = Page.Locator("#hh-out-html");
        await htmlBtn.ClickAsync();
        await Assertions.Expect(htmlBtn).ToHaveAttributeAsync("aria-selected", "true");
        await Assertions.Expect(Page.Locator("#hh-panel-html")).ToBeVisibleAsync();
        await Assertions.Expect(Page.Locator("#hh-panel-preview")).ToBeHiddenAsync();

        await previewBtn.ClickAsync();
        await Assertions.Expect(previewBtn).ToHaveAttributeAsync("aria-selected", "true");
        await Assertions.Expect(Page.Locator("#hh-panel-preview")).ToBeVisibleAsync();
        await Assertions.Expect(Page.Locator("#hh-panel-html")).ToBeHiddenAsync();
    }

    [Theory]
    [InlineData(1440, 900)]
    [InlineData(1220, 900)]
    [InlineData(900, 960)]
    [InlineData(390, 844)]
    public async Task Hero_fits_without_horizontal_overflow_and_stays_compact_on_mobile(int width, int height)
    {
        await Page.SetViewportSizeAsync(width, height);
        await Page.GotoAsync(Site.BaseUrl + "/");
        await Page.EvaluateAsync("() => document.fonts.ready");

        var metrics = await Page.EvaluateAsync<HeroMetrics>("""
            () => {
                const hero = document.querySelector('.home-hero');
                const tabs = document.querySelector('.hh__tabs');
                const code = document.querySelector('#hh-panel-razor');
                const docOverflow = document.documentElement.scrollWidth - window.innerWidth;
                const tabsOverflow = tabs ? tabs.scrollWidth - tabs.clientWidth : 0;
                const codeOverflow = code ? code.scrollWidth - code.clientWidth : 0;
                const heroBottom = hero ? Math.ceil(hero.getBoundingClientRect().bottom) : 0;
                return { docOverflow, tabsOverflow, codeOverflow, heroBottom };
            }
            """);

        Assert.True(metrics.DocOverflow <= 1, $"Document overflow at {width}px: {metrics.DocOverflow}px");
        Assert.True(metrics.TabsOverflow <= 1, $"Tabs overflow at {width}px: {metrics.TabsOverflow}px");
        Assert.True(metrics.CodeOverflow <= 1, $"Code overflow at {width}px: {metrics.CodeOverflow}px");
        if (width == 390)
        {
            Assert.True(metrics.HeroBottom <= 1180, $"Mobile hero too tall: {metrics.HeroBottom}px (limit 1180px)");
        }
    }

    private sealed class HeroMetrics
    {
        public int DocOverflow { get; set; }
        public int TabsOverflow { get; set; }
        public int CodeOverflow { get; set; }
        public int HeroBottom { get; set; }
    }
}
