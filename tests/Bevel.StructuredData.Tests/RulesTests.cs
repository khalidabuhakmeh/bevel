using System.Text.Json;
using Bevel.StructuredData.Internal;

namespace Bevel.StructuredData.Tests;

public class RulesTests
{
    private const string Sentinel = "SENTINEL-CONTENT-9137";

    private static List<StructuredDataIssue> Run(string json)
    {
        using var doc = JsonDocument.Parse(json);
        return new JsonLdDocumentRules().Check(doc.RootElement).ToList();
    }

    private static bool Fires(string json, string code, string needle) =>
        Run(json).Any(i => i.Code == code && i.Message.Contains(needle));

    private const string Article = """{"@type":"BlogPosting","@id":"https://e.com/#a","headline":"H","author":{"name":"A"},"datePublished":"2026-01-01","dateModified":"2026-01-02","image":"https://e.com/i.png"}""";
    private const string Place = """{"@type":"Place","name":"V","address":"Somewhere"}""";
    private static string Event(string loc = Place) => $$$"""{"@type":"Event","@id":"https://e.com/#ev","name":"E","startDate":"2026-05-01","location":{{{loc}}},"description":"d","endDate":"2026-05-02","eventStatus":"EventScheduled","image":"i","offers":{"price":1,"priceCurrency":"USD","availability":"https://schema.org/InStock","url":"https://e.com/t"},"organizer":{"name":"o"},"performer":{"name":"p"}}""";

    [Fact]
    public void CompleteNodesProduceNoIssues()
    {
        Assert.Empty(Run(Article));
        Assert.Empty(Run(Event()));
        Assert.Empty(Run("""{"@type":"WebSite","name":"n","url":"https://e.com/"}"""));
        Assert.Empty(Run("""{"@type":"Organization","name":"n","logo":"https://e.com/l.png"}"""));
        Assert.Empty(Run("""{"@type":"ProfilePage","mainEntity":{"@type":"Person","name":"P"}}"""));
        Assert.Empty(Run("""{"@type":"BreadcrumbList","itemListElement":[{"@type":"ListItem","position":1,"name":"a","item":"https://e.com/"},{"@type":"ListItem","position":2,"name":"b"}]}"""));
    }

    [Theory]
    [InlineData("headline")] [InlineData("author")] [InlineData("datePublished")] [InlineData("dateModified")] [InlineData("image")]
    public void ArticleWarnings(string prop)
    {
        using var d = JsonDocument.Parse(Article);
        var obj = d.RootElement.EnumerateObject().Where(p => p.Name != prop).ToDictionary(p => p.Name, p => p.Value);
        var json = JsonSerializer.Serialize(obj);
        var issues = Run(json);
        var i = Assert.Single(issues);
        Assert.Equal(("BEVEL121", IssueSeverity.Warning), (i.Code, i.Severity));
        Assert.Contains($"'{prop}'", i.Message);
    }

    [Fact]
    public void TechArticleGetsRecommendedChecksWithNote()
    {
        var i = Assert.Single(Run("""{"@type":"TechArticle","headline":"h","author":"a","datePublished":"d","dateModified":"d"}"""));
        Assert.Equal("BEVEL121", i.Code);
        Assert.Contains("not a Google Article type", i.Message);
    }

    [Fact]
    public void OrganizationWarnings()
    {
        Assert.True(Fires("""{"@type":"Organization","name":"n"}""", "BEVEL121", "'logo'"));
        Assert.True(Fires("""{"@type":"Organization","logo":"l"}""", "BEVEL121", "'name'"));
    }

    [Fact]
    public void EventErrorsAndWarnings()
    {
        Assert.True(Fires("""{"@type":"Event","startDate":"d","location":{"name":"v","address":"a"}}""", "BEVEL120", "'name'"));
        Assert.True(Fires("""{"@type":"Event","name":"n","location":{"name":"v","address":"a"}}""", "BEVEL120", "'startDate'"));
        Assert.True(Fires("""{"@type":"Event","name":"n","startDate":"d"}""", "BEVEL120", "'location'"));
        Assert.True(Fires(Event("""{"@type":"Place","address":"a"}"""), "BEVEL120", "location is missing required property 'name'"));
        Assert.True(Fires(Event("""{"@type":"Place","name":"n"}"""), "BEVEL120", "location is missing required property 'address'"));
        Assert.True(Fires(Event("\"just text\""), "BEVEL120", "Place object"));
        foreach (var p in new[] { "description", "endDate", "eventStatus", "image", "offers", "organizer", "performer" })
            Assert.True(Fires("""{"@type":"Event","name":"n","startDate":"d","location":{"name":"v","address":"a"}}""", "BEVEL121", $"'{p}'"));
    }

