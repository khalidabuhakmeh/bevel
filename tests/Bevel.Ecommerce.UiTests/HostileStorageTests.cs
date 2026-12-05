using System.Text.Json;
using Microsoft.Playwright;

namespace Bevel.Ecommerce.UiTests;

/// <summary>localStorage is attacker-controllable (other scripts, extensions, old versions). The cart must validate everything.</summary>
public sealed class HostileStorageTests(EcommerceSiteFixture site) : ShopTest(site)
{
    public static IEnumerable<TheoryDataRow<string, string, string?>> Cases() =>
    [
        // raw storage text, expected "SKU:qty,SKU:qty" after load ("" = empty), a notice fragment (null = none required)
        new("not json at all", "", "could not be read"),
        new("{}", "", "could not be read"),
        new("null", "", "could not be read"),
        new("\"a string\"", "", "could not be read"),
        new("[1,2,3", "", "could not be read"),
        new("""[{"sku":"<img src=x onerror=window.__pwned=1>","qty":1}]""", "", "not valid"),
        new("""[{"sku":"<script>window.__pwned=1</script>","qty":1}]""", "", "not valid"),
        new("""[{"sku":"BB-NOPE-99","qty":1}]""", "", "no longer in the catalog"),
        new("""[{"sku":"BB-CEDAR-60","qty":2}]""", "", "Cedar Grain Capsules (sold out)"),
        new("""[{"sku":"BB-ROSE-60","qty":1.5}]""", "", "not valid"),
        new("""[{"sku":"BB-ROSE-60","qty":"2"}]""", "", "not valid"),
        new("""[{"sku":"BB-ROSE-60","qty":1e999}]""", "", "not valid"),
        new("""[{"sku":"BB-ROSE-60","qty":0}]""", "", "not valid"),
        new("""[{"sku":"BB-ROSE-60","qty":-3}]""", "", "not valid"),
        new("""[{"sku":"BB-ROSE-60","qty":null}]""", "", "not valid"),
        new("""[{"sku":"bb-rose-60","qty":1}]""", "", "not valid"),
        new("""[{"sku":"__proto__","qty":1}]""", "", "not valid"),
        new("""[{"sku":"constructor","qty":1}]""", "", "not valid"),
        new("""[{"qty":1}]""", "", "not valid"),
        new("""[{"sku":"BB-ROSE-60","qty":11}]""", "BB-ROSE-60:10", "adjusted to the limit of 10"),
        new("""[{"sku":"BB-ROSE-60","qty":1e21}]""", "BB-ROSE-60:10", "adjusted to the limit of 10"),
        new("""[{"sku":"BB-ROSE-60","qty":9007199254740993}]""", "BB-ROSE-60:10", "adjusted"),
        new("""[{"sku":"BB-ROSE-60","qty":6},{"sku":"BB-ROSE-60","qty":7}]""", "BB-ROSE-60:10", "adjusted"),
        new("""[{"sku":"BB-ROSE-60","qty":2},{"sku":"BB-ROSE-60","qty":3}]""", "BB-ROSE-60:5", null),
        new("""[{"sku":"BB-ROSE-60","qty":2},null,5,"x",[],{"sku":"BB-GOLD-60","qty":1}]""", "BB-ROSE-60:2,BB-GOLD-60:1", "not valid"),
        new("""[{"sku":"BB-ROSE-60","qty":1,"price":1,"priceCents":1,"title":"<b>free</b>"}]""", "BB-ROSE-60:1", null), // extra fields ignored
    ];

    [Theory, MemberData(nameof(Cases))]
    public async Task Hostile_or_malformed_stored_cart_is_sanitized_never_trusted(string raw, string expected, string? notice)
    {
        await SeedAsync(raw);
        await OpenRenderedAsync("/cart");
        var rendered = string.Join(",", (await RenderedLinesAsync()).Select(l => $"{l.sku}:{l.qty}"));
        Assert.Equal(expected, rendered);
        if (notice is not null) await Expect(Notices).ToContainTextAsync(notice);
        Assert.Null(await Page.EvaluateAsync<object?>("() => window.__pwned"));
        Assert.Equal(0, await Page.Locator("[data-cart-root] script, [data-cart-root] img[src='x'], [data-cart-root] b").CountAsync());

        // Invalid input is repaired in storage; valid input with extra fields is rewritten as sku + qty on the next change.
        if (expected == "") Assert.Null(await StoredAsync());
        else
        {
            var first = await Page.Locator("[data-cart-line]").First.GetAttributeAsync("data-cart-line");
            await SetQtyRawAsync(first!, "1"); // any real edit makes the page write the cart back
            await Expect(Qty(first!)).ToHaveValueAsync("1");
            foreach (var e in JsonDocument.Parse((await StoredAsync())!).RootElement.EnumerateArray())
                Assert.Equal(["qty", "sku"], e.EnumerateObject().Select(p => p.Name).Order());
        }
        if (expected == "") await Expect(Page.GetByRole(AriaRole.Heading, new() { Name = "Your cart is empty" })).ToBeVisibleAsync();
        AssertNoPageErrors();
    }

