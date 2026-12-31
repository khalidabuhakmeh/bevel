using Bevel.Charity;
using Bevel.Charity.Data;
using Bevel.Charity.Pages;
using Bevel.Charity.Services;
using Bevel.Editor;
using Bevel.Images;
using Bevel.Minify;
using Bevel.SocialCards;
using Bevel.StructuredData;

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
builder.Services.AddBevelSocialCards((options, sp) =>
{
    options.Style = SocialCardStyles.MinimalLight;
    options.SiteName = sp.GetRequiredService<ISiteData>().Org.Name;
    options.Stylesheets.Add("cards/card.css"); // web-root relative
    options.Fonts.Add(new SocialCardFont("Newsreader", "wwwroot/fonts/newsreader-latin.woff2", "600"));
    options.Fonts.Add(new SocialCardFont("Work Sans", "wwwroot/fonts/work-sans-latin.woff2", "400"));
});

// Global Organization + WebSite metadata; Event nodes are emitted for volunteer work parties.
builder.Services.AddBevelStructuredData((options, sp) =>
{
    var org = sp.GetRequiredService<ISiteData>().Org;
    options.SiteName = org.Name;
    options.SiteDescription = org.Mission;
    options.OrganizationName = $"{org.Name} (fictional)";
    options.Language = "en";
});

// Minify exported HTML and compile Styles/site.css into /css/site.css outside Development.
builder.Services.AddBevelMinify();

// Development-only DevTools panel and local inline data editor (<Editable>).
builder.Services.AddBevelDevToolsPanel<CharityDevToolsPanel>();
builder.Services.AddBevelEditor();

builder.AddBevel(options =>
{
    options.SiteUrl = Environment.GetEnvironmentVariable("BEVEL_SITE_URL") ?? "https://cascadia-trust.example";
    options.OutputStyle = BevelOutputStyle.DirectoryIndex;
    options.LogStats = true;
});

var app = builder.Build();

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
app.MapStatic("/workparties.ics", () =>
    BevelResults.Razor<WorkPartiesIcs>(null, "text/calendar; charset=utf-8"));
app.MapStatic("/financials.json", (ISiteData data) => BevelResults.Json(data.Financials));
app.MapStatic("/annual-report.csv", () =>
    BevelResults.Razor<AnnualReportCsv>(null, "text/csv; charset=utf-8"));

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
