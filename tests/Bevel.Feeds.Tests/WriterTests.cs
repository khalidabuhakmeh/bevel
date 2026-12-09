using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Xml.Linq;
using Bevel.Feeds.Internal;

namespace Bevel.Feeds.Tests;

public sealed class WriterTests
{
    private static readonly XNamespace Atom = "http://www.w3.org/2005/Atom";
    private static readonly XNamespace Content = "http://purl.org/rss/1.0/modules/content/";

    [Fact]
    public void Rss_HasRequiredChannelElements_AndEscapedContent()
    {
        var doc = XDocument.Parse(RssWriter.Write(Samples.Resolve()));
        var ch = doc.Root!.Element("channel")!;
        Assert.Equal("My Blog", ch.Element("title")!.Value);
        Assert.Equal("https://example.com/repo/", ch.Element("link")!.Value);
        Assert.Equal("All about things", ch.Element("description")!.Value);
        Assert.Equal("https://example.com/repo/feed", ch.Element(Atom + "link")!.Attribute("href")!.Value);
        Assert.Equal("self", ch.Element(Atom + "link")!.Attribute("rel")!.Value);
        var items = ch.Elements("item").ToList();
        Assert.Equal("Tue, 05 Mar 2024 05:30:15 GMT", items[0].Element("pubDate")!.Value);
        Assert.Equal("ann@example.com (Ann)", items[0].Element("author")!.Value);
        Assert.Equal("true", items[0].Element("guid")!.Attribute("isPermaLink")!.Value);
        Assert.Equal("false", items[1].Element("guid")!.Attribute("isPermaLink")!.Value);
        Assert.Null(items[1].Element("author"));
        Assert.Equal("<p>a & b</p><script>x</script>", items[0].Element(Content + "encoded")!.Value);
        Assert.Contains("&lt;p&gt;a &amp; b&lt;/p&gt;", RssWriter.Write(Samples.Resolve()));
    }

    [Fact]
    public void Rss_SurvivesCdataEndAndControlChars()
    {
        var feed = new BevelFeed("T", [new BevelFeedItem("/a", "A") { ContentHtml = "x ]]> y\u0001z" }]);
        var xml = RssWriter.Write(Samples.Resolve(feed));
        var doc = XDocument.Parse(xml);
        Assert.Equal("x ]]> yz", doc.Descendants(Content + "encoded").Single().Value);
    }

    [Fact]
    public void Atom_HasRequiredElements()
    {
        var xml = AtomWriter.Write(Samples.Resolve());
        var doc = XDocument.Parse(xml);
        Assert.Equal(Atom + "feed", doc.Root!.Name);
        foreach (var e in new[] { "id", "title", "updated", "author" })
            Assert.NotNull(doc.Root.Element(Atom + e));
        Assert.Equal("2024-03-06T08:00:00Z", doc.Root.Element(Atom + "updated")!.Value);
        var entries = doc.Root.Elements(Atom + "entry").ToList();
        Assert.Equal(2, entries.Count);
        foreach (var e in entries)
        {
            Assert.NotNull(e.Element(Atom + "id"));
            Assert.NotNull(e.Element(Atom + "title"));
            Assert.Matches(@"^\d{4}-\d\d-\d\dT\d\d:\d\d:\d\dZ$", e.Element(Atom + "updated")!.Value);
        }

        Assert.Equal("html", entries[0].Element(Atom + "content")!.Attribute("type")!.Value);
        Assert.Equal("2024-03-05T05:30:15Z", entries[0].Element(Atom + "published")!.Value);
    }

    [Fact]
    public void Atom_AuthorFallback_IsFeedTitle_WhenEntriesLackAuthors()
    {
        var feed = new BevelFeed("T", [new BevelFeedItem("/a", "A") { Published = DateTimeOffset.UnixEpoch.AddYears(40) }]);
        var doc = XDocument.Parse(AtomWriter.Write(Samples.Resolve(feed)));
        Assert.Equal("T", doc.Root!.Element(Atom + "author")!.Element(Atom + "name")!.Value);
    }

    [Fact]
    public void Atom_WithoutAnyDate_ThrowsNamingRoute_NeverEpoch()
    {
        var feed = new BevelFeed("T", [new BevelFeedItem("/a", "A")]);
        var ex = Assert.Throws<InvalidOperationException>(() => AtomWriter.Write(Samples.Resolve(feed, "/atom.xml")));
        Assert.Contains("'/atom.xml'", ex.Message);
    }

    [Fact]
    public void Atom_ExplicitUpdated_WorksWithoutItemDates()
    {
        var feed = new BevelFeed("T", [new BevelFeedItem("/a", "A")])
            { Updated = new DateTimeOffset(2024, 5, 6, 7, 8, 9, TimeSpan.Zero) };
        var doc = XDocument.Parse(AtomWriter.Write(Samples.Resolve(feed)));
        Assert.Equal("2024-05-06T07:08:09Z", doc.Root!.Element(Atom + "entry")!.Element(Atom + "updated")!.Value);
    }

