using System.Text;

namespace Bevel.StructuredData;

/// <summary>Stable absolute <c>@id</c> conventions, built through <see cref="ISiteLinks"/> so <c>SiteUrl</c> and <c>PathBase</c> apply.</summary>
public static class StructuredDataIds
{
    private static string Root(ISiteLinks links) => links.AbsoluteUrl(links.Asset("/"));

    /// <summary><c>{SiteUrl}{PathBase}/#website</c>.</summary>
    public static string WebSite(ISiteLinks links) => Root(links) + "#website";

    /// <summary><c>{SiteUrl}{PathBase}/#organization</c>.</summary>
    public static string Organization(ISiteLinks links) => Root(links) + "#organization";

    /// <summary><c>{pageUrl}#article</c>. <paramref name="pageUrl"/> may be site-relative.</summary>
    public static string Article(ISiteLinks links, string pageUrl) => Page(links, pageUrl) + "#article";

    /// <summary><c>{pageUrl}#breadcrumb</c>.</summary>
    public static string Breadcrumb(ISiteLinks links, string pageUrl) => Page(links, pageUrl) + "#breadcrumb";

    /// <summary><c>{pageUrl}#event</c>.</summary>
    public static string Event(ISiteLinks links, string pageUrl) => Page(links, pageUrl) + "#event";

    /// <summary><c>{pageUrl}#product</c>.</summary>
    public static string Product(ISiteLinks links, string pageUrl) => Page(links, pageUrl) + "#product";

    /// <summary><c>{profileUrl}#person</c>.</summary>
    public static string PersonFromUrl(ISiteLinks links, string profileUrl) => Page(links, profileUrl) + "#person";

    /// <summary><c>{SiteUrl}{PathBase}/#person-{slug}</c>; the slug is lower-cased and reduced to <c>a-z 0-9 - _ .</c>.</summary>
    public static string Person(ISiteLinks links, string slug)
    {
        ArgumentNullException.ThrowIfNull(slug);
        var sb = new StringBuilder();
        foreach (var c in slug.Trim().ToLowerInvariant())
            sb.Append(c is (>= 'a' and <= 'z') or (>= '0' and <= '9') or '-' or '_' or '.' ? c : '-');
        if (sb.Length == 0) throw new ArgumentException("Person slug is empty after sanitizing.", nameof(slug));
        return Root(links) + "#person-" + sb;
    }

    private static string Page(ISiteLinks links, string pageUrl)
    {
        ArgumentNullException.ThrowIfNull(pageUrl);
        var hash = pageUrl.IndexOf('#');
        if (hash >= 0) pageUrl = pageUrl[..hash];
        if (!Internal.BevelStructuredDataOptionsValidator.IsSafeUrl(pageUrl))
            throw new BevelStructuredDataException(Internal.Diagnostics.InvalidUrl,
                $"Page URL '{Internal.DiagnosticText.Safe(pageUrl)}' must be an absolute http(s) URL or a site-relative path.");
        return pageUrl[0] == '/' ? links.AbsoluteUrl(links.Asset(pageUrl)) : pageUrl;
    }
}
