using Bevel.Docs.Data.Markdown;

namespace Bevel.Docs.Tests;

public sealed class TabsExtensionTests
{
    [Fact]
    public void Renders_accessible_tablist_with_first_panel_visible()
    {
        var md = "::: tabs\n### macOS\nRun `brew`.\n\n== Windows\n\n```bash\nwinget install\n```\n:::\n";
        var (html, toc, d) = ExtensionHost.Render(md, new TabsExtension());
        Assert.Empty(d.Items);
        Assert.Contains("<div class=\"tabs__list\" role=\"tablist\">", html);
        Assert.Contains(
            "role=\"tab\" id=\"tabs-1-tab-1\" aria-controls=\"tabs-1-panel-1\" aria-selected=\"true\" tabindex=\"0\">macOS</button>",
            html);
        Assert.Contains(
            "id=\"tabs-1-tab-2\" aria-controls=\"tabs-1-panel-2\" aria-selected=\"false\" tabindex=\"-1\">Windows</button>",
            html);
        Assert.Contains(
            "<div class=\"tabs__panel\" role=\"tabpanel\" id=\"tabs-1-panel-1\" aria-labelledby=\"tabs-1-tab-1\" tabindex=\"0\">",
            html);
        Assert.Contains("id=\"tabs-1-panel-2\" aria-labelledby=\"tabs-1-tab-2\" tabindex=\"0\" hidden>", html);
        Assert.Contains("<code>brew</code>", html);
        Assert.Contains("winget install", html);
        Assert.Empty(toc);
    }

    [Fact]
    public void Second_group_gets_its_own_ids()
    {
        var (html, _, _) =
            ExtensionHost.Render("::: tabs\n### A\nx\n:::\n\n::: tabs\n### B\ny\n:::\n", new TabsExtension());
        Assert.Contains("id=\"tabs-1-panel-1\"", html);
        Assert.Contains("id=\"tabs-2-panel-1\"", html);
    }

    [Theory]
    [InlineData("::: tabs\nNo label.\n:::\n")]
    [InlineData("::: tabs\n:::\n")]
    public void Malformed_input_is_an_error(string md)
    {
        var (_, _, d) = ExtensionHost.Render(md, new TabsExtension());
        Assert.Equal("DOCS013", Assert.Single(d.Items).Code);
    }
}
