---
title: Build a product catalog
description: Build a static storefront with Markdown products, a demo cart, search and Product schema by following samples/Bevel.Ecommerce, then pick a real checkout.
order: 3
since: "0.8"
---

Run the sample first to see what the recipe builds: a small shop with products in Markdown, a cart, and search. The
sections after that explain how each part works.

```bash title="Terminal"
dotnet run --project samples/Bevel.Ecommerce
```

<Screenshot Src="/img/samples/ecommerce-home-light.png" Dark="/img/samples/ecommerce-home-dark.png" Alt="The Bevel & Bottle home page. A header sits above a Quiet supplements hero with a photo of a supplement bottle, then a From the shelf grid of four products." Caption="The home page of the sample shop." />

This page walks through [
`samples/Bevel.Ecommerce`](https://github.com/khalidabuhakmeh/bevel/tree/main/samples/Bevel.Ecommerce), a fictional shop
called Bevel & Bottle. It has six products in three categories. Each product is one Markdown file. That file drives the
shop page, the product page, the search index, the social card, the structured data and `catalog.json`.

> [!WARNING]
> The cart and checkout are a demo. Nothing takes a payment, creates an order, collects personal data or ships anything.
> The cart lives in the visitor's browser and stores only a SKU and a quantity.
> See [Pick a real checkout](#pick-a-real-checkout) when you are ready to sell.

> [!NOTE]
> The sample targets the current source and the upcoming 0.8.0 release through project references. It is not a published
> package or template. The repository has
> a [README](https://github.com/khalidabuhakmeh/bevel/blob/main/samples/Bevel.Ecommerce/README.md) and
> a [tutorial map](https://github.com/khalidabuhakmeh/bevel/blob/main/samples/Bevel.Ecommerce/TUTORIAL.md) that lists
> every region used below.

## What the sample builds

| Page                                           | What it shows                                          |
|------------------------------------------------|--------------------------------------------------------|
| `/`                                            | Featured products and categories.                      |
| `/shop`                                        | Every product, split by availability.                  |
| `/categories` and `/categories/{slug}`         | The category index and one page for each category.     |
| `/products/{slug}`                             | Photo, price, Markdown copy and an add-to-cart button. |
| `/cart`, `/checkout`, `/checkout/confirmation` | The demo cart and a simulated checkout.                |
| `/credits`                                     | Photo credits, read from a CSV file.                   |

<Screenshot Src="/img/samples/ecommerce-product-light.png" Dark="/img/samples/ecommerce-product-dark.png" Alt="The Amber Reserve Softgels product page. Breadcrumbs sit above a photo of the jar, the title, a price of $42.00, an In stock label, an Add to cart button and shipping notes." Caption="A product page, rendered from one Markdown file." />

It also exports `catalog.json`, `sitemap.xml`, `robots.txt`, a Pagefind index and a social card for the home page, each
product and each category.

## A product is a Markdown file

Add a product by creating a file. The front matter holds the facts and the body holds the copy.

<<< @/samples/Bevel.Ecommerce/Data/Products/Product.cs#product-record title="Data/Products/Product.cs"

- `Slug` comes from the file name. `Sku` and `Slug` must be unique.
- `categoryId: softgels` in the front matter becomes the full `Category`.
- `Available` is a flag group, so `data.Products.Availability` gives you the in-stock and sold-out lists.
- Prices are integer cents, so no code does money math on floating-point numbers.

<<< @/samples/Bevel.Ecommerce/Data/Products/amber-reserve-softgels.md title="Data/Products/amber-reserve-softgels.md"

A processor checks each product while the data loads. A bad price, a duplicate SKU, missing alt text or a missing photo
fails the build.

<<< @/samples/Bevel.Ecommerce/Data/Products/ProductProcessors.cs#validate-product title=
"Data/Products/ProductProcessors.cs"

Categories are Markdown files too:

<<< @/samples/Bevel.Ecommerce/Data/Categories/Category.cs#category-record title="Data/Categories/Category.cs"

## Images, in one place

Images sit inside the Markdown body, such as `![alt](x.jpg){sizes="..."}`, so the author controls them from one file.
`Bevel.Images` turns each into responsive WebP variants, and the same photo is the product card image and the social
card background. See <xref:extensions/bevel-images>.

<<< @/samples/Bevel.Ecommerce/Program.cs#images title="Program.cs"

The credits page credits each photo's photographer.

## `catalog.json` feeds the cart

The cart script needs prices and availability. It reads them from `catalog.json`, which is built from the same Markdown
as the pages, so a price is written once.

<<< @/samples/Bevel.Ecommerce/Services/CatalogJson.cs#catalog-build title="Services/CatalogJson.cs"

<<< @/samples/Bevel.Ecommerce/Program.cs#catalog-route title="Program.cs"

## Routes

<<< @/samples/Bevel.Ecommerce/Program.cs#routes title="Program.cs"

The cart, checkout, and confirmation pages are static shells that the cart script fills in. They are left out of the
sitemap and disallowed in `robots.txt`:

<<< @/samples/Bevel.Ecommerce/Program.cs#seo-routes title="Program.cs"

`Links.To(product)` builds the same URL, so links follow the path base. See <xref:deploy/sub-paths>
and <xref:recipes/tags-and-archives>.

<<< @/samples/Bevel.Ecommerce/Program.cs#options title="Program.cs"

## Social cards

Each product, each category and the home page get a card. The product photo is the background.
See <xref:extensions/bevel-socialcards>.

<<< @/samples/Bevel.Ecommerce/Program.cs#social-cards title="Program.cs"

<<< @/samples/Bevel.Ecommerce/Program.cs#cards title="Program.cs"

## Structured data

Organization and WebSite JSON-LD come from the options. Each product page adds a `Product` with an `Offer`, plus a
breadcrumb. See <xref:extensions/bevel-structureddata/usage>.

<<< @/samples/Bevel.Ecommerce/Program.cs#structured-data title="Program.cs"

<<< @/samples/Bevel.Ecommerce/Pages/ProductPage.razor#structured-data-product title="Pages/ProductPage.razor"

> [!NOTE]
> The export reports six `BEVEL121` recommendations because `Offer.priceValidUntil` is not set. A fixed date would go
> stale in a sample, so this is intentional.

## Search

Pagefind indexes the exported product pages. See <xref:extensions/bevel-pagefind> and <xref:recipes/search-index>.

<<< @/samples/Bevel.Ecommerce/Program.cs#pagefind title="Program.cs"

## CSV and TOML beside Markdown

Photo credits are CSV and the demo shipping policy is TOML. Products stay in Markdown.
See <xref:extensions/bevel-formats>.

<<< @/samples/Bevel.Ecommerce/Data/DataStartup.cs#formats title="Data/DataStartup.cs"

<<< @/samples/Bevel.Ecommerce/Data/Shipping/ShippingPolicy.cs#shipping-record title="Data/Shipping/ShippingPolicy.cs"

<<< @/samples/Bevel.Ecommerce/Data/Credits/PhotoCredit.cs#credit-record title="Data/Credits/PhotoCredit.cs"

## A custom dev tools panel

In Development, the sample adds a `shop.catalog` panel to the dev tools. See <xref:recipes/write-a-dev-tools-panel>.

<<< @/samples/Bevel.Ecommerce/Services/ShopDevToolsPanel.cs#dev-panel title="Services/ShopDevToolsPanel.cs"

## The demo cart

The page HTML is static. `wwwroot/js/cart.js` keeps the cart in `localStorage` under `bevel-bottle:{pathbase}:cart:v1`,
holding only each product's SKU and quantity. Prices, names and availability come from `catalog.json`, and the script
validates everything it reads back. Checkout asks for no card, name, email or address. You tick a "this is a demo" box,
the script simulates an order for about a second, and the confirmation page shows a `DEMO-` reference.

A static page cannot check a price or a stock level on its own. For a real shop, use one of the options below.

## Run, edit and export

Run the sample, edit a product file and Bevel reloads the Markdown, the same way it does for this site.

```bash title="Terminal"
dotnet run --project samples/Bevel.Ecommerce
```

Export with a Release build, so build-time code runs as `Production`:

```bash title="Terminal"
dotnet run -c Release --project samples/Bevel.Ecommerce \
    -- --bevel-build
```

Deploy the exported folder to any static host. See <xref:reference/cli-and-environment> for output folders.

## Pick a real checkout

The sample deliberately has no payment code. When you sell something real, choose the smallest option that fits, and
read the provider's current documentation before you build. Bevel does not include or require any of them.

| You want                                             | Look at                                                                                     |
|------------------------------------------------------|---------------------------------------------------------------------------------------------|
| A hosted cart and checkout on a static site          | [Snipcart](https://docs.snipcart.com/v3/setup/products)                                     |
| A "buy now" button for a fixed product, not a basket | [Stripe Payment Links and the Buy Button](https://docs.stripe.com/payment-links/buy-button) |
| Your own cart with a hosted payment page             | [Stripe Checkout](https://docs.stripe.com/checkout/quickstart)                              |

**Hosted cart (Snipcart).** You describe each product with HTML attributes on your buy button, and the provider runs the
cart and checkout. Its server fetches your published page to check the price, so the price on the page must match what
you charge. Your Markdown product file can fill those attributes at build time. See the
provider's [security notes](https://docs.snipcart.com/v3/security).

**Buy now (Stripe Payment Links and Buy Button).** You create a link or a button for a product in the provider's
dashboard and place it on a page. It sells a predefined item. It does not model a basket. The provider's Buy Button is a
web component that you load with its `buy-button.js` script.

**Custom cart (Stripe Checkout).** You keep your own cart, such as this sample's SKU and quantity list. At checkout,
your page posts those SKUs to an endpoint you host. The provider documents .NET for that server side, and a serverless
function works too. The endpoint must:

- Treat the browser as untrusted. Look up each SKU and its price on the server; never accept a price from the page.
- Create the hosted checkout session and return only its redirect address.
- Keep secret keys in server configuration, never in a static page or in source control.
- Fulfill orders from webhooks, and verify each webhook's signature before you act on it.

A static Bevel export can host the pages and a separate endpoint can host the session code. The Markdown product files
can stay your source for names and descriptions, but make the server the authority for prices, for example by generating
its price list from the same data at build time.

> [!NOTE]
> **Why it works this way.** A product catalog changes slowly and is read often, so Bevel renders it at build time. Only
> the cart needs the browser, so only the cart uses a script. Money and trust belong on a server or with a payment
> provider, so the sample stops short of both.

## Related

- <xref:recipes/blog>
- <xref:recipes/tags-and-archives>
- <xref:recipes/search-index>
- <xref:extensions/bevel-structureddata/usage>
