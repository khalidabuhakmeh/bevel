using Bevel.Classifieds;
using Bevel.Classifieds.Data;
using Bevel.Classifieds.Pages;
using Bevel.Classifieds.Services;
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
    o.Quality = 84;
});

builder.Services.AddBevelPagefind(o =>
    o.Enabled = !string.Equals(builder.Configuration["Pagefind:Enabled"], "false", StringComparison.OrdinalIgnoreCase));

builder.Services.AddBevelSocialCards(o =>
{
    o.Style = SocialCardStyles.MinimalLight;
    o.SiteName = "Neighborhood Exchange";
    o.Stylesheets.Add("cards/card.css");
    o.Fonts.Add(new SocialCardFont("Archivo", "wwwroot/fonts/archivo-latin.woff2", "700"));
    o.Fonts.Add(new SocialCardFont("Figtree", "wwwroot/fonts/figtree-latin.woff2", "400"));
    o.Fonts.Add(new SocialCardFont("JetBrains Mono", "wwwroot/fonts/JetBrainsMono-Bold.woff2", "700"));
});

builder.Services.AddBevelStructuredData(o =>
{
    o.SiteName = "Neighborhood Exchange — Portland";
    o.SiteDescription = "Local bicycles, tools, hi-fi gear, and free household finds across Portland.";
    o.OrganizationName = "Neighborhood Exchange (fictional)";
    o.Language = "en";
});

builder.Services.AddBevelMinify();
builder.Services.AddBevelDevToolsPanel<ClassifiedsDevToolsPanel>();
builder.Services.AddBevelEditor();

builder.AddBevel(options =>
{
    options.PathBase = Environment.GetEnvironmentVariable("BEVEL_PATH_BASE") ?? "";
    options.SiteUrl = Environment.GetEnvironmentVariable("BEVEL_SITE_URL") ?? "https://pdx-exchange.example";
    options.OutputStyle = BevelOutputStyle.DirectoryIndex;
    options.LogStats = true;
});

var app = builder.Build();

var pathBase = app.Services.GetRequiredService<Microsoft.Extensions.Options.IOptions<BevelOptions>>().Value.PathBase;
if (pathBase.Length > 0) app.UsePathBase(pathBase);

app.UseStaticFiles();
app.MapMinifiedAssets("Styles", "/css", "**/*.css");
app.UseStatusCodePagesWithReExecute("/404.html");

app.MapStatic<HomePage>("/");
app.MapStatic<ListingPage>("/listings/{Slug}", (ISiteData data) => data.Listings);
app.MapStatic<CategoryPage>("/categories/{Slug}", (ISiteData data) => data.Categories);
app.MapStatic<NeighborhoodPage>("/neighborhoods/{Slug}", (ISiteData data) => data.Neighborhoods);
app.MapStatic<PriceBandPage>("/price/{Slug}", (ISiteData data) => data.Listings.PriceBands);
app.MapStaticPaged<AllListingsPage>("/all/page/{PageNumber}", (ISiteData data) => data.Listings, pageSize: 6);
app.MapStatic<PostGuidePage>("/post");
app.MapStatic<NotFoundPage>("/404.html");

app.MapStatic("/listings.json", (ISiteData data, ISiteLinks links) =>
    BevelResults.Json(data.Listings.Select(l => new
    {
        l.ListingId,
        l.Slug,
        l.Title,
        Category = l.Category.Name,
        Neighborhood = l.Neighborhood.Name,
        l.PriceDollars,
        l.IsFree,
        l.Condition,
        l.PostedDate,
        Url = links.AbsoluteUrl(links.To(l)),
        Image = links.AbsoluteUrl(links.Asset(l.Image))
    })));

app.MapRssFeed("/rss.xml", ClassifiedsFeed.Build);
app.MapAtomFeed("/atom.xml", ClassifiedsFeed.Build);
app.MapJsonFeed("/feed.json", ClassifiedsFeed.Build);

app.MapSocialCard("/cards/home.png", sp =>
{
    var data = sp.GetRequiredService<ISiteData>();
    return new SocialCardData
    {
        Title = data.Board.Name,
        Description = data.Board.Subtitle,
        Background = "img/listings/steel-road-bike.jpg",
        Tags = [data.Board.City, $"{data.Stats.ListingCount} listings"]
    };
});
app.MapSocialCards<Listing>("/cards/listings/{Slug}.png", (ISiteData data) => data.Listings,
    l => new SocialCardData
    {
        Title = l.Title,
        Description = l.Summary,
        Background = l.CardBackground,
        Tags = [l.PriceDisplay, l.Neighborhood.Name]
    });

app.MapSitemap();
app.MapRobots();

app.Run();
