using Bevel.Editor;
using Bevel.Images;
using Bevel.Minify;
using Bevel.Portfolio;
using Bevel.Portfolio.Data;
using Bevel.Portfolio.Pages;
using Bevel.Portfolio.Services;
using Bevel.SocialCards;
using Bevel.StructuredData;
using Microsoft.Extensions.Options;

var builder = WebApplication.CreateBuilder(args);

// Render time: <MarkdownContent> needs IBevelMarkdown. DataStartup calls the same helper for build time.
builder.Services.AddSiteMarkdown();

// Generate responsive WebP variants for artwork photographs at export time.
builder.Services.AddBevelImages(options =>
{
    options.Widths = [480, 800, 1200];
    options.Quality = 84;
});

// Social share cards (1200x630 PNG) using the MinimalLight preset with studio fonts.
builder.Services.AddBevelSocialCards(options =>
{
    options.Style = SocialCardStyles.MinimalLight;
    options.SiteName = "Sora Takahashi";
    options.Stylesheets.Add("cards/card.css"); // web-root relative
    options.Fonts.Add(new SocialCardFont("Cormorant Garamond", "wwwroot/fonts/cormorant-garamond-latin.woff2", "600"));
    options.Fonts.Add(new SocialCardFont("Plus Jakarta Sans", "wwwroot/fonts/plus-jakarta-sans-latin.woff2", "400"));
});

// Global WebSite metadata; Person, VisualArtwork, and Breadcrumb nodes are emitted per page.
builder.Services.AddBevelStructuredData(options =>
{
    options.SiteName = "Sora Takahashi — Ceramic Studio";
    options.Language = "en";
});

// Minify exported HTML and compile Styles/site.css into /css/site.css outside Development.
builder.Services.AddBevelMinify();

// Development-only DevTools panel and local inline data editor (<Editable>).
builder.Services.AddBevelDevToolsPanel<PortfolioDevToolsPanel>();
builder.Services.AddBevelEditor();

builder.AddBevel(options =>
{
    // Support sub-path hosting (for example GitHub Pages project sites) via environment variables.
    options.PathBase = Environment.GetEnvironmentVariable("BEVEL_PATH_BASE") ?? "";
    options.SiteUrl = Environment.GetEnvironmentVariable("BEVEL_SITE_URL") ?? "https://sora-takahashi.example";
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
app.MapStatic<WorksPage>("/works");
app.MapStatic<WorkPage>("/works/{Slug}", (ISiteData data) => data.Works);
app.MapStatic<SeriesPage>("/series/{Slug}", (ISiteData data) => data.Series);
app.MapStatic<MediumPage>("/mediums/{Slug}", (ISiteData data) => data.Works.Mediums);
app.MapStatic<PeriodPage>("/periods/{Slug}", (ISiteData data) => data.Works.Periods);
app.MapStatic<ExhibitionsPage>("/exhibitions");
app.MapStatic<NotFoundPage>("/404.html");

// Data & feed routes
app.MapStatic("/catalog.json", (ISiteData data, ISiteLinks links) =>
    BevelResults.Json(data.Works.Select(artwork => new
    {
        artwork.CatalogNumber,
        artwork.Slug,
        artwork.Title,
        artwork.Year,
        Series = artwork.Series.Title,
        artwork.Medium,
        artwork.Dimensions,
        artwork.Edition,
        artwork.Available,
        Price = artwork.PriceDisplay,
        Image = links.AbsoluteUrl(links.Asset(artwork.Image)),
        Url = links.AbsoluteUrl(links.To(artwork))
    })));

// Social cards
app.MapSocialCards<Artwork>("/cards/works/{Slug}.png", (ISiteData data) => data.Works,
    artwork => new SocialCardData
    {
        Title = artwork.Title,
        Description = artwork.Summary,
        Background = artwork.Image.TrimStart('/'), // SocialCards resolves backgrounds relative to wwwroot
        Tags = [artwork.Year.ToString(), artwork.Medium, artwork.Available ? artwork.PriceDisplay : "Collected"]
    });
app.MapSocialCard("/cards/home.png", services =>
{
    var artist = services.GetRequiredService<ISiteData>().Artist;
    return new SocialCardData
    {
        Title = artist.Name,
        Description = artist.Headline,
        Background = "img/works/cobalt-celadon-bottle.jpg",
        Tags = [artist.Location]
    };
});

// SEO
app.MapSitemap();
app.MapRobots();

app.Run();
