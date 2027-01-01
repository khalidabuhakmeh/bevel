using Microsoft.Playwright;

namespace Bevel.Docs.UiTests;

public sealed class JsonLdVisualizerUiTests(DocsSiteFixture site) : UiTest(site)
{
    [Fact]
    public async Task Renders_graph_switches_presets_merges_broken_html_and_exports_bevel_csharp()
    {
        var consoleErrors = new List<string>();
        var pageErrors = new List<string>();
        Page.Console += (_, msg) => { if (msg.Type == "error") consoleErrors.Add(msg.Text); };
        Page.PageError += (_, err) => pageErrors.Add(err);

        await Page.GotoAsync(Site.VisualizerUrl, new() { WaitUntil = WaitUntilState.NetworkIdle });

        var app = Page.Locator("[data-jlv-app]");
        await Assertions.Expect(app).ToBeVisibleAsync();
        await Assertions.Expect(Page.Locator("[data-jlv-fallback]")).ToBeHiddenAsync();

        // Default blog-post preset renders connected SVG graph with zero issues
        var svg = Page.Locator(".jlv__stage svg");
        await Assertions.Expect(svg).ToBeVisibleAsync();
        Assert.Equal(5, await Page.Locator(".jlv__stage svg .jlv-node").CountAsync());
        await Assertions.Expect(Page.GetByRole(AriaRole.Tab, new() { Name = "Checks (OK)" })).ToBeVisibleAsync();

        // Click a node to open inspector
        await Page.Locator(".jlv__stage svg .jlv-node").First.ClickAsync();
        await Assertions.Expect(Page.Locator(".jlv__inspector")).ToContainTextAsync("@id");

        // Switch to Broken graph preset and verify hazards are detected
        await Page.GetByRole(AriaRole.Button, new() { Name = "Broken graph (fix me)" }).ClickAsync();
        await Assertions.Expect(Page.Locator(".jlv__issue-list")).ToContainTextAsync("BEVEL123");
        await Assertions.Expect(Page.Locator(".jlv__issue-list")).ToContainTextAsync("BEVEL122");
        await Assertions.Expect(Page.Locator(".jlv__issue-list")).ToContainTextAsync("REF");
        await Assertions.Expect(Page.Locator(".jlv__stage svg .jlv-node.is-missing")).ToHaveCountAsync(1);

        // Merge into @graph resolves the 2-block warning and escapes raw </script>
        await Page.GetByRole(AriaRole.Button, new() { Name = "Merge into @graph" }).ClickAsync();
        await Assertions.Expect(Page.Locator(".jlv__status")).ToContainTextAsync("Merged 2 blocks into one @graph");

        // Verify Search preview tab
        await Page.GetByRole(AriaRole.Tab, new() { Name = "Search preview" }).ClickAsync();
        await Assertions.Expect(Page.Locator(".jlv__serp-title")).ToBeVisibleAsync();

        // Verify Safe JSON-LD tab escapes '<'
        await Page.GetByRole(AriaRole.Tab, new() { Name = "Safe JSON-LD" }).ClickAsync();
        await Assertions.Expect(Page.Locator("#jlv-panel-jsonld .jlv__code")).ToContainTextAsync("\\u003C/script\\u003E");

        // Verify Bevel C# tab emits AddBevelStructuredData and StructuredDataNode
        await Page.GetByRole(AriaRole.Tab, new() { Name = "Bevel C#" }).ClickAsync();
        await Assertions.Expect(Page.Locator("#jlv-panel-bevel .jlv__code")).ToContainTextAsync("AddBevelStructuredData");
        await Assertions.Expect(Page.Locator("#jlv-panel-bevel .jlv__code")).ToContainTextAsync("<StructuredDataNode");

        // Switch to Product preset and verify Merchant checks toggle appears
        await Page.GetByRole(AriaRole.Button, new() { Name = "Product & reviews" }).ClickAsync();
        await Assertions.Expect(Page.GetByLabel("Merchant checks")).ToBeVisibleAsync();

        Assert.Empty(pageErrors);
        Assert.Empty(consoleErrors);
    }
}
