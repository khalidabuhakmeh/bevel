using Bevel.Ecommerce;
using Bevel.Ecommerce.Data;
using Bevel.Ecommerce.Pages;
using Bevel.Ecommerce.Services;
using Bevel.Editor;
using Bevel.Images;
using Bevel.Pagefind;
using Bevel.SocialCards;
using Bevel.StructuredData;

var builder = WebApplication.CreateBuilder(args);

// Render time: <MarkdownContent> needs IBevelMarkdown. DataStartup calls the same method for build time.
builder.Services.AddSiteMarkdown();

#region images
// Images: responsive WebP variants for <BevelImage> and for ![alt](x.jpg) inside product Markdown.
builder.Services.AddBevelImages(o =>
{
    o.Widths = [480, 800, 1200, 1600];
    o.Quality = 78;
    o.Sizes = "(min-width: 60rem) 30vw, (min-width: 40rem) 45vw, 100vw";
    // Text column of a product page, used for Markdown images that do not set their own {sizes="..."}.
    o.MarkdownSizes = "(min-width: 60rem) 36rem, 100vw";
    // Per-path rule: the hero is large and always above the fold, so it gets wider variants and a higher quality.
    o.Rules.Add("**/hero*.jpg", r =>
    {
        r.Widths = [800, 1200, 1600, 2000];
        r.Quality = 82;
    });
});
#endregion images

#region social-cards
// One card per product, one per category, one for the home page. Backgrounds are the shared product photos.
builder.Services.AddBevelSocialCards(o =>
{
    o.Style = SocialCardStyles.MinimalLight;
    o.SiteName = "Bevel & Bottle";
    o.Stylesheets.Add("css/card.css"); // web-root relative, like every other card asset
    o.Fonts.Add(new SocialCardFont("Fraunces", "wwwroot/fonts/fraunces-latin.woff2", "600"));
});
#endregion social-cards

#region pagefind
// Pagefind indexes the exported product pages (data-pagefind-body). Set Pagefind:Enabled=false to skip the download.
builder.Services.AddBevelPagefind(o =>
    o.Enabled = !string.Equals(builder.Configuration["Pagefind:Enabled"], "false", StringComparison.OrdinalIgnoreCase));
#endregion pagefind

#region structured-data
// Organization + WebSite on every page; Product/Offer/Breadcrumb are added per page.
builder.Services.AddBevelStructuredData(o =>
{
    o.SiteName = "Bevel & Bottle";
    o.SiteDescription = "A fictional boutique supplement shop built as a Bevel sample.";
    o.OrganizationLogo = "/img/logo.png"; // 512px PNG (Google rejects SVG logos)
    o.OrganizationName = "Bevel & Bottle (fictional)";
    o.Language = "en";
});
#endregion structured-data

// A custom dev-tools panel (Development only).
builder.Services.AddBevelDevToolsPanel<ShopDevToolsPanel>();
builder.Services.AddBevelEditor();

#region options
builder.AddBevel(options =>
{
    // Hosted under a sub-path (GitHub Pages)? Set BEVEL_PATH_BASE=/bevel-and-bottle: every link, fetch and storage key follows.
    options.PathBase = Environment.GetEnvironmentVariable("BEVEL_PATH_BASE") ?? "";
    // Origin only. og:image, JSON-LD, the sitemap and robots.txt need absolute URLs. .example is a reserved TLD.
    options.SiteUrl = Environment.GetEnvironmentVariable("BEVEL_SITE_URL") ?? "https://bevel-and-bottle.example";
    options.OutputStyle = BevelOutputStyle.DirectoryIndex;
    options.LogStats = true;
});
#endregion options

var app = builder.Build();

// Bevel never calls UsePathBase itself: when serving live under a sub-path, do it here.
var pathBase = app.Services.GetRequiredService<Microsoft.Extensions.Options.IOptions<BevelOptions>>().Value.PathBase;
if (pathBase.Length > 0) app.UsePathBase(pathBase);

app.UseStaticFiles();
app.UseStatusCodePagesWithReExecute("/404.html");

#region routes
// Single pages
app.MapStatic<HomePage>("/");
app.MapStatic<ShopPage>("/shop");
app.MapStatic<CategoriesPage>("/categories");
app.MapStatic<CreditsPage>("/credits");
app.MapStatic<NotFoundPage>("/404.html");

// One page per item: route tokens bind to item properties (Links.To(product) builds the same URL).
app.MapStatic<CategoryPage>("/categories/{Slug}", (ISiteData data) => data.Categories);
app.MapStatic<ProductPage>("/products/{Slug}", (ISiteData data) => data.Products);

// Transactional pages: static HTML shells that the cart script fills in. Never indexed, never in the sitemap.
app.MapStatic<CartPage>("/cart").ExcludeFromSitemap();
app.MapStatic<CheckoutPage>("/checkout").ExcludeFromSitemap();
app.MapStatic<ConfirmationPage>("/checkout/confirmation").ExcludeFromSitemap();
#endregion routes

#region catalog-route
// catalog.json: the cart's only source for prices and availability, built from the same Markdown as the pages.
app.MapStatic("/catalog.json", (ISiteData data, ISiteLinks links) => BevelResults.Json(CatalogJson.Build(data, links)));
#endregion catalog-route

#region seo-routes
app.MapSitemap();
app.MapRobots(disallow: ["/cart", "/checkout"]);
#endregion seo-routes

#region cards
app.MapSocialCards<Product>("/cards/products/{Slug}.png", (ISiteData data) => data.Products,
    p => new SocialCardData
    {
        Title = p.Title,
        Description = p.Summary,
        Tags = [p.Category.Title, Money.Format(p.PriceCents)],
        Background = p.CardBackground
    });
app.MapSocialCards<Category>("/cards/categories/{Slug}.png", (ISiteData data) => data.Categories,
    c => new SocialCardData
    {
        Title = c.Title,
        Description = c.Summary,
        Background = "img/products/" + c.Image
    });
app.MapSocialCard("/cards/home.png", sp =>
{
    var site = sp.GetRequiredService<ISiteData>().Site;
    return new SocialCardData
    {
        Title = site.Title,
        Description = site.Tagline,
        Background = "img/products/hero-open-bottle.jpg"
    };
});
#endregion cards

app.Run();
