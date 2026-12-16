using Microsoft.Extensions.Options;

namespace Bevel;

/// <summary>Scoped implementation of <see cref="IBevelPageContext" />.</summary>
internal sealed class BevelPageContext(ISiteLinks links, IOptions<BevelOptions> options) : IBevelPageContext
{
    private string? _route;

    public string Route => _route ?? "";

    public string? AbsoluteUrl
    {
        get
        {
            var o = options.Value;
            if (string.IsNullOrEmpty(o.SiteUrl) || _route is null or "") return null;
            return links.AbsoluteUrl(links.Asset(
                BevelOutputPathResolver.ResolveLinkUrl(_route, o.OutputStyle, o.TrailingSlash)));
        }
    }

    public object? Item { get; private set; }
    public Type? PageType { get; private set; }

    public bool IsActive(string path, bool prefix = false)
    {
        ArgumentNullException.ThrowIfNull(path);
        if (_route is null or "") return false;
        var target = NormalizeTarget(path);
        if (target is null) return false;
        var current = _route.EndsWith(".html", StringComparison.OrdinalIgnoreCase) ? _route[..^".html".Length] : _route;
        if (current.Length == 0) current = "/";
        if (target == "/") return current == "/";
        if (string.Equals(current, target, StringComparison.OrdinalIgnoreCase)) return true;
        return prefix && current.StartsWith(target + "/", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    ///     Records the page. Route, then item/page type, are first-set-wins per scope (re-entrant renders such as sitemap
    ///     expansion never replace the active page) unless <paramref name="overwrite" /> (re-execution).
    /// </summary>
    internal void Set(string route, object? item, Type? pageType, bool overwrite = false)
    {
        if (overwrite)
        {
            _route = Canonicalize(route);
            Item = item;
            PageType = pageType;
            return;
        }

        _route ??= Canonicalize(route);
        if (pageType is not null && PageType is null)
        {
            PageType = pageType;
            Item ??= item;
        }
        else if (pageType is null && Item is null)
        {
            Item = item;
        }
    }

    internal bool HasPageType => PageType is not null;

    private static string Canonicalize(string route)
    {
        var r = route;
        var cut = r.IndexOfAny(['?', '#']);
        if (cut >= 0) r = r[..cut];
        if (r.Length == 0 || r[0] != '/') r = "/" + r;
        if (r.EndsWith("/index.html", StringComparison.OrdinalIgnoreCase)) r = r[..^"index.html".Length];
        if (r.Length > 1) r = r.TrimEnd('/');
        return r.Length == 0 ? "/" : r;
    }

    private string? NormalizeTarget(string path)
    {
        var p = path.Trim();
        var o = options.Value;
        if (p.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
            p.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
        {
            if (string.IsNullOrEmpty(o.SiteUrl) || !Uri.TryCreate(p, UriKind.Absolute, out var abs) ||
                !Uri.TryCreate(o.SiteUrl, UriKind.Absolute, out var site) ||
                !string.Equals(abs.GetLeftPart(UriPartial.Authority), site.GetLeftPart(UriPartial.Authority),
                    StringComparison.OrdinalIgnoreCase))
                return null;
            p = abs.AbsolutePath;
            var sitePath = site.AbsolutePath.TrimEnd('/');
            if (sitePath.Length > 0 && StripBase(ref p, sitePath)) { }
        }

        var cut = p.IndexOfAny(['?', '#']);
        if (cut >= 0) p = p[..cut];
        if (p.Length == 0 || p[0] != '/') p = "/" + p;

        var pathBase = (links as SiteLinks)?.EffectivePathBase() ?? o.PathBase;
        if (!string.IsNullOrEmpty(pathBase)) StripBase(ref p, pathBase.TrimEnd('/'));

        if (p.EndsWith("/index.html", StringComparison.OrdinalIgnoreCase)) p = p[..^"index.html".Length];
        else if (p.EndsWith(".html", StringComparison.OrdinalIgnoreCase)) p = p[..^".html".Length];
        if (p.Length > 1) p = p.TrimEnd('/');
        return p.Length == 0 ? "/" : p;
    }

    private static bool StripBase(ref string p, string pathBase)
    {
        if (pathBase.Length == 0) return false;
        if (!p.StartsWith(pathBase, StringComparison.OrdinalIgnoreCase)) return false;
        if (p.Length == pathBase.Length) { p = "/"; return true; }
        if (p[pathBase.Length] != '/') return false;
        p = p[pathBase.Length..];
        return true;
    }
}
