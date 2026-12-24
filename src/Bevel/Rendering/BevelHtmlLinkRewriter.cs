using System.Text;

namespace Bevel;

/// <summary>
///     Applies a path base to root-relative URLs in <c>href</c>, <c>src</c>, <c>srcset</c>, <c>action</c> and
///     <c>poster</c> attributes of an HTML string. Idempotent: values already under the path base are left alone.
/// </summary>
internal static class BevelHtmlLinkRewriter
{
    public static string Rewrite(string html, string pathBase,
        IReadOnlyDictionary<string, string>? fingerprints = null)
    {
        var hasFingerprints = fingerprints is { Count: > 0 };
        if ((pathBase.Length == 0 && !hasFingerprints) || string.IsNullOrEmpty(html) || html.IndexOf('<') < 0)
            return html;
        StringBuilder? sb = null;
        var copied = 0;
        var i = 0;
        while (i < html.Length)
        {
            var lt = html.IndexOf('<', i);
            if (lt < 0 || lt + 1 >= html.Length) break;
            var c = html[lt + 1];
            if (c == '!' || c == '?' || c == '/')
            {
                i = SkipNonTag(html, lt);
                continue;
            }

            if (!char.IsAsciiLetter(c))
            {
                i = lt + 1;
                continue;
            }

            var nameEnd = lt + 1;
            while (nameEnd < html.Length && !IsSpace(html[nameEnd]) && html[nameEnd] != '/' &&
                   html[nameEnd] != '>') nameEnd++;
            var tagName = html.AsSpan(lt + 1, nameEnd - lt - 1);
            var end = RewriteAttributes(html, nameEnd, pathBase, fingerprints, ref sb, ref copied);
            if (end < 0) break; // unterminated tag: leave the rest untouched
            i = end;
            if (IsRawText(tagName))
            {
                if (tagName.Equals("plaintext", StringComparison.OrdinalIgnoreCase)) break;
                var close = IndexOfEndTag(html, tagName, i);
                if (close < 0) break;
                i = close;
            }
        }

        if (sb is null) return html;
        return sb.Append(html, copied, html.Length - copied).ToString();
    }

    // Raw text and escapable raw text elements (HTML spec) whose content is not markup.
    private static bool IsRawText(ReadOnlySpan<char> name)
    {
        foreach (var n in RawTextElements)
            if (name.Equals(n, StringComparison.OrdinalIgnoreCase))
                return true;
        return false;
    }

    private static readonly string[] RawTextElements =
        ["script", "style", "textarea", "title", "xmp", "iframe", "noembed", "noframes", "plaintext"];

    private static int IndexOfEndTag(string html, ReadOnlySpan<char> name, int from)
    {
        while (from < html.Length)
        {
            var idx = html.IndexOf("</", from, StringComparison.Ordinal);
            if (idx < 0) return -1;
            var after = idx + 2 + name.Length;
            if (after <= html.Length
                && html.AsSpan(idx + 2, name.Length).Equals(name, StringComparison.OrdinalIgnoreCase)
                && (after == html.Length || IsSpace(html[after]) || html[after] == '>' || html[after] == '/'))
                return idx;
            from = idx + 2;
        }

        return -1;
    }

    private static int SkipNonTag(string html, int lt)
    {
        var span = html.AsSpan(lt);
        if (span.StartsWith("<!--", StringComparison.Ordinal))
        {
            var e = html.IndexOf("-->", lt + 4, StringComparison.Ordinal);
            return e < 0 ? html.Length : e + 3;
        }

        if (span.StartsWith("<![CDATA[", StringComparison.Ordinal))
        {
            var e = html.IndexOf("]]>", lt + 9, StringComparison.Ordinal);
            return e < 0 ? html.Length : e + 3;
        }

        var gt = html.IndexOf('>', lt + 1);
        return gt < 0 ? html.Length : gt + 1;
    }

    private static bool IsSpace(char c) => c is ' ' or '\t' or '\r' or '\n' or '\f';

