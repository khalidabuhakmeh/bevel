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

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddSiteMarkdown();

builder.Services.AddBevelImages(o =>
{
    o.Widths = [480, 800, 1280];
    o.Quality = 85;
});

// Custom SocialCardComponent template with self-hosted Bricolage Grotesque, IBM Plex Sans, and JetBrains Mono.
builder.Services.AddBevelSocialCards(o =>
{
    o.SiteName = "Plumb";
    o.UseTemplate<MarketingSocialCard>();
    o.Stylesheets.Add("cards/card.css");
    o.Fonts.Add(new SocialCardFont("Bricolage Grotesque", "wwwroot/fonts/bricolage-grotesque-latin.woff2", "700"));
    o.Fonts.Add(new SocialCardFont("IBM Plex Sans", "wwwroot/fonts/ibm-plex-sans-latin.woff2", "400"));
    o.Fonts.Add(new SocialCardFont("JetBrains Mono", "wwwroot/fonts/JetBrainsMono-Bold.woff2", "700"));
});

builder.Services.AddBevelStructuredData(o =>
{
    o.SiteName = "Plumb";
    o.SiteDescription = "Predictable deploys for small engineering teams.";
    o.OrganizationName = "Plumb (fictional)";
    o.Language = "en";
});

builder.Services.AddBevelMinify();
builder.Services.AddBevelDevToolsPanel<MarketingDevToolsPanel>();
builder.Services.AddBevelEditor();

builder.AddBevel(options =>
{
    options.PathBase = Environment.GetEnvironmentVariable("BEVEL_PATH_BASE") ?? "";
    options.SiteUrl = Environment.GetEnvironmentVariable("BEVEL_SITE_URL") ?? "https://plumb.example";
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
app.MapStatic<ChangelogPage>("/changelog/{Slug}", (ISiteData data) => data.Changelog);
app.MapStatic<NotFoundPage>("/404.html");

app.MapStatic("/pricing.json", (ISiteData data) => BevelResults.Json(data.Plans));

app.MapRssFeed("/rss.xml", MarketingFeed.Build);
app.MapAtomFeed("/atom.xml", MarketingFeed.Build);
app.MapJsonFeed("/feed.json", MarketingFeed.Build);

app.MapSocialCard("/cards/home.png", sp =>
{
    var data = sp.GetRequiredService<ISiteData>();
    return new SocialCardData
    {
        Title = data.Product.Headline,
        Description = data.Product.Subhead,
        Tags = [$"v{data.Product.CurrentVersion}", $"{data.Metrics.FastestColdBuildMs} ms cold", "Single-file config"]
    };
});
app.MapSocialCards<ChangelogEntry>("/cards/changelog/{Slug}.png", (ISiteData data) => data.Changelog,
    c => new SocialCardData
    {
        Title = c.FullTitle,
        Description = c.Summary,
        Date = new DateTimeOffset(c.ReleaseDate.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc)),
        Tags = [c.Area, c.Version]
    });

app.MapSitemap();
app.MapRobots();

app.Run();
