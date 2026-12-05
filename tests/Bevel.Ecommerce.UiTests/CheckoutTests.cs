using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Playwright;

namespace Bevel.Ecommerce.UiTests;

/// <summary>The simulated checkout: success clears the cart only on success, failure preserves it, confirmation is honest.</summary>
public sealed class CheckoutTests(EcommerceSiteFixture site) : ShopTest(site)
{
    private ILocator Ack => Page.Locator("#ack");
    private ILocator Place => Page.Locator("[data-place-order]");
    private ILocator Status => Page.Locator("[data-checkout-status]");

    [Fact]
    public async Task Checkout_summarizes_the_order_and_asks_for_no_personal_data()
    {
        await SeedLinesAsync((Rose, 2), (Gold, 1));
        await OpenRenderedAsync("/checkout");
        await Expect(Page.Locator(".order-lines li")).ToHaveCountAsync(2);
        await Expect(Page.Locator(".order-lines")).ToContainTextAsync("× 2");
        await Expect(Page.Locator(".cart-summary .totals__total dd, .cart-summary .totals div:nth-child(3) dd").First).ToHaveTextAsync("$96.00");
        // No card, name, email or address fields: only the acknowledgement checkbox.
        var form = Page.Locator("[data-checkout-root] form");
        Assert.Equal(1, await form.Locator("input:not([type=hidden])").CountAsync());
        Assert.Equal(0, await form.Locator("input[type=text], input[type=email], input[type=tel], input[autocomplete], textarea, select").CountAsync());
        Assert.Matches("(?i)nothing will be charged", await form.InnerTextAsync());
    }

    [Fact]
    public async Task Success_clears_the_cart_only_after_the_simulation_and_shows_a_demo_confirmation()
    {
        await SeedLinesAsync((Rose, 2), (Gold, 1));
        await OpenRenderedAsync("/checkout");
        await Ack.CheckAsync();
        await Place.ClickAsync();
        // While "processing" the cart is still intact.
        await Expect(Place).ToBeDisabledAsync();
        await Expect(Place).ToContainTextAsync("Processing");
        Assert.Equal([(Rose, 2), (Gold, 1)], await StoredLinesAsync());

        await Expect(Page).ToHaveURLAsync(new Regex(@"/shop-demo/checkout/confirmation/?$"));
        await Expect(Page.Locator("[data-order-ref]")).ToHaveTextAsync(new Regex(@"^DEMO-[A-HJ-NP-Z2-9]{6}$"));
        await Expect(Page.Locator("[data-confirmation-root]")).ToContainTextAsync("no order exists, nothing was charged and nothing will ship");
        await Expect(Page.Locator("[data-confirmation-root] .order-lines li")).ToHaveCountAsync(2);
        await Expect(Page.Locator("[data-confirmation-root]")).ToContainTextAsync("$96.00");
        await Expect(Page.GetByRole(AriaRole.Heading, new() { Name = "Demo order placed", Level = 1 })).ToBeVisibleAsync();

        Assert.Null(await StoredAsync()); // cart cleared now
        await Expect(Badge).ToBeHiddenAsync();
        // The order lives in sessionStorage only, with no personal data.
        Assert.Null(await StoredAsync(OrderKey));
        var order = JsonDocument.Parse((await Page.EvaluateAsync<string>("k => sessionStorage.getItem(k)", OrderKey))!).RootElement;
        Assert.Equal(["lines", "placedAt", "ref", "v"], order.EnumerateObject().Select(p => p.Name).Order());
        Assert.All(order.GetProperty("lines").EnumerateArray(), l => Assert.Equal(["qty", "sku"], l.EnumerateObject().Select(p => p.Name).Order()));

        // Reload in the same tab: still the honest confirmation, cart still empty.
        await Page.ReloadAsync();
        await Expect(Page.Locator("[data-order-ref]")).ToBeVisibleAsync();
        await OpenRenderedAsync("/cart");
        await Expect(Page.GetByRole(AriaRole.Heading, new() { Name = "Your cart is empty" })).ToBeVisibleAsync();
        AssertNoPageErrors();
    }

