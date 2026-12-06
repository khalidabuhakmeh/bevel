# Bevel.Images

> **Preview (pre-1.0):** optional build-time image optimization for [Bevel](https://khalidabuhakmeh.github.io/bevel/) sites. It turns an image into responsive WebP variants and renders a `<picture>` with a `srcset`. The original stays as the `<img>` fallback and is never changed.

## Quick start

```bash
dotnet add package Bevel.Images
```

Register the package:

```csharp
builder.Services.AddBevelImages(o =>
{
    o.Widths = [480, 960, 1600];
    o.Quality = 80;
});
```

Use the component for an image served from `wwwroot` or an asset folder:

```razor
<BevelImage Src="/images/hero.jpg" Alt="A mountain at dawn" Priority="true" />
```

Export as usual (`dotnet run -c Release -- --bevel-build`). Variants are written next to the image, named like `hero.960w.a1b2c3d4.webp`, and cached under `obj/bevel-images`.

Images written as `![alt](url)` in Markdown get the same treatment when [Bevel.Markdown](https://khalidabuhakmeh.github.io/bevel/extensions/bevel-markdown/) is registered and `<MarkdownContent>` renders them. Nothing else to add:

```razor
<MarkdownContent Content="@post.Markdown" AssetBase="/posts/hello/" />
```

`<img data-bevel-image ...>` tags in the rendered Markdown are rewritten too (`ProcessMarkedHtmlImages`, default `true`). For the same final HTML outside the component, inject the scoped `IBevelMarkdownRenderer` and call `RenderAsync`; the synchronous `IBevelMarkdown.Render` never optimizes images. Set `MarkdownSizes` to describe your text column (for example `"(min-width: 48rem) 48rem, 100vw"`). Turn it off with `ProcessMarkdownImages = false`, or `OptimizeImages="false"` on one component. A Markdown image never fails an export.

Only images rendered through `<BevelImage>` or written as Markdown images get variants. The package makes WebP only: no AVIF and no art direction. Raw `<img>` HTML in Markdown, and `Render(...).Html` that you write into your own markup, are not changed.

Docs: [Bevel.Images](https://khalidabuhakmeh.github.io/bevel/extensions/bevel-images/), [set it up](https://khalidabuhakmeh.github.io/bevel/extensions/bevel-images/setup/) and [troubleshooting](https://khalidabuhakmeh.github.io/bevel/extensions/bevel-images/troubleshooting/).

## Preview notes

The API may change before 1.0. Images are decoded and encoded with [Meziantou.Framework.Imaging](https://github.com/meziantou/Meziantou.Framework) (MIT).
