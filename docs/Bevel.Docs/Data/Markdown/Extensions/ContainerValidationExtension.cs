using Markdig;
using Markdig.Renderers;
using Markdig.Extensions.CustomContainers;
using Markdig.Syntax;

namespace Bevel.Docs.Data.Markdown;

/// <summary>
///     DOCS014: an unknown <c>::: name</c> container fails the build. Runs last, after every container extension has
///     consumed its own. Known names come from <see cref="DocsContainers" />.
/// </summary>
public sealed class ContainerValidationExtension : IDocsMarkdownExtension
{
    public int Order => 1000;

    public void Setup(MarkdownPipelineBuilder pipeline)
    {
    }

    public void Setup(MarkdownPipeline pipeline, IMarkdownRenderer renderer)
    {
    }

    public void Process(MarkdownDocument document, DocsRenderContext context)
    {
        foreach (var container in document.Descendants<CustomContainer>().ToList())
            if (!DocsContainers.IsKnown(container.Info))
                context.Error("DOCS014",
                    $"Unknown container '::: {container.Info}'. Known containers: {string.Join(", ", DocsContainers.Names)}.",
                    container.Line);
    }
}
