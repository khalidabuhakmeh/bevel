using Bevel.Band;
using Bevel.Band.Data;
using Bevel.Band.Pages;
using Bevel.Band.Services;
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

// Generate responsive WebP variants for live photos and release artwork at export time.
builder.Services.AddBevelImages(options =>
{
    options.Widths = [480, 800, 1280];
    options.Quality = 85;
});

// Social share cards (1200x630 PNG) using the dark preset with Oswald and DM Sans.
builder.Services.AddBevelSocialCards(options =>
{
    options.Style = SocialCardStyles.MinimalDark;
    options.SiteName = "GLASS HARBOR";
    options.Stylesheets.Add("cards/card.css"); // web-root relative
    options.Fonts.Add(new SocialCardFont("Oswald", "wwwroot/fonts/oswald-latin.woff2", "700"));
    options.Fonts.Add(new SocialCardFont("DM Sans", "wwwroot/fonts/dm-sans-latin.woff2", "400"));
});

// Pagefind indexes exported release pages marked data-pagefind-body. Set Pagefind:Enabled=false to skip download.
builder.Services.AddBevelPagefind(options =>
    options.Enabled = !string.Equals(builder.Configuration["Pagefind:Enabled"], "false", StringComparison.OrdinalIgnoreCase));

// Global WebSite metadata; MusicGroup, MusicAlbum, Event, and Breadcrumb nodes are emitted per page.
builder.Services.AddBevelStructuredData(options =>
{
    options.SiteName = "GLASS HARBOR";
    options.Language = "en";
});

// Minify exported HTML and compile Styles/site.css into /css/site.css outside Development.
builder.Services.AddBevelMinify();

// Development-only DevTools panel and local inline data editor (<Editable>).
builder.Services.AddBevelDevToolsPanel<BandDevToolsPanel>();
builder.Services.AddBevelEditor();

builder.AddBevel(options =>
{
    // Support sub-path hosting (for example GitHub Pages project sites) via environment variables.
    options.PathBase = Environment.GetEnvironmentVariable("BEVEL_PATH_BASE") ?? "";
    options.SiteUrl = Environment.GetEnvironmentVariable("BEVEL_SITE_URL") ?? "https://glassharbor.example";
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
app.MapStatic<MusicPage>("/music");
app.MapStatic<ReleasePage>("/music/{Slug}", (ISiteData data) => data.Releases);
app.MapStatic<FormatPage>("/formats/{Slug}", (ISiteData data) => data.Releases.Formats);
app.MapStatic<TourPage>("/tour");
app.MapStatic<PressPage>("/press");
app.MapStatic<NotFoundPage>("/404.html");

// Data & feed routes
app.MapStatic("/tour.ics", (ISiteData data) =>
    BevelResults.Text(TourIcs.Build(data), "text/calendar; charset=utf-8"));
app.MapStatic("/discography.json", (ISiteData data, ISiteLinks links) =>
    BevelResults.Json(data.Releases.Select(release => new
    {
        release.CatalogNumber,
        release.Slug,
        release.Title,
        release.Format,
        release.Year,
        release.ReleaseDate,
        release.Label,
        release.RuntimeDisplay,
        Tracks = release.Tracks,
        Preview = links.AbsoluteUrl(links.Asset(release.AudioPreview)),
        Url = links.AbsoluteUrl(links.To(release))
    })));

app.MapRssFeed("/rss.xml", BandFeed.Build);
app.MapAtomFeed("/atom.xml", BandFeed.Build);
app.MapJsonFeed("/feed.json", BandFeed.Build);

// Social cards
app.MapSocialCards<Release>("/cards/music/{Slug}.png", (ISiteData data) => data.Releases,
    release => new SocialCardData
    {
        Title = release.Title,
        Description = release.Summary,
        Background = release.CoverImage.TrimStart('/'), // SocialCards resolves backgrounds relative to wwwroot
        Tags = [release.CatalogNumber, release.Format, release.Year.ToString()]
    });
app.MapSocialCard("/cards/home.png", services =>
{
    var band = services.GetRequiredService<ISiteData>().Band;
    return new SocialCardData
    {
        Title = band.Name,
        Description = band.Tagline,
        Background = "img/hero-live.jpg",
        Tags = [band.Origin, band.Genre]
    };
});

// SEO
app.MapSitemap();
app.MapRobots();

app.Run();
