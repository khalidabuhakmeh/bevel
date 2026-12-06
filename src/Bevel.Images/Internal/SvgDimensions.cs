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

    [GeneratedRegex(@"<svg(?=[\s/>])(?<attrs>(?:""[^""]*""|'[^']*'|[^>""'])*)>", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex RootElement();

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
            var root = RootElement().Match(svg);
            if (!root.Success) return null;
            string? width = null, height = null, viewBox = null;
            foreach (Match m in Attribute().Matches(root.Groups["attrs"].Value))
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
