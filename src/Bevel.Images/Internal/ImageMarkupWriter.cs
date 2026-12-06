using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;

namespace Bevel.Images.Internal;

/// <summary>
///     The one place that turns a <see cref="BevelPreparedImage" /> into HTML, so <c>&lt;BevelImage&gt;</c>, the marker rewrite and
///     Markdown output agree byte for byte. The attribute order is the order <c>BevelImage</c> has always rendered:
///     <c>src width height alt loading decoding fetchpriority class</c>, then the caller's extra attributes. Every value is
///     HTML-encoded. Extra attributes with the name of an earlier one replace its value in place (as Razor splatting does);
///     <c>src</c>, <c>srcset</c> and <c>sizes</c> can never be overridden by a caller.
/// </summary>
internal static class ImageMarkupWriter
{
    private static readonly HashSet<string> Reserved = new(["src", "srcset", "sizes"], StringComparer.OrdinalIgnoreCase);

    /// <summary>Renders <paramref name="image" /> as <c>&lt;picture&gt;</c> (optimized) or a plain <c>&lt;img&gt;</c>.</summary>
    /// <param name="image">The prepared image.</param>
    /// <param name="alt">Alternative text (encoded).</param>
    /// <param name="attributes">Extra attributes for the <c>&lt;img&gt;</c>; <c>bool</c> <c>true</c> writes a bare attribute, <c>false</c> and <c>null</c> omit it.</param>
    /// <param name="loading"><c>loading</c> value.</param>
    /// <param name="fetchPriority"><c>fetchpriority</c> value, or <c>null</c> to omit.</param>
    /// <param name="cssClass"><c>class</c> value, or <c>null</c> to omit.</param>
    /// <param name="themeMode">How a dark pair is written (used once <see cref="BevelPreparedImage.Dark" /> output is supported).</param>
    public static string Write(BevelPreparedImage image, string? alt, IEnumerable<KeyValuePair<string, object?>>? attributes = null,
        string loading = "lazy", string? fetchPriority = null, string? cssClass = null, BevelImageTheme themeMode = BevelImageTheme.Media)
    {
        ArgumentNullException.ThrowIfNull(image);
        // Dark pairs are written in a later step; fail loudly rather than silently dropping the dark image.
        if (image.Dark is not null) throw new NotSupportedException("Writing a dark image pair is not supported yet.");
        _ = themeMode;

        var sb = new StringBuilder();
        WritePicture(sb, image, alt, attributes, loading, fetchPriority, cssClass);
        return sb.ToString();
    }

    private static void WritePicture(StringBuilder sb, BevelPreparedImage image, string? alt,
        IEnumerable<KeyValuePair<string, object?>>? attributes, string loading, string? fetchPriority, string? cssClass)
    {
        var optimized = image.SrcSet is not null;
        if (optimized)
        {
            sb.Append("<picture><source");
            Attr(sb, "type", image.Type ?? "image/webp");
            Attr(sb, "srcset", image.SrcSet);
            Attr(sb, "sizes", image.Sizes);
            sb.Append(" />");
        }

        var attrs = new List<(string Name, string? Value, bool Bare)>
        {
            ("src", image.Src, false),
            ("width", image.Width?.ToString(CultureInfo.InvariantCulture), false),
            ("height", image.Height?.ToString(CultureInfo.InvariantCulture), false),
            ("alt", alt, false),
            ("loading", loading, false),
            ("decoding", "async", false),
            ("fetchpriority", fetchPriority, false),
            ("class", cssClass, false),
        };
        if (attributes is not null)
        {
            foreach (var (name, raw) in attributes)
            {
                if (string.IsNullOrEmpty(name) || Reserved.Contains(name)) continue;
                string? value = raw switch
                {
                    null or false or true => null,
                    string s => s,
                    IFormattable f => f.ToString(null, CultureInfo.InvariantCulture),
                    var o => o.ToString(),
                };
                var present = raw is not (null or false);
                var at = attrs.FindIndex(a => string.Equals(a.Name, name, StringComparison.OrdinalIgnoreCase));
                if (at >= 0)
                {
                    attrs[at] = (attrs[at].Name, present ? value : null, raw is true);
                }
                else if (present)
                {
                    attrs.Add((name, value, raw is true));
                }
            }
        }

        sb.Append("<img");
        foreach (var (name, value, bare) in attrs)
        {
            if (bare) sb.Append(' ').Append(name);
            else if (value is not null) Attr(sb, name, value);
        }

        sb.Append(" />");
        if (optimized) sb.Append("</picture>");
    }

    private static void Attr(StringBuilder sb, string name, string? value)
    {
        sb.Append(' ').Append(name).Append("=\"").Append(HtmlEncoder.Default.Encode(value ?? "")).Append('"');
    }
}
