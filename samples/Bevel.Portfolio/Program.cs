using Bevel.Editor;
using Bevel.Images;
using Bevel.Minify;
using Bevel.Portfolio;
using Bevel.Portfolio.Data;
using Bevel.Portfolio.Pages;
using Bevel.Portfolio.Services;
using Bevel.SocialCards;
using Bevel.StructuredData;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddSiteMarkdown();

builder.Services.AddBevelImages(o =>
{
    o.Widths = [480, 800, 1200];
    o.Quality = 84;
});

builder.Services.AddBevelSocialCards(o =>
{
    o.Style = SocialCardStyles.MinimalLight;
    o.SiteName = "Sora Takahashi";
    o.Stylesheets.Add("cards/card.css");
    o.Fonts.Add(new SocialCardFont("Cormorant Garamond", "wwwroot/fonts/cormorant-garamond-latin.woff2", "600"));
    o.Fonts.Add(new SocialCardFont("Plus Jakarta Sans", "wwwroot/fonts/plus-jakarta-sans-latin.woff2", "400"));
});

builder.Services.AddBevelStructuredData(o =>
{
    o.SiteName = "Sora Takahashi — Ceramic Studio";
    o.Language = "en";
});

builder.Services.AddBevelMinify();
builder.Services.AddBevelDevToolsPanel<PortfolioDevToolsPanel>();
builder.Services.AddBevelEditor();

builder.AddBevel(options =>
{
    options.PathBase = Environment.GetEnvironmentVariable("BEVEL_PATH_BASE") ?? "";
    options.SiteUrl = Environment.GetEnvironmentVariable("BEVEL_SITE_URL") ?? "https://sora-takahashi.example";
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
app.MapStatic<WorksPage>("/works");
app.MapStatic<WorkPage>("/works/{Slug}", (ISiteData data) => data.Works);
app.MapStatic<SeriesPage>("/series/{Slug}", (ISiteData data) => data.Series);
app.MapStatic<MediumPage>("/mediums/{Slug}", (ISiteData data) => data.Works.Mediums);
app.MapStatic<PeriodPage>("/periods/{Slug}", (ISiteData data) => data.Works.Periods);
app.MapStatic<ExhibitionsPage>("/exhibitions");
app.MapStatic<NotFoundPage>("/404.html");

app.MapStatic("/catalog.json", (ISiteData data, ISiteLinks links) =>
    BevelResults.Json(data.Works.Select(w => new
    {
        w.CatalogNumber,
        w.Slug,
        w.Title,
        w.Year,
        Series = w.Series.Title,
        w.Medium,
        w.Dimensions,
        w.Edition,
        w.Available,
        Price = w.PriceDisplay,
        Image = links.AbsoluteUrl(links.Asset(w.Image)),
        Url = links.AbsoluteUrl(links.To(w))
    })));

app.MapSocialCards<Artwork>("/cards/works/{Slug}.png", (ISiteData data) => data.Works,
    w => new SocialCardData
    {
        Title = w.Title,
        Description = w.Summary,
        Background = w.Image.TrimStart('/'),
        Tags = [w.Year.ToString(), w.Medium, w.Available ? w.PriceDisplay : "Collected"]
    });
app.MapSocialCard("/cards/home.png", sp =>
{
    var a = sp.GetRequiredService<ISiteData>().Artist;
    return new SocialCardData
    {
        Title = a.Name,
        Description = a.Headline,
        Background = "img/works/cobalt-celadon-bottle.jpg",
        Tags = [a.Location]
    };
});

app.MapSitemap();
app.MapRobots();

app.Run();
