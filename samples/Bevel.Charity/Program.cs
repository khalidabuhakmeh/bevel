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

builder.Services.AddSiteMarkdown();

builder.Services.AddBevelImages(o =>
{
    o.Widths = [480, 800, 1280];
    o.Quality = 84;
});

builder.Services.AddBevelSocialCards(o =>
{
    o.Style = SocialCardStyles.MinimalLight;
    o.SiteName = "Cascadia Watershed Trust";
    o.Stylesheets.Add("cards/card.css");
    o.Fonts.Add(new SocialCardFont("Newsreader", "wwwroot/fonts/newsreader-latin.woff2", "600"));
    o.Fonts.Add(new SocialCardFont("Work Sans", "wwwroot/fonts/work-sans-latin.woff2", "400"));
});

builder.Services.AddBevelStructuredData(o =>
{
    o.SiteName = "Cascadia Watershed Trust";
    o.SiteDescription = "Cold water, shaded banks, and open salmon runs across the Pacific Northwest.";
    o.OrganizationName = "Cascadia Watershed Trust (fictional)";
    o.Language = "en";
});

builder.Services.AddBevelMinify();
builder.Services.AddBevelDevToolsPanel<CharityDevToolsPanel>();
builder.Services.AddBevelEditor();

builder.AddBevel(options =>
{
    options.PathBase = Environment.GetEnvironmentVariable("BEVEL_PATH_BASE") ?? "";
    options.SiteUrl = Environment.GetEnvironmentVariable("BEVEL_SITE_URL") ?? "https://cascadia-trust.example";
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
app.MapStatic<ProgramPage>("/programs/{Slug}", (ISiteData data) => data.Programs);
app.MapStatic<ReportsPage>("/reports");
app.MapStatic<VolunteerPage>("/volunteer");
app.MapStatic<NotFoundPage>("/404.html");

app.MapStatic("/workparties.ics", (ISiteData data) =>
    BevelResults.Text(WorkPartiesIcs.Build(data), "text/calendar; charset=utf-8"));
app.MapStatic("/financials.json", (ISiteData data) => BevelResults.Json(data.Financials));
app.MapStatic("/annual-report.csv", (ISiteData data) =>
    BevelResults.Text(CharityCsv.BuildAnnualReport(data), "text/csv; charset=utf-8"));

app.MapRssFeed("/rss.xml", CharityFeed.Build);
app.MapAtomFeed("/atom.xml", CharityFeed.Build);
app.MapJsonFeed("/feed.json", CharityFeed.Build);

app.MapSocialCard("/cards/home.png", sp =>
{
    var data = sp.GetRequiredService<ISiteData>();
    return new SocialCardData
    {
        Title = data.Org.Name,
        Description = data.Org.Mission,
        Background = "img/hero-river.jpg",
        Tags = [$"{data.Totals.LatestProgramPercent}% to field work", $"EIN {data.Org.Ein}"]
    };
});
app.MapSocialCards<RestorationProgram>("/cards/programs/{Slug}.png", (ISiteData data) => data.Programs,
    p => new SocialCardData
    {
        Title = p.Title,
        Description = p.Summary,
        Background = p.CardBackground,
        Tags = [p.Region, $"{p.AcresTarget} acres"]
    });

app.MapSitemap();
app.MapRobots();

app.Run();
