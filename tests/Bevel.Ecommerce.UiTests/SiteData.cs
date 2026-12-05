using System.Text.RegularExpressions;

namespace Bevel.Ecommerce.UiTests;

/// <summary>A product as authored in Data/Products/*.md front matter (the single source of truth the tests compare the export to).</summary>
public sealed record AuthoredProduct(string Slug, string Sku, string Title, int PriceCents, bool Available, string CategoryId, string Summary);

public static class SiteData
{
    public static IReadOnlyDictionary<string, string> FrontMatter(string markdown)
    {
        var m = Regex.Match(markdown.Replace("\r\n", "\n"), @"\A---\n(.*?)\n---\n", RegexOptions.Singleline);
        Assert.True(m.Success, "no front matter");
        var map = new Dictionary<string, string>();
        foreach (var line in m.Groups[1].Value.Split('\n'))
        {
            var i = line.IndexOf(':');
            if (i <= 0 || char.IsWhiteSpace(line[0])) continue;
            map[line[..i].Trim()] = line[(i + 1)..].Trim().Trim('"', '\'');
        }
        return map;
    }

    public static List<AuthoredProduct> ReadProducts(string sampleDir) =>
        Directory.GetFiles(Path.Combine(sampleDir, "Data", "Products"), "*.md").OrderBy(f => f).Select(f =>
        {
            var fm = FrontMatter(File.ReadAllText(f));
            return new AuthoredProduct(Path.GetFileNameWithoutExtension(f), fm["sku"], fm["title"], int.Parse(fm["priceCents"]),
                bool.Parse(fm["available"]), fm["categoryId"], fm["summary"]);
        }).ToList();

    public static string Usd(int cents) => "$" + (cents / 100).ToString("N0", System.Globalization.CultureInfo.InvariantCulture) + "." + (cents % 100).ToString("D2");

    /// <summary>Reads width and height from a PNG header; also proves the file is a PNG.</summary>
    public static (int W, int H) PngSize(string path)
    {
        var b = File.ReadAllBytes(path);
        Assert.True(b.Length > 24 && b[0] == 0x89 && b[1] == 'P' && b[2] == 'N' && b[3] == 'G', $"{path} is not a PNG");
        return (b[16] << 24 | b[17] << 16 | b[18] << 8 | b[19], b[20] << 24 | b[21] << 16 | b[22] << 8 | b[23]);
    }
}

/// <summary>Reads exported HTML without a DOM library: enough for meta tags, attributes, srcset and JSON-LD.</summary>
public sealed class ExportedSite(string root)
{
    public string Root { get; } = root;

    public string PathFor(string route) => route switch
    {
        "/" => Path.Combine(Root, "index.html"),
        _ when Path.HasExtension(route) => Path.Combine(Root, route.TrimStart('/')),
        _ => Path.Combine(Root, route.Trim('/'), "index.html"),
    };

    public string Html(string route) => File.ReadAllText(PathFor(route));

    public IEnumerable<string> AllHtmlFiles() => Directory.EnumerateFiles(Root, "*.html", SearchOption.AllDirectories);

    /// <summary>Maps a /shop-demo/... URL (absolute path or full URL) to its exported file; null if outside the base.</summary>
    public string? FileForUrl(string url, string pathBase)
    {
        if (url.StartsWith(EcommerceSiteFixture.SiteOrigin)) url = url[EcommerceSiteFixture.SiteOrigin.Length..];
        var q = url.IndexOfAny(['?', '#']);
        if (q >= 0) url = url[..q];
        if (!url.StartsWith(pathBase + "/") && url != pathBase) return null;
        var rel = url[pathBase.Length..];
        var p = PathFor(rel.Length == 0 ? "/" : rel);
        return p;
    }

    public static string? Meta(string html, string attr, string name)
    {
        foreach (Match m in Regex.Matches(html, @"<meta\s[^>]*>", RegexOptions.IgnoreCase))
        {
            var tag = m.Value;
            if (Regex.IsMatch(tag, $@"{attr}=""{Regex.Escape(name)}""", RegexOptions.IgnoreCase))
                return System.Net.WebUtility.HtmlDecode(Regex.Match(tag, @"content=""([^""]*)""").Groups[1].Value);
        }
        return null;
    }

    public static List<System.Text.Json.JsonElement> JsonLd(string html) =>
        Regex.Matches(html, @"<script type=""application/ld\+json""[^>]*>(.*?)</script>", RegexOptions.Singleline)
            .Select(m => System.Text.Json.JsonDocument.Parse(m.Groups[1].Value).RootElement.Clone()).ToList();

    /// <summary>All nodes of a type across every JSON-LD block (flattens @graph).</summary>
    public static List<System.Text.Json.JsonElement> JsonLdNodes(string html, string type)
    {
        var result = new List<System.Text.Json.JsonElement>();
        foreach (var block in JsonLd(html))
        {
            var nodes = block.TryGetProperty("@graph", out var g) ? g.EnumerateArray().ToList() : [block];
            foreach (var n in nodes)
                if (n.TryGetProperty("@type", out var t) && t.ToString() == type) result.Add(n);
        }
        return result;
    }

    /// <summary>Every URL in src/href/srcset/content attributes that starts with "/" (site-absolute).</summary>
    public static IEnumerable<string> RootRelativeUrls(string html)
    {
        foreach (Match m in Regex.Matches(html, @"\b(?:src|href|action|poster)=""(/[^""]*)"""))
            yield return m.Groups[1].Value;
        foreach (Match m in Regex.Matches(html, @"\bsrcset=""([^""]*)"""))
            foreach (var part in m.Groups[1].Value.Split(','))
            {
                var u = part.Trim().Split(' ')[0];
                if (u.StartsWith('/')) yield return u;
            }
    }
}
