using System.Text;
using System.Xml;
using System.Xml.Linq;
using BevelSite.Data;

namespace BevelSite;

// BaseUrl is the site ORIGIN only (https://example.com). The path base (BevelOptions.PathBase) is added by
// links.To / links.Asset, so a sub-path in BaseUrl would be doubled.
public static class SyndicationBuilder
{
    public static string BuildRss(SiteConfig site, IReadOnlyList<BlogPost> posts, ISiteLinks links)
    {
        var baseUrl = site.BaseUrl.TrimEnd('/');
        var channel = new XElement("channel",
            new XElement("title", site.Title),
            new XElement("link", baseUrl + links.Asset("/")), // blog home, including the path base
            new XElement("description", site.Description),
            posts.Select(post => new XElement("item",
                new XElement("title", post.Title),
                new XElement("link", baseUrl + links.To(post)),
                new XElement("guid", baseUrl + links.To(post)),
                new XElement("pubDate", post.Date.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc).ToString("R")),
                new XElement("description", string.IsNullOrWhiteSpace(post.Summary) ? post.Excerpt : post.Summary))));

        var doc = new XDocument(
            new XDeclaration("1.0", "utf-8", null),
            new XElement("rss", new XAttribute("version", "2.0"), channel));

        return SerializeXml(doc);
    }

    public static string BuildSitemap(string baseUrl, ISiteLinks links, IReadOnlyList<BevelRouteInfo> routes)
    {
        XNamespace ns = "http://www.sitemaps.org/schemas/sitemap/0.9";
        var normalizedBase = baseUrl.TrimEnd('/');

        var urls = routes
            .Where(static r => r is { IsPage: true, IsExported: true } &&
                               !string.Equals(r.Path, "/404.html", StringComparison.OrdinalIgnoreCase))
            .Select(r => r.Path)
            .Select(route =>
            {
                var loc = normalizedBase + links.Asset(route); // Asset adds the path base
                return new XElement(ns + "url", new XElement(ns + "loc", loc));
            });

        var doc = new XDocument(
            new XDeclaration("1.0", "utf-8", null),
            new XElement(ns + "urlset", urls));

        return SerializeXml(doc);
    }

    private static string SerializeXml(XDocument doc)
    {
        using var ms = new MemoryStream();
        using (var writer = XmlWriter.Create(ms, new XmlWriterSettings
               {
                   Indent = true,
                   OmitXmlDeclaration = false,
                   Encoding = new UTF8Encoding(false)
               }))
        {
            doc.Save(writer);
        }

        return Encoding.UTF8.GetString(ms.ToArray());
    }
}
