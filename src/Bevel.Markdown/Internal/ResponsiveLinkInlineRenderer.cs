using Markdig.Renderers;
using Markdig.Renderers.Html;
using Markdig.Renderers.Html.Inlines;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;

namespace Bevel.Markdown.Internal;

/// <summary>
///     Renders prepared images as <c>&lt;picture&gt;&lt;source …&gt;&lt;img …&gt;&lt;/picture&gt;</c>. The <c>&lt;img&gt;</c>
///     (alt, title, attributes) is still written by Markdig's own renderer so escaping is unchanged. Everything else
///     is delegated untouched.
/// </summary>
internal sealed class ResponsiveLinkInlineRenderer(IReadOnlyDictionary<LinkInline, BevelResponsiveImage> images) : LinkInlineRenderer
{
    // A prepared image is never offered to TryWriters: its srcset must always be emitted (the variants are already recorded).
    // BevelMarkdown also keeps TryWriter-claimed images away from the service, so this is a backstop.
    public override void Write(RendererBase renderer, MarkdownObject obj)
    {
        if (obj is LinkInline link && images.ContainsKey(link))
        {
            Write((HtmlRenderer)renderer, link);
            return;
        }

        base.Write(renderer, obj);
    }

    protected override void Write(HtmlRenderer renderer, LinkInline link)
    {
        if (!link.IsImage || !renderer.EnableHtmlForInline || !images.TryGetValue(link, out var image))
        {
            base.Write(renderer, link);
            return;
        }

        link.Url = image.FallbackSrc;
        var attributes = link.GetAttributes();
        // The author's sizes moves to <source>; the service's final value is what gets written there.
        attributes.Properties?.RemoveAll(static p => string.Equals(p.Key, "sizes", StringComparison.OrdinalIgnoreCase));
        attributes.AddPropertyIfNotExist("width", image.Width.ToString(System.Globalization.CultureInfo.InvariantCulture));
        attributes.AddPropertyIfNotExist("height", image.Height.ToString(System.Globalization.CultureInfo.InvariantCulture));
        attributes.AddPropertyIfNotExist("loading", "lazy");
        attributes.AddPropertyIfNotExist("decoding", "async");

        renderer.Write("<picture><source type=\"image/webp\" srcset=\"");
        renderer.WriteEscape(image.SrcSet);
        renderer.Write("\" sizes=\"");
        renderer.WriteEscape(image.Sizes);
        renderer.Write("\">");
        base.Write(renderer, link);
        renderer.Write("</picture>");
    }

    /// <summary>The non-blank <c>sizes</c> attribute set on an image with generic attributes, or null.</summary>
    internal static string? AuthorSizes(LinkInline link)
    {
        var props = link.TryGetAttributes()?.Properties;
        if (props is null)
        {
            return null;
        }

        foreach (var (key, value) in props)
        {
            if (string.Equals(key, "sizes", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrWhiteSpace(value))
            {
                return value;
            }
        }

        return null;
    }
}
