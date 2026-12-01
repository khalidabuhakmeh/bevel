---
title: Bevel.Markdown components
description: Parameters, markup and AssetBase rules for MarkdownContent and TableOfContents.
order: 8
since: "0.4"
---

```razor
<TableOfContents Rendered="rendered" />
<MarkdownContent Rendered="rendered" />
```

Both components are in the `Bevel.Markdown` namespace and need `AddBevelMarkdown` in `Program.cs` ([[BEVELMD002]] if it is missing). They ship no CSS. The class names below are stable, so you can style them.

## MarkdownContent

| Parameter | Type | Default | Meaning |
| --- | --- | --- | --- |
| `Content` | `string?` | none | The Markdown. Ignored when `Rendered` is set. |
| `AssetBase` | `string?` | none | Prefix for relative URLs. |
| `Rendered` | `RenderedMarkdown?` | none | A result from `IBevelMarkdown.Render`. Skips parsing. |
| `Class` | `string?` | `prose` | Class of the wrapper `div`. Pass `null` for none. |
| `ChildContent` | `RenderFragment?` | none | Content shown after the body. It gets the result as a cascading value. |

It renders `<div class="prose">…html…</div>`.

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

## Share one parse

Call `Render` once and pass the result to both components. The links then match the ids in the HTML.

```razor
@inject IBevelMarkdown Md

@{ var rendered = Md.Render(Post.RawMarkdown, assetBase); }
<TableOfContents Rendered="rendered" />
<MarkdownContent Rendered="rendered" />
```

You can also put the table of contents inside `MarkdownContent`. It picks up the cascading result:

```razor
<MarkdownContent Content="@Post.RawMarkdown">
    <TableOfContents />
</MarkdownContent>
```

## AssetBase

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

Raw HTML passes through by default, which suits content you wrote. `AllowRawHtml = false` removes raw HTML and replaces `javascript:`, `vbscript:` and unsafe `data:` URLs in links, images and autolinks with `#` (`data:image/*` stays for images, except SVG). It is **not** a full HTML sanitizer. For content from untrusted people, also run the output through a dedicated HTML sanitizer with a URL-scheme allowlist (for example HtmlSanitizer or Ganss.Xss) before you emit it. See <xref:content/bevel-markdown>.

## Related

- <xref:content/bevel-markdown>
- <xref:reference/bevel-markdown-processors>
