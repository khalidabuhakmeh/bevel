using System.Text;
using System.Text.RegularExpressions;

namespace Bevel.StructuredData.Internal;

/// <summary>
///     Makes untrusted values safe for logs and exception messages (security amendment L1): URL userinfo and query values are
///     redacted, control characters are escaped, and the result is capped at 200 characters.
/// </summary>
internal static class DiagnosticText
{
    private const int MaxLength = 200;

    public static string Safe(string? value)
    {
        if (value is null) return "(null)";
        return Truncate(Escape(Redact(value)));
    }

    private static readonly Regex SchemePrefix = new(@"^[A-Za-z][A-Za-z0-9+.\-]*:", RegexOptions.Compiled | RegexOptions.CultureInvariant);
    private static readonly Regex UserInfo = new(@"(?<=^|[/\s])[^/\s@?#]*:[^/\s@?#]*@", RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static string Redact(string s)
    {
        var hash = s.IndexOf('#');
        var main = hash < 0 ? s : s[..hash];
        var fragment = hash < 0 ? "" : s[hash..];

        var scheme = SchemePrefix.Match(main.TrimStart());
        if (scheme.Success)
        {
            var name = scheme.Value[..^1];
            var isWeb = name.Equals("http", StringComparison.OrdinalIgnoreCase) || name.Equals("https", StringComparison.OrdinalIgnoreCase);
            // Non-http(s) URIs (mailto:, javascript:, data:, ftp:, ...) are never echoed beyond their scheme.
            if (!isWeb) return name + ":***" + fragment;
        }

        var q = main.IndexOf('?');
        var path = q < 0 ? main : main[..q];
        var query = q < 0 ? null : main[(q + 1)..];

        var schemeEnd = path.IndexOf("://", StringComparison.Ordinal);
        if (schemeEnd >= 0 || path.StartsWith("//", StringComparison.Ordinal))
        {
            var start = schemeEnd >= 0 ? schemeEnd + 3 : 2;
            var authEnd = path.IndexOf('/', start);
            if (authEnd < 0) authEnd = path.Length;
            var at = path.LastIndexOf('@', Math.Max(start, authEnd) - 1, authEnd - start);
            if (at >= 0) path = path[..start] + "***@" + path[(at + 1)..];
        }

        path = UserInfo.Replace(path, "***@");
        if (query is null) return path + fragment;
        var parts = query.Split('&').Select(static p =>
        {
            var eq = p.IndexOf('=');
            return eq < 0 ? (p.Length == 0 ? p : "***") : p[..eq] + "=***";
        });
        return path + "?" + string.Join('&', parts) + fragment;
    }

    private static string Escape(string s)
    {
        var sb = new StringBuilder(s.Length);
        foreach (var c in s)
        {
            if (char.IsControl(c) || c is '\u2028' or '\u2029') sb.Append("\\u").Append(((int)c).ToString("X4"));
            else sb.Append(c);
        }

        return sb.ToString();
    }

    private static string Truncate(string s)
    {
        if (s.Length <= MaxLength) return s;
        var cut = MaxLength;
        var bs = s.LastIndexOf('\\', cut - 1);
        if (bs >= 0 && bs > cut - 6 && s[bs + 1] == 'u') cut = bs; // do not split a \uXXXX escape
        return s[..cut] + $"…(+{s.Length - cut} chars)";
    }
}
