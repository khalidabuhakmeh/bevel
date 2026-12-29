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

builder.Services.AddSiteMarkdown();

builder.Services.AddBevelImages(o =>
{
    o.Widths = [480, 800, 1280];
    o.Quality = 85;
});

// Strongly typed SocialCardComponent<FundraiserCardData> with a real rendered funding meter.
builder.Services.AddBevelSocialCards(o =>
{
    o.SiteName = "Alder & Iron Community Woodshop";
    o.UseTemplate<FundraiserSocialCard>();
    o.Stylesheets.Add("cards/card.css");
    o.Fonts.Add(new SocialCardFont("Zilla Slab", "wwwroot/fonts/zilla-slab-700-latin.woff2", "700"));
    o.Fonts.Add(new SocialCardFont("Public Sans", "wwwroot/fonts/public-sans-latin.woff2", "400"));
    o.Fonts.Add(new SocialCardFont("JetBrains Mono", "wwwroot/fonts/JetBrainsMono-Bold.woff2", "700"));
});

builder.Services.AddBevelStructuredData(o =>
{
    o.SiteName = "Alder & Iron Community Woodshop";
    o.SiteDescription = "Help outfit Tacoma's member-owned woodworking shop.";
    o.OrganizationName = "Alder & Iron (fictional)";
    o.Language = "en";
});

builder.Services.AddBevelMinify();
builder.Services.AddBevelDevToolsPanel<FundraiserDevToolsPanel>();
builder.Services.AddBevelEditor();

builder.AddBevel(options =>
{
    options.PathBase = Environment.GetEnvironmentVariable("BEVEL_PATH_BASE") ?? "";
    options.SiteUrl = Environment.GetEnvironmentVariable("BEVEL_SITE_URL") ?? "https://alderandiron.example";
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
app.MapStatic<UpdatePage>("/updates/{Slug}", (ISiteData data) => data.Updates);
app.MapStatic<NotFoundPage>("/404.html");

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

app.MapSocialCard("/cards/home.png", sp =>
{
    var data = sp.GetRequiredService<ISiteData>();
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
    u =>
    {
        var totals = app.Services.GetRequiredService<ISiteData>().Totals;
        return new FundraiserCardData
        {
            Title = $"Update #{u.Number}: {u.Title}",
            Description = u.Summary,
            Background = u.CardPhotoAsset,
            Date = new DateTimeOffset(u.PostedDate.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc)),
            RaisedDollars = totals.TotalRaisedDollars,
            GoalDollars = totals.GoalDollars,
            PercentFunded = totals.PercentFunded,
            BackerCount = totals.BackerCount
        };
    });

app.MapSitemap();
app.MapRobots();

app.Run();
