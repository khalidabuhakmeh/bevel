# Product

<!-- impeccable:product-schema 1 -->

## Platform

web

## Users

.NET developers evaluating Bevel (confirmed). They arrive from the repository README or the NuGet package page, usually with the sample running locally (`dotnet run`) or exported to static files, and are deciding whether Bevel fits their ASP.NET Core project. Within about a minute they should understand that pages are Razor components mapped with `MapStatic`, content comes from files in `Data/` loaded in a prebuild step, and the same app runs live or exports plain HTML.

The sample is not primarily a starter template; people may copy pieces of it, but decisions optimize for the evaluator.

## Product Purpose

"The Bevel Dispatch" is a small sample blog that exists to demonstrate the Bevel static-site library honestly and attractively. Success: an evaluator can see a realistic site, open the code behind any page, and recognize each Bevel feature doing real work.

## Positioning

Bevel adds static pages to an ordinary ASP.NET Core app instead of replacing it: Razor components as pages, build-time typed data from files, Minimal-API-style route mapping, and a one-command export to plain HTML, while dynamic endpoints keep running in the same host. The sample shows exactly that combination; a standalone static-site generator could not truthfully show a hybrid app.

## Operating Context

- Run live in Development (`dotnet run`), or export with `dotnet run -c Release -- --bevel-build`, which writes HTML into `wwwroot/` (generated output is gitignored; only `css`, `fonts` and `img` are tracked).
- Evaluators read the source side by side with the rendered site: `Program.cs`, `Pages/`, `Components/`, `Data/`.

## Capabilities and Constraints

Bevel features the sample must keep exercising for real (confirmed), never faked:

- `MapStatic<TPage>` for single pages (`/`, `/about`, `/404.html`) and one-page-per-item routes (`/posts/{Slug}`, `/tags/{Slug}`, `/categories/{Slug}`, `/archive/{Slug}`).
- `Data/` loaders: Markdown posts, `authors.json`, `site.yaml`, `navigation.xml`, and a C# loader (`BlogMetricsLoader`), surfaced through the generated `ISiteData`.
- `ISiteLinks` for every internal link, so links match exported paths.
- Non-HTML static endpoints: `/rss.xml`, `/sitemap.xml`, `/search-index.json`.
- A hybrid dynamic endpoint (`/api/search`) running beside static routes.
- Draft handling (`unpublished-draft.md` is excluded from output).

Hard constraints (confirmed):

- **Works offline:** fonts and icons are self-hosted (Inter, JetBrains Mono, Material Symbols subset); no CDNs or third-party requests.
- **No-JS friendly:** every page is fully usable without JavaScript. Scripts only enhance (post filter, theme toggle) and must degrade cleanly.

## Brand Commitments

- Follows the Bevel brand (confirmed): the source of truth is `design.sketch` at the repo root and the exported assets in `../../assets/brand/`. The gem logo is the mascot, brand mark and favicon. How the brand is applied to this site lives in `DESIGN.md`.
- Voice: plain, human, editorial. Playful in the frame (home, About, 404, masthead); post bodies stay calm and readable.

## Evidence on Hand

- Content is clearly fictional sample content (confirmed): four published posts and one draft in `Data/Posts/`, and placeholder authors in `Data/Authors/authors.json` (e.g. "Ada Sterling").
- Future work must keep it obviously sample content and must not present it as real people, quotes, testimonials, customers, usage numbers or benchmarks. Computed figures (post count, word counts, reading time) come from the data and are fine.

## Product Principles

1. Show, don't claim: every impressive thing on the page is produced by a real Bevel feature the evaluator can find in the code.
2. Honest by default: sample content stays labeled as sample; no invented stats, claims or social proof.
3. Static first, enhanced second: the exported HTML stands on its own offline and without JavaScript.
4. On brand: the site is a faithful, working expression of the Bevel brand, not a parallel style.
5. Readable code is part of the product: keep pages and data small enough that evaluators can follow them.
