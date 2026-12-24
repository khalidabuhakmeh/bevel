using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using Microsoft.Playwright;

namespace Bevel.Docs.UiTests;

/// <summary>
/// Runs the docs site live (ASPNETCORE_ENVIRONMENT=Development, loopback) on a free port so the dev toolbar and /_bevel can be tested
/// in a real browser. Started lazily once per run; tests skip when browsers are unavailable.
/// </summary>
public sealed class DevServerFixture : IAsyncLifetime
{
    private Process? _proc;
    public string BaseUrl { get; private set; } = "";

    public async ValueTask InitializeAsync()
    {
        if (!BrowserAvailability.ChromiumInstalled) return;
        var l = new TcpListener(IPAddress.Loopback, 0); l.Start();
        var port = ((IPEndPoint)l.LocalEndpoint).Port; l.Stop();
        BaseUrl = $"http://127.0.0.1:{port}";
        var psi = new ProcessStartInfo("dotnet", $"run --project docs/Bevel.Docs --no-launch-profile --urls {BaseUrl}")
        { WorkingDirectory = DocsSiteFixture.RepoRoot, RedirectStandardOutput = true, RedirectStandardError = true };
        psi.Environment["ASPNETCORE_ENVIRONMENT"] = "Development";
        _proc = Process.Start(psi)!;
        _ = _proc.StandardOutput.ReadToEndAsync(); _ = _proc.StandardError.ReadToEndAsync();
        using var http = new HttpClient();
        var deadline = DateTime.UtcNow.AddMinutes(3);
        while (DateTime.UtcNow < deadline)
        {
            if (_proc.HasExited) throw new InvalidOperationException("Dev docs server exited early.");
            try { if ((await http.GetAsync(BaseUrl + "/")).IsSuccessStatusCode) return; } catch { /* not up yet */ }
            await Task.Delay(500);
        }
        throw new TimeoutException("Dev docs server did not start.");
    }

    public ValueTask DisposeAsync()
    {
        try { if (_proc is { HasExited: false }) _proc.Kill(true); } catch { /* best effort */ }
        return ValueTask.CompletedTask;
    }
}

[CollectionDefinition(Name)]
public sealed class DevServerCollection : ICollectionFixture<DevServerFixture>
{
    public const string Name = "dev-server";
}

[Collection(DevServerCollection.Name)]
[Trait("Category", "UI")]
public abstract class DevToolsToolbarBase(DevServerFixture dev) : Microsoft.Playwright.Xunit.v3.PageTest
{
    public virtual ColorScheme Scheme => ColorScheme.Light;

    public override async ValueTask InitializeAsync()
    {
        BrowserAvailability.EnsureOrSkip();
        await base.InitializeAsync();
    }

    public override BrowserNewContextOptions ContextOptions() => new()
    {
        ColorScheme = Scheme,
        ViewportSize = new() { Width = 1300, Height = 900 },
    };

    private List<string> CaptureErrors()
    {
        var errors = new List<string>();
        Page.PageError += (_, e) => errors.Add("pageerror: " + e);
        Page.Console += (_, m) => { if (m.Type == "error") errors.Add("console: " + m.Text); };
        Page.RequestFailed += (_, r) =>
        {
            if (r.Url.EndsWith("/_bevel/live", StringComparison.OrdinalIgnoreCase) && r.Failure == "net::ERR_ABORTED") return;
            errors.Add("requestfailed: " + r.Url);
        };
        return errors;
    }

    private static string? ShotsDir => Environment.GetEnvironmentVariable("BEVEL_DEVTOOLS_SHOTS");

    private async Task ShotAsync(string name)
    {
        if (ShotsDir is { Length: > 0 } d)
        {
            Directory.CreateDirectory(d);
            await Page.ScreenshotAsync(new() { Path = Path.Combine(d, $"{name}-{Scheme.ToString().ToLowerInvariant()}.png") });
        }
    }

