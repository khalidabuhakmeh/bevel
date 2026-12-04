using System.Text.Json;
using Bevel.StructuredData;
using Bevel.StructuredData.Internal;

namespace Bevel.StructuredData.Tests;

public class NodeTests
{
    private sealed class Links(string site, string pathBase) : ISiteLinks
    {
        public string To(object item) => throw new NotSupportedException();
        public string To<TPage>(object itemOrRouteValues) where TPage : Microsoft.AspNetCore.Components.IComponent => throw new NotSupportedException();
        public string To<TPage>() where TPage : Microsoft.AspNetCore.Components.IComponent => throw new NotSupportedException();
        public string Asset(string path) => pathBase + path;
        public string AbsoluteUrl(string url) => url.StartsWith('/') ? site + url : url;
    }

    private static readonly ISiteLinks L = new Links("https://example.com", "/docs");

    private static (string Json, NodeWriteContext Ctx) Write(StructuredDataNode n, bool export = false)
    {
        var ctx = new NodeWriteContext(L, export);
        return (JsonLdSerializer.Serialize(NodeWriter.Write(n, ctx)), ctx);
    }

    [Fact]
    public void IdsAreAbsoluteWithPathBase()
    {
        Assert.Equal("https://example.com/docs/#website", StructuredDataIds.WebSite(L));
        Assert.Equal("https://example.com/docs/#organization", StructuredDataIds.Organization(L));
        Assert.Equal("https://example.com/docs/p/a#article", StructuredDataIds.Article(L, "/p/a"));
        Assert.Equal("https://example.com/p/a#breadcrumb", StructuredDataIds.Breadcrumb(L, "https://example.com/p/a#x"));
        Assert.Equal("https://example.com/docs/e#event", StructuredDataIds.Event(L, "/e"));
        Assert.Equal("https://example.com/docs/#person-jane-doe", StructuredDataIds.Person(L, " Jane Doe "));
        Assert.Equal("https://example.com/docs/me#person", StructuredDataIds.PersonFromUrl(L, "/me"));
        Assert.Throws<ArgumentException>(() => StructuredDataIds.Person(L, ""));
    }

    [Fact]
    public void WebSiteAndOrganizationExactJson()
    {
        var org = new OrganizationNode { Id = StructuredDataIds.Organization(L), Name = "Acme", Logo = "/logo.png", SameAs = ["https://x.com/acme"] };
        Assert.Equal("{\"@type\":\"Organization\",\"@id\":\"https://example.com/docs/#organization\",\"name\":\"Acme\",\"logo\":\"https://example.com/docs/logo.png\",\"sameAs\":[\"https://x.com/acme\"]}".Replace("[\"https://x.com/acme\"]", "\"https://x.com/acme\""),
            Write(org).Json);
        var site = new WebSiteNode { Id = StructuredDataIds.WebSite(L), Name = "S", Url = "/", Publisher = new NodeRef(StructuredDataIds.Organization(L)) };
        Assert.Equal("{\"@type\":\"WebSite\",\"@id\":\"https://example.com/docs/#website\",\"name\":\"S\",\"url\":\"https://example.com/docs/\",\"publisher\":{\"@id\":\"https://example.com/docs/#organization\"}}",
            Write(site).Json);
        var withDesc = site with { Description = "About S" };
        Assert.Equal("{\"@type\":\"WebSite\",\"@id\":\"https://example.com/docs/#website\",\"name\":\"S\",\"description\":\"About S\",\"url\":\"https://example.com/docs/\",\"publisher\":{\"@id\":\"https://example.com/docs/#organization\"}}",
            Write(withDesc).Json);
    }

