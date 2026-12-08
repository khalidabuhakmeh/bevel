using Bevel.Docs.Data.Markdown;

namespace Bevel.Docs.Tests;

public sealed class StackedHeadingsTests
{
    private static List<(bool IsError, string Code, string Message, string? File, int Line)> Run(string md)
        => ExtensionHost.Render(md, new StackedHeadingsExtension(), new StepsExtension(), new TabsExtension()).Item3.Items;

    [Fact]
    public void Heading_followed_by_heading_fails_with_text_and_line()
    {
        var e = Assert.Single(Run("# T\n\nLead.\n\n## Parent\n### Child\n\nText.\n"), i => i.Code == "DOCS036");
        Assert.True(e.IsError);
        Assert.Contains("Parent", e.Message);
        Assert.Contains("add a sentence", e.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(5, e.Line);
    }

    [Fact]
    public void Heading_followed_by_steps_fails()
    {
        var d = Run("## Quick start\n\n::: steps\n### One\nDo it.\n:::\n");
        Assert.Contains(d, i => i.Code == "DOCS036" && i.Message.Contains("Quick start") && i.Message.Contains("steps"));
    }

    [Fact]
    public void Consecutive_step_titles_without_a_body_fail()
    {
        var d = Run("## Guide\n\nIntro.\n\n::: steps\n### One\n### Two\nDo it.\n:::\n");
        Assert.Contains(d, i => i.Code == "DOCS036" && i.Message.Contains("One"));
    }

    [Fact]
    public void A_sentence_between_headings_passes()
    {
        Assert.Empty(Run("## Parent\n\nTwo options follow.\n\n### Child\n\nText.\n\n## Guide\n\nPick:\n\n::: steps\n### One\nDo it.\n:::\n"));
    }

    [Fact]
    public void Tabs_are_exempt()
    {
        Assert.Empty(Run("## Pick\n\n::: tabs\n### A\nOne.\n\n### B\nTwo.\n:::\n"));
        Assert.Empty(Run("## Pick\n::: tabs\n### A\nOne.\n### B\nTwo.\n:::\n"));
    }

    [Fact]
    public void Heading_followed_by_html_or_a_list_passes()
    {
        Assert.Empty(Run("## A\n<div>x</div>\n\n## B\n- one\n- two\n"));
    }
}
