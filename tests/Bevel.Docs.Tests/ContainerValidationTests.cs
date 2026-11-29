using Bevel.Docs.Data.Markdown;

namespace Bevel.Docs.Tests;

public sealed class ContainerValidationTests
{
    [Fact]
    public void Unknown_container_is_an_error_listing_known_names()
    {
        var steps = new StepsExtension();
        var (_, _, d) = ExtensionHost.Render("Hi\n\n::: stepz\nx\n:::\n", steps, new ContainerValidationExtension());
        var e = Assert.Single(d.Items);
        Assert.Equal("DOCS014", e.Code);
        Assert.Equal(3, e.Line);
        Assert.Contains("steps", e.Message);
    }

    [Fact]
    public void Known_containers_pass()
    {
        var (_, _, d) = ExtensionHost.Render("::: steps\n### A\nx\n:::\n", new StepsExtension(),
            new ContainerValidationExtension());
        Assert.Empty(d.Items);
    }

    [Fact]
    public void Other_extensions_can_register_names()
    {
        DocsContainers.Register("custom-test");
        var (_, _, d) = ExtensionHost.Render("::: custom-test\nx\n:::\n", new ContainerValidationExtension());
        Assert.Empty(d.Items);
    }
}
