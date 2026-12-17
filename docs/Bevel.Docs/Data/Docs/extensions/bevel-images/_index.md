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

It works only on images you ask for. An image gets variants when it is rendered through `<BevelImage>`, written as `![]()` in Markdown that `<MarkdownContent>` renders, or marked with `data-bevel-image` (see [Optimize your own images](xref:extensions/bevel-images/extending)), and only if it is a file Bevel serves from `wwwroot` or from an [asset folder](xref:pages/images). Nothing scans your folders, and an unmarked `<img>` is left alone.

> [!NOTE]
> **Preview.** The package is new and its API may change before 1.0. It is not required: core Bevel serves and exports images without it.

## Quick start

Four steps take you from a plain image to responsive variants: install, register, use the component, export.

::: steps
### Install the package
You run `dotnet add package Bevel.Images` in your site project.

### Register it
You call `AddBevelImages` in `Program.cs`. The defaults make three widths: 480, 960 and 1600 pixels. See [Set it up](xref:extensions/bevel-images/setup).

### Use the component
You replace an `<img>` with `<BevelImage Src="..." Alt="..." />`. `Src` is a site-relative path such as `/images/hero.jpg`, and `Alt` is required. Images in Markdown need nothing: see [Markdown images](xref:extensions/bevel-images/setup#markdown-images).

### Export
You run your normal export. The variants are written next to the image, for example `hero.960w.a1b2c3d4.webp`, and the page lists them in `srcset`. See [Variant files](xref:extensions/bevel-images/setup#variant-files).
:::

## What it does not do

- It makes WebP by default. [AVIF](xref:extensions/bevel-images/setup#avif) is opt-in, because it takes several times longer to encode.
- It does not do art direction, such as a different crop for each breakpoint. A light and dark pair is the only choice between two images.
- It does not change a raw `<img>` that has no `data-bevel-image` marker, a `RenderedMarkdown` you built or changed yourself, or `IBevelMarkdown.Render(...).Html` (use `IBevelMarkdownRenderer.RenderAsync` for the final HTML).
- It does not find images by itself. An image needs `<BevelImage>`, `![]()` in Markdown that `<MarkdownContent>` renders, or a `data-bevel-image` marker, as in [Optimize your own images](xref:extensions/bevel-images/extending).

::: cards
- [Optimize your own images](/extensions/bevel-images/extending/){icon=extension} — Use `IBevelImages`, marker tags, `<BevelHtml>` and light and dark pairs from your own components and Markdig extensions.
- [Set it up](/extensions/bevel-images/setup/){icon=build} — Register the package, use the component, set options and rules, and learn where variants and the cache live.
- [Troubleshooting](/extensions/bevel-images/troubleshooting/){icon=bug_report} — [[BEVEL130]] to [[BEVEL136]], and the usual surprises.
:::

## Further reading

- [Responsive images](https://developer.mozilla.org/en-US/docs/Web/HTML/Guides/Responsive_images), MDN
- [WebP](https://developers.google.com/speed/webp), Google

## Related

- <xref:pages/images>
- <xref:extensions/bevel-socialcards>
