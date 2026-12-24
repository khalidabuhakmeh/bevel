---
title: Optimize your own images
description: Optimize images from your own components, Markdig extensions and HTML with IBevelImages, marker tags, BevelHtml and light and dark pairs.
order: 3
since: "0.9"
---

When your markup comes from a custom component, a Markdig extension, or an HTML string instead of `<BevelImage>` or Markdown `![]()`, reach the same optimizer through `IBevelImages`, marker tags, or `<BevelHtml>`.

```razor title="Components/Lightbox.razor" nocompile
@using Bevel.Images
@inject IBevelImages Images

@if (_image is { } image)
{
    <a href="@image.Src" class="lightbox">
        <img src="@image.Src"
             srcset="@image.SrcSet"
             sizes="@image.Sizes"
             width="@image.Width"
             height="@image.Height"
             alt="@Alt" />
    </a>
}

@code {
    [Parameter, EditorRequired]
    public string Src { get; set; } = "";

    [Parameter, EditorRequired]
    public string Alt { get; set; } = "";

    private BevelPreparedImage? _image;

    protected override async Task OnParametersSetAsync() =>
        _image = await Images.PrepareAsync(
            new BevelImageRequest(Src) { Sizes = "20rem" });
}
```

`<BevelImage>` and Markdown images cover most pages. When your markup comes from somewhere else, such as a custom component, a Markdig extension, or an HTML string, you reach the same optimizer in one of four ways. They all produce the same variants and the same markup as `<BevelImage>`.

