---
title: Bevel.Markdown
description: Render Markdown, build a table of contents and compute excerpts, word counts and reading time with the optional Bevel.Markdown package.
order: 12
since: "0.4"
---

```bash
dotnet add package Bevel.Markdown
```

Bevel core does not render Markdown, and you do not need this package. `Bevel.Markdown` is an optional fast start. It is [Markdig](https://github.com/xoofx/markdig) with a sensible setup, a few build-time processors and two small components, so a blog or docs site works in minutes. If you prefer your own renderer, see <xref:recipes/markdown-extensions>.

## What you get

- **Processors** for excerpt, word count, reading time, headings, plain text and the first image. They run during `dotnet build`, so the values are plain data on your record.
- **`<MarkdownContent>` and `<TableOfContents>`** that share one parse, so the table of contents links always match the heading ids in the HTML.
- **An `AssetBase`** that rewrites relative image and link URLs, so a post can sit next to its pictures.
- **A service**, <xref:IBevelMarkdown>, that you can inject anywhere for the same work in your own code.
- **Careful defaults.** GitHub-style heading ids, the advanced Markdig extensions, and an `AllowRawHtml = false` mode that blocks unsafe URL schemes.
- **Diagnostics.** A missing registration fails with [[BEVELMD001]] or [[BEVELMD002]] and a fix, not a null reference.

The package is pre-1.0. Its API may change between minor versions. It depends on Markdig `1.x`.

### Without and with

By hand, a blog needs a pipeline, a parse for the HTML, a second parse for the table of contents with ids that must match, an excerpt rule, a word counter that skips HTML, and URL rewriting for images. That is code you write, test and keep in sync across a processor and a component.

| You need | By hand | With Bevel.Markdown |
| --- | --- | --- |
| HTML | Build a `MarkdownPipeline`, call `ToHtml` | `<MarkdownContent Content="@post.RawMarkdown" />` |
| Table of contents | Walk the AST, generate ids that match the HTML | `<TableOfContents Rendered="rendered" />` |
| Excerpt | Find the first paragraph or a marker, strip markup, cut on a word | `[Process<ExcerptProcessor>(nameof(RawMarkdown))]` |
| Reading time | Count words without HTML, divide, round up | `[Process<ReadingMinutesProcessor>(nameof(RawMarkdown))]` |
| Image paths | Rewrite URLs on the AST or the HTML | `AssetBase="@AssetBase"` |

The package adds no CSS and no layout. You keep control of how it looks.

## Set it up once

Create one extension method under `Data/` and call it from two places.

```csharp title="Data/SiteMarkdown.cs" nocompile
using Bevel.Markdown;

public static class SiteMarkdown
{
    public static IServiceCollection AddSiteMarkdown(this IServiceCollection services)
        => services.AddBevelMarkdown(o =>
        {
            o.WordsPerMinute = 220;
        });
}
```

```csharp title="Data/DataStartup.cs" nocompile
using Bevel.Markdown;

public sealed class DataStartup : IBevelDataStartup
{
    public void ConfigureServices(IServiceCollection services, IConfiguration configuration)
        => services.AddSiteMarkdown();
}
```

```csharp title="Program.cs" nocompile
builder.Services.AddSiteMarkdown();
```

> [!WARNING]
> Add `using Bevel.Markdown;` to every `Data/*.cs` file that uses the package. The build-time step compiles `Data/**/*.cs` on its own and does not see the `using` lines in `_Imports.razor`. Without it the build fails with [[BEVEL074]].

### Why both places

Bevel runs your processors during `dotnet build`, in a service container built from `IBevelDataStartup`. Your pages run in the app, in the container built in `Program.cs`. They are separate. The processors need `AddBevelMarkdown` at build time. The components need it at render time.

Bevel does not run `DataStartup` for the running app, and you may register different things in each. A shared method is a convention that keeps the pipeline the same in both. You can change it. If a registration is missing, you get [[BEVELMD001]] at build time or [[BEVELMD002]] at render time.

### Options from configuration

`AddBevelMarkdown` takes a callback, so you can bind values from configuration. Pass `IConfiguration` into your method:

```csharp nocompile
public static IServiceCollection AddSiteMarkdown(this IServiceCollection services, IConfiguration config)
    => services.AddBevelMarkdown(o =>
    {
        o.WordsPerMinute = config.GetValue("Markdown:WordsPerMinute", 200);
    });
```

Call it with `configuration` from `DataStartup` and `builder.Configuration` from `Program.cs`.

## Options

<OptionsTable For="BevelMarkdownOptions" />

```csharp nocompile
services.AddBevelMarkdown(o => o.Pipeline(b => b.UseEmojiAndSmiley()));
```

Calling `AddBevelMarkdown` twice is safe. Every callback is applied. Each option is documented, with its checks, on <xref:reference/bevel-markdown-service#bevelmarkdownoptions>.

## Compute values at build time

Put a processor on a record member. It reads `RawMarkdown` and fills the member.

<<< @/samples/Bevel.SampleBlog/Data/Posts/BlogPost.cs#post-record

Each processor parses the body with your pipeline. See <xref:reference/bevel-markdown-processors> for the full list.

## Render in a page

Render once, then give the same result to the table of contents and the content:

```razor
@inject IBevelMarkdown Md

@{ var rendered = Md.Render(Post.RawMarkdown, AssetBase); }
<TableOfContents Rendered="rendered" />
<MarkdownContent Rendered="rendered" />
```

<Screenshot Src="/img/bevel-markdown/blog-post.png" Dark="/img/bevel-markdown/blog-post-dark.png" Alt="A blog post page. The header shows the date, one minute read, 173 words and the title. Below it a box titled On this page lists two heading links, followed by the post text." Caption="The sample blog post page. The reading time and word count come from processors, the box is TableOfContents and the text is MarkdownContent." />

Add `@using Bevel.Markdown` to `_Imports.razor`. This sample is `PostPage.razor` in `samples/Bevel.SampleBlog`. For a body with no table of contents, `<MarkdownContent Content="@Post.RawMarkdown" AssetBase="@AssetBase" />` is enough. See <xref:reference/bevel-markdown-components>.

## Raw HTML and untrusted content

Raw HTML in Markdown passes through by default. That suits content you wrote.

`AllowRawHtml = false` removes raw HTML and replaces `javascript:`, `vbscript:` and unsafe `data:` URLs in links, images and autolinks with `#` (`data:image/*` stays for images, except SVG). It is **not** a full HTML sanitizer. For content from untrusted people, also run the output through a dedicated HTML sanitizer with a URL-scheme allowlist (for example HtmlSanitizer or Ganss.Xss) before you emit it.

## Reference

- <xref:reference/bevel-markdown-service>: `IBevelMarkdown`, <xref:BevelMarkdownOptions.WordsPerMinute> and the other options, and the result types.
- <xref:reference/bevel-markdown-processors>: the build-time processors.
- <xref:reference/bevel-markdown-components>: `MarkdownContent`, `TableOfContents` and `AssetBase`.

## Related

- <xref:content/markdown>
- <xref:recipes/blog>
- <xref:recipes/markdown-extensions>
- <xref:reference/bevel-markdown-service>
- <xref:reference/bevel-markdown-processors>
- <xref:reference/bevel-markdown-components>
