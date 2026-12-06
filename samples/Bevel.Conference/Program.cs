using Bevel.StructuredData;
using Bevel.Conference;
using Bevel.Conference.Components;
using Bevel.Conference.Data;
using Bevel.Conference.Pages;

var builder = WebApplication.CreateBuilder(args);

// Render time: <MarkdownContent> needs IBevelMarkdown. DataStartup calls the same method for build time.
builder.Services.AddSiteMarkdown();

// Lets a page mark its nav item as current (see Components/CurrentPage.cs).
builder.Services.AddScoped<CurrentPage>();

#region pathbase
// Hosted under a sub-path (GitHub Pages project sites)? Set it here and every link and asset follows.
// Pass it from the environment so the same code works locally and in CI: BEVEL_PATH_BASE=/bevel-conf
builder.AddBevel(options =>
{
    options.PathBase = Environment.GetEnvironmentVariable("BEVEL_PATH_BASE") ?? "";
    // The origin of the published site. The calendar feed needs it for absolute session URLs.
    options.SiteUrl = Environment.GetEnvironmentVariable("BEVEL_SITE_URL") ?? "https://example.com";
});
#endregion pathbase

// #region structured-data
// JSON-LD for search engines: a WebSite node on every page and an Event node on each session page.
// There is no organizer in the data, so no Organization node is registered.
builder.Services.AddBevelStructuredData(options =>
{
    options.SiteName = "Bevel Conf 2027";
    options.Language = "en";
});
// #endregion structured-data

var app = builder.Build();

app.UseStaticFiles();

// Unknown URLs render the exported /404.html page and keep the 404 status.
#region not-found
app.UseStatusCodePagesWithReExecute("/404.html");
#endregion not-found

#region home-route
app.MapStatic<HomePage>("/");
#endregion home-route

#region schedule-route
app.MapStatic<SchedulePage>("/schedule");
#endregion schedule-route

#region session-route
// One page per item: {Slug} is filled from each session's Slug property.
app.MapStatic<SessionPage>("/sessions/{Slug}", (ISiteData data) => data.Sessions);
#endregion session-route

#region speaker-route
app.MapStatic<SpeakerPage>("/speakers/{Id}", (ISiteData data) => data.Speakers);
#endregion speaker-route

#region ics-route
// A route that is not a page. The file name decides the exported file: calendar.ics.
app.MapStatic("/calendar.ics", (ISiteData data, ISiteLinks links) =>
    BevelResults.Text(CalendarFeed.Build(data.Site, data.Sessions, links), "text/calendar; charset=utf-8"));
#endregion ics-route

#region not-found-route
app.MapStatic<NotFoundPage>("/404.html");
#endregion not-found-route

app.Run();