    [Fact]
    public async Task Simulated_failure_preserves_the_cart_and_allows_a_retry()
    {
        await SeedLinesAsync((Rose, 2), (Gold, 1));
        await OpenRenderedAsync("/checkout?fail");
        await Ack.CheckAsync();
        await Place.ClickAsync();
        await Expect(Status).ToBeVisibleAsync();
        await Expect(Status).ToContainTextAsync("did not go through");
        await Expect(Status).ToContainTextAsync("Your cart is unchanged");
        Assert.Equal("alert", await Status.GetAttributeAsync("role"));
        Assert.Matches(@"/checkout/?\?fail$", Page.Url);
        Assert.Equal([(Rose, 2), (Gold, 1)], await StoredLinesAsync());
        Assert.Null(await Page.EvaluateAsync<string?>("k => sessionStorage.getItem(k)", OrderKey)); // no order exists
        await Expect(Badge).ToHaveTextAsync("3");
        await Expect(Place).ToBeEnabledAsync();
        await Expect(Place).ToHaveTextAsync("Try demo order again");
        Assert.Equal(0, await Page.Locator("[data-order-ref]").CountAsync());

        // Same without ?fail succeeds with the preserved cart.
        await OpenRenderedAsync("/checkout");
        await Ack.CheckAsync();
        await Place.ClickAsync();
        await Expect(Page).ToHaveURLAsync(new Regex(@"/checkout/confirmation/?$"));
        await Expect(Page.Locator("[data-confirmation-root] .order-lines li")).ToHaveCountAsync(2);
    }

    [Fact]
    public async Task Without_the_acknowledgement_nothing_happens()
    {
        await SeedLinesAsync((Rose, 1));
        await OpenRenderedAsync("/checkout");
        await Place.ClickAsync();
        await Expect(Status).ToContainTextAsync("tick the box");
        await Expect(Ack).ToBeFocusedAsync();
        Assert.Equal([(Rose, 1)], await StoredLinesAsync());
        Assert.DoesNotMatch("confirmation", Page.Url);
    }

    [Fact]
    public async Task Stock_change_during_processing_blocks_the_order_and_tells_the_user()
    {
        await SeedLinesAsync((Rose, 1), (Gold, 1));
        await OpenRenderedAsync("/checkout");
        // The second (fresh) catalog fetch, made when the order is placed, says Rose just sold out.
        await Page.UnrouteAsync("**/catalog.json");
        await Page.RouteAsync("**/catalog.json", async r =>
        {
            var res = await r.FetchAsync();
            var json = (await res.TextAsync()).Replace("\"sku\":\"BB-ROSE-60\",\"slug\":\"vesper-rose-capsules\",\"title\":\"Vesper Rose Capsules\",\"priceCents\":3400,\"available\":true",
                "\"sku\":\"BB-ROSE-60\",\"slug\":\"vesper-rose-capsules\",\"title\":\"Vesper Rose Capsules\",\"priceCents\":3400,\"available\":false");
            await r.FulfillAsync(new() { Response = res, Body = json });
        });
        await Ack.CheckAsync();
        await Place.ClickAsync();
        await Expect(Page.Locator("[data-checkout-root]")).ToContainTextAsync("was not placed because your cart changed");
        await Expect(Page.Locator("[data-checkout-root]")).ToContainTextAsync("Vesper Rose Capsules (sold out)");
        Assert.DoesNotMatch("confirmation", Page.Url);
        Assert.Equal([(Gold, 1)], await StoredLinesAsync());
        Assert.Null(await Page.EvaluateAsync<string?>("k => sessionStorage.getItem(k)", OrderKey));
    }

    [Fact]
    public async Task Confirmation_visited_directly_is_an_honest_empty_state()
    {
        await OpenRenderedAsync("/checkout/confirmation");
        await Expect(Page.GetByRole(AriaRole.Heading, new() { Name = "No demo order to show" })).ToBeVisibleAsync();
        await Expect(Page.Locator("[data-confirmation-root]")).ToContainTextAsync("only appears after you place a demo order");
        Assert.Equal(0, await Page.Locator("[data-order-ref]").CountAsync());
        Assert.DoesNotMatch("(?i)thank you|order placed", await Page.Locator("[data-confirmation-root]").InnerTextAsync());
        await Expect(Page.Locator("[data-confirmation-root] a", new() { HasTextString = "Browse the shop" })).ToHaveAttributeAsync("href", "/shop-demo/shop");
    }

    [Theory]
    [InlineData("""{"v":1,"ref":"HACKED","placedAt":"2026-01-01T00:00:00Z","lines":[{"sku":"BB-ROSE-60","qty":1}]}""")]
    [InlineData("""{"v":1,"ref":"DEMO-ABCDEF","placedAt":"nope","lines":[{"sku":"BB-ROSE-60","qty":1}]}""")]
    [InlineData("""{"v":2,"ref":"DEMO-ABCDEF","placedAt":"2026-01-01T00:00:00Z","lines":[{"sku":"BB-ROSE-60","qty":1}]}""")]
    [InlineData("""{"v":1,"ref":"DEMO-ABCDEF","placedAt":"2026-01-01T00:00:00Z","lines":[]}""")]
    [InlineData("""{"v":1,"ref":"DEMO-ABCDEF","placedAt":"2026-01-01T00:00:00Z","lines":[{"sku":"<b>x</b>","qty":1}]}""")]
    [InlineData("not json")]
    public async Task Confirmation_ignores_forged_or_malformed_stored_orders(string forged)
    {
        await GoAsync("/credits");
        await Page.EvaluateAsync("([k, v]) => sessionStorage.setItem(k, v)", new[] { OrderKey, forged });
        await OpenRenderedAsync("/checkout/confirmation");
        await Expect(Page.GetByRole(AriaRole.Heading, new() { Name = "No demo order to show" })).ToBeVisibleAsync();
        Assert.Equal(0, await Page.Locator("[data-order-ref]").CountAsync());
    }

