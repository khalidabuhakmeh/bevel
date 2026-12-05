# Bevel & Bottle: tutorial map

Regions are fenced with `#region name` (C#) or `@* #region name *@` (Razor) so documentation can include them by name.

| Step | Regions | Files |
| --- | --- | --- |
| 1. A product is a Markdown file | `product-record`, `validate-product` | `Data/Products/Product.cs`, `Data/Products/ProductProcessors.cs`, `Data/Products/*.md` |
| 2. Categories and references | `category-record` | `Data/Categories/Category.cs`, `Data/Categories/*.md` |
| 3. Images that are optimized everywhere | `images` | `Program.cs`, `Components/ProductCard.razor`, product bodies (`![alt](x.jpg){sizes="..."}`) |
| 4. catalog.json, the cart's source | `catalog-build`, `catalog-route` | `Services/CatalogJson.cs`, `Program.cs` |
| 5. Social cards from the photo | `social-cards`, `cards` | `Program.cs`, `wwwroot/css/card.css` |
| 6. Structured data | `structured-data`, `structured-data-product` | `Program.cs`, `Pages/ProductPage.razor`, `Pages/CategoryPage.razor` |
| 7. Pagefind search | `pagefind` | `Program.cs`, `Components/MainLayout.razor`, `Pages/ProductPage.razor` |
| 8. CSV and TOML next to Markdown | `formats`, `shipping-record`, `credit-record` | `Data/DataStartup.cs`, `Data/Shipping/*`, `Data/Credits/*` |
| 9. A custom dev-tools panel | `dev-panel` | `Services/ShopDevToolsPanel.cs` |
| 10. Routes, sitemap, robots, PathBase | `routes`, `seo-routes`, `options` | `Program.cs` |
| 11. The cart and the pretend checkout | | `wwwroot/js/cart.js`, `Pages/CartPage.razor`, `Pages/CheckoutPage.razor`, `Pages/ConfirmationPage.razor` |

## Try it

```sh
ASPNETCORE_ENVIRONMENT=Development dotnet run
dotnet run -c Release -- --bevel-build
BEVEL_PATH_BASE=/bevel-and-bottle dotnet run -c Release -- --bevel-build
```

To use these pieces in your own site, reference `Bevel`, `Bevel.Markdown`, `Bevel.Formats`, `Bevel.Images`, `Bevel.SocialCards`, `Bevel.StructuredData` and `Bevel.Pagefind` as packages at version 0.8.0, once 0.8.0 is published. Until then, build from this repository.

## Add a product

1. Put the photo in `wwwroot/img/products/` as a JPEG of about 2000 px on the long edge, without metadata (see the README).
2. Add a row to `Data/Credits/photos.csv`.
3. Add `Data/Products/your-product.md` with `sku`, `title`, `summary`, `priceCents`, `categoryId`, `available`, `image`, `imageAlt`, `size`, `order`.
4. Run the export. The product page, card, search entry, JSON-LD, `catalog.json` row and sitemap entry all appear. A bad price, an unknown category, a duplicate SKU or a missing photo fails the build.
