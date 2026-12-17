---
title: Set it up
description: Register Bevel.Images, use the BevelImage component, tune options and rules, and see where variants, the dev behavior and the cache live.
order: 2
since: "0.8"
---

Set up Bevel.Images once in `Program.cs`, then swap your `<img>` tags for `BevelImage`. The rest of this page covers the
options you can tune.

```csharp title="Program.cs" nocompile
using Bevel.Images;

builder.Services.AddBevelImages(o =>
{
    o.Widths = [480, 960, 1600];
    o.Quality = 80;
    o.Rules.Add("/photos/**", r => r.Quality = 90);
});
```

```razor title="Pages/Home.razor" nocompile
<BevelImage Src="/images/hero.jpg"
            Alt="A mountain at dawn"
            Sizes="(min-width: 800px) 800px, 100vw"
            Priority="true" />
```

::: steps

### Install the package

```bash title="Terminal"
dotnet add package Bevel.Images
```

### Register the package

You call `AddBevelImages`. Calling it twice keeps one registration and applies each callback in order. Options are
checked at startup, and an invalid value fails with [[BEVEL130]].

### Add the component

You use `<BevelImage>` where you would write an `<img>`. Add `@using Bevel.Images` to your `_Imports.razor` if the
component does not resolve.
:::

## Use the component

`<BevelImage>` renders a `<picture>` with one WebP `<source>` and an `<img>` that points to your original file. Every
parameter except `Src` and `Alt` is optional.

