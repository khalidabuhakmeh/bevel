using Bevel.Charity;
using Bevel.Charity.Data;
using Bevel.Charity.Pages;
using Bevel.Charity.Services;
using Bevel.Editor;
using Bevel.Images;
using Bevel.Minify;
using Bevel.SocialCards;
using Bevel.StructuredData;
using Microsoft.Extensions.Options;

var builder = WebApplication.CreateBuilder(args);

// Render time: <MarkdownContent> needs IBevelMarkdown. DataStartup calls the same helper for build time.
builder.Services.AddSiteMarkdown();

// Generate responsive WebP variants for field photography at export time.
builder.Services.AddBevelImages(options =>
{
    options.Widths = [480, 800, 1280];
    options.Quality = 84;
});

// Social share cards (1200x630 PNG) using the MinimalLight preset with Newsreader and Work Sans.
builder.Services.AddBevelSocialCards(options =>
{
    options.Style = SocialCardStyles.MinimalLight;
    options.SiteName = "Cascadia Watershed Trust";
    options.Stylesheets.Add("cards/card.css"); // web-root relative
    options.Fonts.Add(new SocialCardFont("Newsreader", "wwwroot/fonts/newsreader-latin.woff2", "600"));
    options.Fonts.Add(new SocialCardFont("Work Sans", "wwwroot/fonts/work-sans-latin.woff2", "400"));
});

// Global Organization + WebSite metadata; Event nodes are emitted for volunteer work parties.
builder.Services.AddBevelStructuredData(options =>
{
    options.SiteName = "Cascadia Watershed Trust";
    options.SiteDescription = "Cold water, shaded banks, and open salmon runs across the Pacific Northwest.";
    options.OrganizationName = "Cascadia Watershed Trust (fictional)";
    options.Language = "en";
});

// Minify exported HTML and compile Styles/site.css into /css/site.css outside Development.
builder.Services.AddBevelMinify();

// Development-only DevTools panel and local inline data editor (<Editable>).
builder.Services.AddBevelDevToolsPanel<CharityDevToolsPanel>();
builder.Services.AddBevelEditor();

builder.AddBevel(options =>
{
    // Support sub-path hosting (for example GitHub Pages project sites) via environment variables.
    options.PathBase = Environment.GetEnvironmentVariable("BEVEL_PATH_BASE") ?? "";
    options.SiteUrl = Environment.GetEnvironmentVariable("BEVEL_SITE_URL") ?? "https://cascadia-trust.example";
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
app.MapStatic<ProgramPage>("/programs/{Slug}", (ISiteData data) => data.Programs);
app.MapStatic<ReportsPage>("/reports");
app.MapStatic<VolunteerPage>("/volunteer");
app.MapStatic<NotFoundPage>("/404.html");

// Data & feed routes
app.MapStatic("/workparties.ics", (ISiteData data) =>
    BevelResults.Text(WorkPartiesIcs.Build(data), "text/calendar; charset=utf-8"));
app.MapStatic("/financials.json", (ISiteData data) => BevelResults.Json(data.Financials));
app.MapStatic("/annual-report.csv", (ISiteData data) =>
    BevelResults.Text(CharityCsv.BuildAnnualReport(data), "text/csv; charset=utf-8"));

app.MapRssFeed("/rss.xml", CharityFeed.Build);
app.MapAtomFeed("/atom.xml", CharityFeed.Build);
app.MapJsonFeed("/feed.json", CharityFeed.Build);

// Social cards
app.MapSocialCard("/cards/home.png", services =>
{
    var data = services.GetRequiredService<ISiteData>();
    return new SocialCardData
    {
        Title = data.Org.Name,
        Description = data.Org.Mission,
        Background = "img/hero-river.jpg",
        Tags = [$"{data.Totals.LatestProgramPercent}% to field work", $"EIN {data.Org.Ein}"]
    };
});
app.MapSocialCards<RestorationProgram>("/cards/programs/{Slug}.png", (ISiteData data) => data.Programs,
    program => new SocialCardData
    {
        Title = program.Title,
        Description = program.Summary,
        Background = program.CardBackground,
        Tags = [program.Region, $"{program.AcresTarget} acres"]
    });

// SEO
app.MapSitemap();
app.MapRobots();

app.Run();
