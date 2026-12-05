using Microsoft.Playwright;

namespace Bevel.Ecommerce.UiTests;

/// <summary>The store stays browsable and honest with JavaScript turned off.</summary>
public sealed class NoJavaScriptTests(EcommerceSiteFixture site) : ShopTest(site)
{
    public override bool JavaScript => false;

    [Fact]
    public async Task Home_shop_category_and_product_are_readable_and_linked()
    {
        await GoAsync("/");
        await Expect(Page.GetByRole(AriaRole.Heading, new() { Level = 1 })).ToBeVisibleAsync();
        await Page.Locator("nav[aria-label=Primary] a", new() { HasTextString = "Shop" }).ClickAsync();
        await Expect(Page).ToHaveURLAsync(new System.Text.RegularExpressions.Regex(@"/shop-demo/shop/?$"));
        await GoAsync("/shop");
        await Expect(Page.Locator("[data-product-card]")).ToHaveCountAsync(6);
        await Expect(Page.Locator("[data-product-card][data-sku='BB-ROSE-60'] .price")).ToContainTextAsync("$34.00");
        await Page.Locator("[data-product-card] h3 a").First.ClickAsync();
        await Expect(Page.Locator("[data-product-page] h1")).ToBeVisibleAsync();
        await Expect(Page.Locator("[data-product-page] .price")).ToContainTextAsync("$");
        await GoAsync("/categories/softgels");
        await Expect(Page.Locator("[data-product-card]")).ToHaveCountAsync(2);
        AssertNoPageErrors();
    }

    [Fact]
    public async Task Product_page_explains_that_the_cart_needs_JavaScript()
    {
        await GoAsync(Product("vesper-rose-capsules"));
        // Playwright keeps <noscript> content inert even with JavaScript disabled, so read its text instead of asserting visibility.
        Assert.Contains("The cart needs JavaScript", await Page.Locator("[data-product-page] noscript").TextContentAsync());
        await Expect(Page.Locator("[data-product-page] [data-add-to-cart]")).ToHaveCountAsync(1); // markup is there; CSS decides if it shows
        await Expect(Page.Locator("[data-product-page] a", new() { HasTextString = "View cart" })).ToBeVisibleAsync();
        await Expect(Page.Locator("[data-product-page] .price")).ToContainTextAsync("$34.00");
    }

    [Theory]
    [InlineData("/cart", "The cart needs JavaScript")]
    [InlineData("/checkout", "The demo checkout needs JavaScript")]
    [InlineData("/checkout/confirmation", "This page needs JavaScript")]
    public async Task Cart_checkout_and_confirmation_shells_fall_back_to_a_message_and_a_way_out(string path, string message)
    {
        await GoAsync(path);
        Assert.Contains(message, await Page.Locator("main noscript, #main noscript").First.TextContentAsync());
        await Expect(Page.Locator("[data-cart-loading]")).ToBeVisibleAsync(); // the static shell is what a no-JS visitor sees
        await Page.Locator("nav[aria-label=Primary] a", new() { HasTextString = "Shop" }).ClickAsync();
        await Expect(Page).ToHaveURLAsync(new System.Text.RegularExpressions.Regex(@"/shop-demo/shop/?$"));
        await Expect(Page.Locator("[data-product-card]")).ToHaveCountAsync(6);
    }

    [Fact]
    public async Task Not_found_page_still_works_without_JavaScript()
    {
        var res = await Page.GotoAsync(Url("/definitely-missing"));
        Assert.Equal(404, res!.Status);
        await Expect(Page.GetByRole(AriaRole.Link, new() { Name = "shop", Exact = false }).First).ToBeVisibleAsync();
    }
}
