# Bevel.Minify

> **Preview (pre-1.0):** the public API may change.

HTML, CSS and JavaScript minification for [Bevel](https://khalidabuhakmeh.github.io/bevel/) sites, powered by [NUglify](https://github.com/trullock/NUglify).

```bash
dotnet add package Bevel.Minify
```

## Quick start

```csharp
builder.Services.AddBevelMinify();

// Rendered HTML is minified automatically on export and outside Development.
// Map CSS/JS/HTML files from disk (one literal route per matched file):
app.MapMinifiedAssets("Styles", "/css", "**/*.css");

// Or map a single file or an ordered bundle:
app.MapMinifiedCss("/css/site.css", "Styles/site.css");
```

Minification runs during a static export, and in any environment other than Development (set `MinifyInDevelopment` to change that). On a minification error the original content is kept and a `BEVEL143`–`BEVEL145` warning is logged; set `OnError = BevelMinifyErrorPolicy.Fail` to fail instead.

## Third-party notice

This package depends on [NUglify](https://github.com/trullock/NUglify), which is licensed under the BSD-2-Clause license and includes components under the Apache License 2.0 (see the NUglify NOTICE file). NUglify is not modified or redistributed by this repository; it is referenced as a NuGet dependency.
