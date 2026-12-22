using Markdig.Syntax;

namespace Bevel.Docs.Data.Markdown;

/// <summary>
///     Per-page state handed to extensions: the page being rendered, every page (for xrefs), diagnostics, and repo file
///     reading (for snippets). Also stored on the parsed document: <c>document.GetData(DocsRenderContext.Key)</c>, so block
///     renderers can reach it.
/// </summary>
public sealed class DocsRenderContext
{
    public const string Key = "docs.render-context";

    private readonly IDocsDiagnostics _diagnostics;
    private readonly Func<string, string>? _readFile;

    public DocsRenderContext(DocPage page, IReadOnlyList<DocPage> pages, IDocsDiagnostics diagnostics,
        Func<string, string>? readFile = null)
    {
        Page = page;
        Pages = pages;
        _diagnostics = diagnostics;
        _readFile = readFile;
    }

    /// <summary>The page being rendered (metadata is derived; <c>BodyHtml</c> is not set yet).</summary>
    public DocPage Page { get; }

    /// <summary>Every page, with derived metadata (Url, Section, Title...).</summary>
    public IReadOnlyList<DocPage> Pages { get; }

    /// <summary>Diagnostics and options data, for xrefs.</summary>
    public DocsReference Reference { get; init; } = DocsReference.Empty;

    /// <summary>Lines of front matter before the body, so body line numbers map to the file.</summary>
    public int LineOffset { get; init; }

    /// <summary>Content root prefix for diagnostics (defaults to <see cref="DocsBuild.ContentRoot"/>).</summary>
    public string ContentRoot { get; init; } = DocsBuild.ContentRoot;

    /// <summary>The page's path relative to the content root, for diagnostics.</summary>
    public string File => ContentRoot + Page.SourcePath;

    /// <summary>Reads a repo file (<c>@/samples/...</c>) and registers it as a build input. Throws if no reader was supplied.</summary>
    public string ReadFile(string path)
        => _readFile?.Invoke(path) ?? throw new InvalidOperationException("No file reader available for this render.");

    /// <summary>Reports an error at a 0-based Markdig line (the body-relative line is converted to a file line).</summary>
    public void Error(string code, string message, int bodyLine = 0, int column = 0)
        => _diagnostics.Report(true, code, message, File, bodyLine + 1 + LineOffset, column + 1);

    /// <summary>Reports a warning at a 0-based Markdig line.</summary>
    public void Warn(string code, string message, int bodyLine = 0, int column = 0)
        => _diagnostics.Report(false, code, message, File, bodyLine + 1 + LineOffset, column + 1);
}
