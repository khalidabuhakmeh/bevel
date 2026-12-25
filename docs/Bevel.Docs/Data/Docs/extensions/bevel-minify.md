---
title: Bevel.Minify
description: Minify HTML, CSS and JavaScript at export time and in Production with the optional Bevel.Minify package, using NUglify and a few Map methods.
order: 11
since: "0.13"
---

Use Bevel.Minify to shrink the HTML, CSS and JavaScript your site serves and exports. It
wraps [NUglify](https://github.com/trullock/NUglify) and fits the way Bevel already maps routes.

```bash title="Terminal"
dotnet add package Bevel.Minify
```

```csharp title="Program.cs" nocompile
using Bevel;

builder.Services.AddBevelMinify();
```

Those lines minify the HTML your Bevel pages render. For CSS and JavaScript, map the files you want minified
(see [Minify a folder](#minify-a-folder) and [Map single files and bundles](#map-single-files-and-bundles)).

## What you save

A sample landing page (rendered Razor HTML, four stylesheets, and four scripts) was exported with and without Bevel.Minify, then loaded cold in Playwright Chromium behind a gzip server:

<Screenshot Src="/img/bevel-minify/payload-light.png" Dark="/img/bevel-minify/payload-dark.png" Alt="Chart comparing payload and transfer sizes on the sample landing page. Wire transfer drops 33 percent from 36 KB to 24 KB, JavaScript raw size drops 57 percent from 45 KB to 19 KB, and HTTP requests drop from 9 to 3. A breakdown compares JavaScript, CSS and HTML before and after Bevel.Minify." Caption="Payload and gzip transfer sizes on the sample landing page." />

Minifying each file in place with `MapMinifiedAssets` cuts wire transfer by about 22%. Bundling CSS and JavaScript with
`MapMinifiedCss` and `MapMinifiedJs` drops requests from 9 to 3, clears the connection queue stall on slower mobile
networks, and cuts Fast 3G load time by 26%.

<Screenshot Src="/img/bevel-minify/waterfall-light.png" Dark="/img/bevel-minify/waterfall-dark.png" Alt="Playwright Chromium Fast 3G network waterfall comparing 9 unminified requests finishing in 558 milliseconds against 3 minified and bundled requests finishing in 415 milliseconds. The last two unminified scripts stall about 150 milliseconds waiting for an HTTP slot, while the bundled build finishes 143 milliseconds faster." Caption="Median cold-cache Playwright loads on Fast 3G (1.6 Mbps, 150 ms RTT) with gzip enabled." />

Your source files stay readable in Development. On export and in Production, NUglify strips comments, whitespace,
redundant syntax and local JavaScript names.

<Screenshot Src="/img/bevel-minify/anatomy-light.png" Dark="/img/bevel-minify/anatomy-dark.png" Alt="Before and after code excerpts exported from the sample site for HTML, CSS and JavaScript. An inline theme script shrinks from 347 bytes to 164 bytes, a CSS reset block shrinks from 101 bytes to 54 bytes, and a JavaScript storage helper shrinks from 612 bytes to 239 bytes." Caption="HTML, CSS and JavaScript excerpts exported from the sample site." />

## When minification runs

Minification runs when you export, and when the app runs in Production. In Development, Bevel serves your content as
written so that you can read it. Set `MinifyInDevelopment` to turn it on there too.

```csharp title="Program.cs" nocompile
builder.Services.AddBevelMinify(o =>
{
    o.MinifyInDevelopment = true; // default false
    o.Css = true;                 // each format can be switched off
    o.JavaScript = true;
    o.Html = true;
});
```

Because the exporter runs the same endpoints, an export always contains minified output. Set `MinifyAssetsOnExport` to
`false` to export mapped assets unminified. See <xref:deploy/exporting>.

## HTML minification, three ways

**1. Rendered Bevel results.** Pages from `MapStatic` and results from `BevelResults.Razor<T>` and `BevelResults.Html`
are minified for you. Opt out of minification with `.SkipMinification()`.

```csharp title="Program.cs" nocompile
app.MapStatic<AboutPage>("/about");     // minified
app.MapStatic<RawPage>("/raw")
    .SkipMinification();                // left as rendered
```

**2. `BevelMinifyResults.Html`.** Use it in your own handlers when you build the HTML as a string.

```csharp title="Program.cs" nocompile
app.MapStatic("/snippet.html", () =>
    BevelMinifyResults.Html("<div>  <p>Hi</p>  </div>"));
```

**3. Mapped or copied `.html` and `.htm` files.** `MapMinifiedAssets` and `MapMinifiedFile` minify HTML files like CSS
and JavaScript. Files copied from an `AssetFolders` entry are minified on export too.

## Minify a folder

`MapMinifiedAssets` maps every matching file under a source folder as its own minified route.

```csharp title="Program.cs" nocompile
app.MapMinifiedAssets("Styles", "/css", "**/*.css");
```

With no patterns, the defaults are `**/*.css`, `**/*.js`, `**/*.mjs`, `**/*.html` and `**/*.htm`. Pass a
`BevelAssetFolder` for the same shape you use with `AssetFolders`, or a single-file glob such as `"site.css"` to map one
file.

```csharp title="Program.cs" nocompile
app.MapMinifiedAssets(
    new BevelAssetFolder("Assets", "/static", "**/*.css"));
```

| Extension       | Format     |
|-----------------|------------|
| `.css`          | CSS        |
| `.js`, `.mjs`   | JavaScript |
| `.html`, `.htm` | HTML       |

Any other extension that a pattern matches throws [[BEVEL147]] when you map it.

The files are found when the app starts, so restart it to pick up a new file. Editing a mapped file needs no restart:
Bevel notices the change and serves the new minified content.

## Map single files and bundles

`MapMinifiedFile` detects the format from the extension. `MapMinifiedCss` and `MapMinifiedJs` take one file or an
ordered list that is joined into a single bundle.

```csharp title="Program.cs" nocompile
app.MapMinifiedFile("/css/site.css", "Styles/site.css");

app.MapMinifiedCss("/css/all.css",
    ["Styles/reset.css", "Styles/site.css"]);
app.MapMinifiedJs("/js/app.js",
    ["Scripts/vendor.js", "Scripts/app.js"]);
```

For custom handlers, `BevelMinifyResults` returns minified content (`Css`, `Js`, `Html`, `Minified`, `File`, and `Files`):

```csharp title="Program.cs" nocompile
app.MapStatic("/theme.css", () =>
    BevelMinifyResults.Css("body { margin: 0; }"));
```

Per-file options (`Minify`, `ConfigureCss`, `ConfigureJavaScript`, and `ConfigureHtml`) go in the optional `configure` callback. HTML cannot be bundled.

## Fingerprint minified assets

:since[0.17] Enable <xref:BevelOptions.Fingerprinting> to append a content hash (`{name}.{hash}.{ext}`) to exported CSS and JavaScript assets. Browsers and CDNs can cache hashed files for a long time and still pick up edits right away.

```csharp title="Program.cs" nocompile
builder.AddBevel(o => o.Fingerprinting.Enabled = true);
builder.Services.AddBevelMinify();

app.MapMinifiedCss("/css/all.css",
    ["Styles/reset.css", "Styles/site.css"]);
app.MapMinifiedAssets("Scripts", "/js", "**/*.js");
```

Reference those routes through `Links.Asset(...)` in your Razor pages and layouts.

```razor title="Components/Layout.razor" nocompile
@inject ISiteLinks Links

<link rel="stylesheet" href="@Links.Asset("/css/all.css")" />
<script src="@Links.Asset("/js/app.js")" defer></script>
```

In Development, URLs stay unhashed (`/css/all.css`). On export and in Production, `Links.Asset(...)` resolves to the hashed path (for example `/css/all.a1b2c3d4.css`).

### What gets fingerprinted

The `Bevel.Minify` mapping methods opt into fingerprinting automatically while still respecting your `Include` and `Exclude` globs.

- `MapMinifiedAssets`, `MapMinifiedFile`, `MapMinifiedCss`, and `MapMinifiedJs` register `BevelFingerprintAssetMetadata(respectInclude: true)`, so you do not need to call `.FingerprintAsset()` on them.
- CSS (`.css`) and JavaScript (`.js`, `.mjs`) match the default `Fingerprinting.Include` globs and are fingerprinted.
- Mapped HTML files (`.html`, `.htm`) are not in `Fingerprinting.Include` by default, so their URLs stay unchanged.
- Files matching `Fingerprinting.Exclude` (default: `sw.js`, `service-worker.js`, `pagefind/**`, and `.well-known/**`) stay unhashed even when minified.
- Copied assets from `wwwroot` or `AssetFolders` follow the same `Include` and `Exclude` rules.

Custom `MapStatic` routes that return `BevelMinifyResults` do not opt in automatically. Chain `.FingerprintAsset()` on those routes if you want them hashed. They still honor `Fingerprinting.Exclude`.

```csharp title="Program.cs" nocompile
app.MapStatic("/theme.css", () =>
    BevelMinifyResults.Css("body { margin: 0; }"))
    .FingerprintAsset();
```

### How minification and fingerprinting run together

On export, Bevel runs minification before hashing in four steps:

1. **Minify first.** Copied assets (when `MinifyAssetsOnExport` is `true`) and fingerprinted minified routes are minified before any hash is calculated, so every hash reflects the minified bytes.
2. **Hash non-CSS assets.** JavaScript files, fonts (`.woff2`, `.woff`), and any other matched non-CSS assets are hashed first.
3. **Rewrite CSS `url(...)` and hash CSS.** When `RewriteCssUrls` is `true` (default), Bevel rewrites local `url(...)` references inside minified CSS to the hashed paths from step 2, then hashes the CSS afterward. Updating a font or other referenced asset automatically updates the stylesheet's hash too.
4. **Render pages and write the manifest.** Razor pages render with the finished fingerprint map, so `Links.Asset(...)` (and raw HTML links when `RewriteHtmlLinks` is enabled) emit hashed URLs. Bevel records the map under `fingerprints` in `.bevel-output.json` for stale-hash cleanup on later exports and Production caching with `app.UseBevelAssetCaching()`.

See [Fingerprint static assets](xref:pages/links#fingerprint-static-assets) for options such as `HashLength`, `KeepUnfingerprinted`, `Include`, and `Exclude`. For cache headers, see [Cache headers for fingerprinted assets](xref:deploy/dev-vs-production#cache-headers-for-fingerprinted-assets) and [Cache fingerprinted assets](xref:deploy/other-hosts#cache-fingerprinted-assets).

## Export into wwwroot or somewhere else

If `OutputPath` is not set, an export writes into `wwwroot`. A mapped route that has the same path as its source file in
`wwwroot` would overwrite the source with its minified copy, so Bevel stops with [[BEVEL146]].

Keep your sources outside `wwwroot` (for example, in `Styles/`), map them to the URL you want, and let the export write
the minified file into `wwwroot`. Or export to a separate folder:

```csharp title="Program.cs" nocompile
builder.AddBevel(o => o.OutputPath = "dist");
```

See [[BEVEL146]] for details.

## Exclusions

`Exclude` is a list of globs that are never minified. The default is `**/*.min.css`, `**/*.min.js` and `**/*.min.mjs`,
because those files are already minified. They are still served and exported, byte for byte.

```csharp title="Program.cs" nocompile
builder.Services.AddBevelMinify(o => o.Exclude.Add("**/vendor/**"));
```

`BevelMinifyOptions.Exclude` skips minification only. Excluded files such as `.min.css` and `.min.js` are still fingerprinted if they match `Fingerprinting.Include`. Conversely, `Fingerprinting.Exclude` skips fingerprinting only: excluded files such as `sw.js` are still minified if mapped.

## When minification fails

`OnError` decides what happens when NUglify cannot minify some content.

| Policy           | Result                                          |
|------------------|-------------------------------------------------|
| `Warn` (default) | Logs a warning and serves the original content. |
| `Fail`           | Throws, so the request or export stops.         |

The codes are [[BEVEL143]] for CSS, [[BEVEL144]] for JavaScript, and [[BEVEL145]] for HTML. [[BEVEL147]] is always an error.
Bevel never tries to repair invalid input.

## Modern syntax and source maps

NUglify does not support every new CSS or JavaScript feature. If a file fails, it falls back to the original under
`Warn`. Exclude files that use syntax NUglify cannot read, or skip minification for them with `Minify = false`.

Bevel.Minify does not write source maps. The minified output replaces the source at the same route.

## Third-party notice

Bevel.Minify depends on [NUglify](https://github.com/trullock/NUglify), which is licensed under the BSD-2-Clause license
and includes components under the Apache License 2.0 (see the NUglify NOTICE file). NUglify is not modified or
redistributed by Bevel. The minifier arrives as a NuGet dependency.

## Related

- [Fingerprint static assets](xref:pages/links#fingerprint-static-assets) — Configure content-hash fingerprinting options and asset links.
- <xref:deploy/exporting>
- <xref:pages/other-files>
