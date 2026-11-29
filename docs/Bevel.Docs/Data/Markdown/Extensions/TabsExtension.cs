// Classes: tabs (wrapper, data-tabs); tabs__list (role=tablist); tabs__tab (button role=tab, aria-selected); tabs__panel (role=tabpanel; panels after the first have the `hidden` attribute).
// Without JS the first panel shows. wwwroot/js/tabs.js wires clicks and arrow keys.
// DOCS013: malformed ::: tabs.

using Markdig;
using Markdig.Extensions.CustomContainers;
using Markdig.Renderers;
using Markdig.Syntax;

namespace Bevel.Docs.Data.Markdown;

/// <summary><c>::: tabs</c>: each <c>### Label</c> heading or <c>== Label</c> line starts a tab.</summary>
public sealed class TabsExtension : IDocsMarkdownExtension
{
    public int Order => 20;

    public void Setup(MarkdownPipelineBuilder pipeline) => DocsContainers.Register("tabs");

    public void Setup(MarkdownPipeline pipeline, IMarkdownRenderer renderer)
    {
    }

    public void Process(MarkdownDocument document, DocsRenderContext context)
    {
        var containers = document.Descendants<CustomContainer>().Where(c => c.Info == "tabs").ToList();
        var ids = containers.Select((c, i) => (c, id: $"tabs-{i + 1}")).ToList();
        foreach (var (container, id) in ids.AsEnumerable().Reverse())
        {
            var children = ComponentBlocks.Detach(container);
            var tabs = new List<(string Label, List<Block> Body)>();
            var failed = false;
            foreach (var child in children)
            {
                if (TryLabel(child, out var label))
                    tabs.Add((label, []));
                else if (tabs.Count == 0)
                {
                    context.Error("DOCS013",
                        "A '::: tabs' container must start with a '### Label' heading or a '== Label' line.",
                        child.Line);
                    failed = true;
                    break;
                }
                else
                    tabs[^1].Body.Add(child);
            }

            if (failed) continue;
            if (tabs.Count == 0)
            {
                context.Error("DOCS013", "A '::: tabs' container needs at least one tab.", container.Line);
                continue;
            }

            if (tabs.FindIndex(static t => t.Label.Length == 0) is >= 0 and var empty)
            {
                context.Error("DOCS013", $"Tab {empty + 1} has no label.", container.Line);
                continue;
            }

            var list = string.Concat(tabs.Select((t, i) =>
                $"<button type=\"button\" class=\"tabs__tab\" role=\"tab\" id=\"{id}-tab-{i + 1}\" aria-controls=\"{id}-panel-{i + 1}\" " +
                $"aria-selected=\"{(i == 0 ? "true" : "false")}\" tabindex=\"{(i == 0 ? "0" : "-1")}\">{ComponentBlocks.Esc(t.Label)}</button>"));
            var blocks = new List<Block>
            {
                ComponentBlocks.Html(
                    $"<div class=\"tabs\" data-tabs><div class=\"tabs__list\" role=\"tablist\">{list}</div>")
            };
            for (var i = 0; i < tabs.Count; i++)
            {
                blocks.Add(ComponentBlocks.Html(
                    $"<div class=\"tabs__panel\" role=\"tabpanel\" id=\"{id}-panel-{i + 1}\" aria-labelledby=\"{id}-tab-{i + 1}\" tabindex=\"0\"{(i == 0 ? "" : " hidden")}>"));
                blocks.AddRange(tabs[i].Body);
                blocks.Add(ComponentBlocks.Html("</div>"));
            }

            blocks.Add(ComponentBlocks.Html("</div>"));
            ComponentBlocks.Replace(container, blocks);
        }
    }

    private static bool TryLabel(Block block, out string label)
    {
        label = string.Empty;
        switch (block)
        {
            case HeadingBlock { Level: 3 } heading:
                label = HeadingIds.PlainText(heading.Inline);
                return true;
            case ParagraphBlock { Inline: { } inline }
                when inline.FirstChild is Markdig.Syntax.Inlines.LiteralInline lit &&
                     lit.Content.ToString().StartsWith("== ", StringComparison.Ordinal)
                     && inline.LastChild == inline.FirstChild:
                label = lit.Content.ToString()[3..].Trim();
                return true;
            default:
                return false;
        }
    }
}
