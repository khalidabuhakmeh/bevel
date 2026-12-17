// Wraps every Markdown table in <div class="table-frame"><div class="table-frame__viewport"><div class="table-scroll" ...>,
// so a wide table scrolls inside its own box instead of breaking the page layout or splitting code tokens across lines.
// Also classifies prose columns (col-prose) and long multi-word headers (col-wrap), and wraps standalone SVG diagrams in
// <div class="diagram-scroll">. Styles: wwwroot/css/site.css; scroll cue enhancement: wwwroot/js/site.js.

using Markdig;
using Markdig.Extensions.Tables;
using Markdig.Renderers;
using Markdig.Renderers.Html;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;

namespace Bevel.Docs.Data.Markdown;

/// <summary>Scroll container and column classification for Markdown tables and SVG diagrams.</summary>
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
            ClassifyColumns(table);
            if (table.Parent is not ContainerBlock parent) continue;
            var index = parent.IndexOf(table);
            if (index < 0) continue;
            parent.Insert(index + 1, ComponentBlocks.Html("</div></div></div>"));
            parent.Insert(index,
                ComponentBlocks.Html(
                    "<div class=\"table-frame\"><div class=\"table-frame__viewport\"><div class=\"table-scroll\" role=\"region\" tabindex=\"0\" aria-label=\"Table\">"));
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

    private static void ClassifyColumns(Table table)
    {
        TableRow? header = null;
        var bodyRows = new List<TableRow>();
        foreach (var child in table)
        {
            if (child is not TableRow row) continue;
            if (row.IsHeader && header is null) header = row;
            else bodyRows.Add(row);
        }

        if (header is null || header.Count == 0) return;

        for (var c = 0; c < header.Count; c++)
        {
            if (header[c] is not TableCell headerCell) continue;
            var (hdrTotal, _, hdrSpaces) = MeasureCell(headerCell);
            if (hdrTotal > 24 && hdrSpaces >= 2)
                headerCell.GetAttributes().AddClass("col-wrap");

            if (header.Count < 2) continue;
            foreach (var row in bodyRows)
            {
                if (c >= row.Count || row[c] is not TableCell bodyCell) continue;
                var (_, proseLen, proseSpaces) = MeasureCell(bodyCell);
                if (proseLen >= 36 && proseSpaces >= 4)
                {
                    headerCell.GetAttributes().AddClass("col-prose");
                    break;
                }
            }
        }
    }

    private static (int Total, int Prose, int ProseSpaces) MeasureCell(TableCell cell)
    {
        int total = 0, prose = 0, spaces = 0;
        foreach (var leaf in cell.Descendants<LeafBlock>())
        {
            if (leaf.Inline is null) continue;
            Walk(leaf.Inline, ref total, ref prose, ref spaces);
        }

        return (total, prose, spaces);
    }

    private static void Walk(Inline inline, ref int total, ref int prose, ref int spaces)
    {
        switch (inline)
        {
            case CodeInline code:
                total += code.Content.Length;
                break;
            case LiteralInline lit:
                var len = lit.Content.Length;
                total += len;
                prose += len;
                for (var i = lit.Content.Start; i <= lit.Content.End; i++)
                {
                    if (char.IsWhiteSpace(lit.Content.Text[i])) spaces++;
                }

                break;
            case ContainerInline container:
                for (var child = container.FirstChild; child is not null; child = child.NextSibling)
                    Walk(child, ref total, ref prose, ref spaces);
                break;
        }
    }
}
