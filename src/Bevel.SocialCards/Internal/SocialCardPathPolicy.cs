using System.Text;
using System.Text.RegularExpressions;

namespace Bevel.SocialCards.Internal;

/// <summary>
///     Path hygiene for card assets. Card-data paths (front matter, selector results) are untrusted: they must be a
///     conservative relative path (letters, digits, <c>- _ . / @</c> and space; no <c>..</c>, no root, no scheme) and resolve
///     only inside the web root. Code paths (options, mapping builder) keep the web root → content root lookup but still pass
///     <see cref="HasSafeStructure"/>.
/// </summary>
internal static partial class SocialCardPathPolicy
{
    public const int MaxLength = 260;

    /// <summary>Strict syntax for card-data paths.</summary>
    public static bool IsAllowedCardDataPath(string? path) =>
        path is { Length: > 0 and <= MaxLength } && AllowedRegex().IsMatch(path) && HasSafeStructure(path, allowLeadingSlash: false);

    /// <summary>No traversal, root, drive, scheme, backslash, control characters or empty segments (decoded form).</summary>
    public static bool HasSafeStructure(string path, bool allowLeadingSlash)
    {
        if (path.Length == 0) return false;
        foreach (var c in path)
        {
            if (char.IsControl(c) || c == '\\' || c == '\0') return false;
        }

        var p = path;
        if (p[0] == '/')
        {
            if (!allowLeadingSlash) return false;
            p = p.TrimStart('/');
        }

        if (p.Length == 0) return false;
        foreach (var seg in p.Split('/'))
        {
            if (seg.Length == 0 || seg is "." or "..") return false;
            if (seg.Contains(':')) return false; // drive letters, schemes
            if (seg.Trim() != seg || seg.EndsWith('.')) return false;
        }

        return true;
    }

    /// <summary>Decodes a request path once; null when it is not valid or still contains an encoded separator or percent.</summary>
    public static string? DecodeOnce(string encoded)
    {
        string decoded;
        try
        {
            decoded = Uri.UnescapeDataString(encoded);
        }
        catch (UriFormatException)
        {
            return null;
        }

        return decoded.Contains('%') ? null : decoded;
    }

    /// <summary>A short, markup-free rendering of a raw value for diagnostics.</summary>
    public static string Describe(string? raw)
    {
        raw ??= "";
        var sb = new StringBuilder();
        foreach (var c in raw.Take(48))
        {
            sb.Append(char.IsLetterOrDigit(c) || c is '-' or '_' or '.' or '/' or '@' or ' ' ? c : '?');
        }

        if (raw.Length > 48) sb.Append('…');
        return sb.ToString();
    }

    /// <summary>Percent-encodes each segment of a relative path (so quotes, parentheses and markup can never appear).</summary>
    public static string EscapePath(string p) =>
        string.Join('/', p.Replace('\\', '/').Split('/').Select(Uri.EscapeDataString));

    /// <summary>A CSS string literal: <c>"…"</c> with <c>\ " &lt; &gt; &amp;</c> and control characters escaped, so <c>&lt;/style</c> cannot occur.</summary>
    public static string CssString(string value)
    {
        var sb = new StringBuilder("\"");
        foreach (var c in value)
        {
            if (c is '\\' or '"' or '<' or '>' or '&' or '\'' or '(' or ')' or ';' or '{' or '}' || char.IsControl(c))
            {
                sb.Append('\\').Append(((int)c).ToString("X", System.Globalization.CultureInfo.InvariantCulture)).Append(' ');
            }
            else
            {
                sb.Append(c);
            }
        }

        return sb.Append('"').ToString();
    }

    /// <summary>
    ///     Follows symbolic links component by component and returns the real path. Used to make sure a file under a root
    ///     is really under it.
    /// </summary>
    public static string Real(string fullPath, int depth = 0)
    {
        var root = Path.GetPathRoot(fullPath) ?? "";
        var current = root;
        foreach (var seg in fullPath[root.Length..].Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar))
        {
            if (seg.Length == 0) continue;
            current = Path.Combine(current, seg);
            if (depth > 16) return current;
            FileSystemInfo info = Directory.Exists(current) ? new DirectoryInfo(current) : new FileInfo(current);
            if (info.LinkTarget is null) continue;
            var target = info.ResolveLinkTarget(returnFinalTarget: true);
            if (target is not null) current = Real(target.FullName, depth + 1);
        }

        return current;
    }

    /// <summary>True when <paramref name="file"/> (after resolving links) is inside <paramref name="root"/> (also resolved).</summary>
    public static bool IsInside(string root, string file)
    {
        var r = Real(Path.GetFullPath(root)).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
        var f = Real(Path.GetFullPath(file));
        var cmp = OperatingSystem.IsWindows() || OperatingSystem.IsMacOS() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        return f.StartsWith(r, cmp);
    }

    [GeneratedRegex(@"^[\p{L}\p{N}_\-./@ ]+$")]
    private static partial Regex AllowedRegex();
}
