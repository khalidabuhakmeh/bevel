using Bevel.SocialCards.Internal;

namespace Bevel.SocialCards.Tests;

public sealed class SocialCardLayoutMergeTests
{
    private static readonly SocialCardLayout Card = new() { ShowTags = false };
    private static readonly SocialCardLayout Mapping = new() { ShowTags = true, LogoPosition = SocialCardLogoPosition.TopRight, TitleMaxLines = 1 };
    private static readonly SocialCardLayout Site = new() { LogoPosition = SocialCardLogoPosition.None, TitleMaxLines = 2, ShowDate = false, DescriptionMaxLines = 4 };

    [Fact]
    public void Nothing_set_gives_builtin() =>
        Assert.Equal(new ResolvedSocialCardLayout(SocialCardLogoPosition.TopLeft, true, true, true, 3, 2), SocialCardLayoutMerge.Resolve());

    [Fact]
    public void Nulls_are_skipped() =>
        Assert.Equal(SocialCardLayoutMerge.Resolve(), SocialCardLayoutMerge.Resolve(null, null, new SocialCardLayout()));

    [Theory]
    [MemberData(nameof(Rows))]
    public void Per_member(string member, Func<ResolvedSocialCardLayout, object> read, object expected)
    {
        var r = SocialCardLayoutMerge.Resolve(Card, Mapping, Site);
        Assert.Equal(expected, read(r));
        _ = member;
    }

    public static TheoryData<string, Func<ResolvedSocialCardLayout, object>, object> Rows() => new()
    {
        { "ShowTags: card beats mapping", r => r.ShowTags, false },
        { "LogoPosition: mapping beats site", r => r.LogoPosition, SocialCardLogoPosition.TopRight },
        { "TitleMaxLines: mapping beats site", r => r.TitleMaxLines, 1 },
        { "ShowDate: site beats built-in", r => r.ShowDate, false },
        { "DescriptionMaxLines: site beats built-in", r => r.DescriptionMaxLines, 4 },
        { "ShowFooter: built-in", r => r.ShowFooter, true },
    };

    [Fact]
    public void Card_showTags_false_changes_only_that_member()
    {
        var baseline = SocialCardLayoutMerge.Resolve(Mapping, Site);
        var withCard = SocialCardLayoutMerge.Resolve(new SocialCardLayout { ShowTags = false }, Mapping, Site);
        Assert.Equal(baseline with { ShowTags = false }, withCard);
    }
}
