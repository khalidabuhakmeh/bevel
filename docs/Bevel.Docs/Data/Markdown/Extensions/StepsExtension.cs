// Classes: steps (ol); step (li); step__badge (aria-hidden "01"); step__body; step__title (the heading, excluded from the TOC but keeps its id).
// DOCS011: malformed ::: steps.

using Markdig;
using Markdig.Extensions.CustomContainers;
using Markdig.Renderers;
using Markdig.Renderers.Html;
using Markdig.Syntax;

namespace Bevel.Docs.Data.Markdown;

/// <summary>
///     <c>::: steps</c>: every <c>###</c> heading starts a numbered step. Step titles render one level below the
///     section they sit in: <c>h3</c> under a <c>##</c> section, <c>h2</c> when no <c>##</c> heading comes before the
///     container (the steps then sit directly under the page's <c>h1</c>, and an <c>h3</c> would skip a level).
/// </summary>
public sealed class StepsExtension : IDocsMarkdownExtension
{
    public const string TitleClass = "step__title";

    public int Order => 20;

    public void Setup(MarkdownPipelineBuilder pipeline) => DocsContainers.Register("steps");

    public void Setup(MarkdownPipeline pipeline, IMarkdownRenderer renderer)
    {
    }

    public void Process(MarkdownDocument document, DocsRenderContext context)
    {
        // Later containers are processed first, so a promoted title never counts as a section for an earlier one.
        foreach (var container in document.Descendants<CustomContainer>().Where(c => c.Info == "steps").ToList()
                     .AsEnumerable().Reverse())
        {
            var underSection = document.Descendants<HeadingBlock>()
                .Any(h => h.Level == 2 && h.Line < container.Line && h.TryGetAttributes()?.Classes?.Contains(TitleClass) != true);
            var children = ComponentBlocks.Detach(container);
            if (children.Count == 0 || children[0] is not HeadingBlock { Level: 3 })
            {
                context.Error("DOCS011", "A '::: steps' container must start with a '### Step title' heading.",
                    container.Line);
                continue;
            }

            var blocks = new List<Block> { ComponentBlocks.Html("<ol class=\"steps\">") };
            var number = 0;
            var open = false;
            foreach (var child in children)
            {
                if (child is HeadingBlock { Level: 3 } heading)
                {
                    if (open) blocks.Add(ComponentBlocks.Html("</div></li>"));
                    number++;
                    blocks.Add(ComponentBlocks.Html(
                        $"<li class=\"step\"><span class=\"step__badge\" aria-hidden=\"true\">{number:00}</span><div class=\"step__body\">"));
                    heading.GetAttributes().AddClass(TitleClass);
                    if (!underSection) heading.Level = 2;
                    open = true;
                }

                blocks.Add(child);
            }

            blocks.Add(ComponentBlocks.Html("</div></li></ol>"));
            ComponentBlocks.Replace(container, blocks);
        }
    }
}
