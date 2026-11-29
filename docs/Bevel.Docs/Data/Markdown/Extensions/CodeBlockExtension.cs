using Markdig;
using Markdig.Renderers;
using Markdig.Syntax;

namespace Bevel.Docs.Data.Markdown.Extensions;

/// <summary>
///     Renders fenced code blocks as the code-block contract HTML. Options: <c>title="x"</c>, <c>{3-5,8}</c>,
///     <c>showLineNumbers</c>, <c>diff</c>. Leaves <c>tree</c> blocks alone (rendered by another extension).
///     Codes: DOCS020 bad options/range, DOCS021 bad diff line.
/// </summary>
public sealed class CodeBlockExtension : IDocsMarkdownExtension
{
    public int Order => 50;

    public void Setup(MarkdownPipelineBuilder pipeline)
    {
    }

    public void Setup(MarkdownPipeline pipeline, IMarkdownRenderer renderer)
    {
    }

    public void Process(MarkdownDocument document, DocsRenderContext context)
    {
        foreach (var block in document.Descendants<FencedCodeBlock>().ToList())
        {
            var lang = (block.Info ?? string.Empty).Trim();
            if (lang.Equals("tree", StringComparison.OrdinalIgnoreCase) || block.Parent is null) continue;

            var lines = new List<string>();
            for (var i = 0; i < block.Lines.Count; i++) lines.Add(block.Lines.Lines[i].Slice.ToString());
            var meta = block.Arguments ?? string.Empty;
            var diffRequested = meta.Split(' ', StringSplitOptions.RemoveEmptyEntries).Contains("diff");

            string[] code = [.. lines];
            string added = "", removed = "";
            if (diffRequested)
            {
                if (CodeBlockHtml.StripDiff(lines, context, block.Line, "DOCS021") is not { } s) continue;
                (code, added, removed) = s;
            }

            if (CodeBlockHtml.Parse(lang, meta, code.Length, context, block.Line, "DOCS020") is not
                { } options) continue;

            Replace(block, CodeBlockHtml.Render(options, code, added, removed));
        }
    }

    internal static void Replace(Block block, string html)
    {
        var parent = block.Parent!;
        var index = parent.IndexOf(block);
        parent.RemoveAt(index);
        var lines = new Markdig.Helpers.StringLineGroup(html);
        parent.Insert(index, new HtmlBlock(null) { Lines = lines, Line = block.Line });
    }
}
