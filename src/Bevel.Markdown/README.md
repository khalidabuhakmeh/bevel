# Bevel.Markdown

> **Preview (pre-1.0):** the public API may change.

Optional, opinionated Markdown support for [Bevel](https://khalidabuhakmeh.github.io/bevel/). Bevel core does not render Markdown. Use this package, or bring your own renderer.

You get [Markdig](https://github.com/xoofx/markdig) with the advanced extensions and GitHub-style heading ids, build-time processors, and two unstyled Razor components.

```bash
dotnet add package Bevel.Markdown
```

## Set it up

Put the registration in one shared method and call it from both `DataStartup` (build time, for processors) and `Program.cs` (render time, for components):

```csharp
using Bevel.Markdown;

public static IServiceCollection AddSiteMarkdown(this IServiceCollection services)
    => services.AddBevelMarkdown(o => o.WordsPerMinute = 220);
```

Data files need `using Bevel.Markdown;`. The build-time step does not read `_Imports.razor` (otherwise `BEVEL074`).

Options: `UseDefaults`, `AllowRawHtml` (default `true`; `false` removes raw HTML and blocks `javascript:`/`vbscript:`/unsafe `data:` URLs, but is not a full sanitizer, so sanitize untrusted output too), `WordsPerMinute` (200), `ExcerptMarker` (`<!--more-->`), `ExcerptMaxLength` (none), `Pipeline(...)`.

## Use it

Processors: `ExcerptProcessor`, `WordCountProcessor`, `ReadingMinutesProcessor`, `HeadingsProcessor`, `PlainTextProcessor`, `FirstImageProcessor`.

```csharp
[Process<ExcerptProcessor>(nameof(RawMarkdown))] string Excerpt = "",
```

Components, sharing one result so heading ids match:

```razor
@inject IBevelMarkdownRenderer Md
<TableOfContents Rendered="_rendered" />
<MarkdownContent Rendered="_rendered" />

@code {
    private RenderedMarkdown? _rendered;

    // IBevelMarkdownRenderer is scoped: it returns the final HTML (images included) for the current render.
    protected override async Task OnParametersSetAsync() =>
        _rendered = await Md.RenderAsync(Post.RawMarkdown, new BevelMarkdownRenderOptions { AssetBase = assetBase });
}
```

With [Bevel.Images](https://khalidabuhakmeh.github.io/bevel/extensions/bevel-images/) registered, `![alt](url)` images in `<MarkdownContent Content=...>` become responsive WebP `<picture>` elements. Use `OptimizeImages="false"` to turn it off for one component, and `ImageSizes="..."` to set its `sizes` attribute. `Rendered` is emitted exactly as given, so produce it with `IBevelMarkdownRenderer.RenderAsync`. The synchronous `IBevelMarkdown.Render` never optimizes images; use it in prebuild processors and other code outside a render scope.

### Components in Markdown (preview)

Mark a Razor component with `[MarkdownComponent]` and write a self-closing tag alone on a line, at the top level or directly inside a `:::` container. Tags in list items, block quotes and code stay literal. It works with `AllowRawHtml = false`, but parameter values are untrusted author input and are not sanitized: a component must validate URLs (`javascript:`, `data:`) and other security-sensitive values itself. Components are found in the entry assembly and in `ComponentAssemblies`. `RenderedMarkdown.Segments` holds the page cut into HTML and components, and `Html` has them removed. Pass `SourceName` and `LineOffset` to `BevelMarkdownRenderOptions` so errors read `Data/Posts/a.md(9,1): error BEVELMD005: …`.

```razor
@attribute [MarkdownComponent]
```

Diagnostics `BEVELMD003` to `BEVELMD006` cover unknown, malformed and bad-parameter tags and bad registrations.

A missing registration fails with `BEVELMD001` (build) or `BEVELMD002` (render).

Docs:

- Guide: https://khalidabuhakmeh.github.io/bevel/extensions/bevel-markdown/
- Service and options: https://khalidabuhakmeh.github.io/bevel/extensions/bevel-markdown/service/
- Processors: https://khalidabuhakmeh.github.io/bevel/extensions/bevel-markdown/processors/
- Components: https://khalidabuhakmeh.github.io/bevel/extensions/bevel-markdown/components/
- Components in Markdown: https://khalidabuhakmeh.github.io/bevel/extensions/bevel-markdown/markdown-components/
- Responsive images: https://khalidabuhakmeh.github.io/bevel/extensions/bevel-images/setup/#markdown-images