    private async Task FocusHostAsync(ILocator host)
    {
        await Page.EvaluateAsync("() => { document.body.focus(); }");
        for (var i = 0; i < 400; i++)
        {
            await Page.Keyboard.PressAsync("Tab");
            if (await host.EvaluateAsync<bool>("e => e.matches(':focus-within')")) return;
        }
        Assert.Fail("Could not tab into the toolbar.");
    }

    [Fact]
    public async Task Toolbar_is_present_interactive_and_keyboard_operable()
    {
        var errors = CaptureErrors();
        await Page.GotoAsync(dev.BaseUrl + "/");
        var host = Page.Locator("bevel-devtools");
        await Assertions.Expect(host).ToHaveCountAsync(1);
        await Assertions.Expect(host).ToHaveAttributeAsync("data-pagefind-ignore", "");
        await Assertions.Expect(host).ToHaveAttributeAsync("data-state", "collapsed");
        await Page.WaitForTimeoutAsync(1500); // let the badges load
        await ShotAsync("toolbar-collapsed");

        await FocusHostAsync(host);
        await Page.Keyboard.PressAsync("Tab"); // gem is not focusable; first badge or link
        // Activate the first focusable control that opens a panel (badge buttons precede the /_bevel link).
        for (var i = 0; i < 6 && await host.GetAttributeAsync("data-state") != "open"; i++)
        {
            await Page.Keyboard.PressAsync("Enter");
            if (await host.GetAttributeAsync("data-state") == "open") break;
            await Page.Keyboard.PressAsync("Tab");
        }
        await Assertions.Expect(host).ToHaveAttributeAsync("data-state", "open");
        await Page.WaitForTimeoutAsync(400); // let the open animation finish
        await ShotAsync("toolbar-expanded");

        await Page.Keyboard.PressAsync("Escape");
        await Assertions.Expect(host).ToHaveAttributeAsync("data-state", "collapsed");

        await Page.Keyboard.PressAsync("Alt+Shift+B");
        await Assertions.Expect(host).ToHaveAttributeAsync("data-state", "hidden");
        await ShotAsync("toolbar-hidden");
        await Page.ReloadAsync(); // hidden state persists via localStorage
        await Assertions.Expect(host).ToHaveAttributeAsync("data-state", "hidden");
        await Page.Keyboard.PressAsync("Alt+Shift+B");
        await Assertions.Expect(host).ToHaveAttributeAsync("data-state", "collapsed");

        Assert.Empty(errors);
    }

    [Theory]
    [InlineData(1440, 900)]
    [InlineData(390, 800)]
    public async Task Toolbar_cards_never_overflow_horizontally(int width, int height)
    {
        await Page.SetViewportSizeAsync(width, height);
        await Page.GotoAsync(dev.BaseUrl + "/");
        var host = Page.Locator("bevel-devtools");
        await Assertions.Expect(host).ToHaveCountAsync(1);
        await Page.WaitForTimeoutAsync(1500);
        var opened = 0;
        // The shadow root is closed: open each panel in turn with the keyboard and read the host's data-overflow state hook.
        for (var k = 0; k < 8; k++)
        {
            await Page.GotoAsync(dev.BaseUrl + "/");
            await Assertions.Expect(host).ToHaveCountAsync(1);
            await Page.WaitForTimeoutAsync(1500);
            await FocusHostAsync(host);
            for (var i = 0; i < k; i++) await Page.Keyboard.PressAsync("Tab");
            await Page.Keyboard.PressAsync("Enter");
            await Page.WaitForTimeoutAsync(300);
            if (await Page.EvaluateAsync<string?>("() => document.querySelector('bevel-devtools')?.getAttribute('data-state') ?? null") != "open") break; // past the last panel (Enter hit a link)
            opened++;
            await Page.WaitForTimeoutAsync(500);
            Assert.Equal("none", await host.GetAttributeAsync("data-overflow"));
            Assert.False(await Page.EvaluateAsync<bool>("() => document.documentElement.scrollWidth > document.documentElement.clientWidth"));
            await ShotAsync($"toolbar-open-{width}-{k}");
        }
        Assert.True(opened >= 3, $"expected several panels to open, opened {opened}");
    }

