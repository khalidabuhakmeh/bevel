using Microsoft.Playwright;

namespace Bevel.Ecommerce.UiTests;

/// <summary>Add, change, remove, clear, totals, shipping, empty state and the exported PathBase, in real Chromium.</summary>
public sealed class CartTests(EcommerceSiteFixture site) : ShopTest(site)
{
    [Fact]
    public async Task Add_from_product_page_stores_only_sku_and_qty_and_updates_the_header()
    {
        await GoAsync(Product("vesper-rose-capsules"));
        Assert.True(await Badge.IsHiddenAsync());
        await Page.Locator("[data-product-page] [data-add-to-cart]").ClickAsync();
        await Expect(Page.Locator("[data-add-status]")).ToContainTextAsync("Added Vesper Rose Capsules");
        await Expect(Page.Locator("[data-add-status]")).ToContainTextAsync("1 item");
        await Expect(Badge).ToHaveTextAsync("1");
        await Expect(Page.Locator("[data-cart-link]").First).ToHaveAttributeAsync("aria-label", "Cart, 1 item");
        await Expect(Page.Locator("#cart-live")).ToContainTextAsync("Added Vesper Rose Capsules");

        Assert.Equal("""[{"sku":"BB-ROSE-60","qty":1}]""", await StoredAsync());
        await Page.Locator("[data-product-page] [data-add-to-cart]").ClickAsync();
        await Expect(Badge).ToHaveTextAsync("2");
        Assert.Equal("""[{"sku":"BB-ROSE-60","qty":2}]""", await StoredAsync());
        AssertNoPageErrors();
    }

    [Fact]
    public async Task Add_from_a_shop_card_works_and_announces_politely()
    {
        await GoAsync("/shop");
        await Page.Locator("[data-product-card][data-sku=\"BB-GOLD-60\"] [data-add-to-cart]").ClickAsync();
        await Expect(Badge).ToHaveTextAsync("1");
        await Expect(Page.Locator("#cart-live")).ToContainTextAsync("Added Golden Hour Softgels");
        Assert.Equal("polite", await Page.Locator("#cart-live").GetAttributeAsync("aria-live"));
        Assert.Equal([(Gold, 1)], await StoredLinesAsync());
    }

    [Fact]
    public async Task Cart_page_shows_lines_totals_and_survives_reload()
    {
        await SeedLinesAsync((Rose, 2), (Gold, 1));
        await OpenRenderedAsync("/cart");
        await Expect(Line(Rose)).ToContainTextAsync("Vesper Rose Capsules");
        await Expect(Line(Rose)).ToContainTextAsync("$34.00 each");
        await Expect(Line(Rose).Locator(".cart-line__total")).ToContainTextAsync("$68.00");
        await Expect(Line(Gold).Locator(".cart-line__total")).ToContainTextAsync("$28.00");
        await Expect(Totals("div:nth-child(1) dd")).ToHaveTextAsync("$96.00");
        await Expect(Totals("div:nth-child(2) dd")).ToHaveTextAsync("Free"); // 9600 >= 7500
        await Expect(Totals(".totals__total dd, div:nth-child(3) dd").First).ToHaveTextAsync("$96.00");
        await Expect(Badge).ToHaveTextAsync("3");
        await Page.ReloadAsync();
        await Expect(Line(Rose)).ToBeVisibleAsync();
        AssertNoPageErrors();
    }

    [Theory]
    [InlineData(new[] { Rose }, new[] { 1 }, "$34.00", "$6.00", "$40.00", "Add $41.00 more")]
    [InlineData(new[] { Rose }, new[] { 2 }, "$68.00", "$6.00", "$74.00", "Add $7.00 more")]
    [InlineData(new[] { Amber, Glass }, new[] { 1, 1 }, "$74.00", "$6.00", "$80.00", "Add $1.00 more")]   // just under 7500
    [InlineData(new[] { Amber, Rose }, new[] { 1, 1 }, "$76.00", "Free", "$76.00", null)]               // just over 7500
    [InlineData(new[] { Amber }, new[] { 10 }, "$420.00", "Free", "$420.00", null)]
    public async Task Shipping_and_totals_follow_the_policy(string[] skus, int[] qtys, string subtotal, string shipping, string total, string? hint)
    {
        await SeedAsync(Cart(skus.Select((s, i) => (s, qtys[i])).ToArray()));
        await OpenRenderedAsync("/cart");
        await Expect(Totals("div:nth-child(1) dd")).ToHaveTextAsync(subtotal);
        await Expect(Totals("div:nth-child(2) dd")).ToHaveTextAsync(shipping);
        await Expect(Totals("div:nth-child(3) dd")).ToHaveTextAsync(total);
        if (hint is null) await Expect(Page.Locator(".cart-summary .hint", new() { HasTextString = "more for free" })).ToHaveCountAsync(0);
        else await Expect(Page.Locator(".cart-summary .hint", new() { HasTextString = "more for free" })).ToContainTextAsync(hint);
    }

