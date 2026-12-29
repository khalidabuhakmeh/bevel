using Bevel.Editor;
using Bevel.Images;
using Bevel.Minify;
using Bevel.Pagefind;
using Bevel.Podcast;
using Bevel.Podcast.Data;
using Bevel.Podcast.Pages;
using Bevel.Podcast.Services;
using Bevel.SocialCards;
using Bevel.StructuredData;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddSiteMarkdown();

builder.Services.AddBevelImages(o =>
{
    o.Widths = [360, 600, 960];
    o.Quality = 82;
});

builder.Services.AddBevelSocialCards(o =>
{
    o.Style = SocialCardStyles.Bevel;
    o.SiteName = "The Facet Frequency";
    o.Stylesheets.Add("cards/card.css");
});

builder.Services.AddBevelPagefind(o =>
    o.Enabled = !string.Equals(builder.Configuration["Pagefind:Enabled"], "false", StringComparison.OrdinalIgnoreCase));

builder.Services.AddBevelStructuredData(o =>
{
    o.SiteName = "The Facet Frequency";
    o.Language = "en";
});

builder.Services.AddBevelMinify();
builder.Services.AddBevelDevToolsPanel<PodcastDevToolsPanel>();
builder.Services.AddBevelEditor();

builder.AddBevel(options =>
{
    options.PathBase = Environment.GetEnvironmentVariable("BEVEL_PATH_BASE") ?? "";
    options.SiteUrl = Environment.GetEnvironmentVariable("BEVEL_SITE_URL") ?? "https://facet-frequency.example";
    options.OutputStyle = BevelOutputStyle.DirectoryIndex;
    options.LogStats = true;
});

var app = builder.Build();

var pathBase = app.Services.GetRequiredService<Microsoft.Extensions.Options.IOptions<BevelOptions>>().Value.PathBase;
if (pathBase.Length > 0) app.UsePathBase(pathBase);

app.UseStaticFiles();
app.MapMinifiedAssets("Styles", "/css", "**/*.css");
app.UseStatusCodePagesWithReExecute("/404.html");

// Pages
app.MapStatic<HomePage>("/");
app.MapStaticPaged<EpisodesPage>("/episodes/page/{PageNumber}", (ISiteData data) => data.Episodes,
    pageSize: 4, mapFirstPageAtRoot: false);
app.MapStatic<EpisodePage>("/episodes/{Slug}", (ISiteData data) => data.Episodes);
app.MapStatic<GuestsPage>("/guests");
app.MapStatic<GuestPage>("/guests/{Id}", (ISiteData data) => data.Guests);
app.MapStatic<TopicPage>("/topics/{Slug}", (ISiteData data) => data.Episodes.Topics);
app.MapStatic<SeasonPage>("/seasons/{Number}", (ISiteData data) => data.Seasons);
app.MapStatic<AboutPage>("/about");
app.MapStatic<NotFoundPage>("/404.html");

// One shared BevelFeed mapped to RSS 2.0, Atom 1.0, and JSON Feed 1.1
app.MapRssFeed("/rss.xml", PodcastFeed.Build);
app.MapAtomFeed("/atom.xml", PodcastFeed.Build);
app.MapJsonFeed("/feed.json", PodcastFeed.Build);

app.MapStatic("/episodes.json", (ISiteData data, ISiteLinks links) =>
    BevelResults.Json(data.Episodes.Select(e => new
    {
        e.Number,
        e.Slug,
        e.Title,
        e.Published,
        e.DurationSeconds,
        Season = e.Season.Number,
        e.Summary,
        e.Topics,
        Audio = links.AbsoluteUrl(links.Asset(e.AudioFile)),
        Url = links.AbsoluteUrl(links.To(e))
    })));

// Social cards
app.MapSocialCards<Episode>("/cards/episodes/{Slug}.png", (ISiteData data) => data.Episodes,
    e => new SocialCardData
    {
        Title = $"Ep {e.Number}: {e.Title}",
        Description = e.Summary,
        Date = e.Published.ToDateTime(TimeOnly.MinValue),
        Tags = [$"Season {e.Season.Number}", DurationFormat.Minutes(e.DurationSeconds), .. e.Topics.Take(2)]
    });
app.MapSocialCard("/cards/home.png", sp =>
{
    var show = sp.GetRequiredService<ISiteData>().Show;
    return new SocialCardData
    {
        Title = show.Title,
        Description = show.Tagline,
        Background = "img/show-cover.png",
        Stylesheets = ["cards/card-cover.css"],
        Tags = [show.Cadence]
    };
});

app.MapSitemap();
app.MapRobots();

app.Run();
