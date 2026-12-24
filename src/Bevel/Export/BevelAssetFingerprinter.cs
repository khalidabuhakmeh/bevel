using System.Text;
using Microsoft.Extensions.FileSystemGlobbing;

namespace Bevel;

/// <summary>
///     Glob matching, <c>{name}.{hash}.{ext}</c> formatting, query/fragment splitting, and CSS <c>url(...)</c> rewriting
///     for <see cref="BevelOptions.Fingerprinting" />.
/// </summary>
internal static class BevelAssetFingerprinter
{
    public static Matcher CreateMatcher(BevelAssetFingerprintingOptions options)
    {
        var matcher = new Matcher(StringComparison.OrdinalIgnoreCase);
        foreach (var raw in options.Include)
            matcher.AddInclude(NormalizeGlob(raw));
        foreach (var raw in options.Exclude)
            matcher.AddExclude(NormalizeGlob(raw));
        return matcher;
    }

    public static Matcher? CreateExcludeMatcher(BevelAssetFingerprintingOptions options)
    {
        if (options.Exclude.Count == 0) return null;
        var matcher = new Matcher(StringComparison.OrdinalIgnoreCase);
        foreach (var raw in options.Exclude)
            matcher.AddInclude(NormalizeGlob(raw));
        return matcher;
    }

    private static string NormalizeGlob(string raw)
    {
        var p = raw.Trim().Replace('\\', '/');
        return p.Contains('/') ? p : "**/" + p;
    }

    public static string FormatFingerprintedPath(string relativePath, string sha256Hex, int hashLength)
    {
        var hash = sha256Hex[..hashLength].ToLowerInvariant();
        var slash = relativePath.LastIndexOf('/');
        var dir = slash < 0 ? "" : relativePath[..(slash + 1)];
        var file = slash < 0 ? relativePath : relativePath[(slash + 1)..];
        var dot = file.LastIndexOf('.');
        return dot > 0
            ? $"{dir}{file[..dot]}.{hash}{file[dot..]}"
            : $"{dir}{file}.{hash}";
    }

    public static (string PathOnly, string Suffix) SplitPathAndSuffix(string url)
    {
        var idx = url.IndexOfAny(['?', '#']);
        return idx < 0 ? (url, "") : (url[..idx], url[idx..]);
    }

    public static string ResolveUrl(string rootRelativeUrl, IReadOnlyDictionary<string, string>? fingerprints)
    {
        if (fingerprints is not { Count: > 0 }) return rootRelativeUrl;
        var (pathOnly, suffix) = SplitPathAndSuffix(rootRelativeUrl);
        return fingerprints.TryGetValue(pathOnly, out var mapped) ? mapped + suffix : rootRelativeUrl;
    }

    public static string RewriteCssUrls(string css, string cssRelativePath, IReadOnlyDictionary<string, string> fingerprints)
    {
        if (string.IsNullOrEmpty(css) || fingerprints.Count == 0) return css;

        var baseDir = GetDirectorySegments(cssRelativePath);
        StringBuilder? sb = null;
        var copied = 0;
        var i = 0;
        var n = css.Length;

        while (i < n)
        {
            var c = css[i];

            // Skip CSS comments verbatim.
            if (c == '/' && i + 1 < n && css[i + 1] == '*')
            {
                var close = css.IndexOf("*/", i + 2, StringComparison.Ordinal);
                i = close < 0 ? n : close + 2;
                continue;
            }

            // Skip standalone quoted strings (e.g. content: "url(/fonts/a.woff2)").
            if (c is '"' or '\'')
            {
                i = SkipQuotedString(css, i);
                continue;
            }

            // Match case-insensitive url( not preceded by an identifier character.
            if ((c is 'u' or 'U') &&
                i + 4 <= n &&
                css.AsSpan(i, 4).Equals("url(", StringComparison.OrdinalIgnoreCase) &&
                (i == 0 || !IsIdentChar(css[i - 1])))
            {
                var p = i + 4;
                while (p < n && IsCssWhitespace(css[p])) p++;
                if (p >= n) break;

                int urlStart, urlEnd, after;
                if (css[p] is '"' or '\'')
                {
                    var quote = css[p];
                    urlStart = p + 1;
                    var closeQuote = FindClosingQuote(css, p);
                    if (closeQuote < 0)
                    {
                        i = n;
                        break;
                    }

                    urlEnd = closeQuote;
                    var q = closeQuote + 1;
                    while (q < n && IsCssWhitespace(css[q])) q++;
                    if (q >= n || css[q] != ')')
                    {
                        i = q;
                        continue;
                    }

                    after = q + 1;
                }
                else
                {
                    var closeParen = css.IndexOf(')', p);
                    if (closeParen < 0)
                    {
                        i = n;
                        break;
                    }

                    urlStart = p;
                    urlEnd = closeParen;
                    while (urlEnd > urlStart && IsCssWhitespace(css[urlEnd - 1])) urlEnd--;
                    after = closeParen + 1;
                }

                var rawUrl = css.Substring(urlStart, urlEnd - urlStart);
                var rewritten = RewriteSingleCssUrl(rawUrl, baseDir, fingerprints);
                if (!ReferenceEquals(rewritten, rawUrl) && rewritten != rawUrl)
                {
                    sb ??= new StringBuilder(css.Length + 64);
                    sb.Append(css, copied, urlStart - copied).Append(rewritten);
                    copied = urlEnd;
                }

                i = after;
                continue;
            }

            i++;
        }

        if (sb is null) return css;
        return sb.Append(css, copied, n - copied).ToString();
    }

