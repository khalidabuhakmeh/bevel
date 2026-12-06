using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Bevel.Images.Internal;

/// <summary>
///     Reads the intrinsic size of an SVG from its root element without parsing the whole file: numeric <c>width</c> and
///     <c>height</c> (unitless or <c>px</c>), otherwise the <c>viewBox</c>. Anything else (percentages, other units,
///     malformed markup, unreadable files) yields <c>null</c>; it never throws and never warns.
/// </summary>
internal static partial class SvgDimensions
{
    private const int MaxHeadBytes = 64 * 1024;

    [GeneratedRegex(@"(?<name>[A-Za-z_:][-A-Za-z0-9_:.]*)\s*=\s*(?:""(?<v>[^""]*)""|'(?<v>[^']*)')", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Attribute();

    public static (int Width, int Height)? TryRead(string path)
    {
        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 4096, false);
            var buffer = new byte[MaxHeadBytes];
            var read = 0;
            int n;
            while (read < buffer.Length && (n = stream.Read(buffer, read, buffer.Length - read)) > 0) read += n;
            return TryParse(Encoding.UTF8.GetString(buffer, 0, read));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or RegexMatchTimeoutException)
        {
            return null;
        }
    }

    /// <summary>Parses the root <c>&lt;svg&gt;</c> start tag of <paramref name="svg" />.</summary>
    internal static (int Width, int Height)? TryParse(string svg)
    {
        try
        {
            if (RootAttributes(svg) is not { } rootAttributes) return null;
            string? width = null, height = null, viewBox = null;
            foreach (Match m in Attribute().Matches(rootAttributes))
            {
                var value = m.Groups["v"].Value;
                switch (m.Groups["name"].Value)
                {
                    case "width": width = value; break;
                    case "height": height = value; break;
                    case "viewBox": viewBox = value; break;
                }
            }

            if (Length(width) is { } w && Length(height) is { } h) return Whole(w, h);
            if (viewBox is null) return null;
            var parts = viewBox.Split([' ', ',', '\t', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length != 4) return null;
            return double.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out var vw)
                   && double.TryParse(parts[3], NumberStyles.Float, CultureInfo.InvariantCulture, out var vh)
                ? Whole(vw, vh)
                : null;
        }
        catch (RegexMatchTimeoutException)
        {
            return null;
        }
    }

    /// <summary>
    ///     The attribute text of the document's first element when it is <c>svg</c> (case-sensitive; an <c>xmlns</c> prefix such as
    ///     <c>svg:svg</c> is allowed), after skipping the BOM, whitespace, the XML declaration, processing instructions, comments, the
    ///     DOCTYPE (with its internal subset) and CDATA. Text, another root element or an unterminated construct yields <c>null</c>.
    ///     A plain scanner: no XML parser, no DTD processing, never past the end of the window.
    /// </summary>
    private static string? RootAttributes(string s)
    {
        var i = 0;
        if (s.Length > 0 && s[0] == '\uFEFF') i++;
        while (true)
        {
            while (i < s.Length && char.IsWhiteSpace(s[i])) i++;
            if (i >= s.Length || s[i] != '<') return null;
            if (At(s, i, "<?")) { if (!SkipTo(s, ref i, "?>")) return null; continue; }
            if (At(s, i, "<!--")) { i += 4; if (!SkipTo(s, ref i, "-->")) return null; continue; }
            if (At(s, i, "<![CDATA[")) { i += 9; if (!SkipTo(s, ref i, "]]>")) return null; continue; }
            if (At(s, i, "<!DOCTYPE")) { if (!SkipDoctype(s, ref i)) return null; continue; }
            break;
        }

        var nameStart = ++i;
        while (i < s.Length && !char.IsWhiteSpace(s[i]) && s[i] is not ('>' or '/')) i++;
        var name = s[nameStart..i];
        var colon = name.IndexOf(':');
        if ((colon < 0 ? name : name[(colon + 1)..]) != "svg" || colon == 0) return null;

        var attrStart = i;
        char quote = '\0';
        for (; i < s.Length; i++)
        {
            var c = s[i];
            if (quote != '\0') { if (c == quote) quote = '\0'; }
            else if (c is '"' or '\'') quote = c;
            else if (c == '>') return s[attrStart..i];
        }

        return null;
    }

    private static bool At(string s, int i, string token) => string.CompareOrdinal(s, i, token, 0, token.Length) == 0;

    private static bool SkipTo(string s, ref int i, string end)
    {
        var at = s.IndexOf(end, i, StringComparison.Ordinal);
        if (at < 0) return false;
        i = at + end.Length;
        return true;
    }

    /// <summary>Skips <c>&lt;!DOCTYPE ... [internal subset] &gt;</c>: quotes, brackets and comments inside the subset are honored.</summary>
    private static bool SkipDoctype(string s, ref int i)
    {
        i += 9;
        var depth = 0;
        while (i < s.Length)
        {
            var c = s[i];
            if (c is '"' or '\'')
            {
                var q = s.IndexOf(c, i + 1);
                if (q < 0) return false;
                i = q + 1;
            }
            else if (At(s, i, "<!--")) { i += 4; if (!SkipTo(s, ref i, "-->")) return false; }
            else if (At(s, i, "<?")) { if (!SkipTo(s, ref i, "?>")) return false; }
            else
            {
                i++;
                if (c == '[') depth++;
                else if (c == ']' && depth > 0) depth--;
                else if (c == '>' && depth == 0) return true;
            }
        }

        return false;
    }

    private static double? Length(string? value)
    {
        if (value is null) return null;
        var v = value.Trim();
        if (v.EndsWith("px", StringComparison.OrdinalIgnoreCase)) v = v[..^2].TrimEnd();
        return double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out var d) ? d : null;
    }

    private static (int Width, int Height)? Whole(double w, double h)
    {
        if (!double.IsFinite(w) || !double.IsFinite(h) || w <= 0 || h <= 0 || w > 100_000 || h > 100_000) return null;
        return ((int)Math.Max(1, Math.Round(w)), (int)Math.Max(1, Math.Round(h)));
    }
}
