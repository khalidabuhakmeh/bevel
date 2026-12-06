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

For light and dark versions of one image, add `DarkSrc` and choose how the browser switches with `Theme`:

```razor
<BevelImage Src="/img/hero-light.png" DarkSrc="/img/hero-dark.png"
            Alt="The dashboard" Theme="BevelImageTheme.Attribute" />
```

For your own components, Markdig extensions and HTML strings, inject the scoped `IBevelImages` and call `PrepareAsync`, write `BevelImageMarkers.Img(...)` marker tags, or render marked HTML with `<BevelHtml Html="..." />` or `IBevelImages.RewriteHtmlAsync`. A marker is an `<img data-bevel-image ...>` tag. Images that are served as they are, such as SVG, animated or already-WebP files, get `width` and `height` from the file header when they can be known.

### What it does not do

- It makes WebP by default. AVIF is opt-in (`o.Avif = true`), because it takes several times longer to encode.
- It does not do art direction, such as a different crop for each breakpoint. A light and dark pair is the only choice between two images.
- It does not change a raw `<img>` that has no `data-bevel-image` marker, or `IBevelMarkdown.Render(...).Html` that you write into your own markup. Add the marker, or use `IBevelMarkdownRenderer.RenderAsync` for the final HTML.
- It does not find images by itself. An image needs `<BevelImage>`, a Markdown `![]()` rendered by `<MarkdownContent>`, or a marker.

Docs: [Bevel.Images](https://khalidabuhakmeh.github.io/bevel/extensions/bevel-images/), [set it up](https://khalidabuhakmeh.github.io/bevel/extensions/bevel-images/setup/), [optimize your own images](https://khalidabuhakmeh.github.io/bevel/extensions/bevel-images/extending/) and [troubleshooting](https://khalidabuhakmeh.github.io/bevel/extensions/bevel-images/troubleshooting/).

## Preview notes

The API may change before 1.0. Images are decoded and encoded with [Meziantou.Framework.Imaging](https://github.com/meziantou/Meziantou.Framework) (MIT).