    [Fact]
    public async Task Confirmation_renders_stored_order_text_safely_and_drops_unknown_products()
    {
        await GoAsync("/credits");
        await Page.EvaluateAsync("([k, v]) => sessionStorage.setItem(k, v)", new[] { OrderKey,
            """{"v":1,"ref":"DEMO-ABCDEF","placedAt":"2026-01-01T00:00:00Z","lines":[{"sku":"BB-ROSE-60","qty":1},{"sku":"BB-NOPE-99","qty":3}]}""" });
        await OpenRenderedAsync("/checkout/confirmation");
        await Expect(Page.Locator("[data-order-ref]")).ToHaveTextAsync("DEMO-ABCDEF");
        await Expect(Page.Locator("[data-confirmation-root] .order-lines li")).ToHaveCountAsync(1);
    }

    [Fact]
    public async Task Order_without_session_storage_is_shown_in_place_and_still_clears_the_cart()
    {
        await SeedLinesAsync((Rose, 1));
        await Page.EvaluateAsync("() => Object.defineProperty(window, 'sessionStorage', { get() { throw new DOMException('blocked', 'SecurityError'); } })");
        // sessionStorage is probed at script start, so reload under an init script that blocks only sessionStorage.
        await Page.AddInitScriptAsync("Object.defineProperty(window, 'sessionStorage', { get() { throw new DOMException('blocked', 'SecurityError'); } });");
        await OpenRenderedAsync("/checkout");
        await Ack.CheckAsync();
        await Place.ClickAsync();
        await Expect(Page.Locator("[data-order-ref]")).ToBeVisibleAsync();
        Assert.DoesNotMatch("confirmation", Page.Url);
        Assert.Null(await StoredAsync());
    }

    // ---- the customer reviewed one summary; if prices or shipping change before the order, they must look again -------------

    /// <summary>After the checkout rendered, serves a modified catalog for every later fetch (the one made when the order is placed).</summary>
    private async Task ChangeCatalogAfterReviewAsync(Action<System.Text.Json.Nodes.JsonNode> change)
    {
        await Page.UnrouteAsync("**/catalog.json");
        await Page.RouteAsync("**/catalog.json", async r =>
        {
            var res = await r.FetchAsync();
            var node = System.Text.Json.Nodes.JsonNode.Parse(await res.TextAsync())!;
            change(node);
            await r.FulfillAsync(new() { Response = res, Body = node.ToJsonString() });
        });
    }

    private static void SetPrice(System.Text.Json.Nodes.JsonNode catalog, string sku, int cents)
    {
        foreach (var p in catalog["products"]!.AsArray()) if ((string?)p!["sku"] == sku) p["priceCents"] = cents;
    }

    private async Task AssertMustReviewAgainAsync(string expectedNotice, params (string sku, int qty)[] cart)
    {
        await Ack.CheckAsync();
        await Place.ClickAsync();
        await Expect(Page.Locator(".notices")).ToContainTextAsync("Nothing was ordered");
        await Expect(Page.Locator(".notices")).ToContainTextAsync(expectedNotice);
        Assert.DoesNotMatch("confirmation", Page.Url);
        Assert.Equal(cart, await StoredLinesAsync());                                   // cart preserved
        Assert.Null(await Page.EvaluateAsync<string?>("k => sessionStorage.getItem(k)", OrderKey)); // no order or reference
        Assert.Equal(0, await Page.Locator("[data-order-ref]").CountAsync());
        await Expect(Ack).Not.ToBeCheckedAsync();                                       // acknowledgement reset
        await Expect(Place).ToBeEnabledAsync();
        await Expect(Place).ToHaveTextAsync("Place demo order");
    }

    private async Task ThenReconfirmSucceedsAsync()
    {
        await Ack.CheckAsync();
        await Place.ClickAsync();
        await Expect(Page).ToHaveURLAsync(new Regex(@"/checkout/confirmation/?$"));
        await Expect(Page.Locator("[data-order-ref]")).ToBeVisibleAsync();
        Assert.Null(await StoredAsync());
    }