    /// <summary>Scans attributes from <paramref name="p" />; returns the index after the closing '&gt;', or -1.</summary>
    private static int RewriteAttributes(string html, int p, string pathBase,
        IReadOnlyDictionary<string, string>? fingerprints, ref StringBuilder? sb, ref int copied)
    {
        var n = html.Length;
        while (true)
        {
            while (p < n && (IsSpace(html[p]) || html[p] == '/')) p++;
            if (p >= n) return -1;
            if (html[p] == '>') return p + 1;

            var ns = p;
            // A leading '=' is part of the name per the HTML spec.
            p++;
            while (p < n && !IsSpace(html[p]) && html[p] != '=' && html[p] != '>' && html[p] != '/') p++;
            var name = html.AsSpan(ns, p - ns);
            var q = p;
            while (q < n && IsSpace(html[q])) q++;
            if (q >= n) return -1;
            if (html[q] != '=') continue; // valueless attribute

            q++;
            while (q < n && IsSpace(html[q])) q++;
            if (q >= n) return -1;
            int vs, ve;
            if (html[q] is '"' or '\'')
            {
                var close = html.IndexOf(html[q], q + 1);
                if (close < 0) return -1;
                vs = q + 1;
                ve = close;
                p = close + 1;
            }
            else
            {
                vs = q;
                while (q < n && !IsSpace(html[q]) && html[q] != '>') q++;
                ve = q;
                p = q;
            }

            var isSrcSet = name.Equals("srcset", StringComparison.OrdinalIgnoreCase);
            if (!isSrcSet
                && !name.Equals("href", StringComparison.OrdinalIgnoreCase)
                && !name.Equals("src", StringComparison.OrdinalIgnoreCase)
                && !name.Equals("action", StringComparison.OrdinalIgnoreCase)
                && !name.Equals("poster", StringComparison.OrdinalIgnoreCase))
                continue;

            var value = html.Substring(vs, ve - vs);
            var rewritten = isSrcSet
                ? RewriteSrcSet(value, pathBase, fingerprints)
                : RewriteUrl(value, pathBase, fingerprints);
            if (rewritten == value) continue;
            sb ??= new StringBuilder(html.Length + 64);
            sb.Append(html, copied, vs - copied).Append(rewritten);
            copied = ve;
        }
    }

    /// <summary>Prefixes <paramref name="url" /> when it is root-relative (one leading slash) and not already prefixed.</summary>
    public static string RewriteUrl(string url, string pathBase,
        IReadOnlyDictionary<string, string>? fingerprints = null)
    {
        var trimmed = url.Trim();
        if (trimmed.Length == 0 || trimmed[0] != '/') return url;
        if (trimmed.Length > 1 && (trimmed[1] == '/' || trimmed[1] == '\\')) return url;
        if (pathBase.Length > 0 && IsUnder(trimmed, pathBase)) return url;
        var resolved = BevelAssetFingerprinter.ResolveUrl(trimmed, fingerprints);
        var applied = BevelPathBase.Apply(pathBase, resolved);
        return applied == trimmed ? url : applied;
    }

    private static bool IsUnder(string url, string pathBase)
    {
        if (!url.StartsWith(pathBase, StringComparison.Ordinal)) return false;
        return url.Length == pathBase.Length || url[pathBase.Length] is '/' or '?' or '#';
    }

    private static string RewriteSrcSet(string value, string pathBase,
        IReadOnlyDictionary<string, string>? fingerprints)
    {
        var sb = new StringBuilder(value.Length + 16);
        var first = true;
        foreach (var candidate in value.Split(','))
        {
            if (!first) sb.Append(',');
            first = false;
            var lead = candidate.Length - candidate.TrimStart().Length;
            var body = candidate.TrimStart();
            var end = body.IndexOfAny([' ', '\t', '\r', '\n']);
            var url = end < 0 ? body : body[..end];
            var rest = end < 0 ? "" : body[end..];
            sb.Append(candidate, 0, lead).Append(RewriteUrl(url, pathBase, fingerprints)).Append(rest);
        }

        return sb.ToString();
    }
}