    [Fact]
    public async Task Prices_always_come_from_the_catalog_not_from_storage()
    {
        await SeedAsync("""[{"sku":"BB-ROSE-60","qty":1,"price":1,"priceCents":1}]""");
        await OpenRenderedAsync("/cart");
        await Expect(Line(Rose).Locator(".cart-line__total")).ToContainTextAsync("$34.00");
        await Expect(Totals("div:nth-child(1) dd")).ToHaveTextAsync("$34.00");
    }

    [Fact]
    public async Task Oversized_storage_value_is_discarded_without_parsing_trouble()
    {
        var entry = """{"sku":"BB-ROSE-60","qty":1},""";
        var raw = "[" + string.Concat(Enumerable.Repeat(entry, 200)) + """{"sku":"BB-ROSE-60","qty":1}]""";
        Assert.True(raw.Length > 4096);
        await SeedAsync(raw);
        await OpenRenderedAsync("/cart");
        await Expect(Notices).ToContainTextAsync("could not be read");
        Assert.Empty(await RenderedLinesAsync());
        Assert.Null(await StoredAsync());
    }

    [Fact]
    public async Task More_lines_than_the_catalog_allows_are_trimmed_with_a_notice()
    {
        var products = Enumerable.Range(1, 25).Select(i => (object)new
        {
            sku = $"BB-TEST-{i:00}", slug = $"t{i}", title = $"Test {i}", priceCents = 1000, available = true, category = "Test", size = "1", url = $"/shop-demo/products/t{i}",
        });
        await RouteCatalogAsync(CatalogJson(products));
        await SeedAsync(Cart(Enumerable.Range(1, 25).Select(i => ($"BB-TEST-{i:00}", 1)).ToArray()));
        await OpenRenderedAsync("/cart");
        Assert.Equal(20, (await RenderedLinesAsync()).Count);
        await Expect(Notices).ToContainTextAsync("not valid");
        Assert.Equal(20, (await StoredLinesAsync()).Count);
    }

    [Theory]
    [InlineData("""{"sku":"BB-ROSE-60","slug":"x","title":"Rose","priceCents":"3400","available":true}""")]  // string price
    [InlineData("""{"sku":"BB-ROSE-60","slug":"x","title":"Rose","priceCents":34.5,"available":true}""")]   // fractional price
    [InlineData("""{"sku":"BB-ROSE-60","slug":"x","title":"Rose","priceCents":-1,"available":true}""")]     // negative price
    [InlineData("""{"sku":"BB-ROSE-60","slug":"x","title":"Rose","priceCents":0,"available":true}""")]      // free
    [InlineData("""{"sku":"BB-ROSE-60","slug":"x","title":"Rose","priceCents":1e9,"available":true}""")]    // beyond the price bound
    [InlineData("""{"sku":"BB-ROSE-60","slug":"x","title":"Rose","priceCents":3400,"available":"true"}""")] // truthy but not true: treated as sold out
    public async Task Catalog_entries_with_unusable_prices_or_flags_are_ignored_not_priced_wrong(string productJson)
    {
        await Page.RouteAsync("**/catalog.json", r => r.FulfillAsync(new() { ContentType = "application/json",
            Body = $$"""{"schema":1,"maxQuantity":10,"maxLines":20,"shipping":{"flatRateCents":600,"freeOverCents":7500},"products":[{{productJson}}]}""" }));
        await SeedLinesAsync((Rose, 1));
        await OpenRenderedAsync("/cart");
        Assert.Empty(await RenderedLinesAsync());
        await Expect(Notices).ToContainTextAsync(productJson.Contains("\"available\":\"true\"") ? "(sold out)" : "no longer in the catalog");
    }

    [Fact]
    public async Task Hostile_catalog_text_is_rendered_as_text_never_as_markup()
    {
        var evil = "<img src=x onerror=window.__pwned=1><b>bold</b>";
        await RouteCatalogAsync(CatalogJson([new { sku = Rose, slug = "x", title = evil, priceCents = 3400, available = true, category = "c", size = evil, url = "javascript:window.__pwned=1" }]));
        await SeedLinesAsync((Rose, 1));
        await OpenRenderedAsync("/cart");
        await Expect(Line(Rose).Locator("h3")).ToHaveTextAsync(evil);
        Assert.Equal(0, await Line(Rose).Locator("b, img[src='x']").CountAsync());
        Assert.Equal(0, await Line(Rose).Locator("h3 a").CountAsync()); // unsafe url is not turned into a link
        Assert.Null(await Page.EvaluateAsync<object?>("() => window.__pwned"));
    }
}
