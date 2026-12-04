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

Only images rendered through `<BevelImage>` get variants. The package makes WebP only: no AVIF, no art direction, and Markdown images are not changed.

Docs: [Bevel.Images](https://khalidabuhakmeh.github.io/bevel/extensions/bevel-images/), [set it up](https://khalidabuhakmeh.github.io/bevel/extensions/bevel-images/setup/) and [troubleshooting](https://khalidabuhakmeh.github.io/bevel/extensions/bevel-images/troubleshooting/).

## Preview notes

The API may change before 1.0. Images are decoded and encoded with [Meziantou.Framework.Imaging](https://github.com/meziantou/Meziantou.Framework) (MIT).
