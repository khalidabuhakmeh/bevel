using Markdig;
using Markdig.Parsers;
using Markdig.Renderers;
using Markdig.Syntax;

namespace Bevel.Markdown.Internal;

/// <summary>
///     Adds <see cref="ComponentBlockParser"/> (before <c>HtmlBlockParser</c>, or first when HTML is disabled) and its
///     renderer. <paramref name="isRegistered"/> is the registry handoff (see <see cref="ComponentBlockParser"/>).
/// </summary>
internal sealed class ComponentExtension(Func<string, bool>? isRegistered) : IMarkdownExtension
{
    internal const string DataKey = "bevel.markdown.components";

    public void Setup(MarkdownPipelineBuilder pipeline)
    {
        if (pipeline.BlockParsers.Contains<ComponentBlockParser>()) return;
        var parser = new ComponentBlockParser(isRegistered);
        if (!pipeline.BlockParsers.InsertBefore<HtmlBlockParser>(parser)) pipeline.BlockParsers.Insert(0, parser);
    }

    public void Setup(MarkdownPipeline pipeline, IMarkdownRenderer renderer)
    {
        if (renderer is HtmlRenderer html) html.ObjectRenderers.AddIfNotAlready<ComponentBlockRenderer>();
    }

    /// <summary>Components of a parsed document in marker order, or null.</summary>
    public static IReadOnlyList<MarkdownSegment>? ComponentsOf(MarkdownDocument document) =>
        document.GetData(DataKey) is ComponentDocumentState { Segments.Count: > 0 } s ? s.Segments : null;

    /// <summary>Parse problems of a document (empty when none).</summary>
    public static IReadOnlyList<ComponentProblem> ProblemsOf(MarkdownDocument document) =>
        document.GetData(DataKey) is ComponentDocumentState s ? s.Problems : [];

    /// <summary>The per-document nonce, or null when the document has no component state.</summary>
    public static string? NonceOf(MarkdownDocument document) => (document.GetData(DataKey) as ComponentDocumentState)?.Nonce;
}
