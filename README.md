![Bevel](https://raw.githubusercontent.com/khalidabuhakmeh/bevel/main/assets/readme/bevel-logo.svg)

# Bevel

Bevel adds static pages to your ASP.NET Core app. You write pages as Razor components and keep your content in files under `Data/`: Markdown, JSON, YAML, XML, JSON Lines, `.env`, INI, or C# loaders (plus CSV, TSV and TOML with optional packages). Bevel reads those files at build time and turns them into typed C# data. While you develop, the app renders pages live. When you are ready, one command writes plain HTML files you can host anywhere.

![Diagram: files under Data/ go through a build-time data step into a typed ISiteData. Razor pages mapped with MapStatic read it and render live while developing or as static files on export.](https://raw.githubusercontent.com/khalidabuhakmeh/bevel/main/assets/readme/how-it-works.svg)

## Install

You need the .NET 10 SDK or later and an ASP.NET Core project that uses `Microsoft.NET.Sdk.Web`.

```sh
dotnet add package Bevel
```

Bevel does not render Markdown. The optional [`Bevel.Markdown`](https://khalidabuhakmeh.github.io/bevel/extensions/bevel-markdown/) package does (`dotnet add package Bevel.Markdown`), or you can bring your own renderer. See the [Bevel.Markdown guide](https://khalidabuhakmeh.github.io/bevel/extensions/bevel-markdown/) and the [service reference](https://khalidabuhakmeh.github.io/bevel/extensions/bevel-markdown/service/).

### Packages

| Package | What it adds |
| --- | --- |
| [`Bevel`](https://www.nuget.org/packages/Bevel) | The core: datasets, `MapStatic`, export. Reads JSON, YAML, XML, Markdown, JSON Lines, `.env` and INI. |
| [`Bevel.Markdown`](https://khalidabuhakmeh.github.io/bevel/extensions/bevel-markdown/) | Markdown rendering, excerpts, table of contents. |
| [`Bevel.Csv`](https://khalidabuhakmeh.github.io/bevel/extensions/bevel-csv/) | CSV and TSV data files. |
| [`Bevel.Toml`](https://khalidabuhakmeh.github.io/bevel/extensions/bevel-toml/) | TOML data files. |
| [`Bevel.Formats`](https://khalidabuhakmeh.github.io/bevel/extensions/bevel-formats/) | Bevel.Csv and Bevel.Toml together, with one `AddBevelFormats()` call. |

Bevel is pre-1.0, so APIs can change between minor versions. Read the [changelog](https://khalidabuhakmeh.github.io/bevel/help/changelog/) before you upgrade.

## Quickstart

```sh
dotnet new install Bevel.Templates
dotnet new bevel -n MySite            # or: dotnet new bevel-blog -n MyBlog
cd MySite
dotnet watch --no-hot-reload  # live pages, rebuild + reload on every edit
dotnet run -c Release -- --bevel-build   # static export into wwwroot/
```

Export with `-c Release`. A Debug build keeps drafts.

## Read the docs

The docs live at https://khalidabuhakmeh.github.io/bevel/.

- [Get started](https://khalidabuhakmeh.github.io/bevel/get-started/quickstart/): install, quickstart and a step-by-step tutorial.
- [Content](https://khalidabuhakmeh.github.io/bevel/content/): datasets, Markdown, custom formats, groups, references and processors.
- [Pages](https://khalidabuhakmeh.github.io/bevel/pages/): routing, paging, links, images, RSS and sitemaps.
- [Deploy](https://khalidabuhakmeh.github.io/bevel/deploy/): export, sub-paths, GitHub Pages and other hosts.
- [Recipes](https://khalidabuhakmeh.github.io/bevel/recipes/): a blog, tags and archives, a docs site, a search index.
- [Reference](https://khalidabuhakmeh.github.io/bevel/reference/): options, attributes, MSBuild properties, the Bevel.Markdown API and every `BEVELnnn` diagnostic.
- [Help](https://khalidabuhakmeh.github.io/bevel/help/): FAQ, troubleshooting, performance, badges and the changelog.

## Features

- Typed data from Markdown, JSON, YAML, XML or your own loaders, checked at build time.
- References between datasets, groups, `[Unique]` values and processors.
- Razor pages mapped with `MapStatic`: one page per item, paging, RSS and sitemaps.
- Atomic static export with a path base for sub-path hosting.
- Clear `BEVELnnn` errors, each with a help link.

## Contributing

```sh
dotnet build Bevel.slnx
dotnet test Bevel.slnx
./eng/smoke-test.sh      # packs Bevel and installs it into a fresh app
```

Source is in `src/Bevel` (runtime and MSBuild targets) and `src/Bevel.Prebuild` (the build-time data step). Tests are in `tests/Bevel.Tests`.

## Releasing

See [RELEASING.md](https://github.com/khalidabuhakmeh/bevel/blob/main/RELEASING.md).

## Show it off

Built a site with Bevel? Say so.

<p>
  <a href="https://khalidabuhakmeh.github.io/bevel/"><img src="https://raw.githubusercontent.com/khalidabuhakmeh/bevel/main/docs/Bevel.Docs/wwwroot/img/badges/footer-light.gif" width="232" height="64" alt="Built with Bevel"></a>
</p>
<p>
  <a href="https://khalidabuhakmeh.github.io/bevel/"><img src="https://raw.githubusercontent.com/khalidabuhakmeh/bevel/main/docs/Bevel.Docs/wwwroot/img/badges/built-with.gif" width="88" height="31" alt="Built with Bevel"></a>
  <a href="https://khalidabuhakmeh.github.io/bevel/"><img src="https://raw.githubusercontent.com/khalidabuhakmeh/bevel/main/docs/Bevel.Docs/wwwroot/img/badges/hot-off-the-build.gif" width="88" height="31" alt="Hot off the build!"></a>
</p>
<p>
  <a href="https://khalidabuhakmeh.github.io/bevel/"><img src="https://raw.githubusercontent.com/khalidabuhakmeh/bevel/main/docs/Bevel.Docs/wwwroot/img/badges/never-under-construction.gif" width="468" height="60" alt="Never under construction. It's static."></a>
</p>

See all the [badges and copy-paste snippets](https://khalidabuhakmeh.github.io/bevel/help/badges/).

## License

MIT. See [LICENSE](https://github.com/khalidabuhakmeh/bevel/blob/main/LICENSE).
