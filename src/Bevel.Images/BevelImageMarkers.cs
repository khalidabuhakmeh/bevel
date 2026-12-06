using System.Text;
using System.Text.Encodings.Web;
using System.Text.RegularExpressions;

namespace Bevel.Images;

/// <summary>
///     Emits <c>&lt;img data-bevel-image&gt;</c> marker tags from synchronous producers (Markdig renderers and extensions, string
///     builders). A later async pass (<see cref="IBevelImages.RewriteHtmlAsync" />) replaces each marker with optimized markup.
/// </summary>
public static partial class BevelImageMarkers
{
    private static readonly HashSet<string> Reserved = new(
        ["src", "alt", "srcset", "sizes", "data-bevel-image", "data-bevel-dark", "data-bevel-sizes"], StringComparer.OrdinalIgnoreCase);

    [GeneratedRegex(@"^[A-Za-z_:][-A-Za-z0-9_:.]*$", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex AttributeName();

    /// <summary>Builds a marker <c>&lt;img&gt;</c> tag. Every value is HTML-encoded; pass raw text.</summary>
    /// <param name="src">Site-relative source such as <c>/img/a.png</c>.</param>
    /// <param name="alt">Alternative text.</param>
    /// <param name="darkSrc">Optional dark variant (<c>data-bevel-dark</c>).</param>
    /// <param name="sizes">Optional <c>sizes</c> (<c>data-bevel-sizes</c>).</param>
    /// <param name="attributes">
    ///     Extra attributes, written in order after the marker ones (for example <c>class</c>, <c>loading</c>, <c>data-bevel-theme</c>,
    ///     <c>width</c>). <c>src</c>, <c>alt</c>, <c>srcset</c>, <c>sizes</c> and the other marker attributes are ignored here.
    /// </param>
    /// <exception cref="ArgumentException">An attribute name is not a valid HTML attribute name.</exception>
    public static string Img(string src, string alt, string? darkSrc = null, string? sizes = null,
        IReadOnlyDictionary<string, string>? attributes = null)
    {
        ArgumentNullException.ThrowIfNull(src);
        ArgumentNullException.ThrowIfNull(alt);
        var sb = new StringBuilder("<img data-bevel-image");
        Append(sb, "src", src);
        Append(sb, "alt", alt);
        if (!string.IsNullOrEmpty(darkSrc)) Append(sb, "data-bevel-dark", darkSrc);
        if (!string.IsNullOrWhiteSpace(sizes)) Append(sb, "data-bevel-sizes", sizes);
        if (attributes is not null)
        {
            foreach (var (name, value) in attributes)
            {
                if (name is null || !AttributeName().IsMatch(name))
                    throw new ArgumentException($"'{name}' is not a valid HTML attribute name.", nameof(attributes));
                if (Reserved.Contains(name)) continue;
                Append(sb, name, value ?? "");
            }
        }

        return sb.Append(" />").ToString();
    }

    private static void Append(StringBuilder sb, string name, string value) =>
        sb.Append(' ').Append(name).Append("=\"").Append(HtmlEncoder.Default.Encode(value)).Append('"');
}
