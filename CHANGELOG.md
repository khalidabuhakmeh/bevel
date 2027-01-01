# Changelog

## 0.17.1 (2026-12-31)

### Fixed

- `Bevel.Images`: serve live-rendered image variants outside `Development` (and when `BevelOptions.IsDevelopment` is `true`) as a fallback after `UseStaticFiles` and authorization, add `BevelImageVariantMatcherPolicy` so unguarded Bevel parameter routes do not shadow live variant URLs, and log a one-time warning when serving variants from cache outside `Development`.
- `Bevel`: reload the page in Development live reload (`toolbar.js`) when `<picture><source srcset>` image assets change.
- `Bevel.Minify`: preserve `<script type="application/ld+json">`, `application/json`, and `*+json` blocks verbatim during HTML minification so NUglify no longer decodes escaped characters (such as `\u003C` into a raw `<`) inside JSON-LD scripts and triggers `BEVEL123` when paired with `Bevel.StructuredData`. Added regression unit tests covering single and multiple JSON script blocks across `<head>` and `<body>`.

### Docs

- Added the interactive browser JSON-LD `@graph` visualizer and validator at `/extensions/bevel-structureddata/visualizer/`, synced directly with `Bevel.StructuredData` Google guidance.
- Updated `Bevel.Images` setup and troubleshooting docs for live-rendered variants outside `Development`, and added sample `launchSettings.json` profiles.

- Enabled `Bevel.Minify` on `docs/Bevel.Docs` to minify exported HTML, CSS, and JavaScript assets.
- Added `<lastmod>` dates to every entry in `/sitemap.xml` using git dates, blog publish/update dates, and a fallback date for `/` and `/blog/`.
- Configured explicit AI search/assistant (allowed) and AI training (disallowed) crawler rules in `/robots.txt` via `RobotsBuilder`.
- Added `/.well-known/security.txt` (RFC 9116) and a 180×180 `/apple-touch-icon.png` with its `<link rel="apple-touch-icon">` tag.
- Published `/help/privacy/` and `/help/accessibility/` (`nav: false`) and linked both from the site footer.
- Switched homepage testimonial avatars to `<BevelImage>` responsive WebP (`56w`, `112w`, `168w`) and stripped unsupported PNG resolution metadata chunks (`BEVEL133`).

## 0.17.0 (2026-12-24)

### Added

- Opt-in production asset content-hash fingerprinting (`BevelOptions.Fingerprinting` / `BevelAssetFingerprintingOptions`): disabled by default and always inactive in Development. Computes SHA-256 content hashes (`{name}.{hash8}.{ext}`, configurable `HashLength` `6..32`, `Include`/`Exclude` globs, `KeepUnfingerprinted`) across `wwwroot/`, `AssetFolders` (post-`IBevelAssetTransform`), and custom routes marked with `.FingerprintAsset()` (`BevelFingerprintAssetMetadata`), including automatic integration with `Bevel.Minify`'s `MapMinifiedAssets`.
- Three-pass export fingerprinting with CSS `url(...)` rewriting (`RewriteCssUrls`, default `true`) so changed fonts and stylesheet assets cascade into the stylesheet's own hash, preserving query/fragment suffixes and never double-hashing `Bevel.Images` variants or previous in-place `wwwroot/` exports.
- Optional `fingerprints` map persisted in `.bevel-output.json` for Production resolution in `SiteLinks.Asset`, `SiteLinks.Route`, and `SiteLinks.RewriteHtmlLinks` (`BevelProductionFingerprintStore`), plus `app.UseBevelAssetCaching()` middleware sending `Cache-Control: public, max-age=31536000, immutable` for fingerprinted outputs outside Development.

### Changed

- `Bevel.Editor` and DevTools dock UX: removed the redundant persistent top Pick Mode bar and morphed the single bottom dock in-place during Edit mode with clickable `↑`/`↓` region steppers (keyboard shortcuts in tooltips) and an `×` exit button. Matched the inactive Edit button to the compact icon dock and positioned ephemeral editor toasts above the bottom dock.

### Docs

- Enabled production asset fingerprinting and `UseBevelAssetCaching()` on `docs/Bevel.Docs`.
- Documented `BevelOptions.Fingerprinting`, `.FingerprintAsset()`, `UseBevelAssetCaching()`, CDN immutable cache headers, and IIS static hosting (`web.config`).
- Added the homepage **Pick your host** bar, hid unnecessary step anchors on the homepage overview, and refreshed Light/Dark `Bevel.Editor` screenshots.

## 0.16.0 (2026-12-24)

### Added

- In-process Development live reload (`/_bevel/live` SSE): watches `Data/`, `bevel.json`, `wwwroot/`, `AssetFolders`, and `MapMinifiedAssets` folders (`Styles/`). Reloads `ISiteData` atomically in memory without restarting the server, swaps CSS `<link>` stylesheets in place, cache-busts updated `<img>` elements, and shows a non-fatal diagnostic banner inside the dev toolbar when a data file fails to parse while keeping the last healthy snapshot live. Works under plain `dotnet watch`, `dotnet run`, and IDE debugging.
- `IBevelDataChangeNotifier` so custom Singleton services caching derived `ISiteData` lookups can rebuild when `Generation` changes or subscribe to `Reloaded`.
- `MetadataUpdateHandler` (`BevelHotReloadHandler`) to clear internal reflection caches (`BevelResults`, route templates, convention binders) and broadcast a reload when .NET Hot Reload applies `.razor` or `.cs` edits.
- `BevelDevToolsOptions.LiveReload` (default `true`) and `BevelDevToolsOptions.DisableBrowserCache` (default `true`, sending `Cache-Control: no-store` on successful `GET`/`HEAD` responses in Development when no `Cache-Control` header is set).
- `BevelBuildInfoInWatch` MSBuild property (default `false`) to skip spawning `git` for `Data.Build` during `dotnet watch` rebuilds.

### Changed

- `Bevel.Editor` now triggers automatic reload through `/_bevel/live` under both `dotnet watch` and `dotnet run` while keeping Edit mode active.
- Wired `Bevel.Editor` and `<Editable>` regions into `samples/Bevel.SampleBlog`, `samples/Bevel.Ecommerce`, and `samples/Bevel.Conference`.
- Local Debug non-CI builds skip `MinVer` so `AssemblyVersion` stays consistent across MSBuild and Roslyn's hot-reload workspace; sample and template `launchSettings.json` files set `DOTNET_WATCH_RESTART_ON_RUDE_EDIT=true`.

### Docs

- Added blog post `in-process-live-reload-dotnet` with Light/Dark before-and-after graphic comparing `dotnet watch --no-hot-reload` against in-process live reload.
- Updated local development, dev tools, `Bevel.Editor`, security, options, MSBuild properties, quickstart, tutorial, troubleshooting, performance, loaders, recipes, templates, and READMEs to reflect plain `dotnet watch` and in-process live reload.

## 0.15.0 (2026-12-18)

### Added

- `Bevel.Editor`: optional, local-only Development add-on for jumping from rendered Razor components straight to their backing data files. Wrap components in `<Editable Model="@item" Context="t">` to highlight editable regions from the Bevel dev bar (`Edit` / `Alt+Shift+E`), jump between regions via keyboard (`j`/`k`/`]`/`[` + `Enter`, or `Alt+J`/`Alt+K` while editing), and edit Markdown, YAML, JSON, XML, or other source files in a docked drawer with line-range highlighting, nested-region breadcrumbs, `[Reference]` file chips, Markdown Frontmatter+Body split view, JSON formatting, optional IDE deep links (`EditorIde`), SHA-256 ETag conflict protection (`409`), pre-save syntax validation (`422`), and `dotnet watch --no-hot-reload` auto-reload detection. Strictly loopback-only and emits zero markup or scripts in Production or `--bevel-build` static exports.
- Development-only provenance sidecar (`<AssemblyName>.bevel-provenance.json`): emitted by `Bevel.Prebuild` only when building for `Development`, mapping datasets, YAML/JSON/XML item line ranges, Markdown files, custom `IBevelDataLoader` inputs, and `[Reference]` links. Deleted outside `Development` and never embedded or published.
- `IBevelDevToolsAction` / `AddBevelDevToolsAction<TAction>()`: minimal extension seam allowing opt-in packages to register interactive buttons on the closed-Shadow-DOM Bevel dev toolbar while keeping core DevTools read-only.

### Changed

- Redesigned the Bevel DevTools toolbar into a compact single-line icon dock (~492 px) with a short build hash + dirty dot, geometric panel icons with corner status dots and non-zero count badges, floating chamfered tooltips, and a shared tabbed inspector card displaying full panel names.

### Docs

- Added `Bevel.Editor` documentation and screenshots under **Extensions** (`extensions/bevel-editor`), updated `extensions/_index.md` and `help/dev-tools.md`, and dogfooded `<Editable>` in `docs/Bevel.Docs`.

## 0.14.0 (2026-12-16)

### Added

