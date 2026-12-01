---
title: Bevel.Markdown
description: Render Markdown, build a table of contents and compute excerpts, word counts and reading time with the optional Bevel.Markdown package.
order: 12
since: "0.4"
---

```bash
dotnet add package Bevel.Markdown
```

Bevel core does not render Markdown. `Bevel.Markdown` is an optional package that does it for you, with opinions: [Markdig](https://github.com/xoofx/markdig) with the advanced extensions, GitHub-style heading ids, and a few build-time processors. Use it, or bring your own (see <xref:recipes/markdown-extensions>).

You get:

- Processors for excerpt, word count, reading time, headings, plain text and the first image.
- `<MarkdownContent>` and `<TableOfContents>` components that share one parse, so heading ids always match.
- Relative image and link URLs rewritten with an `AssetBase`.

The package is pre-1.0. Its API may change between minor versions. It depends on Markdig `1.x`.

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

| Option | Default | Meaning |
| --- | --- | --- |
| `UseDefaults` | `true` | Apply `UseAdvancedExtensions()` and GitHub-style `UseAutoIdentifiers`. Set `false` to build the pipeline yourself. |
| `AllowRawHtml` | `true` | Pass raw HTML through. `false` removes it and blocks unsafe URL schemes (not a full sanitizer). |
| `WordsPerMinute` | `200` | Reading speed for reading minutes. Must be above zero. |
| `ExcerptMarker` | `<!--more-->` | The line that ends an excerpt. |
| `ExcerptMaxLength` | `null` | Longest excerpt in characters, not counting the `…` added when text is cut. `null` means no limit. |
| `Pipeline(configure)` | none | Add Markdig extensions. Runs after the defaults. You can call it more than once. |

```csharp nocompile
services.AddBevelMarkdown(o => o.Pipeline(b => b.UseEmojiAndSmiley()));
```

Calling `AddBevelMarkdown` twice is safe. Every callback is applied.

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

Add `@using Bevel.Markdown` to `_Imports.razor`. This sample is `PostPage.razor` in `samples/Bevel.SampleBlog`. For a body with no table of contents, `<MarkdownContent Content="@Post.RawMarkdown" AssetBase="@AssetBase" />` is enough. See <xref:reference/bevel-markdown-components>.

## Raw HTML and untrusted content

Raw HTML in Markdown passes through by default. That suits content you wrote.

`AllowRawHtml = false` removes raw HTML and replaces `javascript:`, `vbscript:` and unsafe `data:` URLs in links, images and autolinks with `#` (`data:image/*` stays for images, except SVG). It is **not** a full HTML sanitizer. For content from untrusted people, also run the output through a dedicated HTML sanitizer with a URL-scheme allowlist (for example HtmlSanitizer or Ganss.Xss) before you emit it.

## Related

- <xref:content/markdown>
- <xref:recipes/markdown-extensions>
- <xref:reference/bevel-markdown-processors>
- <xref:reference/bevel-markdown-components>
