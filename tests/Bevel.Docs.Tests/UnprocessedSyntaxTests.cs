using Bevel.Docs.Data;

namespace Bevel.Docs.Tests;

public class UnprocessedSyntaxTests
{
    private static List<string> Codes(string md)
    {
        var d = new CollectingDiagnostics();
        Pages.Build([Pages.Make("index.md", "Home", md: md)], d);
        return d.Items.Where(static i => i.Code == "DOCS007").Select(static i => i.Message).ToList();
    }

    [Fact]
    public void Literal_component_tag_in_a_list_item_is_DOCS007()
    {
        var msgs = Codes("- <Since Version=\"0.2\" />\n");
        Assert.Single(msgs);
        Assert.Contains("<Since Version=\"0.2\" />", msgs[0]);
    }

    [Fact]
    public void Literal_component_tag_in_a_paragraph_is_DOCS007() =>
        Assert.Single(Codes("Text <Since Version=\"0.2\" /> more.\n"));

    [Fact]
    public void Component_tag_in_code_does_not_fire()
    {
        Assert.Empty(Codes("Use `<Since Version=\"0.2\" />` here.\n\n```html\n<Since Version=\"0.2\" />\n```\n"));
    }
}
