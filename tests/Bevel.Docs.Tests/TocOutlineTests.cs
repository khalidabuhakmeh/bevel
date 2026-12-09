using Bevel.Docs.Data;

namespace Bevel.Docs.Tests;

public sealed class TocOutlineTests
{
    private static DocHeading H(int level, string id) => new(level, id, id);

    [Fact]
    public void H3s_nest_under_the_preceding_h2()
    {
        var groups = TocOutline.Group([H(2, "a"), H(3, "a1"), H(3, "a2"), H(2, "b"), H(2, "c"), H(3, "c1")]);

        Assert.Equal(["a", "b", "c"], groups.Select(g => g.Heading.Id));
        Assert.Equal(["a1", "a2"], groups[0].Children.Select(h => h.Id));
        Assert.Empty(groups[1].Children);
        Assert.Equal(["c1"], groups[2].Children.Select(h => h.Id));
    }

    [Fact]
    public void H3s_before_any_h2_stay_top_level()
    {
        var groups = TocOutline.Group([H(3, "x"), H(3, "y"), H(2, "a"), H(3, "a1")]);

        Assert.Equal(["x", "y", "a"], groups.Select(g => g.Heading.Id));
        Assert.Empty(groups[0].Children);
        Assert.Empty(groups[1].Children);
        Assert.Equal(["a1"], groups[2].Children.Select(h => h.Id));
    }

    [Fact]
    public void Only_long_outlines_with_both_levels_collapse()
    {
        var shortList = Enumerable.Range(0, TocOutline.CollapseThreshold).Select(i => H(i % 2 == 0 ? 2 : 3, $"h{i}")).ToList();
        var longList = shortList.Append(H(3, "extra")).ToList();
        var longFlat = Enumerable.Range(0, TocOutline.CollapseThreshold + 5).Select(i => H(2, $"h{i}")).ToList();
        var longOnlyH3 = Enumerable.Range(0, TocOutline.CollapseThreshold + 5).Select(i => H(3, $"h{i}")).ToList();

        Assert.False(TocOutline.ShouldCollapse(shortList));
        Assert.True(TocOutline.ShouldCollapse(longList));
        Assert.False(TocOutline.ShouldCollapse(longFlat));
        Assert.False(TocOutline.ShouldCollapse(longOnlyH3));
    }
}
