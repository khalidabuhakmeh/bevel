# Docs Markdown extensions

Tasks 7-12 plug in here. Add one class per feature in this folder. No registration file to edit.

```csharp
public sealed class AlertExtension : IDocsMarkdownExtension
{
    public int Order => 10;                                   // lower runs first
    public void Setup(MarkdownPipelineBuilder pipeline) { }   // parsers
    public void Setup(MarkdownPipeline pipeline, IMarkdownRenderer renderer) { }  // HTML renderers
    public void Process(MarkdownDocument doc, DocsRenderContext ctx) { }          // optional AST pass
}
```

- `DocsMarkdown` finds every `IDocsMarkdownExtension` in the assembly (parameterless ctor) and adds it to the pipeline.
- `Process` runs after parsing, before heading ids. Use `ctx.Error/Warn(code, msg, bodyLine)`, `ctx.ReadFile("@/...")`, `ctx.Pages`, `ctx.Page`.
- Renderers can reach the context via `document.GetData(DocsRenderContext.Key)`.
- Base pipeline: Markdig advanced extensions minus math, diagrams, citations and auto identifiers; plus YAML front matter, alert blocks and custom containers. Headings get ids from `HeadingIds`.
- In tests, `DocsMarkdown.CreatePipeline(extensions)` + `DocsMarkdown.Render(md, ctx, pipeline, extensions)` isolates one extension.