- `Bevel.Minify` (preview): optional package for HTML, CSS, and JavaScript minification powered by NUglify. `services.AddBevelMinify(...)` registers `IBevelMinifier` and automatic export minification for HTML and `.css`/`.js`/`.mjs` assets, with `app.MapMinifiedAssets(...)` and `BevelMinifyResults` for on-demand and exported asset minification with ETags.
- `IBevelPageContext`: scoped pre-render context available in layouts and pages during both live requests and parallel exports (`ExportParallelism > 1`). Exposes `Route`, `AbsoluteUrl`, `Item` (mapped model or `BevelPagedResult<T>` slice), `PageType`, and `IsActive(path, prefix)` normalized for `PathBase`, `OutputStyle`, and `TrailingSlash`.
- Non-HTML `BevelResults.Razor<T>` overloads accepting a `contentType` parameter (for example `"text/plain; charset=utf-8"` or `"application/xml; charset=utf-8"`). Non-HTML results skip `DefaultLayout` (while still honoring explicit `@layout`), doctype prepending, HTML link rewriting, and DevTools toolbar injection.
- `app.MapRobots(Action<RobotsBuilder>, string route = "/robots.txt")`: fluent builder overload supporting comments, per-agent `Allow`/`Disallow`/`CrawlDelay`, `AllowAll`/`DisallowAll`, `PathBase`-aware paths, and default/extra/absolute sitemaps.
- `BevelOptions` now binds automatically from the `"Bevel"` `IConfiguration` section (`appsettings.json` and `BEVEL__*` environment variables) before user callbacks run. Added DI-aware `Action<TOptions, IServiceProvider>` overloads on `AddBevel`, `AddBevelSocialCards`, and `AddBevelStructuredData`.
- `Bevel.Markdown`: added `ProseClass` on `<MarkdownContent>` to wrap each non-whitespace HTML segment independently so prose typography styles do not bleed into embedded `[MarkdownComponent]`s.
- `Bevel.StructuredData`: added `RawStructuredDataNode` (for merging arbitrary schema.org types into `<StructuredData />`'s `@graph` with `BEVEL120`/`BEVEL122` validation), plus typed `ProductGroupNode`, `CollectionPageNode`, `ItemListNode`, and `ListItemNode` records.
- `Bevel.SocialCards`: parameterless `<SocialCardMeta />` now automatically resolves the generated card for `IBevelPageContext.Item`, falling back to `DefaultImage` for unmapped items.

### Changed

- `samples/Bevel.Conference` and the tutorial docs now use `IBevelPageContext` and `Page.IsActive(...)` instead of the custom `CurrentPage` service and `StateHasChanged`/`IDisposable` event plumbing.
- Repository build adopted central package management (`Directory.Packages.props`), and templates use `VersionOverride` so they restore cleanly inside repos with central package management enabled.

### Docs

- Added documentation for `Bevel.Minify`, `IBevelPageContext`, non-HTML `BevelResults.Razor<T>`, the `MapRobots` builder, `Bevel` configuration binding and DI options overloads, `<MarkdownContent ProseClass="..." />`, the new `Bevel.StructuredData` nodes, and parameterless `<SocialCardMeta />`.

## 0.13.1 (2026-12-09)

### Docs

- The package README on NuGet.org now shows the "Show it off" badges as images. They were raw HTML, which NuGet.org showed as text. No code changes.

## 0.13.0 (2026-12-09)

### Added

- `Bevel.Feeds` (preview): optional package that publishes RSS 2.0, Atom and JSON Feed 1.1. `app.MapRssFeed(route, sp => BevelFeed)`, `MapAtomFeed` and `MapJsonFeed` map a feed with the content type for its format. The model is `BevelFeed`, `BevelFeedItem`, `BevelFeedAuthor` and `BevelFeedEnclosure` (records with init members). Root-relative URLs are treated as `Links` output, so the path base is never added twice; `BevelOptions.SiteUrl` is required. Output is deterministic. Invalid input, an Atom feed with no dates or a missing `SiteUrl` throws an `InvalidOperationException` that names the route. No new diagnostics.

### Changed

- The `bevel-blog` template now uses Bevel.Feeds for `rss.xml` and core `MapSitemap` for `sitemap.xml`, and `SyndicationBuilder.cs` is gone. The sitemap lists sorted URLs. `BevelOptions.SiteUrl` is set in `Program.cs`, and `baseUrl` is removed from `site.yaml`. The sample blog switched the same way.

## 0.12.0 (2026-12-09)

### Added

- `Bevel.Git` (preview): optional package that reads file history from the `git` CLI. `services.AddBevelGit()` registers `IGitHistory.Find(path, fields)` (created and last-modified date, last commit SHA, contributors). `[Process<GitMetadata<T>>]` fills members marked `[GitCreated]`, `[GitLastModified]`, `[GitCommit]` and `[GitContributors]` (`Overwrite = true` lets git replace an existing value). Contributors are ordered by commits, honor `.mailmap` and `Co-authored-by:` trailers, and can exclude bots and be capped. Options: `Enabled`, `Timeout`, `PathScope`, `Paths`, `MaxScopeRuns`, `WarnOnShallowClone`, `Fallback`, `MaxOutputBytes`, `ExcludeBots`, `IncludeCoAuthors`, `MaxContributors`, `GitExecutable`. New diagnostics `BEVEL138` (shallow clone), `BEVEL139` (git failed or timed out), `BEVEL140` (no or invalid markers), `BEVEL141` (no `SourcePath`) and `BEVEL142` (`AddBevelGit()` not called).
- `BevelLoadContext.CurrentDataset` (a `BevelDatasetInfo` with `Name`, `SourcePath` and `SourceBase`) and `BevelLoadContext.ResolveSourcePath(sourcePath)`, so processors can resolve an item's `SourcePath` to a file.

### Changed

- Items loaded from a `FileGlob` source (per-file JSON, YAML and registered formats) now get a `SourcePath` value when the type has a `SourcePath` member, as Markdown items already did.

### Docs

- The docs site uses Bevel.Git for page dates. A renamed page now keeps its original published date.
- New Bevel.Git page under Extensions, and short notes on the datasets, nested folders and processors pages.
- Doc pages show their contributors (Gravatar avatars) in the right rail, read with Bevel.Git.

## 0.11.0 (2026-12-07)

### Added

- `BevelOptions.TrailingSlash` and the `BevelTrailingSlash` enum (`Default`, `Never`, `Always`). Every page URL Bevel generates (`Links.To`, `Links.Route`, the sitemap, the first-page redirect of paged lists) follows one form. `Default` keeps today's behavior: links without a slash, both forms answer 200, no redirect. `Never` also redirects `/x/` to `/x`. `Always` ends extensionless, non-root page links in `/` and redirects `/x` to `/x/`. The root, routes with an extension (`/rss.xml`, `/404.html`) and `Links.Asset` do not change. `RewriteHtmlLinks` still only adds the path base.
- `BevelOptions.RedirectToCanonicalSlash` (default `true`). With `TrailingSlash` set to `Never` or `Always`, Bevel page components answer the other form with a 301 on `GET` and `HEAD`, in live rendering and when serving exported files. It keeps the path base and the query string, skips handler routes, aliases, the root, extension routes, other endpoints, static files and dev tools, runs after authorization, and never runs during an export. It never redirects to a target that is not a single-slash local URL, such as `//host/x`. Set it to `false` to keep the link shape without the redirect. `/blog/page/1` redirects to the canonical root in one hop.
- `BEVEL137`: `TrailingSlash = Always` requires `OutputStyle = DirectoryIndex`. It is reported at startup.
- The dev tools Config panel shows both new options.

### Changed

- `MapSitemap(..., bool? trailingSlash = null)`: the parameter is now nullable. `null` follows `TrailingSlash`, `true` adds the slash for `DirectoryIndex` (ignored for `FlatHtml`, as before) and `false` never adds it. This is source compatible, but it changes the method signature, so recompile code built against an earlier version.

### Fixed

- The first-page redirect of a paged list (`/blog/page/1` to `/blog/`) no longer redirects when the path base would make the target another origin, such as a path base starting with `/\`. It renders page 1 instead.
- In Development, the image variant fallback no longer redirects to the original image when the path base would make the target another origin, such as a path base starting with `/\`. It answers 404 instead.

### Docs

- New "Choose a trailing slash policy" section on the links page, a "Trailing-slash redirects" section on Development vs Production, a "Trailing slashes" section on Host on other platforms (GitHub Pages, Netlify, Cloudflare, Azure Static Web Apps, Vercel, S3, nginx and ASP.NET Core), a GitHub Pages recommendation and a troubleshooting entry. The sitemap note on the other-files page is corrected.

## 0.10.0 (2026-12-07)

### Added

- `Bevel.Markdown` (preview): Razor components inside Markdown. Mark a component with `[MarkdownComponent]` (optional PascalCase name) and write a self-closing tag alone on a line, such as `<Callout Title="Hi" />`, at the top level or directly inside a `:::` container. Tags in list items, block quotes (including alerts) and code stay literal. Only allow-listed components and their declared `[Parameter]`s are reachable (string, int, long, bool, double, decimal, enums and nullables; `[EditorRequired]` is required), and it works with `AllowRawHtml = false`. Parameter values are untrusted author input and are not sanitized, and `AllowRawHtml` does not apply to them: components must validate URLs and other security-sensitive values themselves. Components are found in the entry assembly and `BevelMarkdownOptions.ComponentAssemblies` (`ScanEntryAssembly` turns the entry scan off). `BevelMarkdownOptions.ComponentTags` (`Auto`, `Always`, `Off`) controls recognition; `Always` defers binding for pipelines that render at prebuild. New public types: `MarkdownComponentAttribute`, `MarkdownSegment`, `MarkdownSegmentParameter`, `MarkdownComponentTags`, `MarkdownComponents.Split`/`Problems` and `MarkdownComponentProblem`, and the `<MarkdownComponentSlot>` component. `<MarkdownContent>` gains `SourceName` and `LineOffset`. New diagnostics `BEVELMD003` (unknown component), `BEVELMD004` (malformed tag), `BEVELMD005` (bad parameter) and `BEVELMD006` (bad registration). Discovery uses reflection and is not trim- or AOT-safe. With no component registered and `ComponentTags = Auto`, output is unchanged.

### Changed

- `Bevel.Markdown`: `RenderedMarkdown` has a new `Segments` property (`null` without components; `Html` has the components removed). `BevelMarkdownRenderOptions` gains `SourceName` and `LineOffset`, and `BevelMarkdownException` gains `SourceName` and `Line`, so component errors read `Data/Posts/a.md(9,1): error BEVELMD005: …`. The constructors are unchanged.
- Build: `BevelPrebuild` no longer runs in IDE design-time builds (`DesignTimeBuild=true`), so data loaders that call the network or a database are not run by the IDE. The existing generated files in `obj/` are still compiled, so IntelliSense keeps working.
- Build: with `BevelPrebuildAlwaysRun=true` and unchanged content, `CoreCompile` is now skipped. The prebuild no longer bumps the timestamp of an unchanged `BevelData.g.cs`, and the `BevelPrebuild` target records that it ran in `obj/.../Bevel/bevel-prebuild.stamp` instead. Without `BevelPrebuildAlwaysRun`, skipping behaves as before.
- Build: per-run timings (data step, dataset load and processor times) are no longer compiled into `BevelStats.g.cs`, whose bytes now change only when content does. They are written to `<AssemblyName>.bevel-timings.json`, copied to the output directory and merged by `GetBevelStatsAsync`, the stats log and the dev-tools Data panel when the file is present. Without it, timings are unknown (`BevelStats.DataStepDuration` is `null`, the dataset times are zero).
- Build: `BevelData.g.cs`, `BevelStats.g.cs`, the timings file and the stamp are registered in `FileWrites`, so `dotnet clean` removes them.

### Docs

- A new page, [Components in Markdown](https://getbevel.dev/extensions/bevel-markdown/markdown-components/). The recipe "Embed Razor components in Markdown" is retired to a short pointer to it, and the docs site now uses the package feature.

## 0.9.0 (2026-12-06)

### Breaking

- `Bevel.Markdown`: `<MarkdownContent Rendered="...">` now emits the result exactly as given. It no longer re-renders a result from `IBevelMarkdown.Render` to add responsive images, and the internal origin tracking (a weak table keyed by the result) is gone. To share one render with `<TableOfContents>` and get responsive images, render with the new `IBevelMarkdownRenderer.RenderAsync` (see Added) and pass its result. Migration: replace `@{ var rendered = Md.Render(src, assetBase); }` with `@inject IBevelMarkdownRenderer Md` and `_rendered = await Md.RenderAsync(src, new BevelMarkdownRenderOptions { AssetBase = assetBase });` in `OnParametersSetAsync`.
- `Bevel.Markdown`: `IBevelMarkdown.Render(...)` is documented as synchronous and never optimizing images. Code that wrote `Render(...).Html` into its own markup, or passed the result to `Rendered=` expecting responsive images, now gets plain `<img>` elements. Use `IBevelMarkdownRenderer.RenderAsync` for the final HTML.
- `Bevel.Markdown`: `<MarkdownContent>` now resolves `IBevelMarkdownRenderer` (registered by `AddBevelMarkdown`) instead of `IBevelMarkdown`. A custom DI setup that replaced `IBevelMarkdown` keeps working: the renderer then calls its `Render` and does not optimize images. The `BEVELMD002` message now names `IBevelMarkdownRenderer`.
- `Bevel.Markdown` (internal seam, `InternalsVisibleTo` only): `IBevelResponsiveImages` gained `RewriteMarkedHtmlAsync`, and the internal `BevelMarkdown.ReRenderAsync` and `HasOrigin` were removed.
- `Bevel.Images`: widths are now bounded. `<BevelImage Widths>`, `BevelImageRequest.Widths`, `BevelImagesOptions.Widths` and rule `Widths` reject more than 16 distinct widths or any width above 16384 px (previously accepted); options fail validation with `BEVEL130`, a request or component throws. A `data-bevel-widths` marker over those limits, or longer than 256 characters, logs `BEVEL136` and is kept as written.

### Added

- `Bevel.Markdown`: `IBevelMarkdownRenderer.RenderAsync(markdown, BevelMarkdownRenderOptions?, ct)`, a public async render that returns the final HTML `<MarkdownContent>` produces: `![]()` images as `<picture>`, the `data-bevel-image` marker pass and the asset base, with headings from the same parse. It is **scoped** (`IBevelMarkdown` is a singleton and is used by prebuild processors outside any render): preparing images records variants against one render or export scope. While a static export is running, calling it from a scope that is neither part of the export nor the request scope of a live HTTP request throws `InvalidOperationException` when an image would need optimizing, instead of recording variants nothing exports; with no export running, variants are registered for the dev server. Without `Bevel.Images`, or with `OptimizeImages = false`, it equals `Render`. `BevelMarkdownRenderOptions` has `AssetBase`, `OptimizeImages` and `ImageSizes`.
- `Bevel.Images`: `BevelImagesOptions.ProcessMarkedHtmlImages` (default `true`). `<img data-bevel-image>` tags in the final HTML rendered by `<MarkdownContent>` and `IBevelMarkdownRenderer` (raw HTML blocks and inlines, extension output) become optimized markup after the `![]()` pass. It is also off when `ProcessMarkdownImages` is `false` or `OptimizeImages="false"`; with it off the marker attributes stay in the output.
- `Bevel.Images`: a public, scoped `IBevelImages` service. `PrepareAsync(BevelImageRequest)` returns a `BevelPreparedImage` (`Src`, `Width`, `Height`, `SrcSet`, `Sizes`, `Type`, `Dark`, `Variants`, `IsOptimized`) with the same guarantees as `<BevelImage>`: variants are recorded for the export (or registered for development), a returned `SrcSet` must be emitted as given, and `BevelImageFailureMode.Warn` (default) never fails an export. `BevelImageRequest` takes `Widths`, `Quality`, `Lossless`, `Sizes`, `DarkSrc` and `OnUnresolved`. Using it in an export scope that has no export run throws `InvalidOperationException`.
- `Bevel.Images`: `BevelImageMarkers.Img(...)` builds an encoded `<img data-bevel-image ...>` marker tag for synchronous producers such as Markdig extensions.
- `Bevel.Images`: light and dark pairs. `<BevelImage DarkSrc="..." Theme="Media|Attribute">`: `Media` (default) renders one `<picture>` whose dark `<source media="(prefers-color-scheme: dark)">` elements come first (no CSS needed); `Attribute` renders two sibling `<picture data-bevel-theme="light|dark">` for your own CSS to switch, which supports a manual theme toggle. A dark image that cannot be optimized is still rendered as a plain `<img>`. A debug log notes light and dark images with different aspect ratios in `Media` mode. The library injects no CSS. Output without `DarkSrc` is unchanged.
- `Bevel.Images`: `IBevelImages.RewriteHtmlAsync(html, BevelHtmlRewriteOptions?)` and the `<BevelHtml Html Sizes Theme />` component rewrite `<img data-bevel-image>` tags (see `BevelImageMarkers.Img`) into optimized markup. Only marked tags change; all other bytes are copied as they are, and the same string is returned when there is no marker. Comments and `script`, `style`, `pre`, `code` and `textarea` content are skipped. Marker attributes: `data-bevel-dark`, `data-bevel-sizes`, `data-bevel-theme` (`media` or `attribute`), `data-bevel-widths` (comma-separated). External, `data:` and protocol-relative sources only lose the marker attributes. A malformed marker logs the new diagnostic `BEVEL136` and is kept as authored; the pass never throws for content.
- `Bevel.Images`: images that are served as they are now carry intrinsic `width` and `height` when they can be known: animated GIF, PNG and WebP, already-WebP, over-limit and rule-skipped images (read from the file header, never decoded), and SVG (numeric `width` and `height`, else `viewBox`). A malformed or unsized SVG gets none and logs nothing.
- `Bevel.Images`: opt-in AVIF output. `BevelImagesOptions.Avif` (default `false`) and `AvifQuality` (default 60), the same two on `BevelImageRule`, `BevelImageRequest` and `<BevelImage>` (`Avif`, `AvifQuality`). When on, a `<source type="image/avif">` is written before the WebP `<source>` (also before each dark source, in both `Media` and `Attribute` modes), `BevelPreparedImage` gains `AvifSrcSet` and `AvifVariants`, AVIF variants are named `{name}.{width}w.{hash8}.avif`, cached under their own keys, written by the export together with the WebP ones, and served in development as `image/avif`. Encoding uses Meziantou.Framework.Imaging's managed AV1 encoder with pinned settings (effort 4, 4:2:0, 8-bit). AVIF is about six times slower to encode than WebP; results are cached by content hash. With `Avif` off, the output, variant names and cache keys are unchanged. Not a breaking change: the new `BevelPreparedImage` members are additive.

### Changed

- Docs: a new page, [Optimize your own images](https://getbevel.dev/extensions/bevel-images/extending/), covers `IBevelImages`, marker tags, `<BevelHtml>`, light and dark pairs with CSS for a theme toggle, and the marker attributes. `BEVEL136` has a diagnostics page.
- `Bevel.Images`: `<BevelImage>` and the Markdown integration now go through `IBevelImages`. `<BevelImage>` injects `IBevelImages` instead of an internal type (matters only for custom DI test doubles). Its markup is unchanged for optimized images; a passthrough `<img>` now includes `width` and `height` when known (see above), and an author's `width` or `height` attribute still wins.
- `Bevel.Images`: an over-limit source (`BEVEL132`) now reports its intrinsic size; the warning is unchanged.

## 0.8.2 (2026-12-06)

### Fixed

- `Bevel.Images` and `Bevel.SocialCards`: on x64, encoding images could crash the process with `SIGSEGV` or an `AccessViolationException`, or hang under `dotnet run`. It happened intermittently during an export, more often with many large PNGs. The PNG decoder in `Meziantou.Framework.Imaging` 1.2.23 could write past its output buffer through AVX2 stores and corrupt the heap; arm64 was not affected. Bevel now pins `Meziantou.Framework.Imaging` 1.2.24, which fixes it (upstream [e12c965](https://github.com/meziantou/Meziantou.Framework/commit/e12c965091d985448a57140161ad61c07e1439f0)), and `Meziantou.Framework.Fonts` 1.0.16, which 1.2.24 requires. WebP output is byte-identical. The variant cache is rebuilt once, because the encoder fingerprint includes the library version.

## 0.8.1 (2026-12-05)

### Fixed

- Tests: separate DevTools failure isolation from timeout coverage so healthy panels no longer compete with deliberately blocked panels under a one-second deadline. Explicit gates replace long sleeps, and timeout tests verify that requests return while uncooperative panels remain blocked. Production behavior is unchanged.

## 0.8.0 (2026-12-04)

### Added

- `Bevel.Markdown`: `<MarkdownContent>` takes `OptimizeImages` (`bool?`, `false` turns off responsive images for that component) and `ImageSizes` (`string?`, the `sizes` for its images). They only matter when `Bevel.Images` is registered. See [Bevel.Images](https://getbevel.dev/extensions/bevel-images/setup/#markdown-images).
- `IBevelExportFileContributor` and `AddBevelExportFileContributor<T>()`: add files to the export after pages render and before it commits. Contributed files are checked for collisions with routes, assets and other contributors (`BevelExportCollisionException` names both owners and the path; `Add` takes an optional `onCollision` callback so a contributor can throw its own exception instead), recorded in `.bevel-output.json`, removed when no longer contributed and never overwrite hand edits.
- `Bevel.Images`, an optional package (preview) that turns an image into responsive WebP variants. `AddBevelImages(o => ...)` registers it, and `<BevelImage Src="..." Alt="..." />` renders a `<picture>` with a `srcset`. See [Bevel.Images](https://getbevel.dev/extensions/bevel-images/).
  - Opt-in by use: only images rendered through `<BevelImage>`, and Markdown images rendered by `<MarkdownContent>` (see below), get variants, from `wwwroot` and `AssetFolders` files. The original is always the `<img>` fallback and source files are never modified.
  - Variants: WebP only, named `{name}.{width}w.{hash8}.webp` next to the source (for example `/posts/x/hero.960w.a1b2c3d4.webp`). The hash covers the source content and the encode settings, so a name never changes meaning.
  - Honest `srcset`: it lists only variants that exist. There is no upscaling and no variant is larger than the original. SVG, animated images (GIF, PNG or WebP) and images that are already WebP are served as they are.
  - Export: variants are written through the new export file contributor, so they get the collision checks, the `.bevel-output.json` record and stale cleanup. Encoded variants are cached by content hash under `obj/bevel-images`, so an unchanged image is not encoded again.
  - Development: `dotnet run` serves the same variants.
  - Options: `Widths` (default 480, 960, 1600), `Quality` (default 80), `Lossless`, `Sizes` (default `100vw`), `MaxSourcePixels` and `Rules`. `Rules.Add("glob", r => ...)` overrides `Skip`, `Lossless`, `Quality` or `Widths` for matching images. `<BevelImage>` also takes `Widths`, `Quality`, `Lossless`, `Sizes`, `Priority` and `Class`.
  - Markdown images: with `Bevel.Markdown` registered, `![alt](url)` images rendered by `<MarkdownContent>` get the same `<picture>` and WebP `srcset`. It is on by default; turn it off with `ProcessMarkdownImages = false`. A Markdown image never fails an export: a missing local image logs `BEVEL131` as a warning and stays a plain `<img>`. This also works for the shared pattern `Md.Render(...)` passed to `<MarkdownContent Rendered="...">`, when the result came straight from the built-in service. Raw `<img>` HTML in Markdown, results you built or copied, and `Render(...).Html` written into your own markup are not processed. A variant path conflict (`BEVEL134`) is also a warning for a Markdown image, while `<BevelImage>` still fails the export.
  - New options: `ProcessMarkdownImages` (default `true`), `MarkdownSizes` (default `null`, which uses `Sizes`), and `Sizes` on a rule (also applies to `<BevelImage>`, where the component's `Sizes` still wins). An author can set one image's `sizes` with `![Alt](hero.jpg){sizes="..."}`.
  - Diagnostics `BEVEL130` to `BEVEL135`: invalid options, an unresolved source, a source over `MaxSourcePixels`, a decode or encode failure, a variant path recorded twice with different settings, and a variant path that collides with a route or asset.

## 0.7.0 (2026-12-04)

### Added

- Dev tools, Development only: a toolbar on every HTML page, a `/_bevel` page and a read-only JSON API at `/_bevel/api/v1`. See [Dev tools](https://getbevel.dev/help/dev-tools/).
  - Toolbar: a badge for each panel with a status dot and a count, expanding cards, `Esc` to close, `Alt+Shift+B` to hide and restore, left/center/right placement and light and dark themes. It never changes your layout and is added only to HTML responses.
  - Page: `/_bevel` shows every site panel with freshness chips (`LIVE`, `LAST EXPORT`, `UNKNOWN`) and anchors such as `/_bevel#panel-bevel-routes`. `/_bevel/routes?path=/x` shows one page.
  - API v1: `panels`, `panels/{id}`, `page?path=` and `site`, with `schemaVersion: 1`. Every request needs the `X-Bevel-DevTools: 1` header, so it works for agents and CI with `curl`. A browser script making a cross-origin request with this header first sends an `OPTIONS` preflight, and the API never approves it, so the script cannot read a response.
  - Panels: Build, Routes, Data, Config, Last export and Diagnostics in core; Structured data, Search index and Social cards in the packages. Write your own with `IBevelDevToolsPanel` and `AddBevelDevToolsPanel<T>()`, with `DevToolsText` and `DevToolsUrl` to sanitize values.
  - Structured data panel: on a page, the toolbar also lists the page's head tags (title, description, canonical, robots, Open Graph, Twitter and JSON-LD) with SEO checks. They are read from the page in your browser and never sent to the server or the API. The panel tells a clean page ("No issues") apart from one you have not opened yet ("Not checked yet").
  - Social cards panel: the toolbar shows the card the page actually uses (its `og:image`), including cards picked in markup with `<SocialCardMeta Route="..." />`. Click it to open it full size in a new tab. The site view shows the first 24 cards.
  - The `/_bevel` header has a *Back to site* link, or *Back to page* when you are looking at one page's panels.
  - Last export: `--bevel-build` writes `obj/bevel/last-export.json` so the dev server can show the summary of your last export.
  - Strict CSP: share your nonce through `HttpContext.Items["csp-nonce"]`, or set `DevTools.Toolbar = false` and place `<BevelDevTools Nonce="..." />`.
  - Security model: Development only, never during an export (exported files are identical), loopback peers only, a `Host` allowlist against DNS rebinding, `GET`/`HEAD` only, no CORS approval, allowlisted and sanitized fields and a strict CSP on the page. `DevTools.AllowRemote` with `AllowedHosts` opens it deliberately.
  - Options: `DevTools.Enabled`, `Toolbar`, `Path`, `AllowRemote`, `AllowedHosts` and `PanelTimeout`.
  - Diagnostics `BEVEL127` to `BEVEL129`: dev tools available, remote access allowed and a panel failed.
- Build information: `Data.Build` (and `BevelBuildInfo` from dependency injection) exposes the version, git commit, tag, branch, dirty state, commit date and author, the repository and commit URLs, the Bevel, SDK and target framework versions, the CI run (GitHub Actions, Azure DevOps, GitLab CI) and a count per dataset. See [Build information](https://getbevel.dev/content/build-info/).
  - The values are compiled into your assembly at build time from `git` and an allow-list of CI variables. There is no build time, so an unchanged git state rewrites nothing and `CoreCompile` stays skipped; a new commit, tag, branch or dirty change recompiles. `Git.CommitDate` is the timestamp.
  - Credentials are removed from repository URLs, strings are written through one escaping routine, and a missing `git` or a tool failure never fails the build. Author names are collected; there is no email.
  - `<BevelBuildInfo>false</BevelBuildInfo>` turns it off completely: no `git`, no file, no `Build` member, nothing in DI.
  - Diagnostic `BEVEL125`: a dataset named `Build` collides with `Data.Build`.
  - The sample blog and the docs site show the build in their footers.
- `Bevel.Pagefind`, an optional package (preview) that adds full-text search with [Pagefind](https://pagefind.app). `AddBevelPagefind(o => ...)` registers an export step that runs Pagefind over the exported site after a successful `--bevel-build`, writing the index to `pagefind/`. See [Bevel.Pagefind](https://getbevel.dev/extensions/bevel-pagefind/).
  - Binary: Bevel downloads the pinned, verified Pagefind 1.6.0 release (SHA-256 per platform) and caches it. The binary is not shipped in the package. `BEVEL_PAGEFIND_PATH` uses your own binary; `BEVEL_PAGEFIND_OFFLINE` forbids downloads.
  - `BEVEL_PAGEFIND_VERSION` overrides the version. `<PagefindSearch />` and its UI are written against 1.6.0, so another version may be incompatible (`BEVEL115`). Other versions need `BEVEL_PAGEFIND_SHA256`, the publisher's checksum file, or an explicit `BEVEL_PAGEFIND_ALLOW_UNVERIFIED`.
  - Development: `dotnet run` serves the last built index (possibly stale, `BEVEL116`) under the path base. Refresh it with `dotnet run -- --bevel-build --bevel-out obj/bevel/site-preview`.
  - `<PagefindSearch />`: a drop-in search component (inline or modal) with a CSP `Nonce` parameter.
  - Diagnostics `BEVEL111` to `BEVEL117`: binary unavailable, checksum mismatch, unverified version override, Pagefind failure, possible version incompatibility, stale dev index and invalid options.
  - The docs site and the sample blog use it. `eng/pagefind.sh` is removed, and `eng/pagefind.sha256` is now `eng/tools.sha256`.
- `Bevel.StructuredData`, an optional package (preview) that adds schema.org JSON-LD. `AddBevelStructuredData(o => ...)` registers it. It needs `BevelOptions.SiteUrl`. See [Bevel.StructuredData](https://getbevel.dev/extensions/bevel-structureddata/).
  - Output: `<JsonLd />` writes any value as a safe script, escaping `<`, `>` and `&`, with no API that takes raw JSON text. `<StructuredDataScope>`, `<StructuredData />` and `<StructuredDataNode />` collect nodes into one merged `@graph` per page with stable absolute `@id` values.
  - Typed nodes: `WebSite`, `Organization`, `Person`, `ProfilePage`, `Article`, `BlogPosting`, `TechArticle`, `BreadcrumbList`, `Event` with `Place` and offers, and `Product`, `Offer`, `AggregateOffer`, `Brand`, `Review`, `Rating` and `AggregateRating`. A product targets the Product snippet or a Merchant listing. `Extra` adds properties a node lacks.
  - Google guidance: rules for each type, checked on 2026-12-03, report what is required or recommended. Bevel never fills in a value for you.
  - Export validator: after `--bevel-build`, every exported page is scanned and an invalid or unsafe block fails the export.
  - Diagnostics: one summary line per export, a report under `obj/bevel`, and `IStructuredDataReport`.
  - Diagnostics `BEVEL118` to `BEVEL124`: missing `SiteUrl`, an invalid URL or option, a malformed node, a missing recommended property, a duplicate `@id`, invalid JSON-LD in an exported page and more than one Event on a page.
  - The docs site, the sample blog and the conference sample use it.

### Fixed

- A dataset whose loader returns a scalar, such as `IBevelDataLoader<int>`, `string`, `DateTimeOffset`, `Guid` or `Uri`, no longer fails to compile with `CS0117` in the generated `BevelData.g.cs`. The System.Text.Json source generator cannot take a custom type-info name for types with a built-in converter, so Bevel now reads those through `Default.GetTypeInfo(typeof(T))`. `Memory<byte>` and `ReadOnlyMemory<byte>` datasets had the same problem and are fixed too. Lists, dictionaries, nullables and enums of scalars always compiled. This also fixes the `PostCountLoader` example in the loaders docs.
- A dataset whose items contain arrays, such as `IReadOnlyList<byte[]>`, no longer fails the build with an `ArgumentNullException` during attribute discovery.

### Changed

- The prebuild's values now go in `obj/**/Bevel/bevel-prebuild-args.txt`, which is an input of `BevelPrebuild`. Changing a value such as `RootNamespace` or `DefineConstants` now reruns the prebuild.

### Security

- Bevel no longer runs its prebuild and build-info tools through `Exec`, so they never go through `/bin/sh` or `cmd.exe`. A small MSBuild task, `BevelRunTool`, shipped as `tools/netstandard2.0/Bevel.BuildTasks.dll`, starts `dotnet Bevel.Prebuild.dll` directly with an arguments file. The publish-time static export uses the same task, so no shipped target uses `Exec` any more (a test enforces it). The `dotnet` host is resolved from `DOTNET_HOST_PATH`, `DOTNET_ROOT`, absolute `PATH` entries and the standard install folders, and a missing host is reported as `BEVEL126` instead of falling back to a bare `dotnet`; build info falls back to its disabled file. Project paths and MSBuild properties that contain quotes, `;`, `$(...)`, backticks or `&` can no longer break out of the command line. BEVEL diagnostics still appear as build errors and warnings, with their codes and locations.

## 0.6.0 (2026-12-03)

### Added

- `Bevel.SocialCards`, an optional package (preview) that generates Open Graph / Twitter share images (1200x630 PNG) from Razor card components, rendered by a managed HTML/CSS engine (Meziantou.Framework.WebPlatform.Imaging), with no browser or native dependency. `AddBevelSocialCards(o => ...)` registers it; `app.MapSocialCards<TItem>(...)` and `app.MapSocialCard(...)` serve one card per item or a single card at build time through core's static-item mapping, and `SocialCardUrls` produces the matching `og:image` URLs. Name a mapping with `WithName("...")` when an item has more than one. See [Bevel.SocialCards](https://getbevel.dev/extensions/bevel-socialcards/) and the [recipes](https://getbevel.dev/extensions/bevel-socialcards/usage/#recipes).
  - Pages: `<SocialCardMeta Item="..." />` (or `Route`, `Src`, `Mapping`, `Width`, `Height`, `Alt`) writes the `og:image` and Twitter tags for a page.
  - Cards: derive from `SocialCardComponent` or `SocialCardComponent<TData>` (`SocialCardData` carries title, description, site name, tags, `Dir` and more), or use the built-in `DefaultSocialCard` layout; `SocialCardLayout` and `SocialCardLogoPosition` tune it. Customize with plain CSS (`o.Stylesheets`), fonts (`o.Fonts` and `SocialCardFont`) and `o.UseTemplate<T>()`; override `IncludeBaseStyles` to `false` for a fully custom design.
  - Seven starter styles, `SocialCardStyles.Bevel`, `Blueprint`, `Geometric`, `Mesh`, `Gradient`, `MinimalLight` and `MinimalDark`, as variables-only CSS (the image styles carry a generated background). Backgrounds and styles are original work.
  - Output is deterministic and cached on disk by content hash (`CacheEnabled`, `CachePath`); `MaxParallelism` bounds concurrent renders (default `min(4, ProcessorCount)`, about 150 MB plus about 30 MB per card in flight).
  - Default font Inter (Latin and Latin Extended subset, OFL 1.1, license shipped in the package). Non-Latin text needs a font you supply: right-to-left and shaped Arabic, Noto Sans JP and SC for CJK, and color emoji through a COLRv0 font such as Twemoji Mozilla. Glyphs the fonts lack are reported (`BEVEL104`) instead of failing silently.
  - Diagnostics `BEVEL101` to `BEVEL110`: file not found, asset not found, render failure, missing glyphs, invalid options, unreadable cache entry, unknown template, ignored stylesheet, ambiguous mapping and a disallowed card asset path.
  - Security: a card's own `Background` and `Stylesheets` (front matter, selector results) resolve inside `wwwroot` only, use a strict relative-path syntax, and fail with `BEVEL110` otherwise. Asset URLs are percent-encoded and CSS values escaped, so card data cannot name files outside `wwwroot` or inject markup into the render document. Options and mapping-builder paths still fall back to the content root. Known limitation: a stylesheet that card data selects can still reference `/_card/assets/...` in its own `url()`, which reaches those code-configured fallbacks; keep card-selectable stylesheets free of such references (see the Reference page).
  - Meziantou.Framework packages (MIT) are pinned exactly and never appear in the public API. Third-party licenses are listed in `THIRD-PARTY-NOTICES.md`, which the package also carries under `licenses/`.
- Core: `MapStaticItems<TItem>(pattern, items)` maps one static endpoint per item (used by the social card mapping and usable for any generated file). `BevelRouteTemplate` accepts catch-all tokens (`{*Path}`, `{**Path}`); a catch-all must be the whole last segment (`/cards/{*Path}`, not `/cards/{*Path}.png`), and a catch-all route gets no `/index.html` alias.
- Template `dotnet new bevel-socialcard`: an editable `SocialCard.razor`, plain CSS and a README. `--style` copies one of the starter styles (with its background for image styles) into `wwwroot/cards/` so you edit your own copy.
- Template option `dotnet new bevel-blog --social-cards` adds `Bevel.SocialCards`, a card per post and one for the home page, and the `og:image` tags.
- The sample blog generates a card for every post, and the docs site builds its own cards, including non-Latin and emoji examples with their fonts.

### Changed

- Docs: a GitHub Sponsors link in the footer and on the FAQ page, and `.github/FUNDING.yml`.
- Docs: a Bevel.SocialCards group (setup, usage, design, builder, reference), including a [browser card builder](https://getbevel.dev/extensions/bevel-socialcards/builder/) that produces the Razor template, CSS and `Program.cs`. New front matter `layout: wide` (no "On this page" rail) and `layout: tool` (full-width page for tools). Each extension owns one docs group; a test enforces it.
- Docs: a test keeps the docs and the code in American spelling.
- CI and release: the social card golden tests run on Windows, macOS and Linux, the docs UI tests (Playwright) run in CI and skip when no browser is installed, and the release workflow and template test pack and restore `Bevel.SocialCards` from the local feed.

## 0.5.0 (2026-12-02)

### Added

- More data formats. Core Bevel now reads JSON Lines (`.jsonl`, `.ndjson`), `.env` and INI (`.ini`) with no package. They are soft built-ins: a reader you register for one of these extensions replaces Bevel's silently, while `.json`, `.yaml` and `.yml` still need `replaceBuiltIn: true`. Repeated keys report the warnings `ENV001` and `INI001` (the last value wins). `.env` values are plain strings with no interpolation; do not load secrets from it, because Bevel writes loaded data into your site. See [JSON Lines, .env and INI](https://getbevel.dev/content/more-formats/).
- `Bevel.Csv`, an optional package: `AddBevelCsv(o => ...)` reads `.csv` and `.tsv` as a list of objects (CsvHelper). Options: `Delimiter` (a single ASCII character), `HasHeaderRecord`, `InferTypes`, `TrimFields` and `Extensions`. Type inference makes numbers, booleans and nulls, and keeps `007`, `+1`, `1e3` and dates as strings. Errors are `BEVEL099` and report column 1.
- `Bevel.Toml`, an optional package: `AddBevelToml()` reads `.toml` as one object (Tomlyn). Date-times become ISO-8601 strings, `nan` and `inf` are rejected, duplicate keys are errors, and a root `[[items]]` gives an object with an `items` list.
- `Bevel.Formats`, a meta-package: `AddBevelFormats(csv => ...)` calls `AddBevelCsv` and `AddBevelToml`, and mixes safely with either call.
- The Conference sample loads sponsors (CSV), the venue (TOML) and announcements (JSONL) through `AddBevelFormats()`.
- Live reload documentation: `dotnet watch --no-hot-reload` reruns the data step, restarts the app and refreshes the browser when a `Data/` file or `bevel.json` changes. Plain `dotnet watch` hot reloads code only and reports `No managed code changes to apply` for Markdown edits.
- `Properties/launchSettings.json` with a watch profile and a run profile in both templates and the docs site, so Rider and Visual Studio get live reload from the run button.

### Fixed

- The watch launch profiles in the templates and the docs site set `workingDirectory` to `$(ProjectDir)`, so `dotnet watch` no longer fails with "Could not find a MSBuild project file" when an IDE starts it from `bin/`.
- Docs code blocks fit the content column without horizontal scrolling (one parameter or property per line), enforced by a line-length test.

## 0.4.0 (2026-12-01)

### Added

- `Bevel.Markdown`, an optional package released with `Bevel` (core still does not render Markdown). `AddBevelMarkdown(o => ...)` registers `IBevelMarkdown` with Markdig advanced extensions and GitHub-style heading ids. Options: `UseDefaults`, `AllowRawHtml`, `WordsPerMinute`, `ExcerptMarker`, `ExcerptMaxLength` and `Pipeline(...)`.
  - Member processors: `ExcerptProcessor`, `WordCountProcessor`, `ReadingMinutesProcessor`, `HeadingsProcessor`, `PlainTextProcessor` and `FirstImageProcessor`.
  - Unstyled components `<MarkdownContent>` and `<TableOfContents>` that share one parse, so heading ids match, with `AssetBase` rewriting of relative image and link URLs.
  - `AllowRawHtml = false` also replaces `javascript:`, `vbscript:` and unsafe `data:` URLs in links, images and autolinks with `#`, and `FirstImage` skips such images. It is not a full HTML sanitizer: sanitize untrusted output too.
  - New codes `BEVELMD001` (not registered at build time, shown inside `BEVEL086`) and `BEVELMD002` (not registered at render time). Data files need `using Bevel.Markdown;`, because the data step does not read `_Imports.razor`. See [Bevel.Markdown](https://getbevel.dev/extensions/bevel-markdown/).
- Samples and templates: `dotnet new bevel-blog` now references `Bevel.Markdown` and ships `Data/DataStartup.cs` and `Data/SiteMarkdown.cs` (one `AddSiteMarkdown()` called from both `DataStartup` and `Program.cs`). The sample blog and Conference sample use the package too. This also fixes the sample blog's excerpts, which used a different Markdown pipeline from its pages.

### Changed

- `BEVEL074` now names the namespace and package when the missing type exists in a referenced assembly (for example "Add `using Bevel.Markdown;`"), since prebuild does not read `_Imports.razor`.
- `BEVEL074` wording and the `[Process]`/`[PostProcess]`/`[GroupBy]` docs now say processor and grouper types may be declared under `Data/` or in a referenced package, but not in other project folders.
- Diagnostics no longer get a second `Help:` link when a wrapped inner message (for example a package processor's constructor error in `BEVEL086`) already contains one.
- Docs: heading anchors now use GitHub-style ids; some deep links changed.

## 0.3.0 (2026-11-29)

The documentation moved to a site built with Bevel: https://getbevel.dev/. Building it drove the additions below.

### Added

- Processor-reported diagnostics: a processor that takes `BevelLoadContext` in its constructor (already in the build-time services; existing processor signatures are unchanged) can call `ReportWarning`, `ReportError` or `Report(BevelSeverity, code, message, file, line, column)` with its own code. They print as `path(line,col): warning CODE: message` in `dotnet build`; any error fails the build after all datasets loaded, with every diagnostic listed. Prebuild prints MSBuild-format lines from processors verbatim.
- Repo file access and input tracking: `BevelLoadContext.RepoRootPath` (nearest `.git`, else `.sln`/`.slnx`; `Bevel:RepoRoot` overrides), `@/` repo-relative paths in `ResolvePath`, `ResolveRepoPath`, and `ReadAllText` / `ReadTextAsync` / `FileExists`, which register the file as a build input so editing it (or creating a missing one) reruns the incremental data step. `RegisterInputFile` accepts `@/` paths and tracks a missing file through its directory.
- Whole-dataset post-processing: `[PostProcess<T>]` on a list dataset's item type runs an `IDatasetProcessor<TItem>` once after all items are loaded and processed (before `OrderBy`, `[Unique]` and groups), to resolve cross-references, build navigation or validate links. It can replace, filter and reorder items and report diagnostics. New codes `BEVEL096` (invalid post-processor type) and `BEVEL097` (post-processor failed, returned null, or used on a single-object dataset). `[DependsOn]` now also works on `[DataSource]` item types, so a post-processor can read other datasets with `ctx.Get<T>`.
- Post-export steps: `BevelOptions.AfterExport` (async callbacks) and `services.AddBevelExportStep<TStep>()` / `AddBevelExportStep(callback)` (`IBevelExportStep`) run after a successful export, with a `BevelExportContext` (`OutputDirectory`, `PathBase`, `SiteUrl`, `Routes`, `Result`, `Services`). A step that throws fails the export (non-zero exit with `--bevel-build`); cancellation passes through. Bevel core ships no indexer: wire a link checker yourself, or use the optional Bevel.Pagefind package for Pagefind (see Bevel.Pagefind in Unreleased). See [After the export](https://getbevel.dev/deploy/exporting/#run-steps-after-the-export).
- `BevelOptions.SiteUrl`, `ISiteLinks.AbsoluteUrl(url)`, `MapSitemap()`, `MapRobots()` and `ExcludeFromSitemap()`: a sitemap of HTML routes (path base and `SiteUrl` applied, optional `<lastmod>`) and a `robots.txt` with a `Sitemap:` line. See [Site URL, sitemap and robots](https://getbevel.dev/pages/other-files/).
- `BevelOptions.RewriteHtmlLinks` (opt-in) and `ISiteLinks.RewriteHtmlLinks(html)`: prefix root-relative `href`, `src`, `srcset`, `action` and `poster` values in rendered HTML with `PathBase`, live and on export, so Markdown HTML works under a sub-path. Never double-prefixes; ignores absolute, `//host`, `#fragment`, `mailto:` and already-prefixed values. See [Path base](https://getbevel.dev/deploy/sub-paths/).
- `BevelExportedFile.ContentType` (also in `.bevel-output.json`): non-HTML routes such as `MapStatic("/calendar.ics", ...)` export their exact bytes, with the content type recorded.
- `ISiteLinks.Route(route)`: links a single-route mapping that is not a page (`Links.Route("/calendar.ics")`), with `PathBase` and output style, and throws (listing known routes) for an unknown route or one excluded from the export. The Conference sample uses it instead of `Links.Asset`.
- Diagnostic help links: every `BEVELnnn` message (prebuild output and runtime exceptions such as `GroupException`) ends with `Help: https://getbevel.dev/reference/diagnostics/bevelnnn/`, after the MSBuild prefix so lines still parse.
- `MapSitemap(trailingSlash: true)`: lists directory-style URLs with a trailing slash (`/about/`) to match canonical URLs on hosts such as GitHub Pages. Ignored for `FlatHtml`.
- `BevelOptions.ExcludeAssets`: glob patterns (`*.map`, `js/dev-*.html`, `dev/**`, case-insensitive, matched against the output path) for files from `wwwroot`/`StaticAssetsPath` and asset folders that the export should not copy or list in `.bevel-output.json`. Live serving is unchanged. Default: empty.
- Pluggable data format readers: implement `IBevelFormatReader` (`Extensions`, `Read(BevelFormatSource)` returning a `JsonObject` or `JsonArray`) to load TOML, CSV or any text format through `[DataSource("X", "./*.toml")]` with binding, required members, `[Unique]`, `[Reference]`, processors, groups, globs, recursive folders and input tracking. Public classes in `Data/**/*.cs` register themselves; packages call `services.AddBevelFormat<TReader>()` from `IBevelDataStartup`. JSON and YAML go through the same registry (`replaceBuiltIn: true` replaces them; `.md`, `.markdown` and `.xml` are fixed). Throw `BevelFormatException(message, line, column)` for a bad file. New codes `BEVEL098` (unsupported extension, lists what Bevel can load), `BEVEL099` (format reader failed, with file and line) and `BEVEL100` (invalid or clashing registration). Bevel adds no TOML or CSV dependency. See [Teach Bevel a new format](https://getbevel.dev/content/custom-formats/).

### Fixed

- Export mode (`--bevel-build`) no longer prints the console lifetime messages ("Application started", "Application is shutting down..."): they appeared in the wrong order and added noise.
- Static files were shadowed by page routes whose last segment is a bare parameter (e.g. `MapStatic<Page>("/{Section}/{Slug}")` turned `/css/site.css` into a 404 under `dotnet run`): Unguarded Bevel endpoints now decline requests for files that exist in the web root (a matcher policy; endpoints with any access guard — authorization or a fallback policy, endpoint filters, CORS/rate-limiting/antiforgery metadata — always win over a file at the same URL; no static-file middleware is added or reordered, so app authorization on static files is unaffected) and the app's own `UseStaticFiles()` serves them; its hiding file provider no longer treats an extension-bearing file under such a route as a Bevel-owned URL.

### Changed

- The README (also the NuGet package readme) is now a short introduction that links to the documentation site. The long-form docs in `docs/*.md` moved into the site.

## 0.2.0 (2026-11-29)

### Added

- `Bevel.Templates` package with two `dotnet new` templates: `bevel` (minimal site) and `bevel-blog` (Markdown blog with paging, RSS and a sitemap). Options: `--site-title`, `--base-path` (for sub-path hosting) and, for `bevel-blog`, `--no-sample-content`. Each template pins its `Bevel` reference to the template pack's version at pack time.
- `eng/template-test.sh` installs the template pack into an isolated hive and builds and exports every template/option combination; it runs in CI and before a release.
- Future: a GitHub Pages workflow option for the templates.

## 0.1.0 (2026-11-29)

First release. Bevel is pre-1.0, so APIs may change between minor versions.

### Fixed

- Concurrent exports into sibling output directories no longer delete each other's live staging directory. Cleanup of leftover `.bevel-staging-*` directories now relies on an owner record (process id, start time) in the marker file plus an in-process registry of live directories, not on file locks, and leaves a directory alone whenever its owner is alive or cannot be determined.

### Changed

- Prebuild outputs are promoted as a consistent set: `BevelData.g.cs` is deleted before any snapshot changes and written last, so an interrupted prebuild always reruns. Snapshot resource names now carry a hash of the exact dataset name (`Bevel.Data.<Namespace>.<Dataset>.<hash>.json`) so `Posts.Tags` / `Posts_Tags` or case-only differences cannot collide (`BEVEL095` if they still would). With no datasets, stale snapshots and generated files are removed.
- Faster, leaner export (output byte-identical, `.bevel-output.json` included): pages render in parallel (`BevelOptions.ExportParallelism`, default `Math.Clamp(ProcessorCount / 2, 1, 8)`, `1` = sequential), each in its own scope; pages are hashed while written and existing files are hashed at most once; `Links.To(...)` no longer copies the registrations or runs LINQ on every call (cached per registry version; errors take the slow path so messages are unchanged). A stress site with 10,000 posts: export 27.4 s → 9 s, 1,000 posts 2.5 s → 0.74 s. **Ordering change:** all output path errors (duplicate path, containment, asset folder collisions) are now reported before any page renders, and when several pages fail, the error of the first failing route in route order is thrown. Page code and services must be thread-safe, or set `ExportParallelism = 1`. See [Export performance](https://getbevel.dev/help/performance/).
- The publish export (`BevelExportOnPublish`) runs the export child process with `DOTNET_gcServer=0` (unless `DOTNET_gcServer` is already set), about 60% less peak memory at the same speed. The published site's GC is not changed. For `dotnet run -- --bevel-build` and CI, set `DOTNET_gcServer=0` yourself.
- "No page '…' exists for …; known: …" now lists the known routes in ordinal order (it used to list the first eight of an unordered set).
- The sample caches nothing by Markdown text any more (a post page renders its body once and shares it with its table of contents) and looks up a post's archive month, category and tags through `IPostTaxonomy`, a slug-keyed index built once, instead of scanning every group per card.
- Faster, leaner data step (output byte-identical): each Markdown file is read, split and YAML-parsed once, with span-based front matter splitting and one shared YAML deserializer; snapshots are validated and written as UTF-8 bytes, one dataset at a time (staged, then moved into place only when they differ); per-type caches replace per-item reflection (`BEVEL092`, processors, references); the prebuild tool runs with `TieredPGO` off. A stress site with 10,000 posts: data step 7.7 s → 4.2 s, peak memory 1.9 GB → 1.4 GB. `BEVEL051` now matches only System.Text.Json's cycle/depth errors. The sample's `PostStats` counts words with a parse-only `CountWords` instead of rendering HTML.

### Added

- `BevelOptions.AssetFolders` (`BevelAssetFolder(Source, RequestPath, params Patterns)`): serve and export images and other files next to your content, only those matching the patterns. Served live with static-file middleware in every environment, copied on export and recorded in the manifest; collisions with pages, other assets or `wwwroot` files fail the export. The sample serves `Data/Posts/<slug>/how-it-works.svg`. See [Asset folders](https://getbevel.dev/pages/images/).
- `BevelStats` and `await app.GetBevelStatsAsync()`: datasets (kind, items, files, items removed per processor), build environment and duration, warnings, route counts and the last export. `WriteTo(TextWriter)` and `ToString()` render a table. `BevelOptions.LogStats` logs it at startup and after every export (also an explicit `ExportStaticSiteAsync()`). Each dataset has `LoadTime` and `ProcessorTime` (the table shows `Time`), and the header says when the build skipped the data step. The build records the numbers in a separate generated `BevelStats.g.cs`, so timings never affect `BevelData.g.cs`; several data assemblies are merged per assembly. See [Stats](https://getbevel.dev/help/what-bevel-processed/).
- `BEVEL094`: a `[Reference]` to the member's own dataset now fails with a specific error that recommends storing keys and looking items up at render time, instead of the generic `BEVEL011`.
- The resolved build environment (`ASPNETCORE_ENVIRONMENT`, `DOTNET_ENVIRONMENT`, `BevelEnvironment`) is now an input of `BevelPrebuild`: changing it reruns the step. MSBuild resolves it once and passes it to the tool.
- `BevelDataRegistrationAttribute.Environment` records the environment the data was built under. Exporting data built for `Development` logs a warning. See [Data built for Development](https://getbevel.dev/deploy/dev-vs-production/#data-built-for-development).
- `ProcessResult.Remove`: a record processor can remove an item. Later processors do not run for it, and it is absent from data, groups and `[Unique]`. References to it fail naming the processor. Removing in a single-object dataset is `BEVEL093`. See [Processors](https://getbevel.dev/content/processors/).
- `BEVEL092` also runs after record processors: a non-nullable reference member that is still `null` fails the build.
- Incremental data step. `BevelPrebuild` skips when its inputs are unchanged: `Data/**`, files a source read (including outside `Data/`), `appsettings*.json` and `bevel.json`. `BevelPrebuildAlwaysRun=true` runs it every build, for loaders that read a database or API. `dotnet watch` rebuilds on `Data/` content changes.
- `BevelOptions.PathBase` and `ISiteLinks.Asset(path)` for sites hosted under a sub-path. Export layout is unchanged. See [Path base](https://getbevel.dev/deploy/sub-paths/).
- `BevelEndpointRegistry.GetRoutesAsync` and `BevelRouteInfo` (path, page or not, content type, exported or not, page type, item). `GetAllRoutesAsync` is unchanged.
- `**` in data source paths (`./**/*.md`). `index.md` below the root takes its folder name as slug. `SourcePath` is relative to the wildcard root. 
- `[Unique]` (`IgnoreCase` option) on a member of any list dataset: duplicates fail with `BEVEL079`, case-only differences warn with `BEVEL089`. New errors `BEVEL090` and `BEVEL091`. See [Unique values](https://getbevel.dev/content/required-and-unique/).
- Export checks routes whose output paths differ only by case. On a case-insensitive output directory (probed on disk) the export fails before writing. On a case-sensitive one both files are written and a warning says they will collide on Windows and macOS.
- Processors: `[Process<T>(nameof(Source))]` with `IProcessor<TSource, TResult>` for one member, and `[Process<T>]` on the record with `IProcessor<TItem>` for several. They run at build time with build-time services. Diagnostics `BEVEL081` to `BEVEL088`. See [Processors](https://getbevel.dev/content/processors/).
- Grouping attributes that turn a property of a dataset item into a dataset of groups: `[GroupBy]` for text, `[GroupByDate]` for dates, `[GroupByFlag]` for `bool`, and `[GroupBy<TGrouper>]` for any type through an `IGrouper<TValue, TGroupValue>`. See [Groups](https://getbevel.dev/content/groups/).
- Diagnostics `BEVEL060` to `BEVEL078` for groups, and `BEVEL077` as a warning when text spellings with the same slug are merged.

### Fixed

- Export no longer holds every rendered page in memory. Pages are rendered into a `.bevel-staging-*` directory next to the output directory and moved into place only after the whole export succeeded; a failure or cancellation deletes the staging directory and leaves existing output untouched. Output is byte-identical. See [Atomic export](https://getbevel.dev/deploy/exporting/).
- A registration without a registry no longer re-reads (and rebuilds) every Minimal API endpoint on each lookup; the result is memoized.

- Export time grew far faster than content (1,000 posts took 10 minutes). Every `Links.To(...)` during an export re-read the endpoint data sources, and ASP.NET Core rebuilds every Minimal API endpoint on each read. Bevel now reads its endpoints once and caches them (dropped when a mapping or data source is added, and at the start of every export so conventions added later, such as on a route group, are seen), snapshots the excluded routes once per export, and the sitemap helpers (`GetRoutesAsync`, `GetAllRoutesAsync`) and the Production fallback warning no longer rebuild endpoints per call or request.
- Markdown front matter delimiters may have trailing spaces or tabs, and the closing delimiter may end the file. Before, such a file silently lost its front matter.
- `RawMarkdown` and front matter are always LF (files without front matter used to keep CRLF).
- File-name slugs (and `index.md` folder slugs, and `slug:` values) are NFC-normalized, so they match across macOS and other systems. They are not lowercased.
- Recursive data source paths log each skipped symbolic link or reparse point as a build message. Hidden entries are still skipped silently (documented).
- The prebuild step now sees your package references. The reference list was written before it existed, so it was always empty.
- SDK 11: builds work. The "no component types" failure was the SDK 11.0.100 Razor generator losing the folder from namespaces when the project is reached through a symlinked path (macOS `/var` to `/private/var`). It also happens without Bevel. Build from the real path. A `global.json` pin is no longer needed.
- Prebuild honors the project's global usings, `LangVersion`, `Nullable` and `DefineConstants` when it compiles `Data/**/*.cs`. Types from the SDK's implicit usings (`IServiceCollection`, `IConfiguration`) work in Data code without a `using` directive, and `#if` blocks match the real build. Static and alias usings are supported. A using whose namespace prebuild cannot resolve (for example one declared outside `Data/`) is skipped and logged instead of failing the build.

### Changed

- Routes made with `MapStatic(pattern, handler)` (RSS, sitemaps, JSON) are now served from the export outside Development, like pages: verified bytes, recorded `Content-Type` and status, `ETag`/`304`, live fallback with a warning. Previously the handler ran on every request. Filters, authorization, CORS and output caching still run first. `.ExcludeFromStaticExport()` routes stay live.
- Dataset snapshots are embedded as resources (`Bevel.Data.<Namespace>.<Dataset>.<hash>.json`) instead of UTF-8 string literals in `BevelData.g.cs`. The generated C# no longer grows with content, so large sites compile with much less time and memory. Snapshot files are rewritten only when their content changes, so unchanged builds still skip compilation.
- **Breaking:** missing required values are now a build error (`BEVEL092`) for all dataset formats. Before, a missing non-nullable value became `null` or `default`. Give the parameter a default value or make it nullable. Members Bevel fills, `[Reference]` and `[Process]` members are exempt.
- The built-in Markdown slug collision check is gone. `BEVEL079` now comes from `[Unique]` on the member you choose, with new message text.
- Markdown slugs: `index.md` below a wildcard root now uses the folder name. `SourcePath` of nested files includes the sub-folder.
- The sample renders Markdown with its own component, computes reading time with a processor, pages the home page with `mapFirstPageAtRoot`, links groups with `Links.To(group)` and builds its sitemap from route metadata.
- A dataset that has groups is typed as `<Dataset>Collection` on `ISiteData`, for example `PostsCollection`. It is still an `IReadOnlyList<T>` and adds one property per group: `data.Posts.Tags`.
- Group datasets are named `<Parent>.<Group>` in the data graph. A loader that needs one writes `[DependsOn("Posts.Tags")]` and `context.Get<IReadOnlyList<Group<BlogPost>>>("Posts.Tags")`.
- `[Reference]` and grouping attributes on a positional record are found on every public constructor, not only when there is no parameterless one. An attribute declared both on a property and a constructor parameter now fails the build.

### Breaking

- `IProcessor<TItem>.Process` returns `ProcessResult<TItem>` instead of `TItem`. `return post with { ... };` still compiles (implicit conversion). `IProcessor<TSource, TResult>` is unchanged.
- `DataSourceAttribute.IncludeDrafts` and the built-in `draft: true` handling are removed. `draft` is ordinary front matter now. Drop drafts with a processor (see the README).
- Bevel no longer renders Markdown. Markdown datasets bind front matter plus `Slug`, `SourcePath` and `RawMarkdown` (the body without front matter). Removed: `Html`, `Excerpt`, `WordCount`, `ReadingMinutes`, `Headings`, the `MarkdownHeading` type, and the `MarkdownPipeline` parameters on `BevelLoaders.Markdown.*` and `BevelLoadContext.ReadMarkdown*`. Render `RawMarkdown` in your own component with Markdig, or compute values with a processor. A record that still declares those members fails with `BEVEL080`.
- The Markdig dependency is removed from `Bevel`. Add `Markdig` to your project if you render Markdown.
- Attributes you put on your data types drop the `Bevel` prefix, like `[GroupBy]`: `[BevelDataSource]` is now `[DataSource]`, `[BevelReference]` is `[Reference]`, `[BevelDependsOn]` is `[DependsOn]`, `[BevelOrder]` is `[LoadOrder]`, `[BevelDataSet]` is `[DataSet]`, `[BevelModel]` is `[Model]` and `[BevelNoLayout]` is `[NoLayout]`. The `Order` property on `[DataSource]` is now `LoadOrder`. Rename them in your code.
- `BevelSlug.Slugify` spells out `#`, `+` and `&` as `sharp`, `plus` and `and`. `C#` was `c` and is now `c-sharp`. Slugs built with it can change, and so can URLs that use them. Update links or add redirects. Markdown file-name slugs are unaffected. See [Slugs](https://getbevel.dev/content/groups/#slugs).
