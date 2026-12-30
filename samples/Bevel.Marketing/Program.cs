using Bevel.Editor;
using Bevel.Images;
using Bevel.Marketing;
using Bevel.Marketing.Components;
using Bevel.Marketing.Data;
using Bevel.Marketing.Pages;
using Bevel.Marketing.Services;
using Bevel.Minify;
using Bevel.SocialCards;
using Bevel.StructuredData;
using Microsoft.Extensions.Options;

var builder = WebApplication.CreateBuilder(args);

// Render time: <MarkdownContent> needs IBevelMarkdown. DataStartup calls the same helper for build time.
builder.Services.AddSiteMarkdown();

// Generate responsive WebP variants for product photos at export time.
builder.Services.AddBevelImages(options =>
{
    options.Widths = [480, 800, 1280];
    options.Quality = 85;
});

// Custom SocialCardComponent template with self-hosted Bricolage Grotesque, IBM Plex Sans, and JetBrains Mono.
builder.Services.AddBevelSocialCards(options =>
{
    options.SiteName = "Plumb";
    options.UseTemplate<MarketingSocialCard>();
    options.Stylesheets.Add("cards/card.css"); // web-root relative
    options.Fonts.Add(new SocialCardFont("Bricolage Grotesque", "wwwroot/fonts/bricolage-grotesque-latin.woff2", "700"));
    options.Fonts.Add(new SocialCardFont("IBM Plex Sans", "wwwroot/fonts/ibm-plex-sans-latin.woff2", "400"));
    options.Fonts.Add(new SocialCardFont("JetBrains Mono", "wwwroot/fonts/JetBrainsMono-Bold.woff2", "700"));
});

// Global Organization + WebSite metadata; Product/Offer nodes are emitted on the home page.
builder.Services.AddBevelStructuredData(options =>
{
    options.SiteName = "Plumb";
    options.SiteDescription = "Predictable deploys for small engineering teams.";
    options.OrganizationName = "Plumb (fictional)";
    options.Language = "en";
});

// Minify exported HTML and compile Styles/site.css into /css/site.css outside Development.
builder.Services.AddBevelMinify();

// Development-only DevTools panel and local inline data editor (<Editable>).
builder.Services.AddBevelDevToolsPanel<MarketingDevToolsPanel>();
builder.Services.AddBevelEditor();

builder.AddBevel(options =>
{
    // Support sub-path hosting (for example GitHub Pages project sites) via environment variables.
    options.PathBase = Environment.GetEnvironmentVariable("BEVEL_PATH_BASE") ?? "";
    options.SiteUrl = Environment.GetEnvironmentVariable("BEVEL_SITE_URL") ?? "https://plumb.example";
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
app.MapStatic<ChangelogPage>("/changelog/{Slug}", (ISiteData data) => data.Changelog);
app.MapStatic<NotFoundPage>("/404.html");

// Data & feed routes
app.MapStatic("/pricing.json", (ISiteData data) => BevelResults.Json(data.Plans));

app.MapRssFeed("/rss.xml", MarketingFeed.Build);
app.MapAtomFeed("/atom.xml", MarketingFeed.Build);
app.MapJsonFeed("/feed.json", MarketingFeed.Build);

// Social cards
app.MapSocialCard("/cards/home.png", services =>
{
    var data = services.GetRequiredService<ISiteData>();
    return new SocialCardData
    {
        Title = data.Product.Headline,
        Description = data.Product.Subhead,
        Tags = [$"v{data.Product.CurrentVersion}", $"{data.Metrics.FastestColdBuildMs} ms cold", "Single-file config"]
    };
});
app.MapSocialCards<ChangelogEntry>("/cards/changelog/{Slug}.png", (ISiteData data) => data.Changelog,
    entry => new SocialCardData
    {
        Title = entry.FullTitle,
        Description = entry.Summary,
        Date = new DateTimeOffset(entry.ReleaseDate.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc)),
        Tags = [entry.Area, entry.Version]
    });

// SEO
app.MapSitemap();
app.MapRobots();

app.Run();
