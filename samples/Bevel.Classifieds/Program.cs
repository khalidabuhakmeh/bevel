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

// Render time: <MarkdownContent> needs IBevelMarkdown. DataStartup calls the same helper for build time.
builder.Services.AddSiteMarkdown();

// Generate responsive WebP variants for listing photos at export time.
builder.Services.AddBevelImages(options =>
{
    options.Widths = [480, 800, 1200];
    options.Quality = 84;
});

// Pagefind indexes exported listing pages marked data-pagefind-body.
builder.Services.AddBevelPagefind();

// Social share cards (1200x630 PNG) using the MinimalLight preset with board fonts.
builder.Services.AddBevelSocialCards((options, sp) =>
{
    options.Style = SocialCardStyles.MinimalLight;
    options.SiteName = sp.GetRequiredService<ISiteData>().Board.Name;
    options.Stylesheets.Add("cards/card.css"); // web-root relative
    options.Fonts.Add(new SocialCardFont("Archivo", "wwwroot/fonts/archivo-latin.woff2", "700"));
    options.Fonts.Add(new SocialCardFont("Figtree", "wwwroot/fonts/figtree-latin.woff2", "400"));
    options.Fonts.Add(new SocialCardFont("JetBrains Mono", "wwwroot/fonts/JetBrainsMono-Bold.woff2", "700"));
});

// Global Organization + WebSite metadata; CollectionPage and Product/Offer nodes are emitted per page.
builder.Services.AddBevelStructuredData((options, sp) =>
{
    var board = sp.GetRequiredService<ISiteData>().Board;
    options.SiteName = $"{board.Name} — {board.City}";
    options.SiteDescription = board.Subtitle;
    options.OrganizationName = $"{board.Name} (fictional)";
    options.Language = "en";
});

// Minify exported HTML and compile Styles/site.css into /css/site.css outside Development.
builder.Services.AddBevelMinify();

// Development-only DevTools panel and local inline data editor (<Editable>).
builder.Services.AddBevelDevToolsPanel<ClassifiedsDevToolsPanel>();
builder.Services.AddBevelEditor();

builder.AddBevel(options =>
{
    options.SiteUrl = Environment.GetEnvironmentVariable("BEVEL_SITE_URL") ?? "https://pdx-exchange.example";
    options.OutputStyle = BevelOutputStyle.DirectoryIndex;
    options.LogStats = true;
});

var app = builder.Build();

app.UseStaticFiles();
app.MapMinifiedAssets("Styles", "/css", "**/*.css");
app.UseStatusCodePagesWithReExecute("/404.html");

// Pages
app.MapStatic<HomePage>("/");
app.MapStatic<ListingPage>("/listings/{Slug}", (ISiteData data) => data.Listings);
app.MapStatic<CategoryPage>("/categories/{Slug}", (ISiteData data) => data.Categories);
app.MapStatic<NeighborhoodPage>("/neighborhoods/{Slug}", (ISiteData data) => data.Neighborhoods);
app.MapStatic<PriceBandPage>("/price/{Slug}", (ISiteData data) => data.Listings.PriceBands);
app.MapStaticPaged<AllListingsPage>("/all/page/{PageNumber}", (ISiteData data) => data.Listings, pageSize: 6);
app.MapStatic<PostGuidePage>("/post");
app.MapStatic<NotFoundPage>("/404.html");

// Data & feed routes
app.MapStatic("/listings.json", (ISiteData data, ISiteLinks links) =>
    BevelResults.Json(data.Listings.Select(listing => new
    {
        listing.ListingId,
        listing.Slug,
        listing.Title,
        Category = listing.Category.Name,
        Neighborhood = listing.Neighborhood.Name,
        listing.PriceDollars,
        listing.IsFree,
        listing.Condition,
        listing.PostedDate,
        Url = links.AbsoluteUrl(links.To(listing)),
        Image = links.AbsoluteUrl(links.Asset(listing.Image))
    })));

app.MapRssFeed("/rss.xml", ClassifiedsFeed.Build);
app.MapAtomFeed("/atom.xml", ClassifiedsFeed.Build);
app.MapJsonFeed("/feed.json", ClassifiedsFeed.Build);

// Social cards
app.MapSocialCard("/cards/home.png", services =>
{
    var data = services.GetRequiredService<ISiteData>();
    return new SocialCardData
    {
        Title = data.Board.Name,
        Description = data.Board.Subtitle,
        Background = "img/listings/steel-road-bike.jpg",
        Tags = [data.Board.City, $"{data.Stats.ListingCount} listings"]
    };
});
app.MapSocialCards<Listing>("/cards/listings/{Slug}.png", (ISiteData data) => data.Listings,
    listing => new SocialCardData
    {
        Title = listing.Title,
        Description = listing.Summary,
        Background = listing.CardBackground,
        Tags = [listing.PriceDisplay, listing.Neighborhood.Name]
    });

// SEO
app.MapSitemap();
app.MapRobots();

app.Run();