    [Fact]
    public async Task Inline_image_is_a_new_tab_link_and_a_broken_image_shows_an_error()
    {
        var errors = CaptureErrors();
        await Page.GotoAsync(dev.BaseUrl + "/_bevel");
        var link = Page.Locator("a.bv-img").First;
        await Assertions.Expect(link).ToBeVisibleAsync();
        await Assertions.Expect(link).ToHaveAttributeAsync("target", "_blank");
        await Assertions.Expect(link).ToHaveAttributeAsync("rel", "noopener noreferrer");
        Assert.Equal(0, await Page.Locator("dialog").CountAsync());

        // Break the image: wait for the lazy-loaded original to settle first so replacing src does not abort an in-flight request.
        await link.ScrollIntoViewIfNeededAsync();
        await link.Locator("img").EvaluateAsync("e => e.complete ? null : new Promise(r => { e.addEventListener('load', r, { once: true }); e.addEventListener('error', r, { once: true }); })");
        await link.EvaluateAsync("e => e.closest('figure').id = 'broken-fig'");
        var fig = Page.Locator("#broken-fig");
        await link.Locator("img").EvaluateAsync("e => { e.src = '/definitely-missing-image.png'; }");
        var error = fig.Locator("p.bv-img-error");
        await Assertions.Expect(error).ToContainTextAsync("Could not load the image.");
        await Assertions.Expect(error.Locator("a")).ToHaveAttributeAsync("href", "/definitely-missing-image.png");
        Assert.DoesNotContain(errors, e => !e.Contains("404"));
    }

    private async Task<ILocator> OpenCardAsync()
    {
        await Page.GotoAsync(dev.BaseUrl + "/");
        var host = Page.Locator("bevel-devtools");
        await Assertions.Expect(host).ToHaveCountAsync(1);
        await Page.WaitForTimeoutAsync(1500);
        await FocusHostAsync(host);
        await Page.Keyboard.PressAsync("Tab");
        for (var i = 0; i < 6 && await host.GetAttributeAsync("data-state") != "open"; i++)
        {
            await Page.Keyboard.PressAsync("Enter");
            if (await host.GetAttributeAsync("data-state") == "open") break;
            await Page.Keyboard.PressAsync("Tab");
        }
        await Assertions.Expect(host).ToHaveAttributeAsync("data-state", "open");
        await Page.WaitForTimeoutAsync(300);
        return host;
    }

    [Fact]
    public async Task Open_card_moves_focus_inside_and_cycles_tab_within_it()
    {
        var host = await OpenCardAsync();
        await Assertions.Expect(host).ToHaveAttributeAsync("data-focus", "inside");
        for (var i = 0; i < 12; i++)
        {
            await Page.Keyboard.PressAsync("Tab");
            await Assertions.Expect(host).ToHaveAttributeAsync("data-focus", "inside");
        }
        for (var i = 0; i < 12; i++)
        {
            await Page.Keyboard.PressAsync("Shift+Tab");
            await Assertions.Expect(host).ToHaveAttributeAsync("data-focus", "inside");
        }
    }

    [Fact]
    public async Task Open_card_closes_on_outside_pointerdown_and_escape_returns_focus_to_the_badge()
    {
        var host = await OpenCardAsync();
        await Page.Mouse.ClickAsync(5, 450); // the page, outside the toolbar
        await Assertions.Expect(host).ToHaveAttributeAsync("data-state", "collapsed");

        host = await OpenCardAsync();
        await Page.Keyboard.PressAsync("Escape");
        await Assertions.Expect(host).ToHaveAttributeAsync("data-state", "collapsed");
        await Assertions.Expect(host).ToHaveAttributeAsync("data-focus", "outside");
        Assert.True(await host.EvaluateAsync<bool>("e => e.matches(':focus-within')")); // focus is on the badge
    }

