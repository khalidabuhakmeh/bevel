---
title: Components
description: Parameters, markup and AssetBase rules for MarkdownContent and TableOfContents.
order: 5
since: "0.4"
---

These two components print rendered Markdown and its table of contents. Use them on a post or doc page when you want ready-made markup.


```razor title="Pages/PostPage.razor"
@using Bevel.Markdown
@inject IBevelMarkdownRenderer Md

<TableOfContents Rendered="_rendered" />
<MarkdownContent Rendered="_rendered" />

@code {
    private RenderedMarkdown? _rendered;

    protected override async Task OnParametersSetAsync() =>
        _rendered = await Md.RenderAsync(
            Post.RawMarkdown,
            new BevelMarkdownRenderOptions
            {
                AssetBase = AssetBase
            });
}
```

Both components need `AddBevelMarkdown` in `Program.cs` ([[BEVELMD002]] if it is missing).

<<< @/samples/Bevel.SampleBlog/Program.cs#markdown-register title="Program.cs"

They ship no CSS. The class names below are stable, so you can style them.

## MarkdownContent

| Parameter | Type | Default | Meaning |
| --- | --- | --- | --- |
| `Content` | `string?` | none | The Markdown. Ignored when `Rendered` is set. |
| `AssetBase` | `string?` | none | Prefix for relative URLs. |
| `Rendered` | `RenderedMarkdown?` | none | A finished result, usually from `IBevelMarkdownRenderer.RenderAsync`. It is emitted exactly as given: nothing is parsed or optimized here. |
| `Class` | `string?` | `prose` | Class of the wrapper `div`. Pass `null` for none. |
| `ProseClass` | `string?` | none | Class for a `div` around each HTML segment; components render outside it. See below. |
| `OptimizeImages` | `bool?` | `null` | `false` turns off responsive images for this component, with `Content` or `Rendered`. `null` follows the site default. `true` cannot enable them when `Bevel.Images` is not registered. |
| `ImageSizes` | `string?` | none | The `sizes` attribute for images in this content. Ignored when images are not optimized. |
| `SourceName` | `string?` | none | Source file name used in component error messages, such as `Data/Posts/a.md`. |
| `LineOffset` | `int` | `0` | Lines to add to body line numbers in those errors, such as the front-matter length. |
| `ChildContent` | `RenderFragment?` | none | Content shown after the body. It gets the result as a cascading value. |

It renders `<div class="prose">…html…</div>`.

When `Bevel.Images` is registered too, `![]()` images in `Content` become responsive WebP `<picture>` elements. A `Rendered` result is emitted as given, so render it with `IBevelMarkdownRenderer.RenderAsync` to get the same images. `OptimizeImages` and `ImageSizes` control it for one component (and are the `OptimizeImages` and `ImageSizes` options of `RenderAsync`). Everything else is explained in one place: <xref:extensions/bevel-images/setup#markdown-images>.

When the Markdown has `[MarkdownComponent]` tags, `MarkdownContent` renders them in place, from `Rendered.Segments` or from `Content`. See <xref:extensions/bevel-markdown/markdown-components>.

## Per-segment prose styling

`ProseClass` wraps each HTML segment in its own `div` and renders embedded components outside it, so a component can be full-bleed while the text keeps typographic styling and its width limit.

```razor
<MarkdownContent Content="@body" ProseClass="prose" />
```

```html
<div class="prose"><p>before</p></div>
<section class="hero">…component…</section>
<div class="prose"><p>after</p></div>
```

With Tailwind Typography, `ProseClass="prose"` keeps `prose` (and its `max-width`) off your components. Whitespace-only segments are skipped.

- `ProseClass` set, `Class` not passed: no outer `div`.
- Both set (`Class="article-body" ProseClass="prose"`): an outer `<div class="article-body">` holds the prose divs and components as direct children.
- `ProseClass` null or empty: unchanged, one `Class` wrapper.

## MarkdownComponentSlot

Preview. Renders one `MarkdownSegment`: an HTML segment as markup, a component segment as the allow-listed `[MarkdownComponent]` it names. `MarkdownContent` uses it for every segment. Use it yourself when you store `Segments` (for example from a prebuild with `ComponentTags = Always`) and render them with your own HTML handling.

