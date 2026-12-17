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

That is enough to minify the HTML your Bevel pages render. For CSS and JavaScript, map the files you want minified
(see [Minify a folder](#minify-a-folder) and [Map single files and bundles](#map-single-files-and-bundles)).

## What you save

We exported a sample landing page (rendered Razor HTML, four stylesheets and four scripts) with and without
Bevel.Minify, then loaded both cold in Playwright Chromium behind a gzip server.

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

Any other extension that a pattern matches throws `BEVEL147` when you map it.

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

For your own handlers, `BevelMinifyResults` returns minified content: `Css`, `Js`, `Html`, `Minified` (with a
`BevelMinifyFormat`), `File` and `Files`. Each takes an optional `minify` flag to force or skip minification for that
result. HTML cannot be bundled.

Per-file options (`Minify`, `ConfigureCss`, `ConfigureJavaScript` and `ConfigureHtml`) go in the optional `configure`
callback.

## Export into wwwroot or somewhere else

If `OutputPath` is not set, an export writes into `wwwroot`. A mapped route that has the same path as its source file in
`wwwroot` would overwrite the source with its minified copy, so Bevel stops with `BEVEL146`.

Keep your sources outside `wwwroot` (for example, in `Styles/`), map them to the URL you want, and let the export write
the minified file into `wwwroot`. Or export to a separate folder:

```csharp title="Program.cs" nocompile
builder.AddBevel(o => o.OutputPath = "dist");
```

See <xref:reference/diagnostics> for `BEVEL146`.

## Exclusions

`Exclude` is a list of globs that are never minified. The default is `**/*.min.css`, `**/*.min.js` and `**/*.min.mjs`,
because those files are already minified. They are still served and exported, byte for byte.

```csharp title="Program.cs" nocompile
builder.Services.AddBevelMinify(o => o.Exclude.Add("**/vendor/**"));
```

## When minification fails

`OnError` decides what happens when NUglify cannot minify some content.

| Policy           | Result                                          |
|------------------|-------------------------------------------------|
| `Warn` (default) | Logs a warning and serves the original content. |
| `Fail`           | Throws, so the request or export stops.         |

The codes are `BEVEL143` for CSS, `BEVEL144` for JavaScript and `BEVEL145` for HTML. `BEVEL147` is always an error.
Bevel never tries to repair invalid input. See <xref:reference/diagnostics>.

## Modern syntax and source maps

NUglify does not support every new CSS or JavaScript feature. If a file fails, it falls back to the original under
`Warn`. Exclude files that use syntax NUglify cannot read, or skip minification for them with `Minify = false`.

Bevel.Minify does not write source maps. The minified output replaces the source at the same route.

## Third-party notice

Bevel.Minify depends on [NUglify](https://github.com/trullock/NUglify), which is licensed under the BSD-2-Clause license
and includes components under the Apache License 2.0 (see the NUglify NOTICE file). NUglify is not modified or
redistributed by Bevel. It is referenced as a NuGet dependency.

## Next steps

- <xref:deploy/exporting>
- <xref:pages/other-files>