    [Fact]
    public async Task Toolbar_does_not_affect_page_layout()
    {
        await Page.GotoAsync(dev.BaseUrl + "/");
        await Assertions.Expect(Page.Locator("bevel-devtools")).ToHaveCountAsync(1);
        await Page.WaitForTimeoutAsync(1000);
        var host = await Page.Locator("bevel-devtools").EvaluateAsync<string>(
            "e => { const c = getComputedStyle(e); return c.position + '|' + e.getBoundingClientRect().height; }");
        var scroll = await Page.EvaluateAsync<int>("() => document.documentElement.scrollHeight");
        await Page.Keyboard.PressAsync("Alt+Shift+B");
        await Page.WaitForTimeoutAsync(200);
        var scrollHidden = await Page.EvaluateAsync<int>("() => document.documentElement.scrollHeight");
        Assert.Equal(scrollHidden, scroll);
        Assert.EndsWith("|0", host, StringComparison.Ordinal); // host takes no space in flow; its UI is fixed-position
    }

    [Fact]
    public async Task Bevel_page_renders_all_panels_without_errors_or_csp_violations()
    {
        var errors = CaptureErrors();
        await Page.GotoAsync(dev.BaseUrl + "/_bevel");
        foreach (var h in new[] { "Build", "Routes", "Data", "Config", "Last export", "Diagnostics", "Structured data", "Search index", "Social cards" })
            await Assertions.Expect(Page.GetByRole(AriaRole.Heading, new() { Name = h, Exact = true })).ToBeVisibleAsync();
        await Assertions.Expect(Page.Locator("bevel-devtools")).ToHaveCountAsync(0); // no toolbar on its own page
        await ShotAsync("bevel-page");
        Assert.Empty(errors);
    }
}

public sealed class DevToolsToolbarLight(DevServerFixture dev) : DevToolsToolbarBase(dev);

public sealed class DevToolsToolbarDark(DevServerFixture dev) : DevToolsToolbarBase(dev)
{
    public override ColorScheme Scheme => ColorScheme.Dark;
}

/// <summary>The exported (production) docs site must carry no trace of the dev tools.</summary>
[Collection(DocsSiteCollection.Name)]
[Trait("Category", "UI")]
public sealed class DevToolsExportIsCleanTests(DocsSiteFixture site)
{
    // The docs legitimately *mention* `/_bevel` and the toolbar in prose and code samples (HTML-escaped), so look for
    // injected markup only: the toolbar element, the injected script tag's marker attribute, and asset/API URLs in attributes.
    private static readonly System.Text.RegularExpressions.Regex Injected = new(
        @"<bevel-devtools[\s>]|<[a-z][^<>]*\sdata-bevel-devtools[\s>=/]|\s(?:src|href|data-api)\s*=\s*[""']?[^""'\s>]*/_bevel(?:[/?#""'\s>]|$)",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    [Fact]
    public void Export_contains_no_injected_devtools_markup()
    {
        BrowserAvailability.EnsureOrSkip();
        var hits = new List<string>();
        var count = 0;
        foreach (var f in Directory.EnumerateFiles(site.SiteDirectory, "*", SearchOption.AllDirectories))
        {
            var ext = Path.GetExtension(f).ToLowerInvariant();
            if (ext is not (".html" or ".htm")) continue;
            count++;
            var m = Injected.Match(File.ReadAllText(f));
            if (m.Success) hits.Add($"{Path.GetRelativePath(site.SiteDirectory, f)}: {m.Value}");
        }
        foreach (var f in Directory.EnumerateFiles(site.SiteDirectory, "*", SearchOption.AllDirectories))
        {
            // Dev tools assets are embedded resources served only by the dev server; none may be exported.
            var name = Path.GetFileName(f);
            if (name is "toolbar.js" or "devtools.css") hits.Add($"{Path.GetRelativePath(site.SiteDirectory, f)}: dev tools asset");
        }
        Assert.True(count > 10, "export looked empty");
        Assert.Empty(hits);
        Assert.False(Directory.Exists(Path.Combine(site.SiteDirectory, "_bevel")));
    }
}
