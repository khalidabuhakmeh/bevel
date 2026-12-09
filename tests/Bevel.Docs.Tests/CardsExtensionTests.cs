using Bevel.Docs.Data.Markdown;

namespace Bevel.Docs.Tests;

public sealed class CardsExtensionTests
{
    [Fact]
    public void Renders_link_cards_with_icon_title_and_description()
    {
        var md =
            "::: cards\n- [Datasets](/content/datasets/){icon=database} — Load files into **typed** C#.\n- [Export](/deploy/exporting/) - Write static HTML.\n:::\n";
        var (html, _, d) = ExtensionHost.Render(md, new CardsExtension());
        Assert.Empty(d.Items);
        Assert.Contains("<ul class=\"cards\">", html);
        Assert.Equal(2, System.Text.RegularExpressions.Regex.Matches(html, "<li class=\"card\">").Count);
        Assert.Contains("<span class=\"icon\" aria-hidden=\"true\">database</span>", html);
        Assert.Contains("<span class=\"icon\" aria-hidden=\"true\">article</span>", html);
        Assert.Contains("href=\"/content/datasets/\"", html);
        Assert.Contains(">Datasets</a>", html);
        Assert.DoesNotContain("icon=", html);
        Assert.Contains("<p class=\"card__desc\">Load files into <strong>typed</strong> C#.</p>", html);
        Assert.Contains("<p class=\"card__desc\">Write static HTML.</p>", html);
        Assert.DoesNotContain("Read the guide", html);
    }

    [Fact]
    public void Cta_variant_adds_modifier_class_and_arrow()
    {
        var (html, _, d) = ExtensionHost.Render(
            "::: cards cta\n- [Start](/go/){icon=play_arrow} — Begin.\n:::\n", new CardsExtension());
        Assert.Empty(d.Items);
        Assert.Contains("<ul class=\"cards cards--cta\">", html);
        Assert.Contains("<span class=\"card__arrow\">", html);
        Assert.Contains(">arrow_forward</span>", html);
        Assert.DoesNotContain("card__arrow", ExtensionHost.Render("::: cards\n- [A](/a/) — b\n:::\n", new CardsExtension()).Html);
    }

    [Theory]
    [InlineData("::: cards\nJust text.\n:::\n")]
    [InlineData("::: cards\n- No link here\n:::\n")]
    [InlineData("::: cards\n- [Bad](/x/){icon=Not Valid} — d\n:::\n")]
    public void Malformed_input_is_an_error(string md)
    {
        var (_, _, d) = ExtensionHost.Render(md, new CardsExtension());
        Assert.Equal("DOCS012", d.Items.First().Code);
        Assert.True(d.Items.First().IsError);
    }

    [Fact]
    public void Unknown_icon_name_is_an_error_with_nearest_matches()
    {
        var diagnostics = new CollectingDiagnostics();
        var page = Pages.Make("a/p.md", "P");
        var ext = new CardsExtension();
        var md = "::: cards\n- [Install](/x/){icon=downlod} \u2014 d\n:::\n";
        var ctx = new DocsRenderContext(page, [page], diagnostics, _ => "download\nbolt\nlink\n");
        DocsMarkdown.Render(md, ctx, DocsMarkdown.CreatePipeline([ext]), [ext]);
        var e = Assert.Single(diagnostics.Items);
        Assert.Equal("DOCS012", e.Code);
        Assert.True(e.IsError);
        Assert.Contains("download", e.Message);
        Assert.True(e.Line > 0);
    }
}