| You have | Use |
| --- | --- |
| A component that writes its own markup | [`IBevelImages.PrepareAsync`](#prepare-an-image-in-a-component) |
| A Markdig extension or any synchronous string builder | [`BevelImageMarkers.Img`](#mark-an-image-in-an-extension) |
| An HTML string you render in a component | [`<BevelHtml>`](#render-marked-html-in-a-component) |
| An HTML string you need as a string | [`IBevelImages.RewriteHtmlAsync`](#rewrite-html-as-a-string) |

Markdown you render yourself, for an RSS feed or JSON, goes through [`IBevelMarkdownRenderer`](#render-markdown-for-feeds-and-json).

<Screenshot Src="/img/bevel-images/marker-rewrite-light.png" Dark="/img/bevel-images/marker-rewrite-dark.png" Alt="Three-step diagram showing img elements carrying data-bevel-image markers, content-hash variant encoding to WebP or AVIF, and final responsive picture HTML." Caption="Components and Markdig emit data-bevel-image markers; Bevel.Images encodes variants and rewrites to picture elements." />

## Prepare an image in a component

`IBevelImages` is a **scoped** service. Inject it in a component or resolve it per request or per export. Do not keep it in a singleton: variants are recorded for the export run of the current render scope, and while an export is running, `PrepareAsync` throws `InvalidOperationException` from any scope outside it (see [the scope rules](#rules-that-always-hold)).

`PrepareAsync` takes a `BevelImageRequest` and returns a `BevelPreparedImage`:

| `BevelImageRequest` | What it does |
| --- | --- |
| `Src` | Site-relative path, such as `/images/hero.jpg`. Required. |
| `Widths`, `Quality`, `Lossless`, `Avif`, `AvifQuality`, `Sizes` | The same per-image overrides as `<BevelImage>`. |
| `DarkSrc` | A dark image, prepared with the same settings and returned as `Dark`. |
| `OnUnresolved` | `Warn` (default) logs [[BEVEL131]] and returns the image as it is. `Throw` fails the export, as `<BevelImage>` does. In development it warns. |

| `BevelPreparedImage` | What it holds |
| --- | --- |
| `Src` | The original, with `PathBase` applied. Use it as the `<img src>`. |
| `Width`, `Height` | The size of the original, or `null` when it cannot be known. |
| `SrcSet`, `Sizes`, `Type` | The `srcset` and `sizes` for a `<source>` or `<img>`, and `image/webp`. `SrcSet` is `null` when the image is served as it is. |
| `Variants` | Each kept WebP file as a `Url` and a `Width`, for markup that is not a `srcset`. |
| `AvifSrcSet`, `AvifVariants` | The same for the AVIF files (type `image/avif`), or `null` and empty when [AVIF](xref:extensions/bevel-images/setup#avif) is off or no AVIF was smaller. In your own `<picture>`, write this `<source>` before the WebP one. |
| `IsOptimized` | `true` when there is a `SrcSet`. |
| `Dark` | The prepared `DarkSrc`, or `null`. |

Emit `SrcSet`, `AvifSrcSet`, and the variants exactly as returned. Every URL in them is already recorded for the export, and nothing else is.

An image that cannot be optimized still comes back: `SrcSet` is `null`, and `Width` and `Height` are filled in when the file header (or an SVG's `width`, `height` or `viewBox`) tells Bevel the size. Always write `Src`, and write `SrcSet` only when it is not `null`. Razor omits an attribute whose value is `null`, so the component above needs no check.

## Mark an image in an extension

A Markdig renderer runs synchronously and cannot call an async service. So it writes a marker tag, and an async pass replaces the tag later. `BevelImageMarkers.Img` builds the tag and HTML-encodes every value, so pass raw text.

```csharp title="Extensions/DarkImageExtension.cs" nocompile
using Bevel.Images;
using Markdig;
using Markdig.Renderers;
using Markdig.Renderers.Html;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;

// ![Chart](/img/chart.png){dark="/img/chart-dark.png"}
public sealed class DarkImageExtension : IMarkdownExtension
{
    public void Setup(MarkdownPipelineBuilder pipeline) =>
        pipeline.DocumentProcessed += Rewrite;

    public void Setup(
        MarkdownPipeline pipeline, IMarkdownRenderer renderer) { }

    private static void Rewrite(MarkdownDocument document)
    {
        var images = document.Descendants<LinkInline>()
            .Where(l => l.IsImage && l.Url is not null)
            .ToList();

        foreach (var image in images)
        {
            var dark = image.TryGetAttributes()?.Properties?
                .FirstOrDefault(p => p.Key == "dark").Value;
            if (dark is null) continue;

            var alt = string.Concat(
                image.Descendants<LiteralInline>()
                    .Select(l => l.Content.ToString()));
            var marker = BevelImageMarkers.Img(
                image.Url!, alt, darkSrc: dark,
                attributes: new Dictionary<string, string>
                {
                    ["data-bevel-theme"] = "attribute",
                });
            image.ReplaceBy(
                new HtmlInline(marker), copyChildren: false);
        }
    }
}
```

```csharp title="Data/SiteMarkdown.cs" nocompile
builder.Services.AddBevelMarkdown(o =>
    o.Pipeline(b => b.Extensions.Add(new DarkImageExtension())));
```

`<MarkdownContent>` rewrites the markers for you, so the page now gets an optimized light and dark pair. The extension needs no reference to `Bevel.Images` services, only to the `BevelImageMarkers` helper. Without `Bevel.Images` registered, the tag stays as written, marker attributes included.

`Img(src, alt, darkSrc, sizes, attributes)` writes `data-bevel-image`, `src`, `alt` and, when you set them, `data-bevel-dark` and `data-bevel-sizes`, then each entry of `attributes` in order, such as `class`, `loading` or `data-bevel-theme`. Entries named `src`, `alt`, `srcset`, `sizes` or one of the marker attributes are ignored. Any valid HTML attribute name is accepted; an invalid one (empty, or containing whitespace, quotes, `<`, `>`, `/` or `=`) throws `ArgumentException`. The same rule applies to attributes splatted onto `<BevelImage>`.

### Marker attributes

You can also write the tag yourself, in an HTML block in Markdown or in a string you build.

```html title="Marked HTML"
<img data-bevel-image src="/img/chart.png" alt="Sales by month"
     data-bevel-dark="/img/chart-dark.png"
     data-bevel-sizes="(min-width: 48rem) 48rem, 100vw"
     data-bevel-theme="attribute" data-bevel-widths="480,960">
```

| Attribute | Value | What it does |
| --- | --- | --- |
| `data-bevel-image` | none | Marks the tag. A tag without it is never touched. |
| `data-bevel-dark` | site path | The dark image. Needs a site-local `src`. |
| `data-bevel-sizes` | `sizes` value | The `sizes` for this image. Wins over the defaults. |
| `data-bevel-theme` | `media` or `attribute` | How a light and dark pair is written. See [theme modes](#light-and-dark-pairs). |
| `data-bevel-widths` | `480,960` | Candidate widths for this image: positive whole numbers, comma-separated. |

`src` and `alt` are read from the tag. A `loading` value you write is kept (default `lazy`), and every other attribute (`class`, `id`, `width`, `title`) is copied to the new `<img>`. The marker attributes are removed.

What the pass leaves alone:

- Any tag inside a comment, `<script>`, `<style>`, `<pre>`, `<code>` or `<textarea>`. A code sample that shows a marker stays literal.
- An unmarked `<img>`. Add the marker to opt in.
- A source that is external, `data:` or protocol-relative (`//cdn.example/a.png`). The tag keeps its `src` and drops only the marker attributes.
- Every byte outside a rewritten tag. When there is no marker, you get the same string back.

## Render marked HTML in a component

`<BevelHtml>` rewrites the markers in a string and writes the result, unencoded. Use it for HTML from a custom extension, a CMS field, or a string you built.

```razor title="Pages/Gallery.razor" nocompile
@using Bevel.Images

<BevelHtml Html="@_html"
           Sizes="(min-width: 64rem) 22rem, 100vw"
           Theme="BevelImageTheme.Attribute" />

@code {
    private readonly string _html = BevelImageMarkers.Img(
        "/img/gallery/one.jpg", "A harbor at night");
}
```

| Parameter | What it does |
| --- | --- |
| `Html` | The HTML. Required. Unmarked content is written exactly as given. |
| `Sizes` | The `sizes` for markers without `data-bevel-sizes`. |
| `Theme` | The theme mode for markers without `data-bevel-theme`. Default `Media`. |

> [!WARNING]
> `<BevelHtml>` writes `Html` without encoding it, as a `MarkupString` does. Pass only markup you trust.

## Rewrite HTML as a string

`IBevelImages.RewriteHtmlAsync` is the same pass as `<BevelHtml>`, for code that needs a string. The method takes an optional `BevelHtmlRewriteOptions` with `Sizes` and `Theme`.

```csharp title="Services/FeedHtml.cs" nocompile
using Bevel.Images;

public sealed class FeedHtml(IBevelImages images)
{
    public ValueTask<string> PrepareAsync(
        string html, CancellationToken ct) =>
        images.RewriteHtmlAsync(
            html,
            new BevelHtmlRewriteOptions
            {
                Sizes = "(min-width: 48rem) 48rem, 100vw",
            },
            ct);
}
```

Like `PrepareAsync`, the service is scoped, so `FeedHtml` has to be scoped too. The pass handles marked tags one at a time, in document order, and prepares the same image only once.

## Render Markdown for feeds and JSON

`IBevelMarkdownRenderer.RenderAsync` returns the final HTML that `<MarkdownContent>` writes: `![]()` images as `<picture>`, marker tags rewritten and the asset base applied. Use it when the same HTML goes somewhere other than a Razor page.

```csharp title="Services/PostJson.cs" nocompile
using Bevel.Markdown;

public sealed class PostJson(IBevelMarkdownRenderer renderer)
{
    public async Task<object> ToJsonAsync(
        Post post, CancellationToken ct)
    {
        var rendered = await renderer.RenderAsync(
            post.Markdown,
            new BevelMarkdownRenderOptions
            {
                AssetBase = $"/posts/{post.Slug}/",
            },
            ct);

        return new { post.Title, html = rendered.Html };
    }
}
```

The URLs in the HTML are site-relative with `PathBase` applied. If your feed needs absolute URLs, make them absolute yourself. The synchronous `IBevelMarkdown.Render` never optimizes images. See <xref:extensions/bevel-markdown/service>.

## Light and dark pairs

Give `<BevelImage>` a `DarkSrc` to render a light and dark pair. `Theme` chooses how the browser picks one. The same two modes exist for `data-bevel-theme`, `BevelImageRequest.DarkSrc` and `<BevelHtml Theme>`.

```razor title="Pages/Home.razor" nocompile
<BevelImage Src="/img/hero-light.png"
            DarkSrc="/img/hero-dark.png"
            Alt="The dashboard"
            Theme="BevelImageTheme.Attribute" />
```

| Mode | Markup | Needs CSS | Follows |
| --- | --- | --- | --- |
| `Media` (default) | One `<picture>`. Dark `<source media="(prefers-color-scheme: dark)">` elements come first. | No | The operating system setting only. |
| `Attribute` | Two sibling pictures, `<picture data-bevel-theme="light">` and `<picture data-bevel-theme="dark">`. | Yes | Your own CSS, so a theme toggle works. |

A browser cannot override `prefers-color-scheme` from a page, so under `Media` a site toggle never changes the image. Theme toggles are the reason `Attribute` mode exists. The library ships no CSS and injects no `<style>`. Without your CSS, `Attribute` shows **both** images.

```css title="wwwroot/css/site.css"
/* Light is the default. Hide the dark picture. */
[data-bevel-theme="dark"] {
  display: none;
}

/* An explicit choice on <html data-theme="dark|light"> wins. */
:root[data-theme="dark"] [data-bevel-theme="light"] {
  display: none;
}

:root[data-theme="dark"] [data-bevel-theme="dark"] {
  display: inline;
}

/* No choice yet: follow the operating system. */
@media (prefers-color-scheme: dark) {
  :root:not([data-theme]) [data-bevel-theme="light"] {
    display: none;
  }

  :root:not([data-theme]) [data-bevel-theme="dark"] {
    display: inline;
  }
}
```

Both modes keep the dark image even when it cannot be optimized: it is written as a plain `<img>` in the same structure. Note two edge cases:

- **Layout shift.** In `Media` mode, a light and dark image with different aspect ratios make the page jump when the color scheme changes. Use the same ratio. In development, Bevel logs a debug message when they differ.
- **Loading.** Both pictures are in the page. With the default `loading="lazy"`, the browser skips the one that is `display: none` and fetches it when it is first shown. Avoid `Priority` with `Attribute`: `loading="eager"` fetches both images.

## Rules that always hold

- **It never fails an export for content.** Under `Warn` (the default for `PrepareAsync`, and always for the marker pass) a missing, too large or unreadable image logs a warning and comes back unoptimized. A malformed marker logs [[BEVEL136]] and is kept as you wrote it. Only `BevelImageFailureMode.Throw` fails an export, and only for an unresolved source, like `<BevelImage>`.
- **Write the path without `PathBase`.** Pass `/img/a.png`, not `/docs/img/a.png`. Bevel adds `PathBase` once, to `src` and to every URL in `srcset`. Do not add it yourself. If you do pass the effective base (the configured `PathBase`, or the request's `PathBase` in dev), it is stripped once; when nothing is served at the stripped path, a real folder of that name is tried as written.
- **Widths are bounded.** At most 16 distinct widths, none above 16384; a `data-bevel-widths` marker beyond that (or longer than 256 characters) logs [[BEVEL136]] and is kept as written, and `PrepareAsync` throws for the same values.
- **The service is scoped.** While a static export is running, calling it from a scope that is neither part of the export nor the request scope of a live HTTP request throws `InvalidOperationException` rather than record variants that nothing exports. A live request scope registers dev variants even then. An `IBevelExportFileContributor` runs after the pages are rendered, so calling the service there throws `InvalidOperationException`; prepare images while the page renders. With no export running, such as under `dotnet watch`, variants are registered for the dev server.
- **Emit what you get.** A returned `SrcSet` is correct as is. Do not edit or add to it.

## Related

- <xref:extensions/bevel-images>
- <xref:extensions/bevel-images/setup>
- <xref:extensions/bevel-images/troubleshooting>
- <xref:extensions/bevel-markdown/service>
- <xref:recipes/markdown-extensions>
