using System.Reflection;
using Bevel.Markdown;
using Markdig;
using Markdig.Extensions.AutoIdentifiers;
using Markdig.Extensions.DefinitionLists;
using Markdig.Extensions.Diagrams;
using Markdig.Extensions.Mathematics;
using Markdig.Extensions.Citations;
using Markdig.Syntax;
using Microsoft.Extensions.DependencyInjection;

namespace Bevel.Docs.Data.Markdown;

/// <summary>What a page's Markdown renders to: the HTML and the h2/h3 list for the TOC rail.</summary>
public sealed record DocsRendered(
    string Html,
    IReadOnlyList<DocHeading> Headings,
    IReadOnlyList<MarkdownSegment>? Segments = null,
    IReadOnlyList<DocHeading>? Anchors = null);

/// <summary>
///     Markdown to HTML for docs pages, at build time. One shared <see cref="MarkdownPipeline" /> (built once) plus
///     auto-discovered <see cref="IDocsMarkdownExtension" /> classes. See <c>Extensions/README.md</c>.
/// </summary>
public static class DocsMarkdown
{
    private static readonly Lazy<(MarkdownPipeline Pipeline, IReadOnlyList<IDocsMarkdownExtension> Extensions)> Built =
        new(Create);

    public static IReadOnlyList<IDocsMarkdownExtension> Extensions => Built.Value.Extensions;

    /// <summary>Discovers extensions in this assembly: public or internal, non-abstract, with a parameterless constructor.</summary>
    public static IReadOnlyList<IDocsMarkdownExtension> DiscoverExtensions() =>
        typeof(DocsMarkdown).Assembly.GetTypes()
            .Where(static t =>
                t is { IsAbstract: false, IsInterface: false } && typeof(IDocsMarkdownExtension).IsAssignableFrom(t)
                                                               && t.GetConstructor(
                                                                   BindingFlags.Public | BindingFlags.NonPublic |
                                                                   BindingFlags.Instance, Type.EmptyTypes) is not null)
            .Select(static t => (IDocsMarkdownExtension)Activator.CreateInstance(t, nonPublic: true)!)
            .OrderBy(static e => e.Order).ThenBy(static e => e.GetType().FullName, StringComparer.Ordinal)
            .ToList();

    /// <summary>Builds a pipeline from the base set plus the given extensions (in the given order).</summary>
    public static MarkdownPipeline CreatePipeline(IEnumerable<IDocsMarkdownExtension> extensions)
    {
        // The package supplies the defaults (advanced extensions + GitHub auto ids); the docs layer adds its own.
        var services = new ServiceCollection();
        services.AddBevelMarkdown(o =>
        {
            // Prebuild renders with an empty registry: tags become string segments, bound by MarkdownComponentSlot at render.
            o.ComponentTags = MarkdownComponentTags.Always;
            o.Pipeline(builder =>
        {
            builder.UseYamlFrontMatter().UseAlertBlocks().UseCustomContainers();
            // Not wanted: `$` math eats dollar signs in prose, ```mermaid blocks, `""` citations. Auto identifiers run at
            // parse time, before docs extensions rewrite headings, so HeadingIds assigns ids after them instead.
            builder.Extensions.RemoveAll(static e =>
                e is MathExtension or DiagramExtension or CitationExtension or AutoIdentifierExtension);
            foreach (var extension in extensions)
                builder.Extensions.Add(extension);
        });
        });
        using var provider = services.BuildServiceProvider();
        return provider.GetRequiredService<IBevelMarkdown>().Pipeline;
    }

    /// <summary>Renders with the shared pipeline and the discovered extensions.</summary>
    public static DocsRendered Render(string markdown, DocsRenderContext context)
        => Render(markdown, context, Built.Value.Pipeline, Built.Value.Extensions);

    /// <summary>Renders with a specific pipeline and extension list (tests use this for isolated extensions).</summary>
    public static DocsRendered Render(string markdown, DocsRenderContext context, MarkdownPipeline pipeline,
        IEnumerable<IDocsMarkdownExtension> extensions)
    {
        var document = Markdig.Markdown.Parse(markdown ?? string.Empty, pipeline);
        document.SetData(DocsRenderContext.Key, context);
        foreach (var extension in extensions)
            extension.Process(document, context);

        // Last, so ids also cover headings that extensions added.
        var headings = HeadingIds.Assign(document);
        // After ids: the step anchor links need the final id. Ids, the TOC and the anchors list are unaffected.
        StepsExtension.AddAnchors(document);
        // Every heading with its final id (xref targets), not just the h2/h3 TOC entries.
        var anchors = document.Descendants<HeadingBlock>()
            .Select(static h => new DocHeading(h.Level, HeadingIds.PlainText(h.Inline),
                Markdig.Renderers.Html.HtmlAttributesExtensions.GetAttributes(h).Id ?? string.Empty))
            .Where(static h => h.Id.Length > 0).ToList();
        // Tag syntax problems (BEVELMD004/005) fail the prebuild with the file and line; unknown names and bad parameters
        // are checked when MarkdownComponentSlot binds the segment at render or export.
        foreach (var problem in MarkdownComponents.Problems(document))
            context.Error(problem.Id, problem.Message, problem.Line - 1);
        var (plain, segments) = MarkdownComponents.Split(document, document.ToHtml(pipeline));
        return new DocsRendered(plain, headings, segments, anchors);
    }

    private static (MarkdownPipeline, IReadOnlyList<IDocsMarkdownExtension>) Create()
    {
        var extensions = DiscoverExtensions();
        return (CreatePipeline(extensions), extensions);
    }
}
