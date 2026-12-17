---
title: 6. Calendar feed
seoTitle: "Generate an iCalendar (.ics) feed with Bevel"
description: Map a route that is not a page and write a calendar.ics file attendees can add to their calendar app.
order: 6
since: "0.1"
---

Not every file is a web page. Calendar apps read `.ics` files, the
standard [iCalendar](https://en.wikipedia.org/wiki/ICalendar) format
(see [RFC 5545](https://www.rfc-editor.org/rfc/rfc5545)) that they can subscribe to. Bevel can export those too:
`MapStatic` takes a handler that returns text, XML, or JSON, and the file name in the route names the exported file.

<<< @/samples/Bevel.Conference/Program.cs#ics-route title="Program.cs"

::: steps

### Map the route

Add the route above to `Program.cs`. `BevelResults.Text` returns plain text with the content type you choose. The
handler asks for `ISiteData` and `ISiteLinks`, and Bevel supplies both.

### Write the feed

An iCalendar file is plain text with a few strict rules. Create `CalendarFeed.cs` in the project root. This is the whole
file, so you can copy it as it is:

<<< @/samples/Bevel.Conference/CalendarFeed.cs title="CalendarFeed.cs"

Here is what the parts do:

- `Build` writes one `VEVENT` per session. Session times are in local conference time, so it converts them to UTC with
  the `TimeZone` setting from `site.yaml`.
- `DTSTAMP` is a fixed value, so the file is identical between builds.
- `links.AbsoluteUrl(links.To(session))` adds the site origin to a link that already has your path base, so the `URL` is
  right wherever you host. It needs `options.SiteUrl`, which the sample sets in `Program.cs` from the `BEVEL_SITE_URL`
  environment variable. Step 7 shows it.
- `Escape` handles the characters that mean something in iCalendar: backslash, semicolon, comma and line breaks.
- `Fold` splits lines longer than 75 bytes. It counts bytes, not characters, so a letter like "ã" stays whole. Both
  `Fold` and `Build` use the `NewLine` constant, because iCalendar lines end in `\r\n`.

### Update `Program.cs`

Add `using Bevel.Conference;`, set a fallback `SiteUrl` (which you wire up for CI in step 7), and add the
`/calendar.ics` route. Your `Program.cs` now reads:

```csharp title="Program.cs" nocompile
using Bevel.Conference;
using Bevel.Conference.Data;
using Bevel.Conference.Pages;
using Bevel.Markdown;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddBevelMarkdown();
builder.AddBevel(options =>
{
    options.SiteUrl =
        Environment.GetEnvironmentVariable("BEVEL_SITE_URL")
        ?? "https://example.com";
});

var app = builder.Build();

app.UseStaticFiles();

app.MapStatic<HomePage>("/");
app.MapStatic<SchedulePage>("/schedule");
app.MapStatic<SessionPage>(
    "/sessions/{Slug}",
    (ISiteData data) => data.Sessions);
app.MapStatic<SpeakerPage>(
    "/speakers/{Id}",
    (ISiteData data) => data.Speakers);
app.MapStatic("/calendar.ics", (ISiteData data, ISiteLinks links) =>
    BevelResults.Text(
        CalendarFeed.Build(data.Site, data.Sessions, links),
        "text/calendar; charset=utf-8"));

app.Run();
```

### Link to the feed

Add a link inside the `<nav>` of `Components/MainLayout.razor`. `Links.Route` links to a route that has no page behind
it. This is the finished `<nav>`, with the schedule link from step 4:

<<< @/samples/Bevel.Conference/Components/MainLayout.razor#nav title="Components/MainLayout.razor"

Add two buttons to the hero section of `Pages/HomePage.razor`, under the tagline:

```razor title="Pages/HomePage.razor"
<p>
  <a class="button" href="@(Links.To<SchedulePage>())">
    See the schedule
  </a>
  <a class="button ghost"
     href="@Links.Route("/calendar.ics")">
    Add to your calendar
  </a>
</p>
```

:::

## Run the site

Open `/calendar.ics`. You should see a text file that starts with `BEGIN:VCALENDAR` and has one `BEGIN:VEVENT` per
session.

```text
BEGIN:VCALENDAR
VERSION:2.0
PRODID:-//Bevel Conf//Schedule//EN
CALSCALE:GREGORIAN
X-WR-CALNAME:Bevel Conf 2027
BEGIN:VEVENT
UID:keynote-static-first@bevel-conf.example
```

Your browser may download it instead of showing it. That is fine. Open the file and your calendar app offers to import
eight events.

<Screenshot Src="/img/tutorial/calendar-link-light.png" Dark="/img/tutorial/calendar-link-dark.png" Alt="The top of the home page. The header nav now has Schedule and Calendar links, and the hero has two buttons under the tagline: See the schedule and Add to your calendar." Caption="Step 6: the two places that link to calendar.ics. The feed itself is a text file, so it has no page to show." />

Use `Links.To<TPage>()` for Razor pages and `Links.Route(...)` for non-page routes like `/calendar.ics`; both fail the
export if a route is missing.

Next: <xref:get-started/tutorial/ship>.
