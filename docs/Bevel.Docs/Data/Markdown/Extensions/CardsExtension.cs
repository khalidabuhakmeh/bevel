// Classes: cards (ul); card (li); card__icon (.icon); card__title (p) > card__link (a, stretch it with ::after); card__desc (p). "::: cards compact" adds cards--compact: a quiet inline row (hairline, no icon tile) for secondary links. "::: cards cta" is a call to action: one full-width accent card with a larger title and an arrow.
// Source: "- [Title](link) — description", optional icon: "- [Title](link){icon=rocket_launch} — description". Default icon: article.
// DOCS012: malformed ::: cards.

using System.Text.RegularExpressions;
using Markdig;
using Markdig.Helpers;
using Markdig.Extensions.CustomContainers;
using Markdig.Renderers;
using Markdig.Renderers.Html;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;

namespace Bevel.Docs.Data.Markdown;

/// <summary><c>::: cards</c>: a list of <c>[Title](link) — description</c> items becomes a grid of link cards.</summary>
public sealed class CardsExtension : IDocsMarkdownExtension
{
    public const string DefaultIcon = "article";

    public int Order => 20;

    public void Setup(MarkdownPipelineBuilder pipeline) => DocsContainers.Register("cards");

    public void Setup(MarkdownPipeline pipeline, IMarkdownRenderer renderer)
    {
    }

    public void Process(MarkdownDocument document, DocsRenderContext context)
    {
        foreach (var container in document.Descendants<CustomContainer>().Where(c => c.Info == "cards").ToList()
                     .AsEnumerable().Reverse())
        {
            var children = ComponentBlocks.Detach(container);
            if (children is not [ListBlock list])
            {
                context.Error("DOCS012",
                    "A '::: cards' container must contain exactly one list of '- [Title](link) — description' items.",
                    container.Line);
                continue;
            }

            var known = IconNames.Load(context);
            var arg = container.Arguments?.Trim();
            var modifier = arg is "compact" or "cta" ? $" cards--{arg}" : "";
            var blocks = new List<Block> { ComponentBlocks.Html($"<ul class=\"cards{modifier}\">") };
            var ok = true;
            foreach (var item in list.OfType<ListItemBlock>().ToList())
            {
                if (item is not [ParagraphBlock { Inline: { } inline } paragraph] ||
                    inline.FirstChild is not LinkInline link || string.IsNullOrWhiteSpace(link.Url))
                {
                    context.Error("DOCS012", "Each card must be '- [Title](link) — description'.", item.Line);
                    ok = false;
                    break;
                }

                var icon = DefaultIcon;
                if (link.TryGetAttributes()?.Properties?.FirstOrDefault(p => p.Key == "icon").Value is { } named)
                {
                    if (!IconNamePattern.IsMatch(named))
                    {
                        context.Error("DOCS012",
                            $"Invalid card icon '{named}'. Use a Material Symbols name such as 'rocket_launch'.",
                            item.Line);
                        ok = false;
                        break;
                    }

                    if (known is not null && !known.Contains(named))
                    {
                        context.Error("DOCS012",
                            $"Unknown card icon '{named}': it is not in the icon font. Nearest: {string.Join(", ", IconNames.Nearest(known, named))}. " +
                            "To add one, edit wwwroot/fonts/material-symbols.icons.txt and run eng/fetch-icons.sh.",
                            item.Line);
                        ok = false;
                        break;
                    }

                    icon = named;
                }

                // Description: everything after the link, minus a leading dash.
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
                title.GetAttributes().AddClass("card__title");
                link.GetAttributes().AddClass("card__link");
                link.GetAttributes().Properties?.RemoveAll(p => p.Key == "icon");
                var descInline = new ContainerInline();
                foreach (var node in rest) descInline.AppendChild(node);
                var desc = new ParagraphBlock { Inline = descInline };
                desc.GetAttributes().AddClass("card__desc");

                blocks.Add(ComponentBlocks.Html(
                    $"<li class=\"card\"><span class=\"card__icon\">{ComponentBlocks.Icon(icon)}</span><div class=\"card__content\">"));
                blocks.Add(title);
                blocks.Add(desc);
                blocks.Add(ComponentBlocks.Html(arg == "cta"
                    ? $"</div><span class=\"card__arrow\">{ComponentBlocks.Icon("arrow_forward")}</span></li>"
                    : "</div></li>"));
            }

            if (!ok) continue;
            blocks.Add(ComponentBlocks.Html("</ul>"));
            ComponentBlocks.Replace(container, blocks);
        }
    }

    private static readonly Regex IconNamePattern = new("^[a-z0-9_]+$", RegexOptions.Compiled);
}
