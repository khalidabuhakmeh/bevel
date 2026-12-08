// Classes: ul.link-rows > li.link-row (link-row__icon, link-row__title > a.link-row__link, link-row__desc). Compact rows with a
// leading page icon. No arrow: arrows belong to the prev/next pager, so the two never read as the same thing.
// Items that link to the page's own Previous/Next target are dropped; an emptied section (heading included) is removed.
// Source: an H2 titled exactly "Related" or "Next" directly followed by a bullet list where every item starts with a link,
// "- <xref:uid>", "- [[uid]]", "- [Text](xref:uid)" or "- [Text](/url/)", optionally followed by " — text".
// Description: the text after the link when present, else the target page's front-matter description (not for #fragment links).
// Lists that are not all links, and "## Next" sections that are prose, stay as they are. Unresolved xrefs still fail (DOCS033, XrefExtension).

using Markdig;
using Markdig.Helpers;
using Markdig.Renderers;
using Markdig.Renderers.Html;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;

namespace Bevel.Docs.Data.Markdown;

/// <summary>Renders the link list under a <c>## Related</c> or <c>## Next</c> heading as compact link rows.</summary>
public sealed class RelatedCardsExtension : IDocsMarkdownExtension
{
    private static readonly string[] Titles = ["Related", "Next"];

    /// <summary>After <see cref="XrefExtension" /> (60), so the links are already resolved.</summary>
    public int Order => 70;

    public void Setup(MarkdownPipelineBuilder pipeline)
    {
    }

    public void Setup(MarkdownPipeline pipeline, IMarkdownRenderer renderer)
    {
    }

    public void Process(MarkdownDocument document, DocsRenderContext context)
    {
        for (var i = 0; i < document.Count - 1; i++)
        {
            if (document[i] is not HeadingBlock { Level: 2 } heading ||
                !Titles.Contains(HeadingIds.PlainText(heading.Inline), StringComparer.Ordinal) ||
                document[i + 1] is not ListBlock { IsOrdered: false } list ||
                !IsLinkList(list))
                continue;

            var kept = list.OfType<ListItemBlock>().Where(item => !IsNavNeighbor(LeadingLink(item)!.Url, context)).ToList();
            if (kept.Count == 0)
            {
                document.RemoveAt(i + 1);
                document.RemoveAt(i);
                i--;
                continue;
            }

            foreach (var item in list.OfType<ListItemBlock>().Except(kept).ToList()) list.Remove(item);
            ComponentBlocks.Replace(list, Cards(list, context));
        }
    }

    /// <summary>True when the link is exactly the page's Previous or Next target (a #fragment link is not a duplicate).</summary>
    private static bool IsNavNeighbor(string? url, DocsRenderContext context) =>
        Normalize(url) is { Length: > 0 } n &&
        (n == Normalize(context.Page.Prev?.Url) || n == Normalize(context.Page.Next?.Url));

    private static string? Normalize(string? url)
    {
        if (string.IsNullOrEmpty(url) || !url.StartsWith('/') || url.Contains('#') || url.Contains('?')) return null;
        return url.TrimEnd('/').ToLowerInvariant();
    }

    private static bool IsLinkList(ListBlock list) =>
        list.Count > 0 && list.All(static item => LeadingLink(item) is { IsImage: false, Url: { Length: > 0 } });

    private static LinkInline? LeadingLink(Block item) =>
        item is ListItemBlock { Count: 1 } li && li[0] is ParagraphBlock { Inline.FirstChild: LinkInline link }
            ? link
            : null;

    private static List<Block> Cards(ListBlock list, DocsRenderContext context)
    {
        var blocks = new List<Block> { ComponentBlocks.Html("<ul class=\"link-rows\">") };
        foreach (var item in list.OfType<ListItemBlock>().ToList())
        {
            var link = LeadingLink(item)!;
            var rest = new List<Inline>();
            for (var next = link.NextSibling; next is not null; next = next.NextSibling) rest.Add(next);
            foreach (var node in rest) node.Remove();
            link.Remove();
            if (rest is [LiteralInline first, ..])
                first.Content = new StringSlice(first.Content.ToString().TrimStart()
                    .TrimStart('\u2014', '\u2013', '-').TrimStart());
            link.GetAttributes().AddClass("link-row__link");

            var titleInline = new ContainerInline();
            titleInline.AppendChild(link);
            var title = new ParagraphBlock { Inline = titleInline };
            title.GetAttributes().AddClass("link-row__title");

            blocks.Add(ComponentBlocks.Html(
                "<li class=\"link-row\"><span class=\"link-row__icon icon\" aria-hidden=\"true\">article</span><div class=\"link-row__content\">"));
            blocks.Add(title);
            if (rest.Count > 0 && rest.Any(static n => n is not LiteralInline l || l.Content.Length > 0))
            {
                var descInline = new ContainerInline();
                foreach (var node in rest) descInline.AppendChild(node);
                var desc = new ParagraphBlock { Inline = descInline };
                desc.GetAttributes().AddClass("link-row__desc");
                blocks.Add(desc);
            }
            else if (Describe(link.Url, context) is { Length: > 0 } text)
            {
                blocks.Add(ComponentBlocks.Html($"<p class=\"link-row__desc\">{ComponentBlocks.Esc(text)}</p>"));
            }

            blocks.Add(ComponentBlocks.Html("</div></li>"));
        }

        blocks.Add(ComponentBlocks.Html("</ul>"));
        return blocks;
    }

    /// <summary>The front-matter description of the page a root-relative link points at. Links with a fragment point at a part of a page, so they get none.</summary>
    private static string? Describe(string? url, DocsRenderContext context)
    {
        if (url is null || !url.StartsWith('/') || url.Contains('#')) return null;
        var page = context.Pages.FirstOrDefault(p => string.Equals(p.Url, url, StringComparison.OrdinalIgnoreCase));
        if (page is not null) return page.Description;
        return context.Reference.Diagnostics.FirstOrDefault(d => string.Equals(d.Url, url, StringComparison.OrdinalIgnoreCase))
            ?.Summary;
    }
}
