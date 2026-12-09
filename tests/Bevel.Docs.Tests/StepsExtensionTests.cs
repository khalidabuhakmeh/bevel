using Bevel.Docs.Data.Markdown;

namespace Bevel.Docs.Tests;

public sealed class StepsExtensionTests
{
    [Fact]
    public void Each_h3_becomes_a_numbered_step_and_stays_out_of_the_toc()
    {
        var md = "## Guide\n\n::: steps\n### Install\nRun `dotnet new`.\n\n### Build\nRun it.\n:::\n";
        var (html, toc, d) = ExtensionHost.Render(md, new StepsExtension());
        Assert.Empty(d.Items);
        Assert.Contains("<ol class=\"steps\">", html);
        Assert.Equal(2, System.Text.RegularExpressions.Regex.Matches(html, "<li class=\"step\">").Count);
        Assert.Contains("<span class=\"step__badge\" aria-hidden=\"true\">01</span>", html);
        Assert.Contains("<span class=\"step__badge\" aria-hidden=\"true\">02</span>", html);
        Assert.Contains("<h3 class=\"step__title\" id=\"install\">Install<a class=\"heading-anchor\" href=\"#install\"",
            html.Replace(" id=\"install\" class=\"step__title\"", " class=\"step__title\" id=\"install\""));
        Assert.Contains("<code>dotnet new</code>", html);
        Assert.Equal(["guide"], toc.Select(t => t.Id));
    }

    [Fact]
    public void Content_before_the_first_heading_is_an_error()
    {
        var (_, _, d) = ExtensionHost.Render("::: steps\nText first.\n\n### One\n:::\n", new StepsExtension());
        var e = Assert.Single(d.Items);
        Assert.Equal("DOCS011", e.Code);
        Assert.True(e.IsError);
    }

    [Fact]
    public void Empty_container_is_an_error()
    {
        var (_, _, d) = ExtensionHost.Render("::: steps\n:::\n", new StepsExtension());
        Assert.Equal("DOCS011", Assert.Single(d.Items).Code);
    }

    [Fact]
    public void Step_headings_get_a_hover_anchor_to_their_own_id_and_stay_out_of_the_toc()
    {
        var md = "## Guide\n\n::: steps\n### Install\nText.\n\n### Install\nAgain.\n:::\n\n### Plain\n";
        var (html, toc, d) = ExtensionHost.Render(md, new StepsExtension());
        Assert.Empty(d.Items);
        Assert.Contains("href=\"#install\" aria-label=\"Link to Install\"", html);
        Assert.Contains("href=\"#install-1\"", html);
        Assert.Contains("<span class=\"icon\" aria-hidden=\"true\">link</span></a></h3>", html);
        // Ids unchanged, a plain heading gets no anchor, and only non-step headings reach the TOC.
        Assert.Equal(2, System.Text.RegularExpressions.Regex.Matches(html, "class=\"heading-anchor\"").Count);
        Assert.Equal(["guide", "plain"], toc.Select(t => t.Id));
    }
}
