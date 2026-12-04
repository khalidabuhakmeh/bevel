namespace Bevel;

/// <summary>Maps a browser path (<c>location.pathname</c>) to a Bevel route: normalize, then look it up.</summary>
internal static class DevToolsRouteMatcher
{
    public const int MaxLength = 2048;

    /// <summary>
    ///     Normalizes a requested page path: removes query/fragment, the configured and request path bases and one level of
    ///     percent-encoding. Returns null for an invalid path (not rooted, absolute URL, <c>//</c>, <c>\</c>, <c>..</c>,
    ///     control characters, too long). The result has no trailing slash except <c>/</c>.
    /// </summary>
    public static string? Normalize(string? raw, params string?[] pathBases)
    {
        if (string.IsNullOrEmpty(raw) || raw.Length > MaxLength || raw[0] != '/') return null;
        var p = raw;
        var cut = p.IndexOfAny(['?', '#']);
        if (cut >= 0) p = p[..cut];
        if (!IsClean(p)) return null;

        foreach (var b in pathBases)
        {
            if (string.IsNullOrEmpty(b) || b == "/") continue;
            var bb = b.TrimEnd('/');
            if (p.Equals(bb, StringComparison.OrdinalIgnoreCase)) { p = "/"; break; }
            if (p.StartsWith(bb + "/", StringComparison.OrdinalIgnoreCase)) { p = p[bb.Length..]; break; }
        }

        string decoded;
        try
        {
            decoded = Uri.UnescapeDataString(p);
        }
        catch (UriFormatException)
        {
            return null;
        }

        if (decoded.Length == 0 || decoded[0] != '/' || !IsClean(decoded)) return null;
        if (decoded.Length > 1) decoded = decoded.TrimEnd('/');
        return decoded.Length == 0 ? "/" : decoded;
    }

    private static bool IsClean(string p)
    {
        if (p.Contains("//", StringComparison.Ordinal) || p.Contains("://", StringComparison.Ordinal) ||
            p.Contains("..", StringComparison.Ordinal)) return false;
        return !p.Any(static c => char.IsControl(c) || c == '\\');
    }

    /// <summary>
    ///     Finds the route for a normalized path in the shared route snapshot (D3): a lookup only, it never expands the
    ///     route sources itself.
    /// </summary>
    public static BevelRouteInfo? Match(DevToolsRouteSnapshotData snapshot, string normalized, BevelOutputStyle style)
    {
        return Match(snapshot.Infos, normalized, style);
    }

    /// <summary>Finds the route for a normalized path: exact, trailing-slash-less, <c>/index.html</c>, FlatHtml <c>.html</c>.</summary>
    public static BevelRouteInfo? Match(IReadOnlyList<BevelRouteInfo> routes, string normalized, BevelOutputStyle style)
    {
        BevelRouteInfo? Find(string path)
        {
            // Prefer an exported mapping when the same path is mapped twice.
            BevelRouteInfo? found = null;
            foreach (var r in routes)
            {
                if (!string.Equals(Trim(r.Path), path, StringComparison.OrdinalIgnoreCase)) continue;
                if (r.IsExported) return r;
                found ??= r;
            }

            return found;
        }

        foreach (var candidate in Candidates(normalized, style))
            if (Find(candidate) is { } hit)
                return hit;
        return null;
    }

    private static string Trim(string path)
    {
        return path.Length > 1 ? path.TrimEnd('/') : path;
    }

    private static IEnumerable<string> Candidates(string p, BevelOutputStyle style)
    {
        yield return p;
        const string index = "/index.html";
        if (p.EndsWith(index, StringComparison.OrdinalIgnoreCase))
            yield return p.Length == index.Length ? "/" : p[..^index.Length];
        if (style == BevelOutputStyle.FlatHtml && p.EndsWith(".html", StringComparison.OrdinalIgnoreCase) &&
            !p.EndsWith(index, StringComparison.OrdinalIgnoreCase))
            yield return p[..^5];
    }

    public static DevToolsRouteSummary Summarize(BevelRouteInfo r)
    {
        return new DevToolsRouteSummary(DevToolsText.Safe(r.Path, 512), r.IsPage,
            r.ContentType is null ? null : DevToolsText.Safe(r.ContentType, 100), r.IsExported,
            r.PageType is null ? null : DevToolsText.Safe(r.PageType.Name, 200),
            r.ItemType is null ? null : DevToolsText.Safe(BevelModelMapping.Name(r.ItemType), 200));
    }
}