    [Fact]
    public async Task Changed_unit_price_refreshes_the_summary_and_requires_reconfirmation()
    {
        await SeedLinesAsync((Rose, 2), (Gold, 1));
        await OpenRenderedAsync("/checkout");
        await Expect(Page.Locator(".cart-summary .totals")).ToContainTextAsync("$96.00");
        await ChangeCatalogAfterReviewAsync(c => SetPrice(c, Rose, 3600));
        await AssertMustReviewAgainAsync("price of Vesper Rose Capsules changed from $34.00 to $36.00", (Rose, 2), (Gold, 1));
        await Expect(Page.Locator(".cart-summary .totals")).ToContainTextAsync("$100.00"); // 2*36 + 28 = $100.00, over the $75.00 threshold, so shipping becomes Free
        await Expect(Page.Locator(".order-lines")).ToContainTextAsync("$72.00");
        await ThenReconfirmSucceedsAsync();
    }

    [Fact]
    public async Task Offsetting_price_changes_that_keep_the_total_are_still_caught()
    {
        await SeedLinesAsync((Rose, 1), (Gold, 1)); // 34.00 + 28.00 = 62.00 + 6.00 shipping
        await OpenRenderedAsync("/checkout");
        await ChangeCatalogAfterReviewAsync(c => { SetPrice(c, Rose, 3600); SetPrice(c, Gold, 2600); }); // same subtotal
        await AssertMustReviewAgainAsync("price of Vesper Rose Capsules changed", (Rose, 1), (Gold, 1));
        await Expect(Page.Locator(".notices")).ToContainTextAsync("price of Golden Hour Softgels changed from $28.00 to $26.00");
        await ThenReconfirmSucceedsAsync();
    }

    [Fact]
    public async Task Price_and_shipping_changes_that_cancel_to_the_same_total_are_still_caught()
    {
        await SeedLinesAsync((Rose, 1));
        await OpenRenderedAsync("/checkout"); // $34.00 + $6.00 = $40.00
        await Expect(Page.Locator(".cart-summary .totals")).ToContainTextAsync("$40.00");
        // Price +$2.00 and shipping -$2.00: the final total is identical, the inputs are not.
        await ChangeCatalogAfterReviewAsync(c => { SetPrice(c, Rose, 3600); c["shipping"]!["flatRateCents"] = 400; });
        await AssertMustReviewAgainAsync("price of Vesper Rose Capsules changed from $34.00 to $36.00", (Rose, 1));
        await Expect(Page.Locator(".notices")).ToContainTextAsync("shipping rate changed from $6.00 to $4.00");
        await Expect(Page.Locator(".cart-summary .totals")).ToContainTextAsync("$40.00");
        await ThenReconfirmSucceedsAsync();
    }

    [Fact]
    public async Task Changed_shipping_rate_requires_reconfirmation()
    {
        await SeedLinesAsync((Rose, 1));
        await OpenRenderedAsync("/checkout");
        await Expect(Page.Locator(".cart-summary .totals")).ToContainTextAsync("$40.00");
        await ChangeCatalogAfterReviewAsync(c => c["shipping"]!["flatRateCents"] = 900);
        await AssertMustReviewAgainAsync("shipping rate changed from $6.00 to $9.00", (Rose, 1));
        await Expect(Page.Locator(".cart-summary .totals")).ToContainTextAsync("$43.00");
        await ThenReconfirmSucceedsAsync();
    }

    [Fact]
    public async Task Changed_free_shipping_threshold_requires_reconfirmation()
    {
        await SeedLinesAsync((Rose, 2)); // $68.00 + $6.00 shipping (threshold $75.00)
        await OpenRenderedAsync("/checkout");
        await ChangeCatalogAfterReviewAsync(c => c["shipping"]!["freeOverCents"] = 6800); // now free
        await AssertMustReviewAgainAsync("free-shipping threshold changed from $75.00 to $68.00", (Rose, 2));
        await Expect(Page.Locator(".notices")).ToContainTextAsync("shipping estimate changed from $6.00 to Free");
        await Expect(Page.Locator(".cart-summary .totals")).ToContainTextAsync("$68.00");
        await ThenReconfirmSucceedsAsync();
    }

    [Fact]
    public async Task Unchanged_catalog_places_the_order_without_a_second_review()
    {
        await SeedLinesAsync((Rose, 1));
        await OpenRenderedAsync("/checkout");
        await Ack.CheckAsync();
        await Place.ClickAsync();
        await Expect(Page).ToHaveURLAsync(new Regex(@"/checkout/confirmation/?$"));
        Assert.Null(await StoredAsync());
    }
}
