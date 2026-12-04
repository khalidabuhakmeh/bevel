using System.Text.Json;
using System.Text.RegularExpressions;
using Bevel.StructuredData.Internal;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using SD = Bevel.StructuredData.StructuredDataNode;

namespace Bevel.StructuredData.Tests;

// Same class as GraphTests so the harness (Make/Render/Graph, per-test LayoutSettings) is shared.
public partial class GraphTests
{
    public static IEnumerable<object[]> EvilData() => JsonLdSerializerTests.Evil.Select(e => new object[] { e });

    private static string ScriptBody(string html)
    {
        var m = Regex.Matches(html, "<script type=\"application/ld\\+json\"[^>]*>(.*?)</script>", RegexOptions.Singleline | RegexOptions.IgnoreCase);
        Assert.Single(m);
        Assert.Single(Regex.Matches(html, "<script", RegexOptions.IgnoreCase));
        return m[0].Groups[1].Value;
    }

    private static void AssertInert(string body)
    {
        foreach (var c in "<>&\u2028\u2029") Assert.DoesNotContain(c, body);
        JsonDocument.Parse(body).Dispose();
    }

    private static List<JsonElement> Walk(JsonElement e)
    {
        var l = new List<JsonElement> { e };
        if (e.ValueKind == JsonValueKind.Object) foreach (var p in e.EnumerateObject()) l.AddRange(Walk(p.Value));
        else if (e.ValueKind == JsonValueKind.Array) foreach (var i in e.EnumerateArray()) l.AddRange(Walk(i));
        return l;
    }

    [Theory, MemberData(nameof(EvilData))]
    public async Task Adversarial_value_in_every_string_slot_is_inert_and_round_trips(string evil)
    {
        var env = Make(cfg: o => { o.SiteName = evil; o.SiteAlternateName = evil; o.OrganizationName = evil; });
        var addr = new PostalAddressNode { Id = "/p#addr", StreetAddress = evil, AddressLocality = evil, AddressRegion = evil, PostalCode = evil, AddressCountry = evil };
        var extra = new Dictionary<string, object?> { [evil] = evil, ["nested"] = new Dictionary<string, object?> { [evil + "k"] = new[] { evil } } };
        var nodes = new SD[]
        {
            new ArticleNode { Id = "/a#article", Headline = evil, Description = evil, Url = "/a", Keywords = [evil], InLanguage = evil, Extra = extra },
            new PersonNode { Id = "/p#person", Name = evil, JobTitle = evil, Description = evil, Url = "/p" },
            new BreadcrumbNode { Id = "/a#breadcrumb", Items = [new(evil, "/"), new(evil)] },
            new EventNode { Id = "/e#event", Name = evil, Description = evil, StartDate = new DateOnly(2026, 1, 1), Location = new PlaceNode { Id = "/e#place", Name = evil, Address = addr }, Url = "/e" },
        };
        var body = ScriptBody(await Render(env, Nodes(nodes)));
        AssertInert(body);
        var g = JsonDocument.Parse(body).RootElement.GetProperty("@graph").EnumerateArray().ToList();
        var all = Walk(JsonDocument.Parse(body).RootElement);
        var strings = all.Where(x => x.ValueKind == JsonValueKind.String).Select(x => x.GetString()).ToList();
        Assert.Equal(evil, g[0].GetProperty("name").GetString());
        var art = g.Single(n => n.GetProperty("@type").GetString() == "Article");
        Assert.Equal(evil, art.GetProperty("headline").GetString());
        Assert.Equal(evil, art.GetProperty("description").GetString());
        Assert.Equal(evil, art.GetProperty(evil).GetString());
        Assert.Equal(evil, art.GetProperty("nested").GetProperty(evil + "k")[0].GetString());
        var ev = g.Single(n => n.GetProperty("@type").GetString() == "Event");
        Assert.Equal(evil, ev.GetProperty("name").GetString());
        Assert.Equal(evil, ev.GetProperty("description").GetString());
        var place = ev.GetProperty("location");
        Assert.Equal(evil, place.GetProperty("name").GetString());
        foreach (var f in new[] { "streetAddress", "addressLocality", "addressRegion", "postalCode", "addressCountry" })
            Assert.Equal(evil, place.GetProperty("address").GetProperty(f).GetString());
        Assert.Equal(evil, g.Single(n => n.GetProperty("@type").GetString() == "Person").GetProperty("jobTitle").GetString());
        Assert.Contains(evil, strings);
    }

