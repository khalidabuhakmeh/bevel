---
title: Troubleshooting
description: Fix BEVEL130 to BEVEL135 from Bevel.Images, and the usual surprises, such as a plain img, a missing srcset entry or a stale cache.
order: 3
since: "0.8"
---

```bash
rm -rf obj/bevel-images
```

Delete the cache first if a variant looks wrong, then run the export again. Every Bevel.Images message has a `BEVEL13x` code and a help link that lands on the matching [diagnostic page](xref:reference/diagnostics).

| Code | Severity | Meaning |
| --- | --- | --- |
| [[BEVEL130]] | Error | An option, rule or component parameter is not valid. |
| [[BEVEL131]] | Error (export), warning (development) | A `Src` cannot be resolved to a file Bevel serves. |
| [[BEVEL132]] | Warning | The source is over `MaxSourcePixels` or the decoder limits, so the original is used. |
| [[BEVEL133]] | Warning | Decode or encode failed, so the original is used. |
| [[BEVEL134]] | Error | Two different images or settings produce one variant path. |
| [[BEVEL135]] | Error | A variant path collides with a route, an asset or another file. |

## BEVEL130: invalid option

`Widths` is empty or has a value of zero or less, `Quality` is outside 1 to 100, `Sizes` is empty, `MaxSourcePixels` is zero or less, or a rule glob is empty, absolute or contains `..`. The same `Widths` and `Quality` checks apply to a `<BevelImage>`.

Fix: change the value the message names.

## BEVEL131: image source cannot be used

`Src` must start with `/` and point to a file Bevel serves from `wwwroot` or a matching asset folder. See [Which images qualify](xref:extensions/bevel-images/setup#which-images-qualify). An export fails. In development, the page shows a plain `<img>`.

Fix: check the path and case, and that the asset folder's patterns include the file's extension.

## BEVEL132: image too large

The image has more pixels than `MaxSourcePixels` (40 million by default). The original is served as it is.

Fix: resize the source, or raise `MaxSourcePixels` if you have the memory.

## BEVEL133: decode or encode failed

The file is damaged or not the type its extension says. The original is served, and the build still succeeds. In development, a variant that cannot be encoded redirects to the original.

Fix: save the image again, or skip it with a [rule](xref:extensions/bevel-images/setup#rules).

## BEVEL134: conflicting variants

The same variant path would be written from two different sources or settings. Rename one source image.

## BEVEL135: variant path collision

A variant path matches a route, an asset or another contributed file. The export stops before it writes anything. Rename the colliding file, or the source image. See [Name collisions](xref:extensions/bevel-images/setup#name-collisions).

## The image is a plain img

No `<picture>` means no variant was kept. Common causes:

- The image is an SVG, animated, already WebP, or skipped by a rule.
- The image is narrower than the smallest width, so only the original fits, or every variant was larger than the original.
- A warning was logged. Look for [[BEVEL131]], [[BEVEL132]] or [[BEVEL133]] in the log.

## A width is missing from srcset

`srcset` skips widths larger than the original and variants that are not smaller than it. See [What `srcset` lists](xref:extensions/bevel-images/setup#what-srcset-lists).

## An image in Markdown has no variants

`![]()` in Markdown is not changed. Use `<BevelImage>` in a Razor page or component.

## A variant URL returns 404 in development

The page registered a variant, and then the source image changed. Reload the page, which renders a new URL.

## Variants look stale

The cache is keyed by file content, so it should not be. If something is wrong, delete `obj/bevel-images`.

## Related

- <xref:extensions/bevel-images/setup>
- <xref:reference/diagnostics>
