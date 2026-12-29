using Bevel.Announcement;
using Bevel.Announcement.Data;
using Bevel.Announcement.Pages;
using Bevel.Announcement.Services;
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
    o.SiteName = "Clara & Mateo";
    o.Stylesheets.Add("cards/card.css");
    o.Fonts.Add(new SocialCardFont("Playfair Display", "wwwroot/fonts/playfair-display-latin.woff2", "600"));
    o.Fonts.Add(new SocialCardFont("Source Sans 3", "wwwroot/fonts/source-sans-3-latin.woff2", "400"));
});

builder.Services.AddBevelStructuredData(o =>
{
    o.SiteName = "Clara & Mateo — October 17, 2026";
    o.Language = "en";
});

builder.Services.AddBevelMinify();
builder.Services.AddBevelDevToolsPanel<WeddingDevToolsPanel>();
builder.Services.AddBevelEditor();

builder.AddBevel(options =>
{
    options.PathBase = Environment.GetEnvironmentVariable("BEVEL_PATH_BASE") ?? "";
    options.SiteUrl = Environment.GetEnvironmentVariable("BEVEL_SITE_URL") ?? "https://clara-and-mateo.example";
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
app.MapStatic<StoryPage>("/story/{Slug}", (ISiteData data) => data.Stories);
app.MapStatic<TravelPage>("/travel");
app.MapStatic<RegistryPage>("/registry");
app.MapStatic<NotFoundPage>("/404.html");

app.MapStatic("/wedding.ics", (ISiteData data) =>
    BevelResults.Text(WeddingIcs.Build(data), "text/calendar; charset=utf-8"));
app.MapStatic("/schedule.json", (ISiteData data) =>
    BevelResults.Json(data.Schedule));

app.MapSocialCards<StoryChapter>("/cards/story/{Slug}.png", (ISiteData data) => data.Stories,
    s => new SocialCardData
    {
        Title = s.Title,
        Description = s.Summary,
        Background = s.Photo.TrimStart('/'),
        Tags = ["Clara & Mateo", "Sonoma 2026"]
    });
app.MapSocialCard("/cards/home.png", sp =>
{
    var w = sp.GetRequiredService<ISiteData>().Wedding;
    return new SocialCardData
    {
        Title = w.CoupleShort,
        Description = $"{w.DateDisplay} · {w.CityState}",
        Background = "img/photos/conservatory-hero.jpg",
        Tags = [w.VenueName]
    };
});

app.MapSitemap();
app.MapRobots();

app.Run();
