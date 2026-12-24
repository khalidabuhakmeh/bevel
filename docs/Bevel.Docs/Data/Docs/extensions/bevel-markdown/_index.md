---
title: Bevel.Markdown
description: Render Markdown, build a table of contents and compute excerpts, word counts and reading time with the optional Bevel.Markdown package.
order: 1
since: "0.4"
---

Render Markdown files, generate tables of contents, and compute excerpts, word counts and reading time
with [Markdig](https://github.com/xoofx/markdig) preconfigured for Bevel.

```bash title="Terminal"
dotnet add package Bevel.Markdown
```

`Bevel.Markdown` is optional — if you prefer your own Markdown pipeline, see <xref:recipes/markdown-extensions>.

<Screenshot Src="/img/bevel-markdown/blog-post.png" Dark="/img/bevel-markdown/blog-post-dark.png" Alt="Rendered blog post displaying reading time, word count, an On this page table of contents box, and formatted Markdown body content." Caption="Sample blog post rendered with Bevel.Markdown processors, TableOfContents, and MarkdownContent." />

## Try it

Register it once, then render a post:

<<< @/samples/Bevel.SampleBlog/Data/SiteMarkdown.cs#site-markdown title="Data/SiteMarkdown.cs"

<<< @/samples/Bevel.SampleBlog/Pages/PostPage.razor#render title="Pages/PostPage.razor"

<xref:extensions/bevel-markdown/setup> shows where to call the method.

## What you get

- **Processors** for excerpt, word count, reading time, headings, plain text, and the first image. They run during
  `dotnet build`, so the values are plain data on your record.
- **`<MarkdownContent>` and `<TableOfContents>`** that share one result, so the table of contents links always match the
  heading IDs in the HTML.
- **An `AssetBase`** that rewrites relative image and link URLs, so a post can sit next to its pictures.
- **Components in Markdown** (preview). A Razor component marked `[MarkdownComponent]` can be placed with a one-line
  tag. See <xref:extensions/bevel-markdown/markdown-components>.
- **A service**, <xref:IBevelMarkdown>, that you can inject anywhere for the same work in your own code.
- **Careful defaults.** GitHub-style heading IDs, the advanced Markdig extensions, and an `AllowRawHtml = false` mode
  that blocks unsafe URL schemes.
- **Diagnostics.** A missing registration fails with [[BEVELMD001]] or [[BEVELMD002]] and a fix, not a null reference.

> [!NOTE]
> **Pre-1.0.** The API may change between minor versions. It depends on Markdig `1.x`.

## Without and with

By hand, a blog needs a pipeline, a parse for the HTML, a second parse for the table of contents with ids that must
match, an excerpt rule, a word counter that skips HTML, and URL rewriting for images.

| You need          | By hand                                                           | With Bevel.Markdown                                       |
|-------------------|-------------------------------------------------------------------|-----------------------------------------------------------|
| HTML              | Build a `MarkdownPipeline`, call `ToHtml`                         | `<MarkdownContent Content="@post.RawMarkdown" />`         |
| Table of contents | Walk the AST, generate ids that match the HTML                    | `<TableOfContents Rendered="_rendered" />`                |
| Excerpt           | Find the first paragraph or a marker, strip markup, cut on a word | `[Process<ExcerptProcessor>(nameof(RawMarkdown))]`        |
| Reading time      | Count words without HTML, divide, round up                        | `[Process<ReadingMinutesProcessor>(nameof(RawMarkdown))]` |
| Image paths       | Rewrite URLs on the AST or the HTML                               | `AssetBase="@AssetBase"`                                  |

The package adds no CSS and no layout. You keep control of how it looks.

::: cards
- [Set it up](xref:extensions/bevel-markdown/setup){icon=build} — Register the package for the build and for your pages, and set options.
- [Use it](xref:extensions/bevel-markdown/usage){icon=article} — Compute values, render a page, and handle untrusted HTML.
- [Components in Markdown](xref:extensions/bevel-markdown/markdown-components){icon=deployed_code} — Place allow-listed Razor components with a one-line tag (preview).
- [Components](xref:extensions/bevel-markdown/components){icon=dashboard_customize} — `MarkdownContent`, `TableOfContents`, and `AssetBase`.
- [Processors](xref:extensions/bevel-markdown/processors){icon=settings} — Excerpt, word count, reading time, headings, and more.
- [Service](xref:extensions/bevel-markdown/service){icon=data_object} — `IBevelMarkdown`, `BevelMarkdownOptions`, and the result types.
:::

## Related

- <xref:content/markdown>
- <xref:extensions/bevel-markdown/markdown-components>
- <xref:recipes/blog>
- <xref:recipes/markdown-extensions>
