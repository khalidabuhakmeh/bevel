using Bevel.Feeds.Internal;

namespace Bevel.Feeds.Tests;

public sealed class FeedNormalizerTests
{
    private static ResolvedFeed Resolve(BevelFeed feed, string route = "/rss.xml", BevelOptions? options = null) =>
        FeedNormalizer.Normalize(feed, route, new FakeLinks("/repo"), options ?? Samples.Options(pathBase: "/repo"));

    private static BevelFeed One(BevelFeedItem item) => new("T", [item]);

    [Fact]
    public void PathBase_IsNotAppliedTwice()
    {
        var r = Resolve(One(new BevelFeedItem("/repo/posts/a", "A")));
        Assert.Equal("https://example.com/repo/posts/a", r.Items[0].Url);
        Assert.Equal("https://example.com/repo/rss.xml", r.SelfUrl);
        Assert.Equal("https://example.com/repo/", r.Link);
        Assert.True(r.Items[0].IdIsUrl);
    }

    [Fact]
    public void AbsoluteUrl_IsUnchanged()
    {
        var r = Resolve(One(new BevelFeedItem("https://other.example/x", "A")));
        Assert.Equal("https://other.example/x", r.Items[0].Url);
    }

    [Fact]
    public void MaxItems_TakesFirstN_AndDoesNotValidateTheRest()
    {
        var items = new[] { new BevelFeedItem("/a", "A"), new BevelFeedItem("/b", "B"), new BevelFeedItem("/c", "") };
        var r = Resolve(new BevelFeed("T", items) { MaxItems = 2 });
        Assert.Equal(["https://example.com/a", "https://example.com/b"], r.Items.Select(i => i.Url));
    }

    [Fact]
    public void Defaults_DescriptionFallsBackToTitle()
    {
        Assert.Equal("T", Resolve(new BevelFeed("T", [])).Description);
    }

    [Fact]
    public void Dates_AreNormalizedToUtc_AndFeedUpdatedIsLatestItem()
    {
        var r = Resolve(new BevelFeed("T",
        [
            new BevelFeedItem("/a", "A") { Published = new DateTimeOffset(2024, 1, 1, 5, 0, 0, TimeSpan.FromHours(5)) },
            new BevelFeedItem("/b", "B") { Updated = new DateTimeOffset(2024, 1, 2, 1, 0, 0, TimeSpan.FromHours(2)) }
        ]));
        Assert.Equal(TimeSpan.Zero, r.Items[0].Published!.Value.Offset);
        Assert.Equal(new DateTimeOffset(2024, 1, 1, 0, 0, 0, TimeSpan.Zero), r.Items[0].Published);
        Assert.Equal(new DateTimeOffset(2024, 1, 1, 23, 0, 0, TimeSpan.Zero), r.Updated);
    }

    [Fact]
    public void ExplicitFeedUpdated_Wins()
    {
        var u = new DateTimeOffset(2020, 1, 1, 0, 0, 0, TimeSpan.Zero);
        var r = Resolve(new BevelFeed("T", [new BevelFeedItem("/a", "A") { Published = u.AddYears(3) }]) { Updated = u });
        Assert.Equal(u, r.Updated);
    }

    public static TheoryData<string> Bad => new()
    {
        "javascript:alert(1)", "relative/path", "//cdn.example/x", "ftp://x/y"
    };

    [Theory]
    [MemberData(nameof(Bad))]
    public void InvalidUrl_ThrowsWithRoute(string url)
    {
        var ex = Assert.Throws<InvalidOperationException>(() => Resolve(One(new BevelFeedItem(url, "A"))));
        Assert.Contains("'/rss.xml'", ex.Message);
    }

    [Fact]
    public void DuplicateIds_Throw()
    {
        var ex = Assert.Throws<InvalidOperationException>(() => Resolve(new BevelFeed("T",
            [new BevelFeedItem("/a", "A") { Id = "x" }, new BevelFeedItem("/b", "B") { Id = "x" }])));
        Assert.Contains("'/rss.xml'", ex.Message);
        Assert.Contains("duplicate", ex.Message);
    }

    [Fact]
    public void EmptyItemTitle_Throws()
    {
        var ex = Assert.Throws<InvalidOperationException>(() => Resolve(One(new BevelFeedItem("/a", " "))));
        Assert.Contains("'/rss.xml'", ex.Message);
    }

    [Fact]
    public void EmptyItemUrl_Throws()
    {
        Assert.Throws<InvalidOperationException>(() => Resolve(One(new BevelFeedItem("", "A"))));
    }

    [Fact]
    public void EmptyFeedTitle_Throws()
    {
        Assert.Throws<InvalidOperationException>(() => Resolve(new BevelFeed("", [])));
    }

    [Fact]
    public void MaxItemsBelowOne_Throws()
    {
        Assert.Throws<InvalidOperationException>(() => Resolve(new BevelFeed("T", []) { MaxItems = 0 }));
    }

    [Fact]
    public void MissingSiteUrl_ThrowsWithRoute()
    {
        var ex = Assert.Throws<InvalidOperationException>(() =>
            Resolve(new BevelFeed("T", []), "/rss.xml", new BevelOptions()));
        Assert.Contains("'/rss.xml'", ex.Message);
        Assert.Contains("SiteUrl", ex.Message);
    }

    [Fact]
    public void NegativeEnclosureLength_Throws()
    {
        Assert.Throws<InvalidOperationException>(() => Resolve(One(new BevelFeedItem("/a", "A")
            { Enclosure = new BevelFeedEnclosure("/f", "x/y", -1) })));
    }

    [Fact]
    public void Route_IsNormalized()
    {
        Assert.Equal("https://example.com/repo/rss.xml", Resolve(new BevelFeed("T", []), "rss.xml/").SelfUrl);
    }

    [Fact]
    public void FeedTitle_OnlyControlChars_IsEmpty()
    {
        var ex = Assert.Throws<InvalidOperationException>(() => Resolve(new BevelFeed("\u0001\u0002", [])));
        Assert.Contains("'/rss.xml'", ex.Message);
        Assert.Contains("Title is empty", ex.Message);
    }

    [Fact]
    public void ItemTitle_OnlyControlChars_IsEmpty()
    {
        var ex = Assert.Throws<InvalidOperationException>(() => Resolve(One(new BevelFeedItem("/a", " \u0001"))));
        Assert.Contains("'/rss.xml'", ex.Message);
        Assert.Contains("empty Title", ex.Message);
    }
}
