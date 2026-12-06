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
    /// <param name="attributes">Extra attributes for the <c>&lt;img&gt;</c> (an invalid name throws <see cref="ArgumentException" />); <c>bool</c> <c>true</c> writes a bare attribute, <c>false</c> and <c>null</c> omit it.</param>
    /// <param name="loading"><c>loading</c> value.</param>
    /// <param name="fetchPriority"><c>fetchpriority</c> value, or <c>null</c> to omit.</param>
    /// <param name="cssClass"><c>class</c> value, or <c>null</c> to omit.</param>
    /// <param name="themeMode">
    ///     How a dark pair is written. <see cref="BevelImageTheme.Media" />: one <c>&lt;picture&gt;</c> whose dark <c>&lt;source&gt;</c>
    ///     elements (<c>media="(prefers-color-scheme: dark)"</c>) come first. <see cref="BevelImageTheme.Attribute" />: two sibling
    ///     <c>&lt;picture data-bevel-theme="light|dark"&gt;</c> for the site's CSS to switch. A dark image that could not be optimized is
    ///     written as a plain <c>&lt;img&gt;</c> in the same structure, never dropped.
    /// </param>
    public static string Write(BevelPreparedImage image, string? alt, IEnumerable<KeyValuePair<string, object?>>? attributes = null,
        string loading = "lazy", string? fetchPriority = null, string? cssClass = null, BevelImageTheme themeMode = BevelImageTheme.Media)
    {
        ArgumentNullException.ThrowIfNull(image);
        var sb = new StringBuilder();
        if (image.Dark is not { } dark)
        {
            WritePicture(sb, image, alt, attributes, loading, fetchPriority, cssClass);
        }
        else if (themeMode == BevelImageTheme.Attribute)
        {
            var list = attributes?.ToList();
            WritePicture(sb, image, alt, list, loading, fetchPriority, cssClass, theme: "light");
            WritePicture(sb, dark, alt, list, loading, fetchPriority, cssClass, theme: "dark");
        }
        else
        {
            WritePicture(sb, image, alt, attributes, loading, fetchPriority, cssClass, darkSources: dark);
        }

        return sb.ToString();
    }

    /// <summary>True when both images have known sizes whose aspect ratios differ (layout shift when the theme changes).</summary>
    public static bool RatiosDiffer(BevelPreparedImage image) =>
        image is { Width: > 0, Height: > 0, Dark: { Width: > 0, Height: > 0 } d } &&
        (long)image.Width * d.Height != (long)d.Width * image.Height;

    private static void WritePicture(StringBuilder sb, BevelPreparedImage image, string? alt,
        IEnumerable<KeyValuePair<string, object?>>? attributes, string loading, string? fetchPriority, string? cssClass,
        string? theme = null, BevelPreparedImage? darkSources = null)
    {
        var optimized = image.SrcSet is not null;
        var wrap = optimized || theme is not null || darkSources is not null;
        if (wrap)
        {
            sb.Append("<picture");
            if (theme is not null) Attr(sb, "data-bevel-theme", theme);
            sb.Append('>');
        }

        if (darkSources is not null)
        {
            const string dark = "(prefers-color-scheme: dark)";
            // AVIF first: a browser takes the first <source> whose type it supports and skips the rest.
            if (darkSources.SrcSet is not null && darkSources.AvifSrcSet is not null)
                Source(sb, "image/avif", darkSources.AvifSrcSet, darkSources.Sizes, dark);

            if (darkSources.SrcSet is not null)
            {
                sb.Append("<source");
                Attr(sb, "media", dark);
                Attr(sb, "type", darkSources.Type ?? "image/webp");
                Attr(sb, "srcset", darkSources.SrcSet);
                Attr(sb, "sizes", darkSources.Sizes);
                sb.Append(" />");
            }

            // The dark original: the fallback for browsers without WebP, and the only dark source when it passes through.
            sb.Append("<source");
            Attr(sb, "media", dark);
            Attr(sb, "srcset", darkSources.Src);
            sb.Append(" />");
        }

        if (optimized && image.AvifSrcSet is not null)
            Source(sb, "image/avif", image.AvifSrcSet, image.Sizes, null);

        if (optimized)
        {
            sb.Append("<source");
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
            var index = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            for (var n = 0; n < attrs.Count; n++) index[attrs[n].Name] = n;
            foreach (var (name, raw) in attributes)
            {
                if (!HtmlAttributeName.IsValid(name))
                    throw new ArgumentException($"'{name}' is not a valid HTML attribute name.", nameof(attributes));
                if (Reserved.Contains(name)) continue;
                string? value = raw switch
                {
                    null or false or true => null,
                    string s => s,
                    IFormattable f => f.ToString(null, CultureInfo.InvariantCulture),
                    var o => o.ToString(),
                };
                var present = raw is not (null or false);
                if (index.TryGetValue(name, out var at))
                {
                    attrs[at] = (attrs[at].Name, present ? value : null, raw is true);
                }
                else if (present)
                {
                    index[name] = attrs.Count;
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
        if (wrap) sb.Append("</picture>");
    }

    private static void Source(StringBuilder sb, string type, string srcset, string sizes, string? media)
    {
        sb.Append("<source");
        if (media is not null) Attr(sb, "media", media);
        Attr(sb, "type", type);
        Attr(sb, "srcset", srcset);
        Attr(sb, "sizes", sizes);
        sb.Append(" />");
    }

    private static void Attr(StringBuilder sb, string name, string? value)
    {
        sb.Append(' ').Append(name).Append("=\"").Append(HtmlEncoder.Default.Encode(value ?? "")).Append('"');
    }
}
