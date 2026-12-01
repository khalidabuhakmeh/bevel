using Bevel.Conference;
using Bevel.Conference.Data;
using Bevel.Conference.Pages;

var builder = WebApplication.CreateBuilder(args);

// Render time: <MarkdownContent> needs IBevelMarkdown. DataStartup calls the same method for build time.
builder.Services.AddSiteMarkdown();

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

var app = builder.Build();

app.UseStaticFiles();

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

app.Run();