    [Fact]
    public void ArticleExactJson()
    {
        var a = new ArticleNode
        {
            Type = ArticleType.BlogPosting, Headline = "H", Url = "/p", Images = ["/i.png"],
            DatePublished = new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.FromHours(-5)),
            DateModified = new DateOnly(2026, 2, 3),
            Authors = [new PersonNode { Name = "Jane" }, new NodeRef("https://example.com/#person-x")],
            Keywords = ["a", "b"], WordCount = 10, InLanguage = "en",
        };
        Assert.Equal("{\"@type\":\"BlogPosting\",\"headline\":\"H\",\"url\":\"https://example.com/docs/p\",\"image\":\"https://example.com/docs/i.png\"," +
                     "\"datePublished\":\"2026-01-02T03:04:05-05:00\",\"dateModified\":\"2026-02-03\"," +
                     "\"author\":[{\"@type\":\"Person\",\"name\":\"Jane\"},{\"@id\":\"https://example.com/#person-x\"}]," +
                     "\"keywords\":\"a, b\",\"wordCount\":10,\"inLanguage\":\"en\"}", Write(a).Json);
    }

    [Fact]
    public void PersonProfileBreadcrumbPlaceExactJson()
    {
        Assert.Equal("{\"@type\":\"Person\",\"name\":\"J\",\"jobTitle\":\"Dev\"}", Write(new PersonNode { Name = "J", JobTitle = "Dev" }).Json);
        var pp = new ProfilePageNode { Url = "/me", MainEntity = new PersonNode { Name = "J" }, DateCreated = new DateOnly(2020, 1, 1) };
        Assert.Equal("{\"@type\":\"ProfilePage\",\"url\":\"https://example.com/docs/me\",\"dateCreated\":\"2020-01-01\",\"mainEntity\":{\"@type\":\"Person\",\"name\":\"J\"}}", Write(pp).Json);
        var bc = new BreadcrumbNode { Items = [new("Home", "/"), new("Post")] };
        Assert.Equal("{\"@type\":\"BreadcrumbList\",\"itemListElement\":[{\"@type\":\"ListItem\",\"position\":1,\"name\":\"Home\",\"item\":\"https://example.com/docs/\"},{\"@type\":\"ListItem\",\"position\":2,\"name\":\"Post\"}]}", Write(bc).Json);
        var place = new PlaceNode { Name = "Hall", Address = new PostalAddressNode { StreetAddress = "1 Main", AddressCountry = "US" } };
        Assert.Equal("{\"@type\":\"Place\",\"name\":\"Hall\",\"address\":{\"@type\":\"PostalAddress\",\"streetAddress\":\"1 Main\",\"addressCountry\":\"US\"}}", Write(place).Json);
    }

    [Fact]
    public void EventExactJsonDefaultsToOffline()
    {
        var e = new EventNode
        {
            Name = "Conf", StartDate = new DateTimeOffset(2026, 5, 1, 9, 0, 0, TimeSpan.Zero), Location = new PlaceNode { Name = "Hall" },
            Status = EventStatus.Scheduled,
        };
        Assert.Equal("{\"@type\":\"Event\",\"name\":\"Conf\",\"startDate\":\"2026-05-01T09:00:00\\u002B00:00\",\"eventAttendanceMode\":\"https://schema.org/OfflineEventAttendanceMode\"," +
                     "\"eventStatus\":\"https://schema.org/EventScheduled\",\"location\":{\"@type\":\"Place\",\"name\":\"Hall\"}}", Write(e).Json);
        var mixed = Write(e with { AttendanceMode = EventAttendanceMode.Mixed, OnlineUrl = "https://example.com/live" }).Json;
        Assert.Contains("\"VirtualLocation\"", mixed);
        Assert.Contains("MixedEventAttendanceMode", mixed);
    }

    [Fact]
    public void ExtraCannotOverrideIdOrType()
    {
        var n = new PersonNode
        {
            Id = "https://example.com/#p", Name = "J",
            Extra = new Dictionary<string, object?> { ["@id"] = "https://evil.test/", ["@type"] = "Thing", ["knowsAbout"] = "x</script>" },
        };
        var (json, ctx) = Write(n);
        using var doc = JsonDocument.Parse(json);
        Assert.Equal("Person", doc.RootElement.GetProperty("@type").GetString());
        Assert.Equal("https://example.com/#p", doc.RootElement.GetProperty("@id").GetString());
        Assert.Equal("x</script>", doc.RootElement.GetProperty("knowsAbout").GetString());
        Assert.Equal(2, ctx.Diagnostics.Count(d => d.Code == "BEVEL120" && !d.IsError));
        Assert.DoesNotContain('<', json);
    }

    [Theory]
    [InlineData("javascript:alert(1)")]
    [InlineData("data:text/html,x")]
    [InlineData("//evil.test/x")]
    [InlineData("https://a.test/\\x")]
    [InlineData("https://a.test/x\r\ny")]
    [InlineData("ftp://a.test/")]
    [InlineData("relative/path")]
    public void BadUrlsThrowInExportAndAreDroppedLive(string url)
    {
        var ex = Assert.Throws<BevelStructuredDataException>(() => Write(new PersonNode { Url = url }, export: true));
        Assert.Equal("BEVEL119", ex.Code);
        var (json, ctx) = Write(new PersonNode { Name = "J", Url = url });
        Assert.Equal("{\"@type\":\"Person\",\"name\":\"J\"}", json);
        Assert.Contains(ctx.Diagnostics, d => d.IsError && d.Code == "BEVEL119");
        Assert.DoesNotContain('\r', ctx.Diagnostics[0].Message);
    }

    private static string Date(SchemaDate d, TimeZoneInfo? tz, out NodeWriteContext ctx)
    {
        ctx = new NodeWriteContext(L, false);
        return DateFormatter.Format(d, tz, ctx, "startDate")!;
    }

    [Fact]
    public void DateFormats()
    {
        Assert.Equal("2026-03-04", Date(new DateOnly(2026, 3, 4), null, out _));
        Assert.Equal("2026-03-04T05:06:07+02:00", Date(new DateTimeOffset(2026, 3, 4, 5, 6, 7, 999, TimeSpan.FromHours(2)), null, out _));
        Assert.Equal("2026-03-04T05:06:07Z", Date(new DateTime(2026, 3, 4, 5, 6, 7, DateTimeKind.Utc), null, out var c1));
        Assert.Empty(c1.Diagnostics);
    }

    [Fact]
    public void UnspecifiedWithoutZoneWarnsAndHasNoOffset()
    {
        var s = Date(new DateTime(2026, 3, 4, 5, 6, 7, DateTimeKind.Unspecified), null, out var ctx);
        Assert.Equal("2026-03-04T05:06:07", s);
        Assert.Single(ctx.Diagnostics, d => d.Code == "BEVEL121" && !d.IsError);
        Date(new DateTime(2026, 3, 4, 5, 6, 7, DateTimeKind.Local), null, out var ctx2);
        Assert.Single(ctx2.Diagnostics);
    }

    private static TimeZoneInfo? Ny()
    {
        try { return TimeZoneInfo.FindSystemTimeZoneById("America/New_York"); } catch (TimeZoneNotFoundException) { return null; }
    }

    [Fact]
    public void UnspecifiedWithZoneComputesOffsetAcrossDst()
    {
        var tz = Ny();
        if (tz is null) return;
        Assert.Equal("2026-01-15T12:00:00-05:00", Date(new DateTime(2026, 1, 15, 12, 0, 0), tz, out var c));
        Assert.Empty(c.Diagnostics);
        Assert.Equal("2026-07-15T12:00:00-04:00", Date(new DateTime(2026, 7, 15, 12, 0, 0), tz, out _));
        // DST start 2026-03-08 02:00 -> 03:00: just before and just after.
        Assert.Equal("2026-03-08T01:59:00-05:00", Date(new DateTime(2026, 3, 8, 1, 59, 0), tz, out _));
        Assert.Equal("2026-03-08T03:00:00-04:00", Date(new DateTime(2026, 3, 8, 3, 0, 0), tz, out _));
    }

    [Fact]
    public void EventUsesItsTimeZone()
    {
        var tz = Ny();
        if (tz is null) return;
        var (json, ctx) = Write(new EventNode { StartDate = new DateTime(2026, 7, 1, 10, 0, 0), TimeZone = tz });
        Assert.Contains("\"startDate\":\"2026-07-01T10:00:00-04:00\"", json);
        Assert.Empty(ctx.Diagnostics);
    }
}

