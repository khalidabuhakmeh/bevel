using Bevel.Docs.Data.Markdown;

namespace Bevel.Docs.Tests;

internal static class ExtensionHost
{
    public static (string Html, IReadOnlyList<Bevel.Docs.Data.DocHeading> Toc, CollectingDiagnostics Diagnostics)
        Render(string md, params IDocsMarkdownExtension[] extensions)
    {
        var diagnostics = new CollectingDiagnostics();
        var page = Pages.Make("a/p.md", "P", md: md);
        var pipeline = DocsMarkdown.CreatePipeline(extensions);
        var rendered = DocsMarkdown.Render(md, new DocsRenderContext(page, [page], diagnostics), pipeline, extensions);
        return (rendered.Html, rendered.Headings, diagnostics);
    }
}
