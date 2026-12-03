using Microsoft.Playwright;

namespace Bevel.Docs.UiTests;

public abstract class BuilderSmokeBase(DocsSiteFixture site) : UiTest(site)
{
    [Fact]
    public async Task Loads_without_console_errors_and_has_no_serious_a11y_violations()
    {
        var errors = new List<string>();
        Page.PageError += (_, e) => errors.Add("pageerror: " + e);
        Page.Console += (_, m) => { // Playwright's own injected scripts are blocked in the intentionally script-less sandboxed preview iframe.
            if (m.Type == "error" && !m.Text.StartsWith("Blocked script execution in 'about:")) errors.Add("console: " + m.Text); };
        Page.RequestFailed += (_, r) => errors.Add("requestfailed: " + r.Url);

        var builder = new BuilderPage(Page, Site.BuilderUrl);
        await builder.GotoAsync();
        await Assertions.Expect(builder.App).ToBeVisibleAsync();
        await Assertions.Expect(builder.Fallback).ToBeHiddenAsync();
        await Assertions.Expect(builder.Frame).ToBeVisibleAsync();
        Assert.Empty(errors);
        await AssertNoSeriousA11yViolationsAsync();
    }
}

public sealed class BuilderSmokeLight(DocsSiteFixture site) : BuilderSmokeBase(site);

public sealed class BuilderSmokeDark(DocsSiteFixture site) : BuilderSmokeBase(site)
{
    public override ColorScheme Scheme => ColorScheme.Dark;
}

public sealed class BuilderNoJs(DocsSiteFixture site) : UiTest(site)
{
    public override bool JavaScript => false;

    [Fact]
    public async Task Fallback_is_visible_and_app_hidden()
    {
        await Page.GotoAsync(Site.BuilderUrl);
        await Assertions.Expect(Page.Locator("[data-scb-fallback]")).ToBeVisibleAsync();
        await Assertions.Expect(Page.Locator("[data-scb-app]")).ToBeHiddenAsync();
    }
}

/// <summary>axe needs scripting, so the no-JS state is approximated by blocking only the builder's own scripts.</summary>
public sealed class BuilderNoJsA11y(DocsSiteFixture site) : UiTest(site)
{
    [Fact]
    public async Task Fallback_has_no_serious_a11y_violations()
    {
        await Page.RouteAsync("**/social-card-builder*.js", r => r.AbortAsync());
        await Page.GotoAsync(Site.BuilderUrl);
        await Assertions.Expect(Page.Locator("[data-scb-fallback]")).ToBeVisibleAsync();
        await Assertions.Expect(Page.Locator("[data-scb-app]")).ToBeHiddenAsync();
        await AssertNoSeriousA11yViolationsAsync();
    }
}
