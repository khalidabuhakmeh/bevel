using Bevel.Announcement;
using Bevel.Announcement.Data;
using Bevel.Announcement.Pages;
using Bevel.Announcement.Services;
using Bevel.Editor;
using Bevel.Images;
using Bevel.Minify;
using Bevel.SocialCards;
using Bevel.StructuredData;
using Microsoft.Extensions.Options;

var builder = WebApplication.CreateBuilder(args);

// Render time: <MarkdownContent> needs IBevelMarkdown. DataStartup calls the same helper for build time.
builder.Services.AddSiteMarkdown();

// Generate responsive WebP variants for venue and story photos at export time.
builder.Services.AddBevelImages(options =>
{
    options.Widths = [480, 800, 1280];
    options.Quality = 84;
});

// Social share cards (1200x630 PNG) using the MinimalLight preset with serif display typography.
builder.Services.AddBevelSocialCards(options =>
{
    options.Style = SocialCardStyles.MinimalLight;
    options.SiteName = "Clara & Mateo";
    options.Stylesheets.Add("cards/card.css"); // web-root relative
    options.Fonts.Add(new SocialCardFont("Playfair Display", "wwwroot/fonts/playfair-display-latin.woff2", "600"));
    options.Fonts.Add(new SocialCardFont("Source Sans 3", "wwwroot/fonts/source-sans-3-latin.woff2", "400"));
});

// Global WebSite metadata; Event, Place, and Article nodes are emitted per page.
builder.Services.AddBevelStructuredData(options =>
{
    options.SiteName = "Clara & Mateo — October 17, 2026";
    options.Language = "en";
});

// Minify exported HTML and compile Styles/site.css into /css/site.css outside Development.
builder.Services.AddBevelMinify();

// Development-only DevTools panel and local inline data editor (<Editable>).
builder.Services.AddBevelDevToolsPanel<WeddingDevToolsPanel>();
builder.Services.AddBevelEditor();

builder.AddBevel(options =>
{
    // Support sub-path hosting (for example GitHub Pages project sites) via environment variables.
    options.PathBase = Environment.GetEnvironmentVariable("BEVEL_PATH_BASE") ?? "";
    options.SiteUrl = Environment.GetEnvironmentVariable("BEVEL_SITE_URL") ?? "https://clara-and-mateo.example";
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
app.MapStatic<StoryPage>("/story/{Slug}", (ISiteData data) => data.Stories);
app.MapStatic<TravelPage>("/travel");
app.MapStatic<RegistryPage>("/registry");
app.MapStatic<NotFoundPage>("/404.html");

// Data & calendar routes
app.MapStatic("/wedding.ics", (ISiteData data) =>
    BevelResults.Text(WeddingIcs.Build(data), "text/calendar; charset=utf-8"));
app.MapStatic("/schedule.json", (ISiteData data) =>
    BevelResults.Json(data.Schedule));

// Social cards
app.MapSocialCards<StoryChapter>("/cards/story/{Slug}.png", (ISiteData data) => data.Stories,
    story => new SocialCardData
    {
        Title = story.Title,
        Description = story.Summary,
        Background = story.Photo.TrimStart('/'), // SocialCards resolves backgrounds relative to wwwroot
        Tags = ["Clara & Mateo", "Sonoma 2026"]
    });
app.MapSocialCard("/cards/home.png", services =>
{
    var wedding = services.GetRequiredService<ISiteData>().Wedding;
    return new SocialCardData
    {
        Title = wedding.CoupleShort,
        Description = $"{wedding.DateDisplay} · {wedding.CityState}",
        Background = "img/photos/conservatory-hero.jpg",
        Tags = [wedding.VenueName]
    };
});

// SEO
app.MapSitemap();
app.MapRobots();

app.Run();
