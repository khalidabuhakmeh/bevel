using Markdig.Renderers;
using Markdig.Renderers.Html;

namespace Bevel.Markdown.Internal;

/// <summary>Writes the nonce marker that <c>MarkdownComponents.Split</c> cuts at. Malformed blocks write nothing.</summary>
internal sealed class ComponentBlockRenderer : HtmlObjectRenderer<MarkdownComponentBlock>
{
    internal static string Marker(string nonce, int index) => $"<!--bevelmd:{nonce}:{index}-->";

    protected override void Write(HtmlRenderer renderer, MarkdownComponentBlock obj)
    {
        if (obj.Malformed) return;
        renderer.EnsureLine();
        renderer.Write(Marker(obj.Nonce, obj.Index)).WriteLine();
    }
}