| Parameter     | Type                  | Default      | What it does                                                                                                                                                                     |
|---------------|-----------------------|--------------|----------------------------------------------------------------------------------------------------------------------------------------------------------------------------------|
| `Src`         | `string`              | required     | Site-relative path to the image, such as `/images/hero.jpg`.                                                                                                                     |
| `Alt`         | `string`              | required     | Alternative text. Use `""` for a decorative image.                                                                                                                               |
| `Widths`      | `IReadOnlyList<int>?` | from options | Candidate widths for this image. Overrides options and rules. At most 16 distinct widths, each 1 to 16384.                                                                       |
| `Quality`     | `int?`                | from options | WebP quality, 1 to 100, for this image.                                                                                                                                          |
| `Lossless`    | `bool?`               | from options | Encode lossless WebP for this image.                                                                                                                                             |
| `Avif`        | `bool?`               | from options | Also encode AVIF for this image ([see below](#avif)).                                                                                                                            |
| `AvifQuality` | `int?`                | from options | AVIF quality, 1 to 100, for this image.                                                                                                                                          |
| `Sizes`       | `string?`             | from options | The `sizes` attribute for this image.                                                                                                                                            |
| `DarkSrc`     | `string?`             | `null`       | A dark version of the image. Renders a light and dark pair. See [Light and dark pairs](xref:extensions/bevel-images/extending#light-and-dark-pairs).                             |
| `Theme`       | `BevelImageTheme`     | `Media`      | How a `DarkSrc` pair is switched: `Media` follows the operating system and needs no CSS, `Attribute` writes `data-bevel-theme` pictures for your CSS. Ignored without `DarkSrc`. |
| `Priority`    | `bool`                | `false`      | For an image above the fold: `loading="eager"` and `fetchpriority="high"`. Otherwise `loading="lazy"`.                                                                           |
| `Class`       | `string?`             | `null`       | CSS class on the `<img>`.                                                                                                                                                        |

Any other attribute, such as `id` or `data-*`, is passed to the `<img>`. The `<img>` also gets intrinsic `width`,
`height` and `decoding="async"` so the layout does not shift while loading (any `width` or `height` you set yourself
wins).

```html
<picture>
    <source type="image/webp" sizes="100vw"
            srcset="/images/hero.480w.1a2b3c4d.webp 480w,
            /images/hero.960w.5e6f7a8b.webp 960w">
    <img src="/images/hero.jpg"
         width="1600" height="900"
         alt="A mountain at dawn"
         loading="lazy" decoding="async">
</picture>
```

With `DarkSrc`, `<BevelImage>` renders one `<picture>` per theme so browsers only fetch the active one.

<Screenshot Src="/img/bevel-images/theme-switching-light.png" Dark="/img/bevel-images/theme-switching-dark.png" Alt="Diagram showing a BevelImage tag with Src and DarkSrc splitting into two sibling picture elements. The active theme picture is visible and downloads the best WebP width for the viewport, while the inactive theme picture stays hidden with display none and loading lazy so nothing downloads until the visitor switches themes." Caption="The inactive theme stays hidden and lazy-loaded until the visitor toggles." />

### What `srcset` lists

`srcset` lists only variants that exist in development and in an export alike.

- Widths larger than the original are skipped, so nothing is upscaled. The original's own width is added, so a
  1200-pixel image with the default widths lists 480, 960 and 1200.
- A variant that would not be smaller than the original is dropped.
- If no variant is left, the component renders a plain `<img>` with no `<picture>`.

### Images that stay as they are

These render a plain `<img>` pointing to the original, with `width` and `height` read from the file header when they can
be known, and no variants are written: SVG, animated images (GIF, PNG or WebP), files that are already WebP, formats the
package does not handle, and images skipped by a [rule](#rules). A source that is too large or cannot be read also stays
as it is, with a warning ([[BEVEL132]], [[BEVEL133]]).

## Which images qualify

`Src` must be a site-relative path that starts with `/`, and Bevel must already serve the file:

- from `wwwroot`, or
- from an [asset folder](xref:pages/images) whose patterns match the file.

Write the path without `PathBase`; Bevel adds it. A path that already starts with the effective base (the configured
`PathBase`, or the request's in development) also resolves, and the base is stripped once. External URLs, `data:` URLs,
files that do not exist and files reached through a symbolic link are not processed. An export fails with [[BEVEL131]]
so a broken image cannot ship.

Only images rendered through `<BevelImage>`, or written as `![]()` in Markdown that `<MarkdownContent>` renders
([see below](#markdown-images)), get variants.

## Options

Set these in `AddBevelImages`.

| Option                    | Type                       | Default          | What it does                                                                                                                                           |
|---------------------------|----------------------------|------------------|--------------------------------------------------------------------------------------------------------------------------------------------------------|
| `Widths`                  | `IList<int>`               | `480, 960, 1600` | Candidate widths in pixels. Each must be from 1 to 16384, and at most 16 distinct values. Sorted and de-duplicated.                                    |
| `Quality`                 | `int`                      | `80`             | WebP quality, 1 to 100.                                                                                                                                |
| `Lossless`                | `bool`                     | `false`          | Encode lossless WebP.                                                                                                                                  |
| `Avif`                    | `bool`                     | `false`          | Also encode AVIF variants and list them before the WebP ones ([see below](#avif)).                                                                     |
| `AvifQuality`             | `int`                      | `60`             | AVIF quality, 1 to 100.                                                                                                                                |
| `Sizes`                   | `string`                   | `100vw`          | The default `sizes` attribute. It cannot be empty.                                                                                                     |
| `ProcessMarkdownImages`   | `bool`                     | `true`           | Turn `![]()` images in Markdown into `<picture>` ([see below](#markdown-images)).                                                                      |
| `ProcessMarkedHtmlImages` | `bool`                     | `true`           | Rewrite `<img data-bevel-image>` tags in the final Markdown HTML ([see below](#marked-html-images)). Also off when `ProcessMarkdownImages` is `false`. |
| `MarkdownSizes`           | `string?`                  | `null`           | The `sizes` for Markdown images. With `null`, `Sizes` is used. It cannot be empty.                                                                     |
| `MaxSourcePixels`         | `long`                     | `40000000`       | A source with more pixels (width times height) is not optimized and is served as it is ([[BEVEL132]]).                                                 |
| `Rules`                   | `BevelImageRuleCollection` | empty            | Per-image overrides, below.                                                                                                                            |

## Rules

A rule changes the settings for the images whose URL path matches a glob. Use it to give photos a higher quality, a
different set of widths, or to skip an image.

```csharp title="Program.cs" nocompile
builder.Services.AddBevelImages(o =>
{
    o.Rules.Add("/photos/**", r => r.Quality = 90);
    o.Rules.Add("/photos/raw/**", r => r.Skip = true);
    o.Rules.Add("/posts/**/diagram.png", r => r.Lossless = true);
});
```

| Rule property | Type          | What it does                                           |
|---------------|---------------|--------------------------------------------------------|
| `Skip`        | `bool?`       | `true` renders a plain `<img>` and writes no variants. |
| `Lossless`    | `bool?`       | Overrides `Lossless`.                                  |
| `Quality`     | `int?`        | Overrides `Quality`.                                   |
| `Avif`        | `bool?`       | Overrides `Avif`.                                      |
| `AvifQuality` | `int?`        | Overrides `AvifQuality`.                               |
| `Widths`      | `IList<int>?` | Overrides `Widths`.                                    |
| `Sizes`       | `string?`     | Overrides the `sizes` attribute. It cannot be empty.   |

The glob matches the site-relative URL path, such as `/posts/my-post/hero.jpg`, ignoring case. A leading `/` is
optional. Rules run in the order you add them, and for each property the last matching rule that sets it wins. A
property a rule leaves unset keeps its earlier value.

A `<BevelImage>` parameter wins over every rule, so `<BevelImage Sizes="...">` beats a rule's `Sizes`. There is no
include list: images are opt-in because they use the component, and rules only adjust them. A bad glob fails at startup
with [[BEVEL130]].

## Markdown images

When `Bevel.Markdown` is registered too, an image written as `![alt](url)` and rendered by `<MarkdownContent>` gets the
same treatment as `<BevelImage>`. There is nothing to add: it is on by default, and `AddBevelMarkdown` and
`AddBevelImages` do not reference each other.

```markdown
![A mountain at dawn](hero.jpg)
```

A relative URL such as `hero.jpg` needs `AssetBase` on the component, like any Markdown image
(see <xref:extensions/bevel-markdown/components>). Bevel then renders a `<picture>` with a WebP `<source>`, and the
`<img>` keeps its alt text, title and any attributes. It adds `width`, `height`, `loading="lazy"` and
`decoding="async"`; a `loading` you set yourself wins. An image inside a link, `[![a](x.jpg)](page)`, works too.

### What is not processed

A Markdown image stays a plain `<img>`, exactly as it was, when:

- the URL has a scheme (`https:`, `data:`), starts with `//`, `#` or `?`, or is empty;
- it is an SVG, an animated image or a file that is already WebP;
- a [rule](#rules) skips it, or no variant would be smaller than the original;
- the file is too large, or it is missing or cannot be read when Bevel opens it ([[BEVEL132]], [[BEVEL133]]);
- two files would write the same variant path, for example names that differ only by letter case ([[BEVEL134]]).

Unlike `<BevelImage>`, a Markdown image never fails an export. Every case above logs a **warning** and leaves a plain
`<img>`, including a local image that Bevel cannot find ([[BEVEL131]]) and a variant path conflict ([[BEVEL134]], where
`<BevelImage>` fails the export). The [[BEVEL131]] message names the resolved URL, not the Markdown file or line, so
search your content for that URL.

Also not processed:

- raw `<img>` HTML inside Markdown unless it carries `data-bevel-image` (see below);
- a `RenderedMarkdown` you built yourself or loaded from build-time data (`<MarkdownContent Rendered>` emits it as
  given);
- synchronous `IBevelMarkdown.Render(...).Html` (use `IBevelMarkdownRenderer.RenderAsync` instead);
- pipelines where a custom Markdig link renderer overrides how links and images are written.

`FirstImage` always returns the original URL. Repeating an image does not re-encode it.

### Shared results

Call `IBevelMarkdownRenderer.RenderAsync(...)` once and pass the result to `<TableOfContents Rendered="...">` and
`<MarkdownContent Rendered="...">`. The result already holds the final HTML (`![]()` as `<picture>`, marked `<img>` tags
rewritten, asset base applied), and `<MarkdownContent Rendered>` emits it unchanged, so the two components share one
parse and their heading ids match. `<MarkdownContent Content>` calls the same renderer for you.

### Marked HTML images

`<img data-bevel-image src="/img/a.png" alt="">` written in Markdown (an HTML block or inline) or produced by an
extension is rewritten after the `![]()` pass, with the same variants and markup as `<BevelImage>`. The attributes you
can put on the tag are listed in <xref:extensions/bevel-images/extending#marker-attributes>. Turn it off with
`ProcessMarkedHtmlImages = false`; the marker attributes then stay in the output. It is also off when
`ProcessMarkdownImages` is `false` or `OptimizeImages="false"` is set on the component.

### Choose `sizes`

`sizes` tells the browser how wide the image will be on the page, so it can pick the smallest file that still looks
sharp. The default `100vw` says "the full width of the window". That suits a hero image, but prose is usually a narrower
column, so the browser downloads a larger file than it needs. Set `MarkdownSizes` to describe your column:

```csharp title="Program.cs" nocompile
builder.Services.AddBevelImages(o =>
{
    o.MarkdownSizes = "(min-width: 48rem) 48rem, 100vw";
});
```

This reads: on a window at least `48rem` wide, the image is `48rem` wide; otherwise, it fills the window. Use the width of
your own text column.

For a value that applies to one folder or one component, the most specific one wins, from highest to lowest:

1. `{sizes="..."}` on the image (below)
2. `ImageSizes` on `<MarkdownContent>`
3. a matching rule's `Sizes`
4. `MarkdownSizes`
5. `Sizes`

### Per-image `sizes`

This is optional and you usually won't need it. If one image needs its own value, add Markdig's generic
attributes after it:

```markdown
![A mountain](hero.jpg){sizes="(min-width: 60rem) 40rem, 100vw"}
```

A non-blank `sizes` goes on the `<source>` and wins over everything above. Other attributes in the braces, such as
`{.wide loading=eager}`, land on the `<img>`. If the image is not processed, the `sizes` attribute stays on the `<img>`
as before. The default Bevel.Markdown pipeline supports this syntax. A site that sets `UseDefaults = false` must call
`UseGenericAttributes()` itself.

### Turn it off

| Scope          | How                                                    |
|----------------|--------------------------------------------------------|
| The whole site | `o.ProcessMarkdownImages = false` in `AddBevelImages`. |
| One component  | `<MarkdownContent OptimizeImages="false" ... />`.      |
| One image      | A [rule](#rules) with `Skip = true` for its path.      |

`OptimizeImages="true"` does not enable the feature when `Bevel.Images` is not registered. `ImageSizes="..."` sets the
`sizes` for every image in that component.

With the feature off, or with no `Bevel.Images`, the HTML is identical to what Bevel.Markdown rendered before. The HTML
for a page is built while the page renders, so a page that streams its HTML may show empty Markdown for a moment.

## AVIF

AVIF files are usually smaller than WebP at a similar look, but they are much slower to encode. So AVIF is off by
default, and the output stays WebP only until you turn it on:

```csharp title="Program.cs" nocompile
builder.Services.AddBevelImages(o =>
{
    o.Avif = true;               // everywhere
    o.AvifQuality = 60;          // default
    o.Rules.Add("/icons/**", r => r.Avif = false);
});
```

```html
<picture>
    <source type="image/avif" sizes="100vw"
            srcset="/images/hero.480w.9c8d7e6f.avif 480w, ...">
    <source type="image/webp" sizes="100vw"
            srcset="/images/hero.480w.1a2b3c4d.webp 480w, ...">
    <img src="/images/hero.jpg" ...>
</picture>
```

A browser uses the first `<source>` whose `type` it supports, so AVIF comes first and WebP is the fallback. With
a [light and dark pair](xref:extensions/bevel-images/extending#light-and-dark-pairs) the dark AVIF and WebP sources come
first, each AVIF before its WebP.

- **Cost.** On the test photo (1600 px wide), AVIF took about 0.8 s against 0.13 s for WebP, around six times longer. A
  site with hundreds of large images adds minutes to the first export. Results are cached by content hash in
  `obj/bevel-images`, so later exports and `dotnet watch` reuse them; cache that folder in CI.
- **Size.** On the same photo, AVIF at the default quality was 59 KB against 109 KB for WebP at quality 80. Gains depend
  on the picture; small or flat images can gain little, and a width where AVIF is not smaller than your original gets no
  AVIF source.
- **Quality.** `AvifQuality = 60` looks roughly comparable to WebP at `80`. Output bytes are deterministic for the same
  input, settings and package version.
- **Lossless.** `Lossless` applies to AVIF too, but lossless AVIF is large and very slow to encode. For diagrams and
  screenshots, prefer a rule that turns `Avif` off and keeps lossless WebP.
- **Failures.** AVIF is added next to WebP only for an image that has WebP variants. If an AVIF cannot be encoded, Bevel
  logs [[BEVEL133]] and that image keeps its WebP sources.
- **Files.** AVIF variants are named like WebP ones with an `.avif` extension, are written by the export in the same
  all-or-nothing step as the WebP ones, and are served in development as `image/avif`.

## Variant files

A variant is written next to its source, named `{name}.{width}w.{hash8}.webp` (or `.avif`). For
`/posts/my-post/hero.jpg` at 960 pixels:

```text
/posts/my-post/hero.jpg
/posts/my-post/hero.960w.a1b2c3d4.webp
```

`hash8` is the first eight characters of a hash of the source bytes, the encoder version and the settings (width,
quality, lossless, and the format). An AVIF and a WebP variant of the same image never share a name. Change the image or
a setting and the name changes, so a name never changes meaning. The original keeps its own name.

The export writes variants only. `PathBase` is added to the URLs in `srcset` but never to the file path, like
any asset.

The export writes into `wwwroot` by default, so the variants of an image in `wwwroot` land next to the file you keep in
git. They are build output, like the exported pages. The same goes for the variants of an image in an asset folder, such
as one next to a post: they are written to the export output next to the exported image (for example
`wwwroot/posts/my-post/`), never into the asset folder itself. Keep them out of git with one line in `.gitignore`:

```text
wwwroot/**/*.[0-9]*w.*.webp
wwwroot/**/*.[0-9]*w.*.avif
```

### Caching on your host

Because the name changes with the content, you can cache a variant file for a year. If your host lets you set headers,
serve files that match `*.webp` or `*.avif` with the hashed pattern with:

```text
Cache-Control: public, max-age=31536000, immutable
```

Leave the original `hero.jpg` on normal caching: its name does not change when you replace it, so it must be
revalidated. Bevel does not set headers for an exported site; that is your host's job.
See [Deploy](xref:deploy/exporting).

### Name collisions

Variants go through the same export checks as pages and assets. If a variant path matches a page route, an asset or
another contributed file, the export fails before it writes anything ([[BEVEL135]]). If two different images or settings
would produce the same variant path, it fails with [[BEVEL134]] (for a Markdown image, a warning and a plain `<img>`).
The hash makes both rare.

## In development

Under `dotnet watch` (the Development environment), nothing is written to your output folder. The first time a page
renders `<BevelImage>`, Bevel encodes the variants through the cache and serves them at the URLs the page uses.

- Only URLs that a rendered `<BevelImage>` registered are answered. Other `.webp` and `.avif` requests fall through to
  static files or a normal 404, and the URL never picks the source file.
- Variants are sent with `Cache-Control: no-cache`.
- If you change the image after a page is rendered, the old URL returns `404`. Reload the page to render the new URL.
- If a variant cannot be encoded, Bevel logs [[BEVEL133]] and redirects the request to the original image.
- A `Src` that cannot be used logs a [[BEVEL131]] warning and renders a plain `<img>`. In an export, it is an error.

## The cache

Encoding is slow, so Bevel keeps every encoded variant under `obj/bevel-images` in the content root. The cache is keyed
by the source bytes and the settings, so a changed image is encoded again, and an unchanged one is not. A rebuild and an
export reuse it.

To clear it, delete the folder. The next run encodes everything again.

```bash title="Terminal"
rm -rf obj/bevel-images
```

`obj/` is ignored by the default `.gitignore`. The export log summarizes variants, cache hits, encodes and bytes saved.
For symlink rules and trust boundaries covering `obj/bevel-images` and exported files, see <xref:reference/security>.

## Related

- <xref:extensions/bevel-images>
- <xref:extensions/bevel-images/extending>
- <xref:extensions/bevel-images/troubleshooting>
- <xref:pages/images>
