using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Bevel;

/// <summary>
///     Sanitizes strings for dev tools output (panels, the API, the page, logs): control characters are escaped, length
///     is capped, and URL-like values are reduced to scheme, host, port and path (see <see cref="DevToolsUrl" />).
///     Public so packages can sanitize at the source.
/// </summary>
public static partial class DevToolsText
{
    /// <summary>Default maximum length of a sanitized string.</summary>
    public const int DefaultMaxLength = 500;

    // The truncation marker is never part of a URL: text that was already truncated (and ends in "…") must not have the
    // marker percent-encoded when it passes through here again.
    [GeneratedRegex(@"[A-Za-z][A-Za-z0-9+.\-]*://[^\s<>""'`…]+", RegexOptions.CultureInvariant)]
    private static partial Regex UrlLike();

    /// <summary>
    ///     Single-line safe text: control characters (including line breaks and tabs) become visible escapes
    ///     (<c>\n</c>, <c>\t</c>, <c>\u001B</c>), every <c>scheme://…</c> value goes through
    ///     <see cref="DevToolsUrl.Sanitize" /> (an invalid or non-http(s) one becomes <c>[url omitted]</c>), and the result
    ///     is cut at <paramref name="maxLength" /> characters with a <c>…</c> marker. <c>null</c> gives an empty string.
    /// </summary>
    public static string Safe(string? value, int maxLength = DefaultMaxLength)
    {
        return Sanitize(value, maxLength, false);
    }

    /// <summary>
    ///     Like <see cref="Safe" /> but keeps line breaks (normalized to <c>\n</c>) and tabs, for preformatted text.
    ///     Other control characters are still escaped.
    /// </summary>
    public static string SafeMultiline(string? value, int maxLength = 8000)
    {
        return Sanitize(value, maxLength, true);
    }

    private static string Sanitize(string? value, int maxLength, bool multiline)
    {
        if (string.IsNullOrEmpty(value)) return "";
        if (maxLength < 1) maxLength = 1;

        // Cap early so an enormous input is never fully processed (escapes can grow it, so leave headroom).
        var input = value.Length > maxLength * 4 + 64 ? value[..(maxLength * 4 + 64)] : value;
        input = UrlLike().Replace(input, static m => DevToolsUrl.Sanitize(m.Value) ?? "[url omitted]");

        var sb = new StringBuilder(Math.Min(input.Length, maxLength) + 8);
        var truncated = false;
        for (var i = 0; i < input.Length; i++)
        {
            var c = input[i];
            string? escape = null;
            if (c == '\r')
            {
                if (multiline)
                {
                    if (i + 1 < input.Length && input[i + 1] == '\n') continue; // \r\n -> \n
                    escape = "\n";
                }
                else escape = "\\r";
            }
            else if (c == '\n') escape = multiline ? "\n" : "\\n";
            else if (c == '\t') escape = multiline ? "\t" : "\\t";
            else if (char.IsControl(c) || c is '\u2028' or '\u2029' or '\u200E' or '\u200F' or (>= '\u202A' and <= '\u202E')
                     or (>= '\u2066' and <= '\u2069'))
                escape = "\\u" + ((int)c).ToString("X4", CultureInfo.InvariantCulture);

            var piece = escape ?? c.ToString();
            if (sb.Length + piece.Length > maxLength)
            {
                truncated = true;
                break;
            }

            sb.Append(piece);
        }

        if (!truncated && input.Length < value.Length) truncated = true;
        if (truncated)
        {
            if (sb.Length >= maxLength) sb.Length = Math.Max(0, maxLength - 1);
            sb.Append('…');
        }

        return sb.ToString();
    }
}

/// <summary>
///     The one rule for URLs in dev tools output: only absolute <c>http</c>/<c>https</c> URLs or site-relative paths
///     survive, without credentials, query or fragment.
/// </summary>
public static class DevToolsUrl
{
    /// <summary>The longest URL kept.</summary>
    public const int MaxLength = 2048;

    /// <summary>
    ///     Reduces an absolute URL to <c>scheme://host[:port]/path</c>. Returns <c>null</c> (omit it) for a value that is not
    ///     an absolute <c>http</c>/<c>https</c> URL, contains control characters, has no host or is longer than
    ///     <see cref="MaxLength" />. User info, query and fragment are removed.
    /// </summary>
    public static string? Sanitize(string? url)
    {
        if (string.IsNullOrWhiteSpace(url)) return null;
        var value = url.Trim();
        if (value.Length > MaxLength * 4 || value.Any(static c => char.IsControl(c) || c == '\\')) return null;
        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri)) return null;
        if (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps) return null;
        if (string.IsNullOrEmpty(uri.Host)) return null;

        var port = uri.IsDefaultPort ? "" : ":" + uri.Port.ToString(CultureInfo.InvariantCulture);
        var result = $"{uri.Scheme}://{uri.Host}{port}{uri.AbsolutePath}";
        return result.Length > MaxLength ? null : result;
    }

    /// <summary>
    ///     Normalizes a site-relative path: it must start with a single <c>/</c>; query and fragment are removed; control
    ///     characters, backslashes, <c>//</c> and <c>..</c> segments are rejected (<c>null</c>).
    /// </summary>
    public static string? SanitizePath(string? path)
    {
        if (string.IsNullOrEmpty(path) || path[0] != '/') return null;
        var end = path.IndexOfAny(['?', '#']);
        var p = end >= 0 ? path[..end] : path;
        if (p.Length == 0 || p.Length > MaxLength || p.StartsWith("//", StringComparison.Ordinal) ||
            p.Any(static c => char.IsControl(c) || c == '\\' || char.IsWhiteSpace(c)))
            return null;
        if (p.Split('/').Any(static s => s is ".." or "." || s.Equals("%2e%2e", StringComparison.OrdinalIgnoreCase)))
            return null;
        return p;
    }

    /// <summary>
    ///     <see cref="SanitizePath" /> for values starting with <c>/</c>, else <see cref="Sanitize" />. <c>null</c> means the
    ///     link must be omitted.
    /// </summary>
    public static string? SanitizeLink(string? href)
    {
        if (string.IsNullOrEmpty(href)) return null;
        return href[0] == '/' ? SanitizePath(href) : Sanitize(href);
    }
}
