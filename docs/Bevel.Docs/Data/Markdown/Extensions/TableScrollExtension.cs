// Wraps every Markdown table in <div class="table-scroll" tabindex="0" role="region">, so a wide table scrolls inside
// its own box instead of breaking the page layout. Also wraps a paragraph that holds only an SVG diagram in
// <div class="diagram-scroll" tabindex="0" role="region">, so a diagram that scrolls sideways on a phone can be scrolled
// from the keyboard. Styles: .table-scroll and .diagram-scroll in wwwroot/css/site.css.

using Markdig;
using Markdig.Extensions.Tables;
using Markdig.Renderers;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;

namespace Bevel.Docs.Data.Markdown;

/// <summary>Scroll container around Markdown tables.</summary>
public sealed class TableScrollExtension : IDocsMarkdownExtension
{
    public int Order => 90;

    public void Setup(MarkdownPipelineBuilder pipeline)
    {
    }

    public void Setup(MarkdownPipeline pipeline, IMarkdownRenderer renderer)
    {
    }

    public void Process(MarkdownDocument document, DocsRenderContext context)
    {
        foreach (var table in document.Descendants<Table>().ToList())
        {
            if (table.Parent is not ContainerBlock parent) continue;
            var index = parent.IndexOf(table);
            if (index < 0) continue;
            parent.Insert(index + 1, ComponentBlocks.Html("</div>"));
            parent.Insert(index,
                ComponentBlocks.Html(
                    "<div class=\"table-scroll\" role=\"region\" tabindex=\"0\" aria-label=\"Table\">"));
        }

        foreach (var paragraph in document.Descendants<ParagraphBlock>().ToList())
        {
            if (paragraph.Parent is not ContainerBlock parent) continue;
            if (paragraph.Inline?.FirstChild is not LinkInline { IsImage: true, Url: { } url } image
                || image.NextSibling is not null
                || !url.EndsWith(".svg", StringComparison.OrdinalIgnoreCase)) continue;
            var index = parent.IndexOf(paragraph);
            if (index < 0) continue;
            parent.Insert(index + 1, ComponentBlocks.Html("</div>"));
            parent.Insert(index,
                ComponentBlocks.Html(
                    "<div class=\"diagram-scroll\" role=\"region\" tabindex=\"0\" aria-label=\"Diagram, scrolls sideways on narrow screens\">"));
        }
    }
}
