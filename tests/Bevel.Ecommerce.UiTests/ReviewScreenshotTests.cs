using Microsoft.Playwright;

namespace Bevel.Ecommerce.UiTests;

/// <summary>
/// Writes desktop and mobile screenshots (light and dark) of the main pages and states for human review into
/// artifacts/ecommerce-review/{desktop|mobile}/{light|dark}/NN-name.png, and asserts nothing overflows horizontally.
/// </summary>
[Trait("Category", "Screenshots")]
public sealed class ReviewScreenshotTests(EcommerceSiteFixture site) : ShopTest(site)
{
    public static readonly string OutDir = Path.Combine(EcommerceSiteFixture.RepoRoot, "artifacts", "ecommerce-review");

    private static readonly (string name, string path, string state)[] Shots =
    [
        ("01-home", "/", ""),
        ("02-shop", "/shop", ""),
        ("03-category-softgels", "/categories/softgels", ""),
        ("04-product-in-stock", "/products/vesper-rose-capsules", ""),
        ("05-product-sold-out", "/products/cedar-grain-capsules", ""),
        ("06-cart-empty", "/cart", "empty"),
        ("07-cart-filled", "/cart", "filled"),
        ("08-checkout", "/checkout", "filled"),
        ("09-checkout-failed", "/checkout?fail", "failed"),
        ("10-confirmation-empty", "/checkout/confirmation", ""),
        ("11-credits", "/credits", ""),
        ("12-not-found", "/definitely-missing", ""),
    ];

    public static IEnumerable<TheoryDataRow<string, string, bool, bool>> Cases() =>
        from s in Shots from mobile in new[] { false, true } from dark in new[] { false, true }
        select new TheoryDataRow<string, string, bool, bool>(s.name, s.name, mobile, dark);

    [Theory, MemberData(nameof(Cases))]
    public async Task Capture_and_check_no_horizontal_overflow(string name, string _, bool mobile, bool dark)
    {
        var shot = Shots.Single(s => s.name == name);
        await Page.SetViewportSizeAsync(mobile ? 390 : 1440, mobile ? 844 : 900);
        await Page.EmulateMediaAsync(new() { ColorScheme = dark ? ColorScheme.Dark : ColorScheme.Light });
        if (shot.state is "filled" or "failed") await SeedLinesAsync((Rose, 2), (Gold, 1), (Amber, 1));
        if (shot.path.StartsWith("/c")) await OpenRenderedAsync(shot.path);
        else await GoAsync(shot.path);
        if (shot.state == "failed")
        {
            await Page.Locator("#ack").CheckAsync();
            await Page.Locator("[data-place-order]").ClickAsync();
            await Expect(Page.Locator("[data-checkout-status]")).ToBeVisibleAsync();
        }
        await Page.EvaluateAsync("() => document.fonts.ready");
        await Page.WaitForLoadStateAsync(LoadState.NetworkIdle);

        var overflow = await Page.EvaluateAsync<int>("() => document.documentElement.scrollWidth - document.documentElement.clientWidth");
        Assert.True(overflow <= 0, $"{name} {(mobile ? "mobile" : "desktop")}: page scrolls horizontally by {overflow}px");

        var dir = Path.Combine(OutDir, mobile ? "mobile" : "desktop", dark ? "dark" : "light");
        Directory.CreateDirectory(dir);
        await Page.ScreenshotAsync(new() { Path = Path.Combine(dir, name + ".png"), FullPage = true });
        AssertNoPageErrors();
    }
}
