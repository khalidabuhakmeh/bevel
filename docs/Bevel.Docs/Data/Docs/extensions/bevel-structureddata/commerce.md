---
title: Commerce
description: Describe products, offers, brands, reviews and ratings with typed nodes, and learn which Google result each one targets and which policies apply.
order: 4
since: "0.7"
---

Product pages are where structured data pays off most, and where wrong data is most costly. This page shows each
product-related node and what Google expects from it.

```csharp title="A product page"
var product = new ProductNode
{
    Id = StructuredDataIds.Product(links, "/shop/widget/"),
    Name = "Widget",
    Images = ["/img/widget.jpg"],
    Brand = new BrandNode { Name = "Acme" },
    Offers =
    [
        new OfferNode
        {
            Price = 19.99m,
            PriceCurrency = "USD",
            Availability = OfferAvailability.InStock,
            ItemCondition = OfferItemCondition.New,
        },
    ],
};
```

Add that node with `<StructuredDataNode Node="product" />` on the product page, as
in [Use it](xref:extensions/bevel-structureddata/usage).

> [!IMPORTANT]
> Only mark up products, prices, and reviews that are real and visible on the page. Prices must match the page and stay
> current. Google can take a manual action against misleading markup
> ([structured data policies](https://developers.google.com/search/docs/appearance/structured-data/sd-policies)).

## Two Google results, one Product

Google uses `Product` markup for two different experiences. Pick the one that matches what you do.

<Screenshot Src="/img/bevel-structureddata/rich-results-light.png" Dark="/img/bevel-structureddata/rich-results-dark.png" Alt="Side-by-side product search preview comparing a plain HTML listing against a typed ProductNode and OfferNode result with breadcrumbs, price ($19.99 USD), In stock status, and 4.9 star rating checked at build time." Caption="Plain HTML product listing compared with typed ProductNode and OfferNode markup." />

|                       | Product snippet                                                                                         | Merchant listing                                                                                          |
|-----------------------|---------------------------------------------------------------------------------------------------------|-----------------------------------------------------------------------------------------------------------|
| For                   | Any page about one product, including reviews and roundups                                              | Pages where **you sell** the product                                                                      |
| `ProductResultTarget` | `ProductSnippet` (default)                                                                              | `MerchantListing`                                                                                         |
| Needs                 | `name` plus a `review`, `aggregateRating` or `offers`                                                   | `name`, `image` and `offers` with an `Offer`                                                              |
| Price                 | Only when an `Offer` is used: `price` required, 0 allowed                                               | `price` above 0 and `priceCurrency`                                                                       |
| `AggregateOffer`      | Allowed                                                                                                 | Not allowed                                                                                               |
| Guide                 | [Product snippet](https://developers.google.com/search/docs/appearance/structured-data/product-snippet) | [Merchant listing](https://developers.google.com/search/docs/appearance/structured-data/merchant-listing) |

The product must be the one focus of the page. Category and list pages do not qualify for the product snippet.

Bevel never decides this for you. A product that has an offer is not automatically a merchant listing, because the JSON
alone cannot show whether you sell it. You opt in:

```csharp title="Opt in to merchant listing"
var product = new ProductNode
{
    Target = ProductResultTarget.MerchantListing,
    Name = "Widget",
    Images = ["/img/widget.jpg"],
    Offers =
    [
        new OfferNode { Price = 19.99m, PriceCurrency = "USD" },
    ],
};
```

For `MerchantListing`, Bevel runs the stricter checks when the page renders. In an export, an error there fails the
page. The export validator always applies the product snippet rules, because it only sees the written JSON.

## Offers

`OfferNode` writes `price` as a JSON number with a `.` decimal point and no currency symbol. `PriceCurrency` is an ISO
4217 code of three uppercase letters. Anything else fails with [[BEVEL120]], and the property is left out.

| Property                    | Values                                                                                                                                                           |
|-----------------------------|------------------------------------------------------------------------------------------------------------------------------------------------------------------|
| `Price`                     | `decimal`. `0` means free.                                                                                                                                       |
| `PriceCurrency`             | `"USD"`, `"EUR"`, and so on.                                                                                                                                      |
| `Availability`              | `OfferAvailability`: `BackOrder`, `Discontinued`, `InStock`, `InStoreOnly`, `LimitedAvailability`, `OnlineOnly`, `OutOfStock`, `PreOrder`, `PreSale`, `SoldOut`. |
| `ItemCondition`             | `OfferItemCondition`: `New`, `Refurbished`, `Used`.                                                                                                              |
| `PriceValidUntil`           | A date. An expired date can suppress the result.                                                                                                                 |
| `ValidFrom`, `ValidThrough` | A date or date-time. Give a time zone.                                                                                                                           |
| `Url`, `Seller`             | A page URL, and an Organization or Person.                                                                                                                       |

The enums are written as canonical `https://schema.org/...` URLs
([ItemAvailability](https://schema.org/ItemAvailability), [OfferItemCondition](https://schema.org/OfferItemCondition)),
so an invalid value cannot compile.

### AggregateOffer

Use `AggregateOfferNode` for a price range across sellers. It needs `LowPrice` and `PriceCurrency`, and Google
recommends `HighPrice` and `OfferCount`. It is for the product snippet only, and not for variants.

```csharp title="A price range"
var product = new ProductNode
{
    Name = "Widget",
    AggregateOffer = new AggregateOfferNode
    {
        LowPrice = 9.99m,
        HighPrice = 24.99m,
        PriceCurrency = "USD",
        OfferCount = 6,
    },
};
```

### Event ticket offers

Put `OfferNode`s in `EventNode.Offers`. Google only warns when they are incomplete. Set `Price` and `PriceCurrency` (0
is free), and give a `Url` that leads to a public page where tickets can be bought. For availability, Google's event
guide limits the values to `InStock`, `SoldOut` and `PreOrder`. When tickets are not on sale yet, leave availability out
and set `ValidFrom` ([Event guide](https://developers.google.com/search/docs/appearance/structured-data/event)).

## Brand and identifiers

`BrandNode` takes a `Name`. On a `ProductNode`, `Sku`, `Mpn`, `Gtin`, `Category`, `Color`, `Size`, `Material` and
`Pattern` are plain values. A `Gtin` must be digits only with a length of 8, 12, 13 or 14. Bevel writes it as `gtin8`,
`gtin12`, `gtin13` or `gtin14`. An invalid one fails with [[BEVEL120]] and is left out. For a merchant listing, Bevel
warns with [[BEVEL121]] when a `Sku` contains whitespace,
following [Google's merchant listing guide](https://developers.google.com/search/docs/appearance/structured-data/merchant-listing).

## Reviews and ratings

```csharp title="Ratings and a review"
var product = new ProductNode
{
    Name = "Widget",
    AggregateRating = new AggregateRatingNode
    {
        RatingValue = 4.6m,
        ReviewCount = 128,
    },
    Reviews =
    [
        new ReviewNode
        {
            Author = new PersonNode { Name = "Sam" },
            ReviewRating = new RatingNode { RatingValue = 5 },
            DatePublished = new DateOnly(2026, 11, 2),
        },
    ],
};
```

- A `Review` needs an `Author` (name under 100 characters) and a `ReviewRating` with a value. An `AggregateRating` needs
  `RatingValue` and a `RatingCount` or `ReviewCount`. A review or rating that stands alone in the graph also needs
  `ItemReviewed` with a name. Nested in a Product, it takes the parent's name.
- `BestRating` and `WorstRating` default to 5 and 1. State them if your scale is different.

> [!WARNING]
> Reviews must be genuine and visible on the page. Reviews of your own business or organization, on your own site, do
> not get stars
> ([review snippet guide](https://developers.google.com/search/docs/appearance/structured-data/review-snippet)). Never
> write ratings you did not collect.

## Shipping, returns and variants: use Extra

The first version does not have typed nodes for shipping, return policies, variants, member pricing or certifications.
Add them through `Extra`. The data is merged last, as plain JSON.

```csharp title="Return policy through Extra"
var offer = new OfferNode
{
    Price = 19.99m,
    PriceCurrency = "USD",
    Extra = new Dictionary<string, object?>
    {
        ["hasMerchantReturnPolicy"] = new Dictionary<string,
            object?>
        {
            ["@type"] = "MerchantReturnPolicy",
            ["applicableCountry"] = "US",
            ["returnPolicyCategory"] = "https://schema.org/" +
                "MerchantReturnFiniteReturnWindow",
            ["merchantReturnDays"] = 30,
        },
    },
};
```

```csharp title="Shipping through Extra"
var offer = new OfferNode
{
    Price = 19.99m,
    PriceCurrency = "USD",
    Extra = new Dictionary<string, object?>
    {
        ["shippingDetails"] = new Dictionary<string, object?>
        {
            ["@type"] = "OfferShippingDetails",
            ["shippingRate"] = new Dictionary<string, object?>
            {
                ["@type"] = "MonetaryAmount",
                ["value"] = 4.99,
                ["currency"] = "USD",
            },
            ["shippingDestination"] = new Dictionary<string,
                object?>
            {
                ["@type"] = "DefinedRegion",
                ["addressCountry"] = "US",
            },
        },
    },
};
```

These examples show the shape. Check each property against Google's guides before you
ship: [return policy](https://developers.google.com/search/docs/appearance/structured-data/return-policy), [shipping policy](https://developers.google.com/search/docs/appearance/structured-data/shipping-policy), [product variants](https://developers.google.com/search/docs/appearance/structured-data/product-variants).
Missing shipping or return details in a merchant listing are not errors, but Google recommends them.

## Recent Google changes

Google often changes its commerce and event guidance. These dated changes are worth knowing. See the
full [Search Central updates](https://developers.google.com/search/updates).

- 2026-07-07: `Product.category` and sale-date clarifications.
- 2026-05-20: `hasAdultConsideration` added.
- 2025-11-19: `hasShippingService` on Organization.
- 2025-07-11: changes to the scope of return policies.
- 2025-06-05: events must be physical and publicly bookable.

## Keep a feed too

Markup on a page is one way to give Google product data. A Merchant Center feed is another, and Google suggests using
them together
([share your product data](https://developers.google.com/search/docs/specialty/ecommerce/share-your-product-data-with-google), [Merchant Center product data specification](https://support.google.com/merchants/answer/7052112)).
Bevel does not write a feed.

## Rules to keep in mind

- Prices and availability must match the page and stay current.
- Do not mark up content the reader cannot see.
- Merchant listings are for products you sell.
- Fake or self-serving reviews can lead to a manual action, which removes rich-result eligibility.
- Google changes its commerce guidance often. Bevel pins the date it last checked.
  See [Check it](xref:extensions/bevel-structureddata/validation#pinned-google-guidance).

## Further reading

- [Product snippet](https://developers.google.com/search/docs/appearance/structured-data/product-snippet), Google
- [Merchant listing](https://developers.google.com/search/docs/appearance/structured-data/merchant-listing), Google
- [Review snippet](https://developers.google.com/search/docs/appearance/structured-data/review-snippet), Google
- [Return policy](https://developers.google.com/search/docs/appearance/structured-data/return-policy)
  and [shipping policy](https://developers.google.com/search/docs/appearance/structured-data/shipping-policy), Google
- [Product variants](https://developers.google.com/search/docs/appearance/structured-data/product-variants), Google
- [Merchant Center product data specification](https://support.google.com/merchants/answer/7052112)
- [schema.org/Offer](https://schema.org/Offer), [schema.org/Product](https://schema.org/Product)

## Related

- <xref:extensions/bevel-structureddata/usage>
- <xref:extensions/bevel-structureddata/validation>
