---
title: Troubleshooting
seoTitle: "Bevel.Images troubleshooting"
description: Fix BEVEL130 to BEVEL136 from Bevel.Images, and the usual surprises, such as a plain img, a missing srcset entry or a stale cache.
order: 4
since: "0.8"
---

When an image looks wrong, or the export warns about one, clear the cache first. If that does not help, the table below
explains each message.

```bash title="Terminal"
rm -rf obj/bevel-images
```

Every Bevel.Images message has a `BEVEL13x` code and a help link to its [diagnostic page](xref:reference/diagnostics):

| Code         | Severity                              | Meaning                                                                                         |
|--------------|---------------------------------------|-------------------------------------------------------------------------------------------------|
| [[BEVEL130]] | Error                                 | An option, rule or component parameter is not valid.                                            |
| [[BEVEL131]] | Error (export), warning (development) | A `Src` cannot be resolved to a file Bevel serves. For a Markdown image it is always a warning. |
| [[BEVEL132]] | Warning                               | The source is over `MaxSourcePixels` or the decoder limits, so the original is used.            |
| [[BEVEL133]] | Warning                               | Decode or encode failed, so the original is used.                                               |
| [[BEVEL134]] | Error (warning for a Markdown image)  | Two different images or settings produce one variant path.                                      |
| [[BEVEL135]] | Error                                 | A variant path collides with a route, an asset or another file.                                 |
| [[BEVEL136]] | Warning                               | A `data-bevel-image` tag has no `src` or an unusable option, so it is kept as written.          |

## BEVEL130: invalid option

Common validation errors:

- `Widths` is empty, has a value outside `1..16384`, or has more than 16 distinct values.
- `Quality` or `AvifQuality` is outside `1..100`.
- `Sizes` or `MarkdownSizes` is empty, or `MaxSourcePixels` is zero or less.
- A rule glob is empty, absolute, or contains `..`.

Fix: change the value the message names.

## BEVEL131: image source cannot be used

`Src` must start with `/` and point to a file Bevel serves from `wwwroot` or a matching asset folder.
See [Which images qualify](xref:extensions/bevel-images/setup#which-images-qualify). For `<BevelImage>`, an export
fails. In development, the page shows a plain `<img>`. A Markdown image only logs a warning and stays a plain `<img>`.

Fix: check the path and case, and ensure that the asset folder's patterns include the file's extension.

## BEVEL132: image too large

The image has more pixels than `MaxSourcePixels` (40 million by default). The original is served as-is.

Fix: resize the source, or raise `MaxSourcePixels` if you have the memory.

## BEVEL133: decode or encode failed

The file is damaged or not the type its extension says it is. The original is served, and the build still succeeds. In
development, a variant that cannot be encoded redirects to the original.

Fix: save the image again, or skip it with a [rule](xref:extensions/bevel-images/setup#rules).

## BEVEL134: conflicting variants

The same variant path would be written from two different sources or settings. For `<BevelImage>` the export fails. A
Markdown image logs a warning instead, and stays a plain `<img>`. The usual cause is two files whose names differ only
by letter case (`Hero.jpg` and `hero.jpg`) with identical content, on a case-sensitive file system. Rename one source
image.

## BEVEL135: variant path collision

A variant path matches a route, an asset, or another contributed file. The export stops before writing output files. Rename
the colliding file, or the source image. See [Name collisions](xref:extensions/bevel-images/setup#name-collisions).

## BEVEL136: image marker is malformed

Bevel found `<img data-bevel-image>` but could not use it. The tag has no `src`, `data-bevel-widths` is not a
comma-separated list of at most 16 distinct whole numbers from 1 to 16384 (and at most 256 characters),
`data-bevel-theme` is neither `media` nor `attribute`, or `data-bevel-dark` is set on an image that is not a site-local
path. The tag is kept as written, so the page still works, but it isn't optimized. The build succeeds.

Fix: correct the attribute the message shows, or remove `data-bevel-image`.
See [Marker attributes](xref:extensions/bevel-images/extending#marker-attributes).

## The image is a plain img

No `<picture>` means no variant was kept. Common causes:

- The image is an SVG, animated, already WebP, or skipped by a rule.
- It is an `<img>` without `data-bevel-image` in Markdown or in your own markup, or a marker on an external image.
  See [Optimize your own images](xref:extensions/bevel-images/extending).
- The image is narrower than the smallest width, so only the original fits, or every variant was larger than the
  original.
- A warning was logged. Look for [[BEVEL131]], [[BEVEL132]] or [[BEVEL133]] in the log.

## A width is missing from srcset

`srcset` skips widths larger than the original and variants that are not smaller than it. See [What
`srcset` lists](xref:extensions/bevel-images/setup#what-srcset-lists).

## A Markdown image has no variants

A `![]()` image stays a plain `<img>` when `Bevel.Images` is not registered, it is rendered via synchronous `IBevelMarkdown.Render(...)`, it uses a custom Markdig link renderer, the URL is external/SVG/animated/already WebP, or a rule skips it. See <xref:extensions/bevel-images/setup#what-is-not-processed> for the full checklist, and check the log for [[BEVEL131]], [[BEVEL132]], or [[BEVEL133]].

## BEVEL131 for a Markdown image

A Markdown image that Bevel cannot find logs [[BEVEL131]] as a warning, in development and in an export. The export
still succeeds, and the page keeps a plain `<img>`. The message names the resolved URL, for example `/posts/a/hero.jpg`,
not the Markdown file or line, so search your content for that URL. Fix the URL, or add `AssetBase` to
`<MarkdownContent>` for relative paths.

## Turn Markdown images off

Set `ProcessMarkdownImages = false` for the site, `OptimizeImages="false"` on one `<MarkdownContent>`, or add
a [rule](xref:extensions/bevel-images/setup#rules) with `Skip = true` for one image or folder.

## A variant URL returns 404 in development

The page registered a variant, and then the source image changed or the server restarted. Reload the page to render a
new URL.

## Variants look stale

The cache is keyed by file content, so variants should not go stale. If a stale variant appears, delete `obj/bevel-images`.

## Related

- <xref:extensions/bevel-images/setup>
- <xref:extensions/bevel-images/extending>
- <xref:reference/diagnostics>