    [Fact]
    public async Task Quantity_buttons_input_remove_and_clear_work_and_persist()
    {
        await SeedLinesAsync((Rose, 1), (Gold, 1));
        await OpenRenderedAsync("/cart");
        Assert.True(await Page.GetByRole(AriaRole.Button, new() { Name = "Decrease quantity of Vesper Rose Capsules" }).IsDisabledAsync());

        await Page.GetByRole(AriaRole.Button, new() { Name = "Increase quantity of Vesper Rose Capsules" }).ClickAsync();
        await Expect(Qty(Rose)).ToHaveValueAsync("2");
        await Expect(Totals("div:nth-child(1) dd")).ToHaveTextAsync("$96.00");
        Assert.Equal([(Rose, 2), (Gold, 1)], await StoredLinesAsync());

        await Qty(Rose).FillAsync("4");
        await Qty(Rose).PressAsync("Tab");
        await Expect(Line(Rose).Locator(".cart-line__total")).ToContainTextAsync("$136.00");
        Assert.Equal([(Rose, 4), (Gold, 1)], await StoredLinesAsync());
        await Expect(Badge).ToHaveTextAsync("5");

        await Page.GetByRole(AriaRole.Button, new() { Name = "Decrease quantity of Vesper Rose Capsules" }).ClickAsync();
        await Expect(Qty(Rose)).ToHaveValueAsync("3");

        await Page.GetByRole(AriaRole.Button, new() { Name = "Remove Golden Hour Softgels from cart" }).ClickAsync();
        await Expect(Line(Gold)).ToHaveCountAsync(0);
        await Expect(Page.Locator("#cart-live")).ToContainTextAsync("Removed Golden Hour Softgels");
        Assert.Equal([(Rose, 3)], await StoredLinesAsync());

        await Page.Locator("[data-clear-cart]").ClickAsync();
        await Expect(Page.GetByRole(AriaRole.Heading, new() { Name = "Your cart is empty" })).ToBeVisibleAsync();
        Assert.Null(await StoredAsync());
        await Expect(Badge).ToBeHiddenAsync();
        AssertNoPageErrors();
    }

    [Fact]
    public async Task Increase_is_disabled_at_the_limit_and_adding_past_it_is_refused_with_a_reason()
    {
        await SeedLinesAsync((Rose, 10));
        await OpenRenderedAsync("/cart");
        Assert.True(await Page.GetByRole(AriaRole.Button, new() { Name = "Increase quantity of Vesper Rose Capsules" }).IsDisabledAsync());
        await GoAsync(Product("vesper-rose-capsules"));
        await Page.Locator("[data-product-page] [data-add-to-cart]").ClickAsync();
        await Expect(Page.Locator("[data-add-status]")).ToContainTextAsync("most of Vesper Rose Capsules that one demo order allows (10)");
        Assert.Equal([(Rose, 10)], await StoredLinesAsync());
    }

    [Theory]
    [InlineData("1.5")] [InlineData("abc")] [InlineData("0")] [InlineData("-1")] [InlineData("11")] [InlineData("1e2")]
    [InlineData("Infinity")] [InlineData("NaN")] [InlineData("")] [InlineData("99999999999999999999")]
    public async Task Invalid_typed_quantities_are_rejected_and_the_cart_keeps_its_value(string typed)
    {
        await SeedLinesAsync((Rose, 2));
        await OpenRenderedAsync("/cart");
        await SetQtyRawAsync(Rose, typed);
        await Expect(Notices).ToContainTextAsync("Quantity must be a whole number from 1 to 10.");
        await Expect(Qty(Rose)).ToHaveValueAsync("2");
        Assert.Equal([(Rose, 2)], await StoredLinesAsync());
    }

    [Fact]
    public async Task Valid_typed_quantity_with_surrounding_text_rules_is_accepted_only_when_whole()
    {
        await SeedLinesAsync((Rose, 2));
        await OpenRenderedAsync("/cart");
        await SetQtyRawAsync(Rose, "10");
        await Expect(Line(Rose).Locator(".cart-line__total")).ToContainTextAsync("$340.00");
        Assert.Equal([(Rose, 10)], await StoredLinesAsync());
    }

