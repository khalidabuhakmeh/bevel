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

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddSiteMarkdown();

builder.Services.AddBevelImages(o =>
{
    o.Widths = [480, 800, 1280];
    o.Quality = 85;
});

builder.Services.AddBevelSocialCards(o =>
{
    o.Style = SocialCardStyles.MinimalDark;
    o.SiteName = "GLASS HARBOR";
    o.Stylesheets.Add("cards/card.css");
    o.Fonts.Add(new SocialCardFont("Oswald", "wwwroot/fonts/oswald-latin.woff2", "700"));
    o.Fonts.Add(new SocialCardFont("DM Sans", "wwwroot/fonts/dm-sans-latin.woff2", "400"));
});

builder.Services.AddBevelPagefind(o =>
    o.Enabled = !string.Equals(builder.Configuration["Pagefind:Enabled"], "false", StringComparison.OrdinalIgnoreCase));

builder.Services.AddBevelStructuredData(o =>
{
    o.SiteName = "GLASS HARBOR";
    o.Language = "en";
});

builder.Services.AddBevelMinify();
builder.Services.AddBevelDevToolsPanel<BandDevToolsPanel>();
builder.Services.AddBevelEditor();

builder.AddBevel(options =>
{
    options.PathBase = Environment.GetEnvironmentVariable("BEVEL_PATH_BASE") ?? "";
    options.SiteUrl = Environment.GetEnvironmentVariable("BEVEL_SITE_URL") ?? "https://glassharbor.example";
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
app.MapStatic<MusicPage>("/music");
app.MapStatic<ReleasePage>("/music/{Slug}", (ISiteData data) => data.Releases);
app.MapStatic<FormatPage>("/formats/{Slug}", (ISiteData data) => data.Releases.Formats);
app.MapStatic<TourPage>("/tour");
app.MapStatic<PressPage>("/press");
app.MapStatic<NotFoundPage>("/404.html");

app.MapStatic("/tour.ics", (ISiteData data) =>
    BevelResults.Text(TourIcs.Build(data), "text/calendar; charset=utf-8"));
app.MapStatic("/discography.json", (ISiteData data, ISiteLinks links) =>
    BevelResults.Json(data.Releases.Select(r => new
    {
        r.CatalogNumber,
        r.Slug,
        r.Title,
        r.Format,
        r.Year,
        r.ReleaseDate,
        r.Label,
        r.RuntimeDisplay,
        Tracks = r.Tracks,
        Preview = links.AbsoluteUrl(links.Asset(r.AudioPreview)),
        Url = links.AbsoluteUrl(links.To(r))
    })));

app.MapRssFeed("/rss.xml", BandFeed.Build);
app.MapAtomFeed("/atom.xml", BandFeed.Build);
app.MapJsonFeed("/feed.json", BandFeed.Build);

app.MapSocialCards<Release>("/cards/music/{Slug}.png", (ISiteData data) => data.Releases,
    r => new SocialCardData
    {
        Title = r.Title,
        Description = r.Summary,
        Background = r.CoverImage.TrimStart('/'),
        Tags = [r.CatalogNumber, r.Format, r.Year.ToString()]
    });
app.MapSocialCard("/cards/home.png", sp =>
{
    var b = sp.GetRequiredService<ISiteData>().Band;
    return new SocialCardData
    {
        Title = b.Name,
        Description = b.Tagline,
        Background = "img/hero-live.jpg",
        Tags = [b.Origin, b.Genre]
    };
});

app.MapSitemap();
app.MapRobots();

app.Run();
