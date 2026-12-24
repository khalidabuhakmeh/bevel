---
title: Markdown extensions
description: Add Markdig extensions to Bevel.Markdown, or bring your own pipeline, with alerts, custom containers and your own extensions.
order: 7
since: "0.1"
---

Use this recipe when plain Markdown is not enough: alerts, custom containers or your own syntax. It starts with the
one-line setup for Bevel.Markdown.

```csharp title="Data/SiteMarkdown.cs" nocompile
services.AddBevelMarkdown(o => o.Pipeline(b => b.UseAlertBlocks()));
```

Bevel does not render Markdown. Bevel gives you the body as `RawMarkdown`, and you choose the renderer. You have two
choices:

- **Use `Bevel.Markdown`.** It is optional and opinionated: Markdig, GitHub-style heading ids, processors and
  components. Add your own Markdig extensions with `o.Pipeline(...)`. See <xref:extensions/bevel-markdown>.
- **Bring your own.** Build a Markdig pipeline yourself and use it in a processor and a component. The rest of this page
  shows how, and how this docs site extends Markdig.

<Screenshot Src="/img/recipes/markdown-extensions-light.png" Dark="/img/recipes/markdown-extensions-dark.png" Alt="Grid showing the six Markdig alert callouts rendered by Bevel.Docs: NOTE, TIP, IMPORTANT, WARNING, CAUTION, and TRY IT." Caption="All six alert blocks rendered with Markdig alert extensions in Bevel.Docs." />

## Extend the package pipeline

`Pipeline` adds extensions after the defaults, so alerts, containers, and emoji are one line. Register it in the shared
method that `DataStartup` and `Program.cs` both call.

<<< @/samples/Bevel.SampleBlog/Data/SiteMarkdown.cs#site-markdown

Processors and components then use the same pipeline.
See <xref:extensions/bevel-markdown/service>, <xref:extensions/bevel-markdown/processors>
and <xref:extensions/bevel-markdown/components>.

## Bring your own pipeline

If you skip the package, build one pipeline and share it between a processor (build time) and a component (render time).
Put the pipeline in a class under `Data/` so the build-time step can compile it, and register the class in both service
containers.

```csharp title="Data/Markdown/MyMarkdown.cs" nocompile
using Markdig;

public sealed class MyMarkdown
{
    public MarkdownPipeline Pipeline { get; } =
        new MarkdownPipelineBuilder()
            .UseAdvancedExtensions()
            .UseAutoIdentifiers(
                Markdig.Extensions.AutoIdentifiers
                    .AutoIdentifierOptions.GitHub)
            .Build();

    public string ToHtml(string markdown)
        => Markdown.ToHtml(markdown, Pipeline);
}
```

```razor title="Components/Markdown.razor" nocompile
@inject MyMarkdown Md

@((MarkupString)Md.ToHtml(Content))

@code {
    [Parameter, EditorRequired]
    public string Content { get; set; } = "";
}
```

The prebuild cannot see your Razor or the generated `ISiteData`, so keep build-time code under `Data/`. A processor
takes `MyMarkdown` in its constructor and is created from the build-time services
(see <xref:content/loaders#build-time-services>).

> [!WARNING]
> Links in Markdown HTML are plain strings, so they miss your `PathBase`. Turn on link rewriting :since[0.3] and Bevel
> prefixes root-relative `href`, `src` and similar values for you. See <xref:BevelOptions.RewriteHtmlLinks>.

```csharp title="Program.cs" nocompile
builder.AddBevel(options =>
{
    options.PathBase = "/repo";
    options.RewriteHtmlLinks = true;
});
```

## Alerts

Markdig can turn `> [!NOTE]` blocks into alert blocks. Add the extension to the builder:

```csharp title="Data/Markdown/MyMarkdown.cs"
var pipeline = new MarkdownPipelineBuilder()
    .UseAdvancedExtensions()
    .UseAlertBlocks()
    .Build();
```

You write an alert in Markdown like this:

```markdown title="Data/Docs/example.md"
> [!TIP]
> Run `dotnet watch --no-hot-reload` to see edits as you type.
```

The six kinds used on this site are `NOTE`, `TIP`, `IMPORTANT`, `WARNING`, `CAUTION`, and `TRY` (rendered as "Try it"). Any other kind fails the build (`DOCS010`).

## Custom containers

`UseCustomContainers()` reads `::: name` blocks. This site uses them for steps, cards, and tabs:

```csharp title="Data/Markdown/MyMarkdown.cs"
var pipeline = new MarkdownPipelineBuilder()
    .UseAdvancedExtensions()
    .UseCustomContainers()
    .Build();
```

```markdown title="Data/Docs/example.md"
::: steps

### Install the template

Run `dotnet new install Bevel.Templates`.
:::
```

Markdig gives you a `CustomContainer` block with `Info` set to `steps`. You decide what HTML it becomes.

## Write your own extension

For your own site, implement Markdig's `IMarkdownExtension` directly. As a concrete example of organizing multiple extensions, **this docs site** wraps Markdig in its own internal `IDocsMarkdownExtension` interface inside `docs/Bevel.Docs` (discovered by reflection):

```csharp title="Data/Markdown/Extensions/StepsExtension.cs"
public sealed class StepsExtension : IDocsMarkdownExtension
{
    // lower runs first
    public int Order => 20;
    // register parsers
    public void Setup(MarkdownPipelineBuilder pipeline) { }
    // register HTML renderers
    public void Setup(
        MarkdownPipeline pipeline,
        IMarkdownRenderer renderer) { }
    // optional pass over the parsed tree
    public void Process(
        MarkdownDocument document,
        DocsRenderContext context) { }
}
```

`Process` runs after parsing and before heading IDs. Use it to rewrite blocks, resolve cross-references, read repo files, and report problems with `context.Error(code, message, line)`. The sources are in [`Data/Markdown/Extensions`](https://github.com/khalidabuhakmeh/bevel/tree/main/docs/Bevel.Docs/Data/Markdown/Extensions). Start with `AlertExtension.cs` and `StepsExtension.cs`.

## Report problems from Markdown processing

A dataset processor taking `BevelLoadContext` can report diagnostics printed as `file(line,col): error CODE: message`. Any error fails the build after every dataset finishes loading:

```csharp title="Data/Docs/LinkCheck.cs"
public sealed class LinkCheck(BevelLoadContext ctx)
    : IDatasetProcessor<Page>
{
    public IReadOnlyList<Page> Process(IReadOnlyList<Page> items)
    {
        foreach (var page in items)
            if (string.IsNullOrWhiteSpace(page.Title))
                ctx.ReportError(
                    "DOC002",
                    "Page title is required.",
                    file: page.SourcePath,
                    line: 1);
        return items;
    }
}
```

## Related

- <xref:extensions/bevel-markdown>
- <xref:recipes/docs-site>
- <xref:recipes/blog>
- <xref:reference/attributes#process>