    [Fact]
    public async Task Empty_cart_is_useful_not_broken()
    {
        await OpenRenderedAsync("/cart");
        await Expect(Page.GetByRole(AriaRole.Heading, new() { Name = "Your cart is empty" })).ToBeVisibleAsync();
        await Expect(Page.Locator("[data-cart-root] a", new() { HasTextString = "Browse the shop" })).ToHaveAttributeAsync("href", "/shop-demo/shop");
        await Expect(Page.Locator("[data-cart-root]").GetByText("Continue to demo checkout")).ToHaveCountAsync(0);
        await Expect(Badge).ToBeHiddenAsync();
        await Expect(Page.Locator("[data-cart-link]").First).ToHaveAttributeAsync("aria-label", "Cart, empty");

        await OpenRenderedAsync("/checkout");
        await Expect(Page.GetByRole(AriaRole.Heading, new() { Name = "There is nothing to check out" })).ToBeVisibleAsync();
        await Expect(Page.Locator("[data-place-order]")).ToHaveCountAsync(0);
        AssertNoPageErrors();
    }

    [Fact]
    public async Task Sold_out_product_cannot_be_added_even_if_the_button_is_forged()
    {
        await GoAsync(Product("cedar-grain-capsules"));
        var btn = Page.GetByRole(AriaRole.Button, new() { Name = "Sold out" });
        Assert.True(await btn.IsDisabledAsync());
        // Forge an add button for the sold-out SKU: the script checks the catalog, not the markup.
        await Page.EvaluateAsync("""
            () => { const b = document.createElement('button'); b.id = 'forged'; b.setAttribute('data-add-to-cart',''); b.dataset.sku = 'BB-CEDAR-60'; b.dataset.title = 'Cedar';
                    document.querySelector('[data-product-page]').append(b); }
            """);
        await Page.Locator("#forged").ClickAsync();
        await Expect(Page.Locator("[data-add-status]")).ToContainTextAsync("is sold out");
        Assert.Null(await StoredAsync());
    }

    [Theory]
    [InlineData("BB-NOPE-99", "isn't in the catalog right now")]
    [InlineData("not a sku!", "could not be added")]
    [InlineData("<img src=x onerror=window.__pwned=1>", "could not be added")]
    public async Task Forged_add_buttons_with_unknown_or_hostile_skus_add_nothing(string sku, string message)
    {
        await GoAsync(Product("vesper-rose-capsules"));
        await Page.EvaluateAsync("""
            (sku) => { const b = document.createElement('button'); b.id = 'forged'; b.setAttribute('data-add-to-cart',''); b.dataset.sku = sku; b.dataset.title = 'Forged';
                       document.querySelector('[data-product-page]').append(b); }
            """, sku);
        await Page.Locator("#forged").ClickAsync();
        await Expect(Page.Locator("[data-add-status]")).ToContainTextAsync(message);
        Assert.Null(await StoredAsync());
        Assert.Null(await Page.EvaluateAsync<object?>("() => window.__pwned"));
    }

    [Fact]
    public async Task Storage_key_and_requests_stay_inside_the_PathBase()
    {
        var requests = new List<string>();
        Page.Request += (_, r) => requests.Add(r.Url);
        await GoAsync(Product("vesper-rose-capsules"));
        await Page.Locator("[data-product-page] [data-add-to-cart]").ClickAsync();
        await Expect(Badge).ToHaveTextAsync("1");
        var keys = await Page.EvaluateAsync<string[]>("() => Object.keys(localStorage).filter(k => k.startsWith('bevel-bottle'))");
        Assert.Equal([CartKey], keys);
        Assert.Contains(Url("/catalog.json"), requests);
        Assert.DoesNotContain(requests, u => u.StartsWith(Site.Origin) && !u.StartsWith(Site.BaseUrl));

        // A cart stored under another base (or none) is a different cart.
        await SeedAsync("""[{"sku":"BB-GOLD-60","qty":3}]""", "bevel-bottle:/:cart:v1");
        await OpenRenderedAsync("/cart");
        await Expect(Line(Gold)).ToHaveCountAsync(0);
        await Expect(Line(Rose)).ToBeVisibleAsync();

        foreach (var href in await Page.Locator("a[href^='/']").EvaluateAllAsync<string[]>("els => els.map(e => e.getAttribute('href'))"))
            Assert.StartsWith("/shop-demo", href);
        await Expect(Page.Locator("[data-cart-root] a", new() { HasTextString = "Continue to demo checkout" })).ToHaveAttributeAsync("href", "/shop-demo/checkout");
    }

    [Fact]
    public async Task Cart_updates_in_another_tab_are_reflected()
    {
        await SeedLinesAsync((Rose, 1));
        await OpenRenderedAsync("/cart");
        var other = await Context.NewPageAsync();
        await other.GotoAsync(Url("/shop"));
        await other.Locator("[data-product-card][data-sku=\"BB-GOLD-60\"] [data-add-to-cart]").ClickAsync();
        await Expect(Line(Gold)).ToBeVisibleAsync();
        await Expect(Badge).ToHaveTextAsync("2");
    }
}
