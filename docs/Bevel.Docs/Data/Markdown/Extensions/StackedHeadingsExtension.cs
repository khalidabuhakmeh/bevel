// DOCS036: a heading directly followed by another heading, or by a '::: steps' container (whose step titles render as headings).
// Tab labels are not headings: '::: tabs' is exempt. Heading followed by HTML, components, lists or code is fine.

using Markdig;
using Markdig.Extensions.CustomContainers;
using Markdig.Renderers;
using Markdig.Syntax;

namespace Bevel.Docs.Data.Markdown;

/// <summary>
///     DOCS036: never stack headings. Every heading needs at least one sentence before the next heading or
///     <c>::: steps</c> block. Runs before the container extensions rewrite the tree, so step titles are still headings.
///     Headings inside <c>::: tabs</c> are labels, not headings, and are skipped. Runs before rendered includes
///     (<c><<< @/file render</c>) are expanded, so repo-owned files such as CHANGELOG.md are not held to it.
/// </summary>
public sealed class StackedHeadingsExtension : IDocsMarkdownExtension
{
    public int Order => -1;

    public void Setup(MarkdownPipelineBuilder pipeline)
    {
    }

    public void Setup(MarkdownPipeline pipeline, IMarkdownRenderer renderer)
    {
    }

    public void Process(MarkdownDocument document, DocsRenderContext context) => Check(document, context);

    private static void Check(ContainerBlock parent, DocsRenderContext context)
    {
        for (var i = 0; i < parent.Count; i++)
        {
            var block = parent[i];
            if (block is CustomContainer { Info: "tabs" }) continue;
            if (block is HeadingBlock heading && i + 1 < parent.Count)
            {
                var next = parent[i + 1];
                var stacked = next is HeadingBlock
                              || next is CustomContainer { Info: "steps" } steps && steps.Count > 0 && steps[0] is HeadingBlock;
                if (stacked)
                {
                    var text = HeadingIds.PlainText(heading.Inline);
                    context.Error("DOCS036",
                        $"Heading '{text}' (line {heading.Line + 1 + context.LineOffset}) is followed directly by " +
                        $"{(next is HeadingBlock ? "another heading" : "a '::: steps' block")}. " +
                        "Add a sentence under it that says what the parts cover or how to choose between them.",
                        heading.Line);
                }
            }

            if (block is ContainerBlock inner) Check(inner, context);
        }
    }
}
