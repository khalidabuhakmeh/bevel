using Microsoft.Playwright;

namespace Bevel.Ecommerce.UiTests;

/// <summary>Regression for the dark chip at a filled button's cut corner; also writes zoomed captures to artifacts/ecommerce-review/buttons.</summary>
[Trait("Category", "Screenshots")]
public sealed class ButtonStyleTests(EcommerceSiteFixture site) : ShopTest(site)
{
    [Theory, InlineData(false), InlineData(true)]
    public async Task Filled_buttons_have_no_corner_overlay_and_ghost_keeps_its_diagonal(bool dark)
    {
        await Page.EmulateMediaAsync(new() { ColorScheme = dark ? ColorScheme.Dark : ColorScheme.Light });
        await GoAsync(Product("vesper-rose-capsules"));
        var add = Page.Locator("[data-add-to-cart]").First;
        await Expect(add).ToBeVisibleAsync();
        await Page.EvaluateAsync("() => { const a = document.createElement('a'); a.className = 'btn btn--ghost'; a.id = 'ghost-probe'; a.href = '#'; a.textContent = 'Keep browsing'; document.querySelector('[data-add-to-cart]').insertAdjacentElement('afterend', a); }");
        var ghost = Page.Locator("#ghost-probe");

        const string Js = "(e, p) => getComputedStyle(e, p).content";
        Assert.Equal("none", await add.EvaluateAsync<string>(Js, "::after"));
        Assert.Equal("\"\"", await ghost.EvaluateAsync<string>(Js, "::after"));

        var dir = Path.Combine(ReviewScreenshotTests.OutDir, "buttons");
        Directory.CreateDirectory(dir);
        var t = dark ? "dark" : "light";
        await Page.EvaluateAsync("() => document.fonts.ready");
        var actions = Page.Locator(".product__actions").First;
        var pb = (await actions.BoundingBoxAsync())!;
        var area = new Clip { X = pb.X - 12, Y = pb.Y - 12, Width = pb.Width + 24, Height = pb.Height + 24 };
        await Page.ScreenshotAsync(new() { Path = Path.Combine(dir, $"after-{t}.png"), Clip = area });

        await Page.Keyboard.PressAsync("Tab");
        await add.FocusAsync();
        await Page.Keyboard.PressAsync("Shift+Tab");
        await Page.Keyboard.PressAsync("Tab");
        await Expect(add).ToBeFocusedAsync();
        Assert.Equal("none", await add.EvaluateAsync<string>("e => getComputedStyle(e).clipPath"));
        await Page.ScreenshotAsync(new() { Path = Path.Combine(dir, $"after-{t}-focus.png"), Clip = area });
        AssertNoPageErrors();
    }
}
