// Classes: showcase (ul); showcase__item (li); showcase__shot (span, holds both themed images); data-bevel-theme="light|dark" (picture, from Bevel.Images);
// showcase__title (p) > showcase__link (a, stretched with ::after); showcase__desc (p).
// Source: "- [Title](link){img=name} — description". {img=name} names a pair under wwwroot/img/samples: name-light.png and name-dark.png (800x500).
// DOCS012: malformed ::: showcase.

using System.Text.RegularExpressions;
using Bevel.Images;
using Markdig;
using Markdig.Extensions.CustomContainers;
using Markdig.Helpers;
using Markdig.Renderers;
using Markdig.Renderers.Html;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;

namespace Bevel.Docs.Data.Markdown;

/// <summary>
///     <c>::: showcase</c>: a short row of linked screenshots. Each item emits one Bevel.Images marker <c>&lt;img&gt;</c> with a dark pair; the render-time rewrite turns it into two
///     <c>&lt;picture data-bevel-theme&gt;</c> and CSS shows the one that matches the theme, so a hidden one is never fetched (lazy loading). Width and height are fixed
///     (800x500) so the page does not shift while images load.
/// </summary>
public sealed class ShowcaseExtension : IDocsMarkdownExtension
{
    private static readonly Regex NamePattern = new("^[a-z0-9-]+$", RegexOptions.Compiled);

    public int Order => 20;

    public void Setup(MarkdownPipelineBuilder pipeline) => DocsContainers.Register("showcase");

    public void Setup(MarkdownPipeline pipeline, IMarkdownRenderer renderer)
    {
    }

    public void Process(MarkdownDocument document, DocsRenderContext context)
    {
        foreach (var container in document.Descendants<CustomContainer>().Where(c => c.Info == "showcase").ToList()
                     .AsEnumerable().Reverse())
        {
            var children = ComponentBlocks.Detach(container);
            if (children is not [ListBlock list])
            {
                context.Error("DOCS012",
                    "A '::: showcase' container must contain exactly one list of '- [Title](link){img=name} — description' items.",
                    container.Line);
                continue;
            }

            var blocks = new List<Block> { ComponentBlocks.Html("<ul class=\"showcase\">") };
            var ok = true;
            foreach (var item in list.OfType<ListItemBlock>().ToList())
            {
                if (item is not [ParagraphBlock { Inline: { } inline }] ||
                    inline.FirstChild is not LinkInline link || string.IsNullOrWhiteSpace(link.Url) ||
                    link.TryGetAttributes()?.Properties?.FirstOrDefault(p => p.Key == "img").Value is not { } name ||
                    !NamePattern.IsMatch(name))
                {
                    context.Error("DOCS012", "Each showcase item must be '- [Title](link){img=name} — description'.",
                        item.Line);
                    ok = false;
                    break;
                }

                var altText = $"Home page of {link.FirstChild?.ToString() ?? "the sample"}";
                var rest = new List<Inline>();
                for (var next = link.NextSibling; next is not null; next = next.NextSibling) rest.Add(next);
                foreach (var node in rest) node.Remove();
                link.Remove();
                if (rest is [LiteralInline first, ..])
                    first.Content = new StringSlice(first.Content.ToString().TrimStart()
                        .TrimStart('\u2014', '\u2013', '-').TrimStart());
                var titleInline = new ContainerInline();
                titleInline.AppendChild(link);
                var title = new ParagraphBlock { Inline = titleInline };
                title.GetAttributes().AddClass("showcase__title");
                link.GetAttributes().AddClass("showcase__link");
                link.GetAttributes().Properties?.RemoveAll(p => p.Key == "img");
                var descInline = new ContainerInline();
                foreach (var node in rest) descInline.AppendChild(node);
                var desc = new ParagraphBlock { Inline = descInline };
                desc.GetAttributes().AddClass("showcase__desc");

                // One marker per item: Bevel.Images rewrites it at render time (PageBody -> <BevelHtml>) into two sibling
                // <picture data-bevel-theme="light|dark"> that site.css switches. Raw text in, the marker encodes it.
                var marker = BevelImageMarkers.Img($"/img/samples/{name}-light.png", altText, $"/img/samples/{name}-dark.png",
                    sizes: "(min-width: 64rem) 22rem, min(32rem, 100vw)", // site.css: 3 columns >= 1024px, else one <= 32rem
                    attributes: new Dictionary<string, string>
                    {
                        ["data-bevel-theme"] = "attribute", ["width"] = "800", ["height"] = "500", ["loading"] = "lazy",
                        ["decoding"] = "async"
                    });
                blocks.Add(ComponentBlocks.Html("<li class=\"showcase__item\"><span class=\"showcase__shot\">" +
                                                marker +
                                                "</span><div class=\"showcase__text\">"));
                blocks.Add(title);
                blocks.Add(desc);
                blocks.Add(ComponentBlocks.Html("</div></li>"));
            }

            if (!ok) continue;
            blocks.Add(ComponentBlocks.Html("</ul>"));
            ComponentBlocks.Replace(container, blocks);
        }
    }
}
