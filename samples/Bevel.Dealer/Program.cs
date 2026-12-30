using Bevel.Dealer;
using Bevel.Dealer.Data;
using Bevel.Dealer.Pages;
using Bevel.Dealer.Services;
using Bevel.Editor;
using Bevel.Images;
using Bevel.Minify;
using Bevel.Pagefind;
using Bevel.SocialCards;
using Bevel.StructuredData;
using Microsoft.Extensions.Options;

var builder = WebApplication.CreateBuilder(args);

// Render time: <MarkdownContent> needs IBevelMarkdown. DataStartup calls the same helper for build time.
builder.Services.AddSiteMarkdown();

// Generate responsive WebP variants for vehicle photos at export time.
builder.Services.AddBevelImages(options =>
{
    options.Widths = [480, 800, 1200];
    options.Quality = 82;
});

// Social share cards (1200x630 PNG) using the MinimalLight preset with Fraunces display type.
builder.Services.AddBevelSocialCards(options =>
{
    options.Style = SocialCardStyles.MinimalLight;
    options.SiteName = "Bevel Motors";
    options.Stylesheets.Add("cards/card.css"); // web-root relative
    options.Fonts.Add(new SocialCardFont("Fraunces", "wwwroot/fonts/fraunces-latin.woff2", "600"));
});

// Pagefind indexes exported vehicle pages marked data-pagefind-body. Set Pagefind:Enabled=false to skip download.
builder.Services.AddBevelPagefind(options =>
    options.Enabled = !string.Equals(builder.Configuration["Pagefind:Enabled"], "false", StringComparison.OrdinalIgnoreCase));

// Global Organization + WebSite metadata; Product/Offer and Breadcrumb nodes are emitted per vehicle page.
builder.Services.AddBevelStructuredData(options =>
{
    options.SiteName = "Bevel Motors";
    options.SiteDescription = "Classic and enthusiast cars documented as a Bevel static-site sample.";
    options.OrganizationName = "Bevel Motors (fictional)";
    options.Language = "en";
});

// Minify exported HTML and compile Styles/site.css into /css/site.css outside Development.
builder.Services.AddBevelMinify();

// Development-only DevTools panel and local inline data editor (<Editable>).
builder.Services.AddBevelDevToolsPanel<DealerDevToolsPanel>();
builder.Services.AddBevelEditor();

builder.AddBevel(options =>
{
    // Support sub-path hosting (for example GitHub Pages project sites) via environment variables.
    options.PathBase = Environment.GetEnvironmentVariable("BEVEL_PATH_BASE") ?? "";
    options.SiteUrl = Environment.GetEnvironmentVariable("BEVEL_SITE_URL") ?? "https://bevel-motors.example";
    options.OutputStyle = BevelOutputStyle.DirectoryIndex;
    options.LogStats = true;
});

var app = builder.Build();

// Bevel never calls UsePathBase itself, so apply it when serving live under a sub-path.
var pathBase = app.Services.GetRequiredService<IOptions<BevelOptions>>().Value.PathBase;
if (pathBase.Length > 0) app.UsePathBase(pathBase);

app.UseStaticFiles();
app.MapMinifiedAssets("Styles", "/css", "**/*.css");
app.UseStatusCodePagesWithReExecute("/404.html");

// Pages
app.MapStatic<HomePage>("/");
app.MapStatic<InventoryPage>("/inventory");
app.MapStatic<VehiclePage>("/vehicles/{Slug}", (ISiteData data) => data.Vehicles);
app.MapStatic<MakePage>("/makes/{Slug}", (ISiteData data) => data.Makes);
app.MapStatic<BodyStylePage>("/styles/{Slug}", (ISiteData data) => data.Vehicles.BodyStyles);
app.MapStatic<EraPage>("/eras/{Slug}", (ISiteData data) => data.Vehicles.Eras);
app.MapStatic<PriceBandPage>("/price/{Slug}", (ISiteData data) => data.Vehicles.PriceBands);
app.MapStatic<ShowroomPage>("/showroom");
app.MapStatic<NotFoundPage>("/404.html");

// Data & feed routes
app.MapStatic("/inventory.json", (ISiteData data, ISiteLinks links) =>
    BevelResults.Json(InventoryJson.Build(data, links)));

// Social cards
app.MapSocialCards<Vehicle>("/cards/vehicles/{Slug}.png", (ISiteData data) => data.Vehicles,
    vehicle => new SocialCardData
    {
        Title = vehicle.FullTitle,
        Description = vehicle.Summary,
        Background = vehicle.CardBackground,
        Tags = [DealerFormatting.Price(vehicle.PriceDollars), DealerFormatting.Mileage(vehicle.Mileage), vehicle.Available ? "Available" : "Sold"]
    });
app.MapSocialCard("/cards/home.png", services =>
{
    var showroom = services.GetRequiredService<ISiteData>().Showroom;
    return new SocialCardData
    {
        Title = showroom.Name,
        Description = showroom.Tagline,
        Background = "img/vehicles/1968-volvo-p1800s.jpg",
        Tags = [showroom.City]
    };
});

// SEO
app.MapSitemap();
app.MapRobots();

app.Run();