| Parameter | Type | Default | Meaning |
| --- | --- | --- | --- |
| `Segment` | `MarkdownSegment` | required | The segment to render. A component segment is bound to its component here, so an unknown name or a bad parameter throws `BEVELMD003` or `BEVELMD005`. |
| `SourceName` | `string?` | none | Source file name used in error messages. |
| `LineOffset` | `int` | `0` | Lines added to `Segment.Line` in error messages. |

```razor title="Components/PageBody.razor" nocompile
@foreach (var segment in Segments)
{
    <MarkdownComponentSlot Segment="segment"
                           SourceName="@Page.SourcePath"
                           LineOffset="@Page.LineOffset" />
}
```

It needs `AddBevelMarkdown` in the app's services.

## TableOfContents

| Parameter | Type | Default | Meaning |
| --- | --- | --- | --- |
| `Rendered` | `RenderedMarkdown?` | cascading value | The result to list. |
| `MinLevel` | `int` | `2` | Lowest heading level. |
| `MaxLevel` | `int` | `3` | Highest heading level. |
| `Title` | `string` | `On this page` | Heading text and the `aria-label` of the nav. |
| `TitleContent` | `RenderFragment?` | none | Markup for the heading, such as an icon. `Title` still labels the nav. |

It renders this, and nothing at all when no heading is in range:

```html
<nav class="toc" aria-label="On this page">
  <h2>On this page</h2>
  <ol>
    <li class="toc-level-2"><a href="#install">Install</a></li>
    <li class="toc-level-3"><a href="#options">Options</a></li>
  </ol>
</nav>
```

> [!TIP]
> To place your own Razor component inside Markdown with a one-line tag, mark it `[MarkdownComponent]`. See <xref:extensions/bevel-markdown/markdown-components>.

## Share one parse

Call `IBevelMarkdownRenderer.RenderAsync` once and pass the result to both components, so the links match the ids in the HTML. The result already holds the final HTML, including responsive images when `Bevel.Images` is registered. This is the sample blog's post page:

<<< @/samples/Bevel.SampleBlog/Pages/PostPage.razor#render title="Pages/PostPage.razor"

You can also put the table of contents inside `MarkdownContent`. It picks up the cascading result:

```razor title="Pages/PostPage.razor"
<MarkdownContent Content="@Post.RawMarkdown">
    <TableOfContents />
</MarkdownContent>
```

## AssetBase

Pass the folder your post's pictures are served from:

```razor title="Pages/PostPage.razor"
<MarkdownContent Content="@Post.RawMarkdown"
                 AssetBase="/posts/hello" />
```

`AssetBase` is joined to a relative URL with exactly one `/`. It applies to images and links, including reference-style ones. The query and fragment stay.

| URL | Result with `AssetBase="/posts/hello"` |
| --- | --- |
| `img.png`, `sub/img.png` | `/posts/hello/img.png`, `/posts/hello/sub/img.png` |
| `./img.png`, `../img.png` | joined as written, not normalized |
| `img.png?x=1#y` | `/posts/hello/img.png?x=1#y` |
| `/abs.png`, `//cdn/x.png` | skipped |
| `https://x/y.png`, `mailto:a@b`, `data:…` | skipped (has a scheme) |
| `#section`, `?query`, empty | skipped |

A null or empty `AssetBase` changes nothing. Windows-style `..\` paths are not supported. The rewrite works on the parsed Markdown, not on the HTML, so raw `<img>` tags are left alone.

## Raw HTML

Raw HTML passes through by default, which suits content you wrote. Turn it off when registering (the block is in <xref:extensions/bevel-markdown/usage#raw-html-and-untrusted-content>). `AllowRawHtml = false` removes raw HTML and replaces `javascript:`, `vbscript:` and unsafe `data:` URLs in links, images and autolinks with `#` (`data:image/*` stays for images, except SVG). It is **not** a full HTML sanitizer. For content from untrusted people, also run the output through a dedicated HTML sanitizer with a URL-scheme allowlist (for example HtmlSanitizer or Ganss.Xss) before you emit it. See <xref:extensions/bevel-markdown>.

## Related

- <xref:extensions/bevel-markdown>
- <xref:extensions/bevel-markdown/processors>
