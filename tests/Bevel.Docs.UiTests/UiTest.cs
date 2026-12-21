using Deque.AxeCore.Commons;
using Deque.AxeCore.Playwright;
using Microsoft.Playwright;
using Microsoft.Playwright.Xunit.v3;

namespace Bevel.Docs.UiTests;

/// <summary>Base for UI tests: skips without browsers, records a trace, saves a screenshot on failure.</summary>
[Collection(DocsSiteCollection.Name)]
[Trait("Category", "UI")]
public abstract class UiTest(DocsSiteFixture site) : PageTest
{
    protected DocsSiteFixture Site { get; } = site;

    public virtual ColorScheme Scheme => ColorScheme.Light;
    public virtual bool JavaScript => true;

    public override async ValueTask InitializeAsync()
    {
        BrowserAvailability.EnsureOrSkip();
        await base.InitializeAsync();
        await Context.RouteAsync("https://www.googletagmanager.com/**", r => r.FulfillAsync(new() { Status = 200, ContentType = "application/javascript", Body = "" }));
        await Context.Tracing.StartAsync(new() { Screenshots = true, Snapshots = true, Sources = false });
    }

    public override async ValueTask DisposeAsync()
    {
        if (BrowserAvailability.ChromiumInstalled)
        {
            var dir = Path.Combine(DocsSiteFixture.RepoRoot, "artifacts", "ui-test-results");
            Directory.CreateDirectory(dir);
            var name = TestContext.Current.Test?.TestDisplayName ?? "test";
            name = string.Concat(name.Select(c => char.IsLetterOrDigit(c) ? c : '_'));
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
        ViewportSize = new() { Width = 1300, Height = 900 },
        Permissions = ["clipboard-read", "clipboard-write"],
    };

    /// <summary>
    /// Runs axe (local, no network) and fails on serious/critical violations. Scoped to the builder (<c>[data-scb]</c>) by default,
    /// or the whole page with <paramref name="fullPage"/>. The sandboxed preview iframe is always excluded (it is a rendered image
    /// stand-in, and axe's cross-frame pass crashes the browser connection).
    /// </summary>
    protected async Task AssertNoSeriousA11yViolationsAsync(bool fullPage = false)
    {
        var context = new AxeRunContext { Exclude = [new AxeSelector("iframe")] };
        if (!fullPage) context.Include = [new AxeSelector("[data-scb]")];
        var result = await Page.RunAxe(context);
        var bad = result.Violations.Where(v => v.Impact is "serious" or "critical").ToList();
        Assert.True(bad.Count == 0, "axe violations:\n" + string.Join("\n", bad.Select(v =>
            $"[{v.Impact}] {v.Id}: {v.Help} ({v.Nodes.Length} nodes) e.g. {v.Nodes.FirstOrDefault()?.Target}")));
    }
}
