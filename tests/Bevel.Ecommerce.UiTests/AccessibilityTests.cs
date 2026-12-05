using Deque.AxeCore.Commons;
using Deque.AxeCore.Playwright;
using Microsoft.Playwright;

namespace Bevel.Ecommerce.UiTests;

/// <summary>axe-core on representative pages (serious/critical fail), light and dark, with real cart content.</summary>
public sealed class AccessibilityTests(EcommerceSiteFixture site) : ShopTest(site)
{
    public static IEnumerable<TheoryDataRow<string, bool>> Pages() =>
        from p in new[] { "/", "/shop", "/categories/softgels", "/products/vesper-rose-capsules", "/products/cedar-grain-capsules", "/cart", "/checkout", "/checkout/confirmation", "/credits", "/definitely-missing" }
        from dark in new[] { false, true }
        select new TheoryDataRow<string, bool>(p, dark);

    [Theory, MemberData(nameof(Pages))]
    public async Task Page_has_no_serious_or_critical_axe_violations(string path, bool dark)
    {
        await Page.EmulateMediaAsync(new() { ColorScheme = dark ? ColorScheme.Dark : ColorScheme.Light });
        if (path is "/cart" or "/checkout") await SeedLinesAsync((Rose, 2), (Gold, 1), (Cedar, 1));
        if (path is "/cart" or "/checkout" or "/checkout/confirmation") await OpenRenderedAsync(path);
        else await GoAsync(path);
        await AssertNoSeriousA11yViolationsAsync();
    }

    [Fact]
    public async Task Cart_error_and_failed_checkout_states_have_no_serious_violations()
    {
        await SeedLinesAsync((Rose, 1));
        await Page.RouteAsync("**/catalog.json", r => r.AbortAsync());
        await OpenRenderedAsync("/cart");
        await AssertNoSeriousA11yViolationsAsync();
        await Page.UnrouteAsync("**/catalog.json");
        await OpenRenderedAsync("/checkout?fail");
        await Page.Locator("#ack").CheckAsync();
        await Page.Locator("[data-place-order]").ClickAsync();
        await Expect(Page.Locator("[data-checkout-status]")).ToBeVisibleAsync();
        await AssertNoSeriousA11yViolationsAsync();
    }

    [Fact]
    public async Task Cart_is_operable_by_keyboard_and_pages_have_one_h1_and_a_main_landmark()
    {
        await SeedLinesAsync((Rose, 1));
        await OpenRenderedAsync("/cart");
        await Page.Locator("[data-cart-line] .qty__btn").Last.FocusAsync();
        await Page.Keyboard.PressAsync("Enter"); // increase
        await Expect(Qty(Rose)).ToHaveValueAsync("2");
        await Expect(Page.Locator("[data-cart-line] .qty__btn").Last).ToBeFocusedAsync(); // focus restored after re-render
        foreach (var p in new[] { "/", "/shop", "/products/vesper-rose-capsules", "/cart", "/checkout", "/credits" })
        {
            await OpenIfRendered(p);
            Assert.Equal(1, await Page.Locator("main h1, h1").CountAsync());
            Assert.Equal(1, await Page.Locator("main").CountAsync());
            Assert.Equal("en", await Page.Locator("html").GetAttributeAsync("lang"));
        }
    }

    [Fact]
    public async Task Search_trigger_has_no_serious_violations()
    {
        await GoAsync("/");
        var trigger = Page.Locator(".pf-trigger-btn");
        await trigger.WaitForAsync(new() { State = WaitForSelectorState.Visible, Timeout = 30_000 }); // custom element upgraded
        var result = await Page.RunAxe(new AxeRunContext { Include = [new AxeSelector(".pf-trigger-btn")] });
        var bad = result.Violations.Where(v => v.Impact is "serious" or "critical").Select(v => $"[{v.Impact}] {v.Id}: {v.Help}").ToList();
        Assert.True(bad.Count == 0, "search trigger axe violations:\n" + string.Join("\n", bad));
    }

    [Fact]
    public async Task Search_finds_a_product_from_the_real_pagefind_index()
    {
        await GoAsync("/");
        await Page.Locator(".pf-trigger-btn").ClickAsync();
        var input = Page.Locator("pagefind-modal input").First;
        await input.FillAsync("rose");
        var hit = Page.Locator("pagefind-modal a[href*=\"vesper-rose-capsules\"]").First;
        await hit.WaitForAsync(new() { State = WaitForSelectorState.Visible, Timeout = 30_000 });
        Assert.Contains("/shop-demo/products/vesper-rose-capsules", await hit.GetAttributeAsync("href"));
    }

    [Fact]
    public async Task Confirmation_empty_state_still_has_a_level_one_heading()
    {
        await OpenRenderedAsync("/checkout/confirmation");
        Assert.Equal(1, await Page.Locator("h1").CountAsync());
    }

    private async Task OpenIfRendered(string p)
    {
        if (p.StartsWith("/c")) await OpenRenderedAsync(p); else await GoAsync(p);
    }
}
