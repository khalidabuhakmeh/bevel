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
using Microsoft.Extensions.Options;

var builder = WebApplication.CreateBuilder(args);

// Render time: <MarkdownContent> needs IBevelMarkdown. DataStartup calls the same helper for build time.
builder.Services.AddSiteMarkdown();

// Generate responsive WebP variants for show cover and episode artwork at export time.
builder.Services.AddBevelImages(options =>
{
    options.Widths = [360, 600, 960];
    options.Quality = 82;
});

// Social share cards (1200x630 PNG) using the Bevel preset with show-specific stylesheet overrides.
builder.Services.AddBevelSocialCards(options =>
{
    options.Style = SocialCardStyles.Bevel;
    options.SiteName = "The Facet Frequency";
    options.Stylesheets.Add("cards/card.css"); // web-root relative
});

// Pagefind indexes exported episode pages marked data-pagefind-body. Set Pagefind:Enabled=false to skip download.
builder.Services.AddBevelPagefind(options =>
    options.Enabled = !string.Equals(builder.Configuration["Pagefind:Enabled"], "false", StringComparison.OrdinalIgnoreCase));

// Global WebSite metadata; PodcastSeries, PodcastEpisode, and Person nodes are emitted per page.
builder.Services.AddBevelStructuredData(options =>
{
    options.SiteName = "The Facet Frequency";
    options.Language = "en";
});

// Minify exported HTML and compile Styles/site.css into /css/site.css outside Development.
builder.Services.AddBevelMinify();

// Development-only DevTools panel and local inline data editor (<Editable>).
builder.Services.AddBevelDevToolsPanel<PodcastDevToolsPanel>();
builder.Services.AddBevelEditor();

builder.AddBevel(options =>
{
    // Support sub-path hosting (for example GitHub Pages project sites) via environment variables.
    options.PathBase = Environment.GetEnvironmentVariable("BEVEL_PATH_BASE") ?? "";
    options.SiteUrl = Environment.GetEnvironmentVariable("BEVEL_SITE_URL") ?? "https://facet-frequency.example";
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
app.MapStaticPaged<EpisodesPage>("/episodes/page/{PageNumber}", (ISiteData data) => data.Episodes,
    pageSize: 4, mapFirstPageAtRoot: false);
app.MapStatic<EpisodePage>("/episodes/{Slug}", (ISiteData data) => data.Episodes);
app.MapStatic<GuestsPage>("/guests");
app.MapStatic<GuestPage>("/guests/{Id}", (ISiteData data) => data.Guests);
app.MapStatic<TopicPage>("/topics/{Slug}", (ISiteData data) => data.Episodes.Topics);
app.MapStatic<SeasonPage>("/seasons/{Number}", (ISiteData data) => data.Seasons);
app.MapStatic<AboutPage>("/about");
app.MapStatic<NotFoundPage>("/404.html");

// Data & feed routes (one shared BevelFeed mapped to RSS 2.0, Atom 1.0, and JSON Feed 1.1).
app.MapRssFeed("/rss.xml", PodcastFeed.Build);
app.MapAtomFeed("/atom.xml", PodcastFeed.Build);
app.MapJsonFeed("/feed.json", PodcastFeed.Build);

app.MapStatic("/episodes.json", (ISiteData data, ISiteLinks links) =>
    BevelResults.Json(data.Episodes.Select(episode => new
    {
        episode.Number,
        episode.Slug,
        episode.Title,
        episode.Published,
        episode.DurationSeconds,
        Season = episode.Season.Number,
        episode.Summary,
        episode.Topics,
        Audio = links.AbsoluteUrl(links.Asset(episode.AudioFile)),
        Url = links.AbsoluteUrl(links.To(episode))
    })));

// Social cards
app.MapSocialCards<Episode>("/cards/episodes/{Slug}.png", (ISiteData data) => data.Episodes,
    episode => new SocialCardData
    {
        Title = $"Ep {episode.Number}: {episode.Title}",
        Description = episode.Summary,
        Date = episode.Published.ToDateTime(TimeOnly.MinValue),
        Tags = [$"Season {episode.Season.Number}", DurationFormat.Minutes(episode.DurationSeconds), .. episode.Topics.Take(2)]
    });
app.MapSocialCard("/cards/home.png", services =>
{
    var show = services.GetRequiredService<ISiteData>().Show;
    return new SocialCardData
    {
        Title = show.Title,
        Description = show.Tagline,
        Background = "img/show-cover.png",
        Stylesheets = ["cards/card-cover.css"],
        Tags = [show.Cadence]
    };
});

// SEO
app.MapSitemap();
app.MapRobots();

app.Run();
