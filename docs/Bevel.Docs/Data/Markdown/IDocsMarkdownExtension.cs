using Markdig;
using Markdig.Syntax;

namespace Bevel.Docs.Data.Markdown;

/// <summary>
///     Plug-in point for the docs Markdown pipeline. Drop a class implementing this interface (public or internal,
///     parameterless constructor) anywhere in this assembly; <see cref="DocsMarkdown" /> finds it by reflection, so no
///     shared registration file needs editing.
/// </summary>
/// <remarks>
///     <list type="bullet">
///         <item><c>Setup(pipeline)</c>: register block/inline parsers (e.g. a custom-container renderer key, a fence handler).</item>
///         <item><c>Setup(pipeline, renderer)</c>: register HTML renderers.</item>
///         <item><see cref="Process" />: optional AST pass after parsing and before heading ids are assigned. Use it for
///         snippet includes, xref resolution and validation; report problems with <see cref="DocsRenderContext.Error" />.</item>
///     </list>
/// </remarks>
public interface IDocsMarkdownExtension : IMarkdownExtension
{
    /// <summary>Lower runs first (Setup registration order and <see cref="Process" /> order). Default 0.</summary>
    int Order => 0;

    /// <summary>AST pass for one page. Default: nothing.</summary>
    void Process(MarkdownDocument document, DocsRenderContext context)
    {
    }
}