    private static string RewriteSingleCssUrl(
        string rawUrl,
        string[] baseDir,
        IReadOnlyDictionary<string, string> fingerprints)
    {
        if (rawUrl.Length == 0 ||
            rawUrl[0] == '#' ||
            rawUrl.StartsWith("//", StringComparison.Ordinal) ||
            HasUrlScheme(rawUrl))
            return rawUrl;

        var (pathOnly, suffix) = SplitPathAndSuffix(rawUrl);
        if (pathOnly.Length == 0) return rawUrl;

        if (pathOnly[0] == '/')
        {
            return fingerprints.TryGetValue(pathOnly, out var mapped)
                ? mapped + suffix
                : rawUrl;
        }

        var resolvedSitePath = ResolveRelativeSitePath(baseDir, pathOnly);
        if (resolvedSitePath is null || !fingerprints.TryGetValue(resolvedSitePath, out var mappedRel))
            return rawUrl;

        var mappedSlash = mappedRel.LastIndexOf('/');
        var fingerprintedFileName = mappedSlash < 0 ? mappedRel : mappedRel[(mappedSlash + 1)..];
        var pathSlash = pathOnly.LastIndexOf('/');
        var rewrittenPath = pathSlash < 0
            ? fingerprintedFileName
            : pathOnly[..(pathSlash + 1)] + fingerprintedFileName;
        return rewrittenPath + suffix;
    }

    private static string[] GetDirectorySegments(string relativePath)
    {
        var slash = relativePath.LastIndexOf('/');
        if (slash <= 0) return [];
        return relativePath[..slash].Split('/', StringSplitOptions.RemoveEmptyEntries);
    }

    private static string? ResolveRelativeSitePath(string[] baseDir, string relativeUrl)
    {
        var segments = new List<string>(baseDir.Length + 4);
        segments.AddRange(baseDir);

        foreach (var part in relativeUrl.Split('/'))
        {
            if (part.Length == 0 || part == ".") continue;
            if (part == "..")
            {
                if (segments.Count == 0) return null;
                segments.RemoveAt(segments.Count - 1);
            }
            else
            {
                segments.Add(part);
            }
        }

        return segments.Count == 0 ? null : "/" + string.Join('/', segments);
    }

    private static bool HasUrlScheme(string url)
    {
        for (var i = 0; i < url.Length; i++)
        {
            var c = url[i];
            if (c == ':') return true;
            if (c is '/' or '?' or '#') return false;
        }

        return false;
    }

    private static int SkipQuotedString(string text, int start)
    {
        var close = FindClosingQuote(text, start);
        return close < 0 ? text.Length : close + 1;
    }

    private static int FindClosingQuote(string text, int quoteStart)
    {
        var quote = text[quoteStart];
        var i = quoteStart + 1;
        while (i < text.Length)
        {
            var c = text[i];
            if (c == '\\')
            {
                i += 2;
                continue;
            }

            if (c == quote) return i;
            i++;
        }

        return -1;
    }

    private static bool IsCssWhitespace(char c) => c is ' ' or '\t' or '\r' or '\n' or '\f';

    private static bool IsIdentChar(char c) => char.IsAsciiLetterOrDigit(c) || c is '_' or '-';
}
