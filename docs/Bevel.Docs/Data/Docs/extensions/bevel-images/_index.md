---
title: Bevel.Images
description: Turn images into responsive WebP (and optionally AVIF) variants at build time with the optional Bevel.Images package and a drop-in BevelImage component.
order: 2
since: "0.8"
---

Large photos slow a page down. Bevel.Images resizes them at build time, so each visitor downloads one that fits their screen.


```bash title="Terminal"
dotnet add package Bevel.Images
```

```csharp title="Program.cs" nocompile
using Bevel.Images;

builder.Services.AddBevelImages();
```

```razor title="Pages/Home.razor" nocompile
<BevelImage Src="/images/hero.jpg"
            Alt="A mountain at dawn" />
```

A photo straight from a camera can be several megabytes, and a phone does not need all of them. `Bevel.Images` makes smaller [WebP](https://developers.google.com/speed/webp) copies of an image at a few widths and renders a `<picture>` with a `srcset`, so each visitor downloads the size that fits. Your original file stays as the `<img>` fallback and is never changed.

<Screenshot Src="/img/bevel-images/responsive-variants-light.png" Dark="/img/bevel-images/responsive-variants-dark.png" Alt="Chart showing WebP variant sizes from a 2560-pixel source PNG. A 665 KB source shrinks to 244 KB at 2560w (63 percent smaller), 163 KB at 1920w (75 percent smaller), 97 KB at 1280w (85 percent smaller), 52 KB at 800w (92 percent smaller), and 26 KB at 480w (96 percent smaller). A 430 KB hero PNG shrinks to 28 KB at 1280w and 9 KB at 480w, with width and height attributes added so the layout does not shift." Caption="WebP variants encoded from two docs screenshots at export." />

It only processes images you opt into: `<BevelImage>`, Markdown `![]()` images rendered by `<MarkdownContent>`, or HTML `<img>` tags with `data-bevel-image` (<xref:extensions/bevel-images/extending>). Images must live in `wwwroot` or an [asset folder](xref:pages/images); unmarked `<img>` tags stay untouched.

> [!NOTE]
> **Preview.** The package is new and its API may change before 1.0. `Bevel.Images` is optional: core Bevel serves and exports unmodified images on its own.

## What it does not do

- It makes WebP by default. [AVIF](xref:extensions/bevel-images/setup#avif) is opt-in, because it takes several times longer to encode.
- It does not do art direction, such as a different crop for each breakpoint. A light and dark pair is the only choice between two images.
- It does not change a raw `<img>` without `data-bevel-image`, a `RenderedMarkdown` you built yourself, or synchronous `IBevelMarkdown.Render(...).Html`.

::: cards
- [Set it up](xref:extensions/bevel-images/setup){icon=build} — Register the package, use `<BevelImage>`, tune options and rules, and manage the cache.
- [Optimize your own images](xref:extensions/bevel-images/extending){icon=extension} — Use `IBevelImages`, marker tags, `<BevelHtml>`, and light/dark pairs.
- [Troubleshooting](xref:extensions/bevel-images/troubleshooting){icon=bug_report} — [[BEVEL130]] to [[BEVEL136]], and common surprises.
:::

## Further reading

- [Responsive images](https://developer.mozilla.org/en-US/docs/Web/HTML/Guides/Responsive_images), MDN
- [WebP](https://developers.google.com/speed/webp), Google

## Related

- <xref:pages/images>
- <xref:extensions/bevel-socialcards>
