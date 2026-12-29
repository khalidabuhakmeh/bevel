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

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddSiteMarkdown();

builder.Services.AddBevelImages(o =>
{
    o.Widths = [480, 800, 1200];
    o.Quality = 82;
});

builder.Services.AddBevelSocialCards(o =>
{
    o.Style = SocialCardStyles.MinimalLight;
    o.SiteName = "Bevel Motors";
    o.Stylesheets.Add("cards/card.css");
    o.Fonts.Add(new SocialCardFont("Fraunces", "wwwroot/fonts/fraunces-latin.woff2", "600"));
});

builder.Services.AddBevelPagefind(o =>
    o.Enabled = !string.Equals(builder.Configuration["Pagefind:Enabled"], "false", StringComparison.OrdinalIgnoreCase));

builder.Services.AddBevelStructuredData(o =>
{
    o.SiteName = "Bevel Motors";
    o.SiteDescription = "Classic and enthusiast cars documented as a Bevel static-site sample.";
    o.OrganizationName = "Bevel Motors (fictional)";
    o.Language = "en";
});

builder.Services.AddBevelMinify();
builder.Services.AddBevelDevToolsPanel<DealerDevToolsPanel>();
builder.Services.AddBevelEditor();

builder.AddBevel(options =>
{
    options.PathBase = Environment.GetEnvironmentVariable("BEVEL_PATH_BASE") ?? "";
    options.SiteUrl = Environment.GetEnvironmentVariable("BEVEL_SITE_URL") ?? "https://bevel-motors.example";
    options.OutputStyle = BevelOutputStyle.DirectoryIndex;
    options.LogStats = true;
});

var app = builder.Build();

var pathBase = app.Services.GetRequiredService<Microsoft.Extensions.Options.IOptions<BevelOptions>>().Value.PathBase;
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

// JSON catalog feed
app.MapStatic("/inventory.json", (ISiteData data, ISiteLinks links) =>
    BevelResults.Json(InventoryJson.Build(data, links)));

// Share cards
app.MapSocialCards<Vehicle>("/cards/vehicles/{Slug}.png", (ISiteData data) => data.Vehicles,
    v => new SocialCardData
    {
        Title = v.FullTitle,
        Description = v.Summary,
        Background = v.CardBackground,
        Tags = [DealerFormatting.Price(v.PriceDollars), DealerFormatting.Mileage(v.Mileage), v.Available ? "Available" : "Sold"]
    });
app.MapSocialCard("/cards/home.png", sp =>
{
    var s = sp.GetRequiredService<ISiteData>().Showroom;
    return new SocialCardData
    {
        Title = s.Name,
        Description = s.Tagline,
        Background = "img/vehicles/1968-volvo-p1800s.jpg",
        Tags = [s.City]
    };
});

app.MapSitemap();
app.MapRobots();

app.Run();