    [Fact]
    public void Json_IsValidJsonFeed11()
    {
        var json = JsonFeedWriter.Write(Samples.Resolve());
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        Assert.Equal("https://jsonfeed.org/version/1.1", root.GetProperty("version").GetString());
        Assert.Equal("https://example.com/repo/feed", root.GetProperty("feed_url").GetString());
        var items = root.GetProperty("items");
        Assert.Equal(JsonValueKind.String, items[0].GetProperty("id").ValueKind);
        Assert.Equal("2024-03-05T05:30:15Z", items[0].GetProperty("date_published").GetString());
        Assert.Equal("Only summary", items[1].GetProperty("content_text").GetString());
        Assert.Contains("\\u003Cscript", json);
        Assert.DoesNotContain("<script", json);
    }

    [Fact]
    public void Json_ContentFallsBackToTitle()
    {
        var json = JsonFeedWriter.Write(Samples.Resolve(new BevelFeed("T", [new BevelFeedItem("/a", "Only title")])));
        using var doc = JsonDocument.Parse(json);
        Assert.Equal("Only title", doc.RootElement.GetProperty("items")[0].GetProperty("content_text").GetString());
    }

    [Fact]
    public void Atom_ZeroItems_NoAuthors_EmitsFallbackFeedAuthor()
    {
        var feed = new BevelFeed("T", []) { Updated = new DateTimeOffset(2024, 1, 1, 0, 0, 0, TimeSpan.Zero) };
        var doc = XDocument.Parse(AtomWriter.Write(Samples.Resolve(feed)));
        Assert.Equal("T", doc.Root!.Element(Atom + "author")!.Element(Atom + "name")!.Value);
    }

    [Fact]
    public void Atom_AllEntriesHaveAuthors_NoFeedAuthor()
    {
        var feed = new BevelFeed("T", [new BevelFeedItem("/a", "A")
            { Published = DateTimeOffset.UnixEpoch.AddYears(40), Authors = [new BevelFeedAuthor("Ann")] }]);
        var doc = XDocument.Parse(AtomWriter.Write(Samples.Resolve(feed)));
        Assert.Null(doc.Root!.Element(Atom + "author"));
    }

    [Theory]
    [InlineData("not-an-email")]
    [InlineData("a@")]
    [InlineData("Ann <ann@example.com>")]
    public void Rss_InvalidEmail_OmitsAuthorAndManagingEditor(string email)
    {
        var feed = new BevelFeed("T", [new BevelFeedItem("/a", "A") { Authors = [new BevelFeedAuthor("Ann") { Email = email }] }])
            { Authors = [new BevelFeedAuthor("Own") { Email = email }] };
        var doc = XDocument.Parse(RssWriter.Write(Samples.Resolve(feed)));
        Assert.Empty(doc.Descendants("author"));
        Assert.Empty(doc.Descendants("managingEditor"));
    }

    [Fact]
    public void Rss_ValidEmail_WritesEmailAndName()
    {
        var doc = XDocument.Parse(RssWriter.Write(Samples.Resolve()));
        Assert.Equal("ann@example.com (Ann)", doc.Descendants("author").Single().Value);
        Assert.Equal("owner@example.com (Site Owner)", doc.Descendants("managingEditor").Single().Value);
    }

    [Fact]
    public void Output_IsGolden()
    {
        var feed = Samples.Resolve();
        Golden.Assert("rss.xml", RssWriter.Write(feed));
        Golden.Assert("atom.xml", AtomWriter.Write(feed));
        Golden.Assert("feed.json", JsonFeedWriter.Write(feed));
    }

    [Theory]
    [InlineData("tr-TR")]
    [InlineData("ar-SA")]
    [InlineData("th-TH")]
    public void Output_IsIdenticalAcrossCultures_AndHasNoBomOrCr(string culture)
    {
        string[] Render() =>
        [
            RssWriter.Write(Samples.Resolve()), AtomWriter.Write(Samples.Resolve()), JsonFeedWriter.Write(Samples.Resolve())
        ];

        var baseline = Render();
        var saved = (CultureInfo.CurrentCulture, CultureInfo.CurrentUICulture);
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.CurrentUICulture = new CultureInfo(culture);
            var other = Render();
            Assert.Equal(baseline, other);
            Assert.Equal(baseline, Render());
        }
        finally
        {
            (CultureInfo.CurrentCulture, CultureInfo.CurrentUICulture) = saved;
        }

        foreach (var text in baseline)
        {
            Assert.DoesNotContain('\r', text);
            Assert.NotEqual('\uFEFF', text[0]);
            Assert.EndsWith("\n", text);
        }

        Assert.StartsWith("<?xml version=\"1.0\" encoding=\"utf-8\"?>", baseline[0]);
    }
}