public class DiagnosticTextTests
{
    [Fact]
    public void RedactsUserinfoAndQueryValuesKeepsFragment()
    {
        var s = DiagnosticText.Safe("https://user:secret@example.com/p?token=abc&x=1#article");
        Assert.Equal("https://***@example.com/p?token=***&x=***#article", s);
        Assert.DoesNotContain("secret", s);
        Assert.DoesNotContain("abc", s);
    }

    [Fact]
    public void RedactsRelativeQuery() => Assert.Equal("/p?k=***", DiagnosticText.Safe("/p?k=v"));

    [Fact]
    public void TruncatesLongValues()
    {
        var s = DiagnosticText.Safe(new string('a', 10_000));
        Assert.Equal(new string('a', 200) + "…(+9800 chars)", s);
    }

    [Fact]
    public void EscapesControlCharacters()
    {
        var s = DiagnosticText.Safe("a\r\nb\u2028c\u2029d\te\u0085\u007f");
        Assert.Equal("a\\u000D\\u000Ab\\u2028c\\u2029d\\u0009e\\u0085\\u007F", s);
        Assert.Equal("(null)", DiagnosticText.Safe(null));
    }

    [Fact]
    public void EscapeDoesNotSplitAtTruncation()
    {
        var s = DiagnosticText.Safe(new string('a', 198) + "\n\n\n");
        Assert.DoesNotMatch(@"\\u[0-9A-F]{0,3}…", s);
    }
}
