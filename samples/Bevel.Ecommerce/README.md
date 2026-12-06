# Bevel & Bottle

A fictional boutique supplement shop, built as a Bevel sample. Six invented products in three categories, a demo cart, a pretend checkout, search, share cards and structured data. **Nothing is for sale. No payment is taken, no personal data is collected, and nothing is ever shipped.**

It targets the current repository source (the upcoming 0.8.0 release) through project references, like the other samples. It is not a published package or template.

## Docs

The walkthrough for this sample is the [Ecommerce recipe](https://khalidabuhakmeh.github.io/bevel/recipes/ecommerce/). `TUTORIAL.md` lists the code regions it quotes.

## Run it

```sh
# Live in Development at http://localhost:5187 (toolbar and /_bevel dashboard):
dotnet run --launch-profile "Ecommerce (run)"

# Static export into wwwroot/ (git-ignored output), including optimized images, cards and the Pagefind index:
dotnet run -c Release -- --bevel-build

# Export for a sub-path (GitHub Pages project site) and set the absolute origin:
BEVEL_PATH_BASE=/bevel-and-bottle BEVEL_SITE_URL=https://example.github.io dotnet run -c Release -- --bevel-build

# Skip the Pagefind binary download (offline, CI without network):
Pagefind__Enabled=false dotnet run -c Release -- --bevel-build
```

In your IDE, choose **Ecommerce (run)** or **Ecommerce (watch)**. Both profiles enable Development; port 5187 avoids macOS AirPlay's use of port 5000. The dev toolbar sits at the bottom of the browser viewport. If an IDE configuration still reports Production, remove any `DOTNET_ENVIRONMENT=Production` override.

Restart the app after changing `wwwroot/css/card.css` to regenerate cached social cards.

`BEVEL_SITE_URL` defaults to `https://bevel-and-bottle.example` (`.example` is a reserved name; nothing lives there).

## What is where

| Path | What |
| --- | --- |
| `Data/Products/*.md` | **The only source** of product names, prices (`priceCents`), photos, alt text, descriptions, category (`categoryId`) and availability (`available`). |
| `Data/Categories/*.md` | Categories. There is no limit; the sample ships three. |
| `Data/Shipping/shipping.toml` | Demo shipping policy (TOML, `Bevel.Formats`). Feeds the cart estimate. |
| `Data/Credits/photos.csv` | Photo credits (CSV, `Bevel.Formats`). Feeds `/credits`. |
| `Data/Site/site.yaml` | Site title, tagline, disclaimer. |
| `Pages/`, `Components/` | Razor pages and components. |
| `Services/` | `CatalogJson`, `Money`, `CartRules`, a custom dev-tools panel. |
| `wwwroot/js/cart.js` | The whole cart and checkout, vanilla JS. |
| `wwwroot/img/products/` | Photos shared by `<BevelImage>`, Markdown images and social card backgrounds. |

## Routes

`/`, `/shop`, `/categories`, `/categories/{slug}`, `/products/{slug}`, `/cart`, `/checkout`, `/checkout/confirmation`, `/credits`, `/404.html`, `/catalog.json`, `/sitemap.xml`, `/robots.txt`, `/cards/home.png`, `/cards/products/{slug}.png`, `/cards/categories/{slug}.png`. Cart, checkout and confirmation are `noindex`, left out of the sitemap and disallowed in `robots.txt`.

## Which Bevel features it uses

| Feature | Where |
| --- | --- |
| Datasets, `[DataSource]`, `OrderBy` | `Product`, `Category`, `SiteConfig`, `ShippingPolicy`, `PhotoCredit` |
| `[Reference]` | `Product.Category` (front matter `categoryId`, key `Slug`) |
| `[Unique]` | `Slug` and `Sku` on products |
| Groups | `[GroupByFlag("Availability")]` on `Product.Available`; the shop page renders `Data.Products.Availability` |
| Processors | `ValidateProduct` (fails the build on bad price, SKU, alt text, missing photo), `ExcerptProcessor` |
| Typed links | `Links.To(product)`, `Links.To(category)`, `Links.To<CartPage>()`, `Links.Route("/catalog.json")` |
| Build info | `Data.Build` in the footer |
| Dev tools | Built-in panels plus `ShopDevToolsPanel` (`shop.catalog`) at `/_bevel` in Development |
| Export | `--bevel-build`, `OutputStyle = DirectoryIndex`, `PathBase`, `MapSitemap`, `MapRobots`, `ExcludeFromSitemap` |
| Markdown | Product and category bodies through `IBevelMarkdownRenderer.RenderAsync` and `<MarkdownContent>` |
| Images | `<BevelImage>` with `Widths` and `Sizes`, a `**/hero*.jpg` rule, `MarkdownSizes`, and `![alt](x.jpg){sizes="..."}` in product bodies |
| Social cards | `MapSocialCards<Product>`, `MapSocialCards<Category>`, `MapSocialCard("/cards/home.png")`, with the product photo as `Background` and a card stylesheet |
| Structured data | Organization and WebSite (options); `ProductNode` with `OfferNode`, and `BreadcrumbNode` on pages; a generic `<JsonLd>` `ItemList` on category pages |
| Pagefind | `<PagefindSearch Mode="Modal">`, `data-pagefind-body` on product pages only, `data-pagefind-filter` and `data-pagefind-meta` |
| Formats | CSV credits and TOML shipping policy through `AddBevelFormats()`. Products stay in Markdown. |

## How the cart behaves

- Storage key: `bevel-bottle:{PathBase or /}:cart:v1`, holding only `[{"sku":"BB-ROSE-60","qty":2}]`. Two copies of the sample on one origin, or two samples, never share a cart. The pending confirmation is in `sessionStorage` under `...:order:v1`.
- Prices, titles, availability and URLs come from `catalog.json`, which is built from the same Markdown. Money is integer cents; dollars are formatted text (`Intl.NumberFormat` groups the whole dollars, the cents are padded as text).
- Limits: quantity 1 to 10, at most 20 lines (both are published in `catalog.json`).
- Everything read from storage is validated: bad JSON, wrong shapes, unsafe SKUs, non-integer or huge quantities, duplicates, unknown and sold-out products. Bad entries are removed and the cart says so.
- Storage blocked (private mode): the cart works in memory for that page, and says it cannot follow you to checkout.
- Catalog fetch fails or is malformed: the cart explains it and offers "Try again"; adding to the cart is refused with a message.
- Rendering uses DOM APIs and `textContent` only; no `innerHTML`.
- Checkout asks for no card, name, email or address. One checkbox confirms "this is a demo". The button runs a 1.4 second simulation, re-fetches the catalog, and only then writes the order reference (`DEMO-XXXXXX`) and clears the cart. The confirmation page shows only when that reference exists in this tab's `sessionStorage`.
- Add `?fail` to `/checkout` to preview the failed-simulation state.

## Hooks for tests

`[data-add-to-cart][data-sku]`, `[data-add-status]`, `[data-cart-count]`, `[data-cart-link]`, `#cart-live`, `[data-cart-root]`, `[data-cart-line="SKU"]`, `[data-qty-input="SKU"]`, `[data-clear-cart]`, `[data-checkout-root]`, `#ack`, `[data-place-order]`, `[data-checkout-status]`, `[data-confirmation-root]`, `[data-order-ref]`. `<body>` carries `data-shop-catalog`, `data-shop-cart`, `data-shop-checkout`, `data-shop-confirmation` and `data-shop-home`, all built with `ISiteLinks` so they include the PathBase.

## Photography

Every photograph is by [Supliful - Supplements On Demand](https://unsplash.com/@supliful) on Unsplash, used under the [Unsplash License](https://unsplash.com/license), downloaded once at 2000 px on the long edge, converted to sRGB and re-saved without metadata. See `Data/Credits/photos.csv` and the `/credits` page. The packaging in the photos is blank, and the product names are invented.

> Re-saving without metadata matters: `Bevel.Images` reports `BEVEL133` and serves a JPEG as-is when it cannot store its resolution tag in WebP.

## Known limits

- `Offer.priceValidUntil` is not set (the export reports a `BEVEL121` recommendation) because a fixed date would go stale.
- Pagefind needs its binary (downloaded on first export). In Development there is no index until you export once; the search trigger shows a short message instead.
- The category `ItemList` is written with the generic `<JsonLd>` component (the typed nodes have no `ItemList`).
- Bevel never calls `UsePathBase` itself; `Program.cs` does when `BEVEL_PATH_BASE` is set.
