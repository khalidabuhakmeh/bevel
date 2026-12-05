using Microsoft.Playwright;

namespace Bevel.Ecommerce.UiTests;

/// <summary>Blocked storage, catalog network failures and retries.</summary>
public sealed class ResilienceTests(EcommerceSiteFixture site) : ShopTest(site)
{
    private const string BlockAll = """
        for (const name of ['localStorage', 'sessionStorage'])
          Object.defineProperty(window, name, { get() { throw new DOMException('The operation is insecure.', 'SecurityError'); } });
        """;

    [Fact]
    public async Task Blocked_storage_add_still_works_on_the_page_and_says_why_it_will_not_last()
    {
        await Page.AddInitScriptAsync(BlockAll);
        await GoAsync(Product("vesper-rose-capsules"));
        await Page.Locator("[data-product-page] [data-add-to-cart]").ClickAsync();
        await Expect(Page.Locator("[data-add-status]")).ToContainTextAsync("Added Vesper Rose Capsules");
        await Expect(Page.Locator("[data-add-status]")).ToContainTextAsync("browser is blocking storage");
        Assert.Equal("warn", await Page.Locator("[data-add-status]").GetAttributeAsync("data-kind"));
        await Expect(Badge).ToHaveTextAsync("1");
        AssertNoPageErrors();
    }

    [Fact]
    public async Task Blocked_storage_cart_and_checkout_pages_explain_instead_of_crashing()
    {
        await Page.AddInitScriptAsync(BlockAll);
        await OpenRenderedAsync("/cart");
        await Expect(Page.GetByRole(AriaRole.Heading, new() { Name = "Your cart is empty" })).ToBeVisibleAsync();
        await Expect(Notices).ToContainTextAsync("blocking site storage");
        await OpenRenderedAsync("/checkout");
        await Expect(Notices).ToContainTextAsync("blocking site storage");
        await Expect(Page.GetByRole(AriaRole.Heading, new() { Name = "There is nothing to check out" })).ToBeVisibleAsync();
        await OpenRenderedAsync("/checkout/confirmation");
        await Expect(Page.GetByRole(AriaRole.Heading, new() { Name = "No demo order to show" })).ToBeVisibleAsync();
        AssertNoPageErrors();
    }

    [Fact]
    public async Task Write_failures_quota_or_private_mode_are_reported()
    {
        await Page.AddInitScriptAsync("Storage.prototype.setItem = function (k) { if (k.startsWith('bevel-bottle')) throw new DOMException('quota', 'QuotaExceededError'); };");
        await GoAsync(Product("vesper-rose-capsules"));
        await Page.Locator("[data-product-page] [data-add-to-cart]").ClickAsync();
        await Expect(Page.Locator("[data-add-status]")).ToContainTextAsync("browser is blocking storage");
        AssertNoPageErrors();
    }

    [Fact]
    public async Task Catalog_network_failure_on_add_changes_nothing_and_a_retry_succeeds()
    {
        await GoAsync(Product("vesper-rose-capsules"));
        await Page.RouteAsync("**/catalog.json", r => r.AbortAsync("connectionrefused"));
        var add = Page.Locator("[data-product-page] [data-add-to-cart]");
        await add.ClickAsync();
        await Expect(Page.Locator("[data-add-status]")).ToContainTextAsync("couldn't reach the catalog, so nothing was added");
        Assert.Equal("error", await Page.Locator("[data-add-status]").GetAttributeAsync("data-kind"));
        Assert.Null(await StoredAsync());
        await Expect(Badge).ToBeHiddenAsync();
        Assert.False(await add.IsDisabledAsync()); // not stuck busy

        await Page.UnrouteAsync("**/catalog.json");
        await add.ClickAsync();
        await Expect(Page.Locator("[data-add-status]")).ToContainTextAsync("Added Vesper Rose Capsules"); // failure was not cached
        Assert.Equal([(Rose, 1)], await StoredLinesAsync());
    }

    [Theory]
    [InlineData("abort")] [InlineData("500")] [InlineData("404")] [InlineData("garbage")] [InlineData("shape")]
    public async Task Cart_page_catalog_failure_shows_error_keeps_the_saved_cart_and_retry_recovers(string mode)
    {
        await SeedLinesAsync((Rose, 2));
        await Page.RouteAsync("**/catalog.json", mode switch
        {
            "abort" => r => r.AbortAsync("internetdisconnected"),
            "500" => r => r.FulfillAsync(new() { Status = 500, Body = "boom" }),
            "404" => r => r.FulfillAsync(new() { Status = 404, Body = "nope" }),
            "garbage" => r => r.FulfillAsync(new() { Status = 200, ContentType = "application/json", Body = "<html>not json" }),
            _ => r => r.FulfillAsync(new() { Status = 200, ContentType = "application/json", Body = """{"products":"oops"}""" }),
        });
        await OpenRenderedAsync("/cart");
        await Expect(Page.GetByRole(AriaRole.Alert).Filter(new() { HasTextString = "Something went wrong" })).ToBeVisibleAsync();
        await Expect(Page.Locator("[data-cart-root]")).ToContainTextAsync("Your saved cart is untouched");
        Assert.Equal([(Rose, 2)], await StoredLinesAsync());
        await Expect(Badge).ToHaveTextAsync("2"); // the header works from storage alone
        await Expect(Page.Locator("[data-cart-root] a", new() { HasTextString = "Back to the shop" })).ToHaveAttributeAsync("href", "/shop-demo/shop");

        await Page.UnrouteAsync("**/catalog.json");
        await Page.GetByRole(AriaRole.Button, new() { Name = "Try again" }).ClickAsync();
        await Expect(Line(Rose)).ToBeVisibleAsync();
        await Expect(Qty(Rose)).ToHaveValueAsync("2");
        AssertNoPageErrors();
    }

    [Fact]
    public async Task Checkout_catalog_failure_shows_error_and_does_not_touch_the_cart()
    {
        await SeedLinesAsync((Rose, 1));
        await Page.RouteAsync("**/catalog.json", r => r.AbortAsync());
        await OpenRenderedAsync("/checkout");
        await Expect(Page.GetByRole(AriaRole.Alert).Filter(new() { HasTextString = "Nothing was changed" })).ToBeVisibleAsync();
        Assert.Equal([(Rose, 1)], await StoredLinesAsync());
        Assert.Equal(0, await Page.Locator("[data-place-order]").CountAsync());
    }

    [Fact]
    public async Task Slow_catalog_shows_the_loading_shell_then_content()
    {
        await SeedLinesAsync((Rose, 1));
        await Page.RouteAsync("**/catalog.json", async r => { await Task.Delay(600); await r.ContinueAsync(); });
        await GoAsync("/cart");
        await Expect(Page.Locator("[data-cart-loading]")).ToBeVisibleAsync();
        await Expect(Line(Rose)).ToBeVisibleAsync();
    }
}
