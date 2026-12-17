using Microsoft.Playwright;

namespace Bevel.Docs.UiTests;

/// <summary>Table rendering: unbroken code tokens and explicit horizontal scroll chrome only when tables overflow.</summary>
public abstract class TableScrollTestsBase(DocsSiteFixture site) : UiTest(site)
{
    private const string WrappedCodeCheck = """
        () => Array.from(document.querySelectorAll('.table-frame :is(th, td) code'))
            .filter(c => c.getClientRects().length > 1)
            .map(c => c.textContent)
        """;

    [Theory]
    [InlineData("/get-started/quickstart/")]
    [InlineData("/deploy/github-pages/")]
    public async Task Fitting_tables_keep_code_tokens_on_one_line_and_hide_scroll_bar(string path)
    {
        await Page.SetViewportSizeAsync(1440, 900);
        await Page.GotoAsync(Site.BaseUrl + path);

        var wrapped = await Page.EvaluateAsync<string[]>(WrappedCodeCheck);
        Assert.Empty(wrapped);

        var frame = Page.Locator(".table-frame").First;
        await Assertions.Expect(frame).ToBeVisibleAsync();
        Assert.Null(await frame.GetAttributeAsync("data-overflow"));
        await Assertions.Expect(frame.Locator(".table-frame__bar")).ToHaveCountAsync(0);
    }

    [Fact]
    public async Task Wide_table_shows_scroll_bar_and_buttons_scroll_horizontally()
    {
        await Page.SetViewportSizeAsync(1440, 900);
        await Page.GotoAsync(Site.BaseUrl + "/extensions/bevel-pagefind/options/");

        var wrapped = await Page.EvaluateAsync<string[]>(WrappedCodeCheck);
        Assert.Empty(wrapped);

        var frame = Page.Locator(".table-frame").First;
        var bar = frame.Locator(".table-frame__bar");
        var prev = bar.GetByRole(AriaRole.Button, new() { Name = "Scroll table left" });
        var next = bar.GetByRole(AriaRole.Button, new() { Name = "Scroll table right" });

        await Assertions.Expect(frame).ToHaveAttributeAsync("data-overflow", "true");
        await Assertions.Expect(frame).ToHaveAttributeAsync("data-scroll-left", "false");
        await Assertions.Expect(frame).ToHaveAttributeAsync("data-scroll-right", "true");
        await Assertions.Expect(bar).ToBeVisibleAsync();
        await Assertions.Expect(prev).ToBeDisabledAsync();
        await Assertions.Expect(next).ToBeEnabledAsync();

        await next.ClickAsync();
        await Assertions.Expect(frame).ToHaveAttributeAsync("data-scroll-left", "true");
        await Assertions.Expect(prev).ToBeEnabledAsync();

        await AssertNoSeriousA11yViolationsAsync(fullPage: true);
    }

    [Fact]
    public async Task Narrow_mobile_viewport_scrolls_quickstart_table_without_wrapping_tokens()
    {
        await Page.SetViewportSizeAsync(390, 844);
        await Page.GotoAsync(Site.BaseUrl + "/get-started/quickstart/");

        var wrapped = await Page.EvaluateAsync<string[]>(WrappedCodeCheck);
        Assert.Empty(wrapped);

        var frame = Page.Locator(".table-frame").First;
        await Assertions.Expect(frame).ToHaveAttributeAsync("data-overflow", "true");
        await Assertions.Expect(frame).ToHaveAttributeAsync("data-scroll-right", "true");
        await Assertions.Expect(frame.Locator(".table-frame__bar")).ToBeVisibleAsync();
    }
}

public sealed class TableScrollTestsLight(DocsSiteFixture site) : TableScrollTestsBase(site);

public sealed class TableScrollTestsDark(DocsSiteFixture site) : TableScrollTestsBase(site)
{
    public override ColorScheme Scheme => ColorScheme.Dark;
}
