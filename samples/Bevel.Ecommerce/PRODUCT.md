# Product

<!-- impeccable:product-schema 1 -->

## Platform

web

## Users

.NET developers evaluating Bevel for a small storefront (confirmed). They open the sample from the repository or the documentation, run it with `dotnet run` or look at the exported static HTML, and want to know: can Bevel carry a catalog, search, share cards, structured data and a cart without a backend? Within a minute they should see that every product is a Markdown file and everything else is derived from it.

A second audience is anyone who only looks at the rendered site. They should read it as a calm, believable boutique and still understand, at every step, that it is a fictional demo.

## Product Purpose

"Bevel & Bottle" is a fictional boutique supplement shop that exists to demonstrate Bevel honestly. Success: a reader can find any Bevel feature at work (datasets, references, groups, processors, typed links, images, social cards, structured data, Pagefind, extra data formats, export) and trace it to a short piece of code.

## Positioning

A Bevel site is an ordinary ASP.NET Core app that exports static HTML. The sample shows the commerce-shaped version of that: content in Markdown, a generated `catalog.json` as the one source of prices, a vanilla JavaScript cart for the browser, and no server at runtime.

## Operating Context

- Live: `ASPNETCORE_ENVIRONMENT=Development dotnet run`. Static: `dotnet run -c Release -- --bevel-build` writes into `wwwroot/` (generated output is git-ignored; `css`, `fonts`, `img`, `js` are tracked).
- The cart and checkout must work in the exported HTML, under a sub-path (`BEVEL_PATH_BASE=/bevel-and-bottle`), without a server.

## Capabilities and Constraints

Hard constraints (confirmed):

- **Fictional, everywhere.** A demo strip on every page, a disclaimer in the footer, "demo" in the checkout. Nothing is for sale. No payment, no accounts, no addresses, no personal data, no real integrations.
- **No health claims.** Copy is about the object and the shelf. No ratings, reviews, testimonials or efficacy language.
- **Products live in Markdown.** Names, prices, images, descriptions, categories and availability come only from front matter and bodies. `catalog.json`, JSON-LD, cards and the cart are derived.
- **Money is integer cents.** Dollars appear only as formatted text.
- **The browser stores SKU and quantity only**, under a key that includes the site's PathBase. Everything read back is validated.
- **Works offline and without JavaScript for browsing.** Fonts are self-hosted. The cart needs JavaScript and says so.
- **Photos are Supliful's, from Unsplash**, stored locally with per-image credits. No runtime hotlinking.

## Brand Commitments

- Shares the Bevel palette (ink, paper, citrine) and the 45-degree cut, used far more quietly than in the Bevel blog sample. The shop's own voice is a boutique: spacious, editorial, plain-spoken.
- Voice: short, concrete, a little dry. It describes the photograph and the shelf, never the body.

## Evidence on Hand

- Six invented products, three categories, one sold-out product, one demo shipping policy, twelve credited photographs.
- Future work must keep it obviously fictional and must not add invented customers, quotes, reviews, stock numbers or benchmarks.

## Product Principles

1. Show, don't claim: each Bevel feature on the page is produced by real code in this project.
2. Honest by default: it says "demo" before anyone has to ask.
3. One source of truth: Markdown first, derived everywhere else.
4. Calm over clever: the photograph leads and the interface stays out of the way.
5. States are part of the design: empty, sold out, failed, blocked and corrupt are designed, not afterthoughts.