    [Fact]
    public void BreadcrumbErrors()
    {
        Assert.True(Fires("""{"@type":"BreadcrumbList","itemListElement":[{"position":1,"name":"a"}]}""", "BEVEL120", "at least 2"));
        Assert.True(Fires("""{"@type":"BreadcrumbList"}""", "BEVEL120", "at least 2"));
        const string head = """{"@type":"BreadcrumbList","itemListElement":[""";
        Assert.True(Fires(head + """{"name":"a","item":"u"},{"position":2,"name":"b"}]}""", "BEVEL120", "'position'"));
        Assert.True(Fires(head + """{"position":1,"item":"u"},{"position":2,"name":"b"}]}""", "BEVEL120", "'name'"));
        Assert.True(Fires(head + """{"position":1,"name":"a"},{"position":2,"name":"b"}]}""", "BEVEL120", "'item'"));
    }

    [Fact]
    public void ProfilePageAndWebSiteErrors()
    {
        Assert.True(Fires("""{"@type":"ProfilePage"}""", "BEVEL120", "'mainEntity'"));
        Assert.True(Fires("""{"@type":"ProfilePage","mainEntity":{"@type":"Person"}}""", "BEVEL120", "'name'"));
        Assert.Empty(Run("""{"@type":"ProfilePage","mainEntity":{"alternateName":"x"}}"""));
        Assert.True(Fires("""{"@type":"WebSite","url":"u"}""", "BEVEL120", "'name'"));
        Assert.True(Fires("""{"@type":"WebSite","name":"n"}""", "BEVEL120", "'url'"));
    }

    [Fact]
    public void DocumentShapes()
    {
        var bad = """{"@type":"WebSite","name":"n"}""";
        Assert.Single(Run(bad));
        Assert.Single(Run($"[{bad}]"));
        Assert.Single(Run($$"""{"@graph":[{{bad}},{{Article}}]}"""));
        Assert.Empty(Run("""{"@graph":[]}"""));
        Assert.Empty(Run("\"str\""));
    }

    [Fact]
    public void ReferencesResolveWithinGraph()
    {
        var place = """{"@type":"Place","@id":"https://e.com/#venue","name":"V","address":"A"}""";
        var ev = Event("""{"@id":"https://e.com/#venue"}""");
        Assert.Empty(Run($$"""{"@graph":[{{ev}},{{place}}]}"""));
        // unresolved ref cannot be proven to be a Place
        Assert.True(Fires(ev, "BEVEL120", "location"));
        var pp = """{"@type":"ProfilePage","mainEntity":{"@id":"https://e.com/#me"}}""";
        var me = """{"@type":"Person","@id":"https://e.com/#me","name":"P"}""";
        Assert.Empty(Run($"[{pp},{me}]"));
        Assert.True(Fires(pp, "BEVEL120", "mainEntity"));
        // a reference is never validated as a node
        Assert.Empty(Run("""[{"@id":"https://e.com/#x"}]"""));
    }

    [Fact]
    public void MultipleTypesApplyBoth()
    {
        var issues = Run("""{"@type":["Article","Organization"],"@id":"x"}""");
        Assert.Contains(issues, i => i.Message.StartsWith("Article node"));
        Assert.Contains(issues, i => i.Message.StartsWith("Organization node"));
    }

    [Fact]
    public void MoreThanOneEventWarns()
    {
        var issues = Run($"[{Event()},{Event()}]");
        var i = Assert.Single(issues);
        Assert.Equal(("BEVEL124", IssueSeverity.Warning), (i.Code, i.Severity));
        Assert.Empty(Run($"[{Event()}]"));
    }

    [Fact]
    public void MessagesCarryDocUrlAndSanitizedIdButNoContent()
    {
        var json = $$"""{"@graph":[{"@type":"Article","@id":"https://user:pw@e.com/p?token=abc#a","headline":"{{Sentinel}}"},{"@type":"Event","name":"{{Sentinel}}","@id":"x\ny"}]}""";
        var issues = Run(json);
        Assert.NotEmpty(issues);
        foreach (var i in issues)
        {
            Assert.DoesNotContain(Sentinel, i.Message);
            Assert.DoesNotContain("pw", i.Message);
            Assert.DoesNotContain("abc", i.Message);
            Assert.DoesNotContain('\n', i.Message);
            Assert.Contains("https://developers.google.com/", i.Message);
        }

        Assert.Contains(issues, i => i.Message.Contains("https://***@e.com/p?token=***#a"));
        Assert.Contains(issues, i => i.Message.Contains("x\\u000Ay"));
    }

    [Fact]
    public void GuidanceTableHasDate() => Assert.Equal("2026-12-03", GoogleGuidance.CheckedOn);
}
