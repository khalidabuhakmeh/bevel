using Bevel.Docs.Data;
using Bevel.Docs.Data.Markdown;

namespace Bevel.Docs.Tests;

public sealed class BadgeExtensionTests
{
    [Fact]
    public void Renders_since_and_named_badges_inline()
    {
        using var _ = DocsFeatures.OverrideShowSinceBadges(true);
        var (html, _, d) =
            ExtensionHost.Render("Added :since[0.5] and :badge[experimental], :badge[new], :badge[deprecated].\n",
                new BadgeExtension());
        Assert.Empty(d.Items);
        Assert.Contains(
            "<span class=\"badge badge--since\"><span class=\"icon\" aria-hidden=\"true\">history</span>Since 0.5</span>",
            html);
        Assert.Contains("badge--experimental\"><span class=\"icon\" aria-hidden=\"true\">science</span>Experimental",
            html);
        Assert.Contains("badge--new\"><span class=\"icon\" aria-hidden=\"true\">new_releases</span>New", html);
        Assert.Contains("badge--deprecated\"><span class=\"icon\" aria-hidden=\"true\">block</span>Deprecated", html);
        Assert.StartsWith("<p>Added ", html);
    }

    [Fact]
    public void Unknown_badge_is_an_error()
    {
        var (_, _, d) = ExtensionHost.Render("Line one\n\nText :badge[beta] here\n", new BadgeExtension());
        var e = Assert.Single(d.Items);
        Assert.Equal("DOCS016", e.Code);
        Assert.Equal(3, e.Line);
    }

    [Fact]
    public void Bad_version_is_an_error()
    {
        var (_, _, d) = ExtensionHost.Render(":since[soon]\n", new BadgeExtension());
        Assert.Equal("DOCS016", Assert.Single(d.Items).Code);
    }

    [Fact]
    public void Colons_and_code_spans_are_left_alone()
    {
        var (html, _, d) = ExtensionHost.Render("Time 10:30 and `:since[x]` and :smile:\n", new BadgeExtension());
        Assert.Empty(d.Items);
        Assert.Contains("10:30", html);
        Assert.Contains("<code>:since[x]</code>", html);
    }

    [Fact]
    public void Hidden_since_marker_is_consumed_without_leaking_or_double_space()
    {
        Assert.False(DocsFeatures.ShowSinceBadges);
        var (html, _, d) = ExtensionHost.Render("Read files :since[0.5] now :badge[new].\n\nEnd :since[0.5]\n",
            new BadgeExtension());
        Assert.Empty(d.Items);
        Assert.DoesNotContain("badge--since", html);
        Assert.DoesNotContain(":since", html);
        Assert.DoesNotContain("  ", html);
        Assert.Contains("<p>Read files now ", html);
        Assert.Contains("<p>End</p>", html);
        Assert.Contains("badge--new", html);
    }

    [Fact]
    public void Hidden_since_marker_still_validates_the_version()
    {
        var (_, _, d) = ExtensionHost.Render(":since[soon]\n", new BadgeExtension());
        Assert.Equal("DOCS016", Assert.Single(d.Items).Code);
    }
}
