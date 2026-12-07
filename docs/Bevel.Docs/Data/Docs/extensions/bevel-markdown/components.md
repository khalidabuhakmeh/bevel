---
title: Components
description: Parameters, markup and AssetBase rules for MarkdownContent and TableOfContents.
order: 6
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
| `OptimizeImages` | `bool?` | `null` | `false` turns off responsive images for this component, with `Content` or `Rendered`. `null` follows the site default. `true` cannot enable them when `Bevel.Images` is not registered. |
| `ImageSizes` | `string?` | none | The `sizes` attribute for images in this content. Ignored when images are not optimized. |
| `ChildContent` | `RenderFragment?` | none | Content shown after the body. It gets the result as a cascading value. |

It renders `<div class="prose">…html…</div>`.

When `Bevel.Images` is registered too, `![]()` images in `Content` become responsive WebP `<picture>` elements. A `Rendered` result is emitted as given, so render it with `IBevelMarkdownRenderer.RenderAsync` to get the same images. `OptimizeImages` and `ImageSizes` control it for one component (and are the `OptimizeImages` and `ImageSizes` options of `RenderAsync`). Everything else is explained in one place: <xref:extensions/bevel-images/setup#markdown-images>.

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
> `Bevel.Markdown` does not render Razor components written inside Markdown. To place a component with a tag like `<OptionsTable />`, see <xref:recipes/razor-components-in-markdown>.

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
