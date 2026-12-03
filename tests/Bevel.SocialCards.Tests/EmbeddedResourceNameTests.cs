namespace Bevel.SocialCards.Tests;

public sealed class EmbeddedResourceNameTests
{
    [Fact]
    public void Bundled_styles_backgrounds_and_font_have_forward_slash_logical_names()
    {
        var names = typeof(SocialCardData).Assembly.GetManifestResourceNames();
        Assert.DoesNotContain(names, n => n.Contains('\\'));
        string[] styles = ["bevel", "blueprint", "geometric", "gradient", "mesh", "minimal-dark", "minimal-light"];
        foreach (var s in styles) Assert.Contains($"/_card/bevel/styles/{s}/style.css", names);
        Assert.Equal(4, names.Count(n => n.EndsWith("/background.png", StringComparison.Ordinal)));
        Assert.Contains("/_card/bevel/fonts/Inter.woff2", names);
        Assert.Contains("/_card/bevel/social-card.css", names);
    }
}
