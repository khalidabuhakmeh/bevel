using Bevel.Docs.Data;

namespace Bevel.Docs.Tests;

public sealed class SponsorResolverTests
{
    private static readonly SponsorMessage[] Messages =
    [
        new("default", "D", "d"),
        new("deploy", "Deploy", "b", ["/deploy/"]),
        new("ext", "Ext", "b", ["/extensions/"]),
        new("cards", "Cards", "b", ["/extensions/bevel-socialcards/"])
    ];

    private static string? Id(string? sponsor, string url) => SponsorResolver.Resolve(Messages, sponsor, url)?.Id;

    [Fact]
    public void Front_matter_id_wins_over_the_url()
        => Assert.Equal("deploy", Id("deploy", "/extensions/x/"));

    [Theory]
    [InlineData("none")]
    [InlineData("false")]
    [InlineData("None")]
    public void None_or_false_hides_the_card(string value)
        => Assert.Null(Id(value, "/deploy/x/"));

    [Fact]
    public void Longest_prefix_wins()
    {
        Assert.Equal("cards", Id(null, "/extensions/bevel-socialcards/setup/"));
        Assert.Equal("ext", Id(null, "/extensions/bevel-csv/"));
    }

    [Fact]
    public void No_match_falls_back_to_the_default()
        => Assert.Equal("default", Id(null, "/"));

    [Fact]
    public void Unknown_id_falls_back_to_url_matching()
    {
        Assert.Equal("deploy", Id("nope", "/deploy/a/"));
        Assert.Equal("default", Id("nope", "/other/"));
    }

    [Fact]
    public void Href_defaults_to_github_sponsors_and_honors_override()
    {
        Assert.Equal(SponsorMessage.DefaultUrl, Messages[0].Href);
        Assert.Equal("https://x.test/", (Messages[0] with { Url = "https://x.test/" }).Href);
    }
}