    private sealed class FrontMatter { public string Title { get; set; } = ""; public string Summary { get; set; } = ""; public string City { get; set; } = ""; }

    [Fact]
    public async Task Front_matter_strings_loaded_through_the_markdown_loader_are_inert_and_round_trip()
    {
        var dir = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "bevel-sd-fm-" + Guid.NewGuid().ToString("N"))).FullName;
        try
        {
            // Every adversarial value, as YAML double-quoted scalars (JSON string syntax is valid YAML flow).
            string Q(string s) => JsonSerializer.Serialize(s, new JsonSerializerOptions { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
            var titles = JsonLdSerializerTests.Evil;
            foreach (var (evil, i) in titles.Select((e, i) => (e, i)))
            {
                var path = Path.Combine(dir, $"post{i}.md");
                await File.WriteAllTextAsync(path, $"---\ntitle: {Q(evil)}\nsummary: {Q("S" + evil)}\ncity: {Q(evil + "C")}\n---\nbody </script>\n");
                var doc = await BevelLoaders.Markdown.LoadAsync<FrontMatter>(path, dir);
                Assert.Equal(evil, doc.FrontMatter.Title); // loader really delivered the adversarial string
                var env = Make();
                var node = new ArticleNode { Id = "/a#article", Headline = doc.FrontMatter.Title, Description = doc.FrontMatter.Summary, Url = "/a" };
                var addr = new PlaceNode { Id = "/a#place", Name = doc.FrontMatter.City, Address = new PostalAddressNode { Id = "/a#addr", AddressLocality = doc.FrontMatter.City } };
                var ev = new EventNode { Id = "/a#event", Name = doc.FrontMatter.Title, StartDate = new DateOnly(2026, 1, 1), Location = addr, Url = "/a" };
                var body = ScriptBody(await Render(env, Nodes(node, ev)));
                AssertInert(body);
                var g = JsonDocument.Parse(body).RootElement.GetProperty("@graph").EnumerateArray().ToList();
                var art = g.Single(n => n.GetProperty("@type").GetString() == "Article");
                Assert.Equal(evil, art.GetProperty("headline").GetString());
                Assert.Equal("S" + evil, art.GetProperty("description").GetString());
                Assert.Equal(evil + "C", g.Single(n => n.GetProperty("@type").GetString() == "Event").GetProperty("location").GetProperty("name").GetString());
            }

            // Untyped dictionary variant too.
            var dict = await BevelLoaders.Markdown.LoadAsync(Path.Combine(dir, "post0.md"), dir);
            Assert.Equal("</script>", dict.FrontMatter["title"]);
        }
        finally { try { Directory.Delete(dir, true); } catch { /* best effort */ } }
    }

    [Fact]
    public async Task Site_with_UnsafeRelaxedJsonEscaping_everywhere_does_not_change_graph_output()
    {
        var evil = "</script><!--&\u2028\u2029'\"";
        var baseline = Make();
        var relaxed = Make(services: s =>
        {
            s.ConfigureHttpJsonOptions(o => o.SerializerOptions.Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping);
            s.Configure<Microsoft.AspNetCore.Mvc.JsonOptions>(o => o.JsonSerializerOptions.Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping);
        });
        var page = Nodes(Article(headline: evil));
        var a = await Render(baseline, page);
        var b = await Render(relaxed, page);
        Assert.Equal(a, b);
        AssertInert(ScriptBody(b));
    }

    [Theory]
    [InlineData("javascript:alert(1)")]
    [InlineData("  JaVaScRiPt:alert(1)")]
    [InlineData("data:text/html,<script>alert(1)</script>")]
    [InlineData("//evil.example/x")]
    [InlineData("vbscript:x")]
    public async Task Unsafe_urls_fail_the_export_and_are_dropped_live(string url)
    {
        var node = Article() with { Url = url };
        var ex = await Assert.ThrowsAnyAsync<Exception>(() => Render(Make(export: true), Nodes(node)));
        Assert.Equal("BEVEL119", Find(ex).Code);

        var live = Make();
        var body = ScriptBody(await Render(live, Nodes(node)));
        Assert.DoesNotContain("alert(1)", body);
        Assert.DoesNotContain("evil.example", body);
        Assert.Contains(live.Logs.Lines, l => l.Contains("BEVEL119"));
    }

    [Fact]
    public async Task PathBase_appears_in_ids_urls_and_auto_refs()
    {
        var env = Make();
        env.Layout.PathBase = "/docs";
        var g = Graph(await Render(env, Nodes(Article("/docs/a#article"))));
        Assert.Equal("https://example.com/docs/a", g[2].GetProperty("url").GetString());
        Assert.Equal("https://example.com/docs/#website", g[0].GetProperty("@id").GetString());
        Assert.Equal("https://example.com/docs/#organization", g[1].GetProperty("@id").GetString());
        Assert.Equal("https://example.com/docs/#organization", g[2].GetProperty("publisher").GetProperty("@id").GetString());
    }

    // ---- L1: the real logging path (render through the graph / export, capture ILogger output and arguments) ----

    private const string CredId = "https://user:secret@example.com/p?token=abc#article";

    private static void AssertLogsClean(Env env, params string[] forbidden)
    {
        var all = env.Logs.Lines.Concat(env.Logs.Args).ToList();
        Assert.NotEmpty(all);
        Assert.All(all, s =>
        {
            foreach (var c in "\r\n\u2028\u2029\u0085") Assert.DoesNotContain(c, s);
            foreach (var f in forbidden) Assert.DoesNotContain(f, s);
        });
    }

    [Fact]
    public async Task Log_path_redacts_credentials_in_node_ids_and_urls()
    {
        var env = Make();
        // Conflicting duplicate (BEVEL122 names the @id), bad URL (BEVEL119 names the URL), missing-recommended (BEVEL121 names @id via real rules).
        await Render(env, Nodes(
            new ArticleNode { Id = CredId, Headline = "one", Url = "/a" },
            new ArticleNode { Id = CredId, Headline = "two", Url = "/a" },
            new ArticleNode { Id = "/b#article", Headline = "three", Url = "javascript://user:secret@example.com/p?token=abc" }));
        AssertLogsClean(env, "secret", "abc");
        Assert.Contains(env.Logs.Lines.Concat(env.Logs.Args), s => s.Contains("https://***@example.com/p?token=***#article"));
        Assert.Contains(env.Logs.Lines, l => l.Contains("BEVEL122"));
        Assert.Contains(env.Logs.Lines, l => l.Contains("BEVEL119"));
    }

    [Fact]
    public async Task Export_exception_text_redacts_credentials()
    {
        var env = Make(export: true);
        var ex = await Assert.ThrowsAnyAsync<Exception>(() => Render(env, Nodes(
            new ArticleNode { Id = CredId, Headline = "one", Url = "/a" }, new ArticleNode { Id = CredId, Headline = "two", Url = "/a" })));
        var text = Find(ex).ToString();
        Assert.DoesNotContain("secret", text);
        Assert.DoesNotContain("abc", text);
        Assert.Contains("https://***@example.com/p?token=***#article", Find(ex).Message);
        Assert.Equal("BEVEL122", Find(ex).Code);
    }

    [Fact]
    public async Task Log_path_escapes_control_characters_in_ids_extra_keys_and_urls()
    {
        var env = Make();
        var evil = "x\r\nERROR forged\u2028y\u2029z";
        await Render(env, Nodes(
            new ArticleNode { Id = "/a#" + evil, Headline = "one", Url = "/a", Extra = new Dictionary<string, object?> { ["@id"] = "q", [evil] = 1 } },
            new ArticleNode { Id = "/a#" + evil, Headline = "two", Url = "/a" },
            new ArticleNode { Id = "/c#article", Url = "javascript:" + evil }));
        AssertLogsClean(env);
        var joined = string.Join("\n", env.Logs.Lines);
        Assert.Contains("\\u000D\\u000A", joined);
        Assert.Contains("\\u2028", joined);
        Assert.Contains(env.Logs.Lines, l => l.Contains("BEVEL119") && l.Contains("@id '/a#x")); // invalid @id is rejected before duplicate detection
        Assert.Contains(env.Logs.Lines, l => l.Contains("BEVEL120") && l.Contains("Extra key"));
    }

    [Fact]
    public async Task Log_path_caps_values_at_200_characters()
    {
        var env = Make();
        var id = "/a#" + new string('z', 10_000);
        await Render(env, Nodes(new ArticleNode { Id = id, Headline = "one", Url = "/a" }, new ArticleNode { Id = id, Headline = "two", Url = "/a" },
            new ArticleNode { Id = "/b#article", Url = "not a url " + new string('q', 10_000) }));
        Assert.Contains(env.Logs.Lines, l => l.Contains("BEVEL122") && l.Contains("…(+"));
        Assert.Contains(env.Logs.Lines, l => l.Contains("BEVEL119") && l.Contains("…(+"));
        Assert.All(env.Logs.Lines.Concat(env.Logs.Args), s => Assert.True(s.Length < 600, $"log text too long: {s.Length}"));
        Assert.DoesNotContain(env.Logs.Lines, l => l.Contains(new string('z', 201)) || l.Contains(new string('q', 201)));
    }

    [Fact]
    public async Task Log_path_never_contains_content_values()
    {
        var rules = new FixedRules(new StructuredDataIssue("BEVEL121", IssueSeverity.Warning, "Missing a recommended property."));
        // Real rules fire too (no image/author/date): run both rule sets.
        foreach (var r in new IJsonLdDocumentRules?[] { null, rules })
        {
            var env = Make(rules: r);
            await Render(env, Nodes(
                new ArticleNode { Id = "/a#article", Headline = "HEADLINE-SENTINEL", Description = "DESC-SENTINEL", Url = "/a", Extra = new Dictionary<string, object?> { ["@type"] = "Foo", ["@id"] = "EXTRA-SENTINEL" } },
                new PersonNode { Id = "/p#person", Name = "NAME-SENTINEL", Url = "/p" },
                new ArticleNode { Id = "/a#article", Headline = "OTHER-HEADLINE-SENTINEL", Url = "/a" }, // conflicting duplicate
                new ArticleNode { Id = "/d#article", Headline = "DATE-SENTINEL", Url = "/d", DatePublished = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Unspecified) }));
            AssertLogsClean(env, "SENTINEL");
        }
    }

    [Fact]
    public async Task Export_exception_never_contains_content_values()
    {
        var env = Make(export: true);
        var ex = await Assert.ThrowsAnyAsync<Exception>(() => Render(env, Nodes(
            new ArticleNode { Id = "/a#article", Headline = "HEADLINE-SENTINEL", Description = "DESC-SENTINEL", Url = "/a" },
            new ArticleNode { Id = "/a#article", Headline = "OTHER-SENTINEL", Url = "/a" })));
        Assert.DoesNotContain("SENTINEL", ex.ToString());
        Assert.DoesNotContain(env.Logs.Lines.Concat(env.Logs.Args), s => s.Contains("SENTINEL")); // export throws before logging; nothing may carry content
    }
}
