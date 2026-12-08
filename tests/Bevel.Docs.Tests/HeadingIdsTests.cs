using Bevel.Docs.Data;
using Bevel.Docs.Data.Markdown;

namespace Bevel.Docs.Tests;

public sealed class HeadingIdsTests
{
    [Fact]
    public void Since_badge_is_not_part_of_id_or_toc_text_but_still_renders()
    {
        using var _ = DocsFeatures.OverrideShowSinceBadges(true);
        var (html, toc, d) = ExtensionHost.Render("## Report problems :since[0.2]\n\n### Sub :badge[new] part\n",
            new BadgeExtension());
        Assert.Empty(d.Items);
        Assert.Collection(toc,
            h =>
            {
                Assert.Equal("Report problems", h.Text);
                Assert.Equal("report-problems", h.Id);
            },
            h =>
            {
                Assert.Equal("Sub part", h.Text.Replace("  ", " "));
                Assert.Equal("sub-part", h.Id);
            });
        Assert.Contains("id=\"report-problems\"", html);
        Assert.Contains("badge--since", html);
    }

    [Fact]
    public void Badge_only_difference_gives_same_slug_base()
    {
        var (_, toc, _) = ExtensionHost.Render("## Same :since[0.2]\n\n## Same\n", new BadgeExtension());
        Assert.Equal(["same", "same-1"], toc.Select(static h => h.Id));
    }

    [Fact]
    public void Full_pipeline_strips_badges_and_inline_html_from_ids()
    {
        var diag = new CollectingDiagnostics();
        var page = Pages.Make("a/p.md", "P");
        var r = DocsMarkdown.Render("## Next release <Since Version=\"0.2\" />\n\n## Read files :since[0.2]\n",
            new DocsRenderContext(page, [page], diag));
        Assert.Equal(["next-release", "read-files"], r.Headings.Select(static h => h.Id));
        Assert.Equal(["Next release", "Read files"], r.Headings.Select(static h => h.Text));
    }
}
