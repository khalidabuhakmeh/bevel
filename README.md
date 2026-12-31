![Bevel](https://raw.githubusercontent.com/khalidabuhakmeh/bevel/main/assets/readme/bevel-logo.svg)

# Bevel

Bevel adds static pages to your ASP.NET Core app. You write pages as Razor components and keep your content in files under `Data/`: Markdown, JSON, YAML, XML, JSON Lines, `.env`, INI, or C# loaders (plus CSV, TSV and TOML with optional packages). Bevel reads those files at build time and turns them into typed C# data. While you develop, the app renders pages live. When you are ready, one command writes plain HTML files you can host anywhere.

![Diagram: files under Data/ go through the build-time prebuild step into a typed ISiteData. Razor pages mapped with MapStatic read it and render live while developing or as static files on export.](https://raw.githubusercontent.com/khalidabuhakmeh/bevel/main/assets/readme/how-it-works.svg)

## Install

You need the .NET 10 SDK or later and an ASP.NET Core project that uses `Microsoft.NET.Sdk.Web`.

```sh
dotnet add package Bevel
```

Bevel does not render Markdown. The optional [`Bevel.Markdown`](https://getbevel.dev/extensions/bevel-markdown/) package does (`dotnet add package Bevel.Markdown`), or you can bring your own renderer. See the [Bevel.Markdown guide](https://getbevel.dev/extensions/bevel-markdown/) and the [service reference](https://getbevel.dev/extensions/bevel-markdown/service/).

### Packages

| Package | What it adds |
| --- | --- |
| [`Bevel`](https://www.nuget.org/packages/Bevel) | The core: datasets, `MapStatic`, export. Reads JSON, YAML, XML, Markdown, JSON Lines, `.env` and INI. |
| [`Bevel.Markdown`](https://getbevel.dev/extensions/bevel-markdown/) | Markdown rendering, excerpts, table of contents. |
| [`Bevel.Csv`](https://getbevel.dev/extensions/bevel-csv/) | CSV and TSV data files. |
| [`Bevel.Toml`](https://getbevel.dev/extensions/bevel-toml/) | TOML data files. |
| [`Bevel.Formats`](https://getbevel.dev/extensions/bevel-formats/) | Bevel.Csv and Bevel.Toml together, with one `AddBevelFormats()` call. |
| [`Bevel.SocialCards`](https://getbevel.dev/extensions/bevel-socialcards/) | Open Graph card images rendered from Razor components, without a browser. |
| [`Bevel.Pagefind`](https://getbevel.dev/extensions/bevel-pagefind/) | Full-text search for exported sites, with a search component. |
| [`Bevel.StructuredData`](https://getbevel.dev/extensions/bevel-structureddata/) | Safe schema.org JSON-LD: one merged `@graph` per page, typed nodes and an export check. |
| [`Bevel.Images`](https://getbevel.dev/extensions/bevel-images/) | Responsive WebP images for `<BevelImage>` and Markdown, with cached variants and the original as a fallback. |
| [`Bevel.Git`](https://getbevel.dev/extensions/bevel-git/) | Git dates, last commit and contributors on your records, opt-in per member. |
| [`Bevel.Feeds`](https://getbevel.dev/extensions/bevel-feeds/) | RSS 2.0, Atom and JSON Feed 1.1 from your site data. |
| [`Bevel.Minify`](https://getbevel.dev/extensions/bevel-minify/) | Minified HTML, CSS and JavaScript at export time and in Production, powered by NUglify. |
| [`Bevel.Templates`](https://www.nuget.org/packages/Bevel.Templates) | `dotnet new` starter templates: `bevel`, `bevel-blog` and `bevel-socialcard`. |

Bevel is pre-1.0, so APIs can change between minor versions. Read the [changelog](https://getbevel.dev/help/changelog/) before you upgrade.

## Quickstart

```sh
dotnet new install Bevel.Templates
dotnet new bevel -n MySite            # or: dotnet new bevel-blog -n MyBlog
cd MySite
dotnet watch  # live pages, in-process reload on every edit
dotnet run -c Release -- --bevel-build   # static export into wwwroot/
```

Export with `-c Release`. A Debug build keeps drafts.

## Read the docs

The docs live at https://getbevel.dev/.

- [Get started](https://getbevel.dev/get-started/quickstart/): install, quickstart and a step-by-step tutorial.
- [Content](https://getbevel.dev/content/): datasets, Markdown, custom formats, groups, references and processors.
- [Pages](https://getbevel.dev/pages/): routing, paging, links, images, RSS and sitemaps.
- [Deploy](https://getbevel.dev/deploy/): export, sub-paths, GitHub Pages and other hosts.
- [Recipes](https://getbevel.dev/recipes/): a blog, a product catalog, tags and archives, a docs site, a search index.
- [Reference](https://getbevel.dev/reference/): options, attributes, MSBuild properties, the Bevel.Markdown API and every `BEVELnnn` diagnostic.
- [Help](https://getbevel.dev/help/): FAQ, troubleshooting, performance, badges and the changelog.

## Samples

Complete sites in `samples/` build against the current source. Run one with `dotnet run --project samples/<name>`.

| Sample | What it shows | Docs |
| --- | --- | --- |
| [`Bevel.SampleBlog`](samples/Bevel.SampleBlog) | A blog: Markdown posts, authors, drafts, paging, tags, RSS, sitemap and search. | [Build a blog](https://getbevel.dev/recipes/blog/) |
| [`Bevel.Conference`](samples/Bevel.Conference) | A conference site: speakers, sessions, schedule and a calendar feed. | [Tutorial](https://getbevel.dev/get-started/tutorial/) |
| [`Bevel.Ecommerce`](samples/Bevel.Ecommerce) ([README](samples/Bevel.Ecommerce/README.md), [tutorial map](samples/Bevel.Ecommerce/TUTORIAL.md)) | Bevel & Bottle, a fictional shop: six Markdown-managed products in three categories, a static demo cart and checkout (no payment, no personal data), local Supliful photography, optimized images, social cards, structured data and Pagefind search. | [Build a product catalog](https://getbevel.dev/recipes/ecommerce/) |
| [`Bevel.OpenApiDocs`](samples/Bevel.OpenApiDocs) | Petstore API reference: custom `IBevelDataLoader` parsing OpenAPI 3.0 JSON into tag pages, raw spec download, sitemap and `robots.txt`. | [OpenAPI docs recipe](https://getbevel.dev/recipes/openapi-docs/) |
| [`Bevel.Resume`](samples/Bevel.Resume) | Megan Liu, a personal resume: case studies, skills CSV, endorsements, print CV, vCard and JSON Resume export. | [README](samples/Bevel.Resume/README.md) |
| [`Bevel.Podcast`](samples/Bevel.Podcast) | The Facet Frequency, a podcast: chapters, guest profiles, paged archive, audio player, Pagefind search and RSS/Atom/JSON feeds. | [README](samples/Bevel.Podcast/README.md) |
| [`Bevel.Dealer`](samples/Bevel.Dealer) | Bevel Motors, a classic-car inventory site: custom decade/price groupers, inspection CSV, 2-car comparison, payment estimator and Pagefind search. | [README](samples/Bevel.Dealer/README.md) |
| [`Bevel.Portfolio`](samples/Bevel.Portfolio) | Takahashi Ceramic Studio, an art portfolio: CC0 museum ceramics, `<dialog>` lightbox, exhibition CV, `PeriodGrouper` and catalog JSON. | [README](samples/Bevel.Portfolio/README.md) |
| [`Bevel.Band`](samples/Bevel.Band) | GLASS HARBOR, a dark-first rock band site: discography with WAV previews, press kit, `.ics` tour calendar, Pagefind search and feeds. | [README](samples/Bevel.Band/README.md) |
| [`Bevel.Announcement`](samples/Bevel.Announcement) | Clara & Mateo, a wedding announcement: grouped weekend schedule, `.ics` invite, story chapters, lodging blocks and no-JS FAQ. | [README](samples/Bevel.Announcement/README.md) |
| [`Bevel.Marketing`](samples/Bevel.Marketing) | Plumb, a dark-first product marketing one-pager: install bar, benchmarks, pricing toggle, seat estimator, changelog and custom social card. | [README](samples/Bevel.Marketing/README.md) |
| [`Bevel.Charity`](samples/Bevel.Charity) | Cascadia Watershed Trust, a nonprofit site: Form 990 breakdown, impact estimator, 5-year table, CSV export, `.ics` work parties and feeds. | [README](samples/Bevel.Charity/README.md) |
| [`Bevel.Fundraiser`](samples/Bevel.Fundraiser) | Alder & Iron Community Woodshop, a crowdfunding one-pager: live totals, typed progress-bar social card, reward tiers, budget table and donor ledger. | [README](samples/Bevel.Fundraiser/README.md) |
| [`Bevel.Classifieds`](samples/Bevel.Classifieds) | Neighborhood Exchange, a Portland classifieds board: price-band grouper, paging, Pagefind search, filter bar and `localStorage` watchlist. | [README](samples/Bevel.Classifieds/README.md) |

## Features

- Typed data from Markdown, JSON, YAML, XML or your own loaders, checked at build time.
- References between datasets, groups, `[Unique]` values and processors.
- Razor pages mapped with `MapStatic`: one page per item, paging, RSS and sitemaps.
- Atomic static export with a path base for sub-path hosting.
- Clear `BEVELnnn` errors, each with a help link.
- Development dev tools: a toolbar, a `/_bevel` page and a read-only JSON API for build, routes, data and diagnostics.

## Contributing

```sh
dotnet build Bevel.slnx
dotnet test Bevel.slnx
./eng/smoke-test.sh      # packs Bevel and installs it into a fresh app
```

Source is in `src/Bevel` (runtime and MSBuild targets) and `src/Bevel.Prebuild` (the build-time prebuild step). Tests are in `tests/Bevel.Tests`. Browser UI tests (`tests/Bevel.Docs.UiTests`, Playwright) skip unless Chromium is installed; see the folder's README.

### Documenting an extension

Every optional package (`Bevel.Markdown`, `Bevel.SocialCards`, and so on) gets **one** place in the docs, so the sidebar stays short:

- One entry under `docs/Bevel.Docs/Data/Docs/extensions/`, named after the package: `Bevel.Foo` becomes `extensions/bevel-foo.md`, or a folder `extensions/bevel-foo/` once it needs more than one page.
- The folder's `_index.md` is titled with the package name (`Bevel.Foo`) and covers what it does, install and a quick start.
- At most six sub-pages, with short titles that don't repeat the package name: for example "Set it up", "Use it", "Design", "Reference". Prefer a longer page with clear headings over another page.
- Guides, recipes, galleries, tools and reference for the package all live inside that folder. Other sections (Recipes, Reference, and so on) may link to it, but never host the package's pages.
- One card for the package on `extensions/_index.md`.

`ExtensionsStructureTests` in `tests/Bevel.Docs.Tests` fails the build when a change breaks these rules. The full guide is in [CONTRIBUTING-DOCS.md](docs/Bevel.Docs/CONTRIBUTING-DOCS.md) under "One extension = one group".

### Build-time steps

Bevel's MSBuild targets run on every developer machine and CI runner that builds a Bevel site. Project paths, MSBuild properties, git output and CI variables can all contain characters a shell treats as code, so a build step must never go through a shell:

- **No `<Exec>`** in any `.targets` or `.props` file that Bevel ships. `Exec` runs through `/bin/sh` or `cmd.exe`, and a `"` in a folder name or property is enough to run a command. Start processes with the `BevelRunTool` task (`src/Bevel.BuildTasks`), which passes arguments to the process directly.
- **Pass values in an args file or as separate arguments**, never interpolated into a command string. Write the file with `WriteLinesToFile` from item metadata, and make it an input of the target so a changed value reruns the step.
- **Resolve executables to an absolute path.** `BevelRunTool` finds `dotnet` through `DOTNET_HOST_PATH`, `DOTNET_ROOT`, absolute `PATH` entries and the standard install folders. If none exists it reports `BEVEL126` instead of falling back to a bare `dotnet`; for build info that error is downgraded and the empty fallback is compiled.
- **Treat every outside value as untrusted.** Strip credentials from URLs before they reach a file or a log, and write strings into generated C# only through `CSharpLiteral.Escape`.
- **Don't fail the build over optional data.** A step that gathers optional data, like build info, falls back to an empty result. A required step reports a `BEVELnnn` error.

`BuildTargetsSecurityTests` in `tests/Bevel.Tests` fails the build if a shipped targets or props file contains `<Exec>`. A change to these rules or to `BevelRunTool` needs a security review.

## Releasing

See [RELEASING.md](https://github.com/khalidabuhakmeh/bevel/blob/main/RELEASING.md).

## Show it off

Built a site with Bevel? Say so.

[![Built with Bevel](https://raw.githubusercontent.com/khalidabuhakmeh/bevel/main/docs/Bevel.Docs/wwwroot/img/badges/footer-light.png)](https://getbevel.dev/)

[![Built with Bevel](https://raw.githubusercontent.com/khalidabuhakmeh/bevel/main/docs/Bevel.Docs/wwwroot/img/badges/built-with.png)](https://getbevel.dev/) [![Hot off the build!](https://raw.githubusercontent.com/khalidabuhakmeh/bevel/main/docs/Bevel.Docs/wwwroot/img/badges/hot-off-the-build.png)](https://getbevel.dev/)

[![Never under construction. It's static.](https://raw.githubusercontent.com/khalidabuhakmeh/bevel/main/docs/Bevel.Docs/wwwroot/img/badges/never-under-construction.png)](https://getbevel.dev/)

See all the [badges and copy-paste snippets](https://getbevel.dev/community/badges/).

## Sponsor

Bevel is free and MIT-licensed. If it saves you time, you can support its development through [GitHub Sponsors](https://github.com/sponsors/khalidabuhakmeh).

## License

MIT. See [LICENSE](https://github.com/khalidabuhakmeh/bevel/blob/main/LICENSE).
