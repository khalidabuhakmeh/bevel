using System.Text.Json;
using Deque.AxeCore.Commons;
using Deque.AxeCore.Playwright;
using Microsoft.Playwright;
using Microsoft.Playwright.Xunit.v3;

namespace Bevel.Ecommerce.UiTests;

/// <summary>Base for browser tests against the exported store: skips without Chromium, records JS errors, helpers for the cart.</summary>
[Collection(EcommerceSiteCollection.Name)]
[Trait("Category", "UI")]
public abstract class ShopTest(EcommerceSiteFixture site) : PageTest
{
    public const string CartKey = "bevel-bottle:/shop-demo:cart:v1";
    public const string OrderKey = "bevel-bottle:/shop-demo:order:v1";
    public const string Rose = "BB-ROSE-60", Glass = "BB-GLASS-90", Gold = "BB-GOLD-60", Amber = "BB-AMBER-90", Field = "BB-FIELD-60", Cedar = "BB-CEDAR-60";

    protected EcommerceSiteFixture Site { get; } = site;
    protected List<string> PageErrors { get; } = [];

    public virtual ColorScheme Scheme => ColorScheme.Light;
    public virtual bool JavaScript => true;

    public override async ValueTask InitializeAsync()
    {
        BrowserAvailability.EnsureOrSkip();
        await base.InitializeAsync();
        Page.PageError += (_, e) => PageErrors.Add(e);
        await Context.Tracing.StartAsync(new() { Screenshots = true, Snapshots = true, Sources = false });
    }

    public override async ValueTask DisposeAsync()
    {
        if (BrowserAvailability.ChromiumInstalled)
        {
            var dir = Path.Combine(EcommerceSiteFixture.RepoRoot, "artifacts", "ecommerce-test-results");
            Directory.CreateDirectory(dir);
            var name = string.Concat((TestContext.Current.Test?.TestDisplayName ?? "test").Select(c => char.IsLetterOrDigit(c) ? c : '_'));
            if (name.Length > 120) name = name[..120];
            var failed = TestContext.Current.TestState?.Result == TestResult.Failed;
            await Context.Tracing.StopAsync(failed ? new() { Path = Path.Combine(dir, name + ".zip") } : new());
            if (failed) await Page.ScreenshotAsync(new() { Path = Path.Combine(dir, name + ".png"), FullPage = true });
        }
        await base.DisposeAsync();
    }

    public override BrowserNewContextOptions ContextOptions() => new()
    {
        ColorScheme = Scheme,
        JavaScriptEnabled = JavaScript,
        ReducedMotion = ReducedMotion.Reduce,
        ViewportSize = new() { Width = 1280, Height = 900 },
    };

    protected string Url(string path) => Site.Url(path);
    protected Task GoAsync(string path) => Page.GotoAsync(Url(path));
    protected string Product(string slug) => "/products/" + slug;

    // ---- storage ---------------------------------------------------------------------------------------------------

    /// <summary>Puts raw text (or removes the key when null) into localStorage for the site origin, then leaves the page on /shop.</summary>
    protected async Task SeedAsync(string? raw, string key = CartKey)
    {
        await GoAsync("/credits"); // any page that does not render the cart
        await Page.EvaluateAsync("([k, v]) => { if (v === null) localStorage.removeItem(k); else localStorage.setItem(k, v); }", new[] { key, raw });
    }

    protected static string Cart(params (string sku, int qty)[] lines) =>
        JsonSerializer.Serialize(lines.Select(l => new { sku = l.sku, qty = l.qty }));

    protected Task SeedLinesAsync(params (string sku, int qty)[] lines) => SeedAsync(Cart(lines));

    protected Task<string?> StoredAsync(string key = CartKey) => Page.EvaluateAsync<string?>("k => localStorage.getItem(k)", key);

    protected async Task<List<(string sku, int qty)>> StoredLinesAsync()
    {
        var raw = await StoredAsync();
        if (raw is null) return [];
        return JsonDocument.Parse(raw).RootElement.EnumerateArray()
            .Select(e => (e.GetProperty("sku").GetString()!, e.GetProperty("qty").GetInt32())).ToList();
    }

    // ---- page helpers ----------------------------------------------------------------------------------------------

    /// <summary>Navigates to a cart-script page and waits until the script replaced the loading shell.</summary>
    protected async Task OpenRenderedAsync(string path)
    {
        await GoAsync(path);
        await Page.Locator("[data-cart-loading]").WaitForAsync(new() { State = WaitForSelectorState.Detached });
    }

    protected ILocator Line(string sku) => Page.Locator($"[data-cart-line=\"{sku}\"]");
    protected ILocator Qty(string sku) => Page.Locator($"[data-qty-input=\"{sku}\"]");
    protected ILocator Badge => Page.Locator("[data-cart-count]").First;
    protected ILocator Notices => Page.Locator(".notices");
    protected ILocator Totals(string which) => Page.Locator($".cart-summary .totals {which}");

    protected async Task<List<(string sku, int qty)>> RenderedLinesAsync()
    {
        var lines = new List<(string, int)>();
        foreach (var l in await Page.Locator("[data-cart-line]").AllAsync())
            lines.Add((await l.GetAttributeAsync("data-cart-line") ?? "", int.Parse(await l.Locator("[data-qty-input]").InputValueAsync())));
        return lines;
    }

    protected async Task SetQtyRawAsync(string sku, string value) =>
        await Qty(sku).EvaluateAsync("(el, v) => { el.value = v; el.dispatchEvent(new Event('change', { bubbles: true })); }", value);

    protected static string CatalogJson(IEnumerable<object> products, int maxQuantity = 10, int maxLines = 20) =>
        JsonSerializer.Serialize(new
        {
            schema = 1, currency = "USD", locale = "en-US", maxQuantity, maxLines,
            shipping = new { name = "Demo standard shipping", flatRateCents = 600, freeOverCents = 7500 },
            products,
        });

    protected Task RouteCatalogAsync(string body, int status = 200, string contentType = "application/json") =>
        Page.RouteAsync("**/catalog.json", r => r.FulfillAsync(new() { Status = status, Body = body, ContentType = contentType }));

    protected async Task AddFromProductPageAsync(string slug, string sku)
    {
        await GoAsync(Product(slug));
        await Page.Locator($"[data-product-page] [data-add-to-cart][data-sku=\"{sku}\"]").ClickAsync();
        await Page.Locator("[data-add-status]").Filter(new() { HasNotTextString = "" }).WaitForAsync();
    }

    protected void AssertNoPageErrors() => Assert.True(PageErrors.Count == 0, "page errors: " + string.Join(" | ", PageErrors));

    /// <summary>Runs axe on the whole page (local, no network) and fails on serious/critical violations.</summary>
    protected async Task AssertNoSeriousA11yViolationsAsync()
    {
        // The Pagefind search trigger is covered by its own test so one component does not hide every other result.
        var result = await Page.RunAxe(new AxeRunContext { Exclude = [new AxeSelector(".pf-trigger-btn")] });
        var bad = result.Violations.Where(v => v.Impact is "serious" or "critical").ToList();
        Assert.True(bad.Count == 0, "axe violations:\n" + string.Join("\n", bad.Select(v =>
            $"[{v.Impact}] {v.Id}: {v.Help} ({v.Nodes.Length} nodes) e.g. {v.Nodes.FirstOrDefault()?.Target}")));
    }
}
