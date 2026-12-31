using Bevel.Editor;
using Bevel.Fundraiser;
using Bevel.Fundraiser.Components;
using Bevel.Fundraiser.Data;
using Bevel.Fundraiser.Pages;
using Bevel.Fundraiser.Services;
using Bevel.Images;
using Bevel.Minify;
using Bevel.SocialCards;
using Bevel.StructuredData;

var builder = WebApplication.CreateBuilder(args);

// Render time: <MarkdownContent> needs IBevelMarkdown. DataStartup calls the same helper for build time.
builder.Services.AddSiteMarkdown();

// Generate responsive WebP variants for workshop photos at export time.
builder.Services.AddBevelImages(options =>
{
    options.Widths = [480, 800, 1280];
    options.Quality = 85;
});

// Strongly typed SocialCardComponent<FundraiserCardData> with a rendered funding meter.
builder.Services.AddBevelSocialCards((options, sp) =>
{
    options.SiteName = sp.GetRequiredService<ISiteData>().Campaign.Title;
    options.UseTemplate<FundraiserSocialCard>();
    options.Stylesheets.Add("cards/card.css"); // web-root relative
    options.Fonts.Add(new SocialCardFont("Zilla Slab", "wwwroot/fonts/zilla-slab-700-latin.woff2", "700"));
    options.Fonts.Add(new SocialCardFont("Public Sans", "wwwroot/fonts/public-sans-latin.woff2", "400"));
    options.Fonts.Add(new SocialCardFont("JetBrains Mono", "wwwroot/fonts/JetBrainsMono-Bold.woff2", "700"));
});

// Global Organization + WebSite metadata.
builder.Services.AddBevelStructuredData((options, sp) =>
{
    var campaign = sp.GetRequiredService<ISiteData>().Campaign;
    options.SiteName = campaign.Title;
    options.SiteDescription = campaign.Summary;
    options.OrganizationName = $"{campaign.ShortName} (fictional)";
    options.Language = "en";
});

// Minify exported HTML and compile Styles/site.css into /css/site.css outside Development.
builder.Services.AddBevelMinify();

// Development-only DevTools panel and local inline data editor (<Editable>).
builder.Services.AddBevelDevToolsPanel<FundraiserDevToolsPanel>();
builder.Services.AddBevelEditor();

builder.AddBevel(options =>
{
    options.SiteUrl = Environment.GetEnvironmentVariable("BEVEL_SITE_URL") ?? "https://alderandiron.example";
    options.OutputStyle = BevelOutputStyle.DirectoryIndex;
    options.LogStats = true;
});

var app = builder.Build();

app.UseStaticFiles();
app.MapMinifiedAssets("Styles", "/css", "**/*.css");
app.UseStatusCodePagesWithReExecute("/404.html");

// Pages
app.MapStatic<HomePage>("/");
app.MapStatic<UpdatePage>("/updates/{Slug}", (ISiteData data) => data.Updates);
app.MapStatic<NotFoundPage>("/404.html");

// Data & feed routes
app.MapStatic("/campaign.json", (ISiteData data) => BevelResults.Json(new
{
    data.Campaign,
    data.Totals,
    data.Tiers,
    data.Budget
}));

app.MapRssFeed("/rss.xml", FundraiserFeed.Build);
app.MapAtomFeed("/atom.xml", FundraiserFeed.Build);
app.MapJsonFeed("/feed.json", FundraiserFeed.Build);

// Social cards
app.MapSocialCard("/cards/home.png", services =>
{
    var data = services.GetRequiredService<ISiteData>();
    return new FundraiserCardData
    {
        Title = data.Campaign.Title,
        Description = data.Campaign.Tagline,
        Background = "img/hero-woodshop.jpg",
        RaisedDollars = data.Totals.TotalRaisedDollars,
        GoalDollars = data.Totals.GoalDollars,
        PercentFunded = data.Totals.PercentFunded,
        BackerCount = data.Totals.BackerCount,
        Tags = [data.Campaign.CityState]
    };
});
app.MapSocialCards<CampaignUpdate>("/cards/updates/{Slug}.png", (ISiteData data) => data.Updates,
    update =>
    {
        // MapSocialCards passes only the item, so read the prebuilt ISiteData singleton for shared campaign totals.
        var totals = app.Services.GetRequiredService<ISiteData>().Totals;
        return new FundraiserCardData
        {
            Title = $"Update #{update.Number}: {update.Title}",
            Description = update.Summary,
            Background = update.CardPhotoAsset,
            Date = new DateTimeOffset(update.PostedDate.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc)),
            RaisedDollars = totals.TotalRaisedDollars,
            GoalDollars = totals.GoalDollars,
            PercentFunded = totals.PercentFunded,
            BackerCount = totals.BackerCount
        };
    });

// SEO
app.MapSitemap();
app.MapRobots();

app.Run();
