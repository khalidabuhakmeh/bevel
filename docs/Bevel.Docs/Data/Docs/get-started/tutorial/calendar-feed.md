---
title: 6. Calendar feed
description: Map a route that is not a page and write a calendar.ics file attendees can add to their calendar app.
order: 6
since: "0.1"
---

<<< @/samples/Bevel.Conference/Program.cs#ics-route title="Program.cs"

Not every file is a web page. Calendar apps read `.ics` files. Bevel can export those too: `MapStatic` takes a handler that returns text, XML or JSON, and the file name in the route names the exported file.

::: steps
### Map the route
Add the route above to `Program.cs`. `BevelResults.Text` returns plain text with the content type you choose. The handler asks for `ISiteData` and `ISiteLinks`, and Bevel supplies both.

### Write the feed
An iCalendar file is plain text with a few strict rules. Create `CalendarFeed.cs` in the project root. This is the whole file, so you can copy it as it is:

<<< @/samples/Bevel.Conference/CalendarFeed.cs title="CalendarFeed.cs"

Here is what the parts do:

- `Build` writes one `VEVENT` per session. Session times are in local conference time, so it converts them to UTC with the `TimeZone` setting from `site.yaml`.
- `DTSTAMP` is a fixed value, so the file is identical between builds.
- `links.AbsoluteUrl(links.To(session))` adds the site origin to a link that already has your path base, so the `URL` is right wherever you host. It needs `options.SiteUrl`, which the sample sets in `Program.cs` from the `BEVEL_SITE_URL` environment variable. Step 7 shows it.
- `Escape` handles the characters that mean something in iCalendar: backslash, semicolon, comma and line breaks.
- `Fold` splits lines longer than 75 bytes. It counts bytes, not characters, so a letter like "ã" stays whole. Both `Fold` and `Build` use the `NewLine` constant, because iCalendar lines end in `\r\n`.

### Add the using
The route calls `CalendarFeed`, so `Program.cs` needs `using Bevel.Conference;` next to the other `using` lines. This is the finished `Program.cs` of the sample, with the Markdown setup from step 5 and the path base you add in step 7:

<<< @/samples/Bevel.Conference/Program.cs title="Program.cs"

### Link to it
Add a link inside the `<nav>` of `Components/MainLayout.razor`. `Links.Route` links to a route that has no page behind it:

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

## Run it

Open `/calendar.ics`. You should see a text file that starts with `BEGIN:VCALENDAR` and has one `BEGIN:VEVENT` per session.

```text
BEGIN:VCALENDAR
VERSION:2.0
PRODID:-//Bevel Conf//Schedule//EN
CALSCALE:GREGORIAN
X-WR-CALNAME:Bevel Conf 2027
BEGIN:VEVENT
UID:keynote-static-first@bevel-conf.example
```

Your browser may download it instead of showing it. That is fine. Open the file and your calendar app offers to import eight events.

<Screenshot Src="/img/tutorial/home-final.png" Alt="The finished home page with the Add to your calendar button next to See the schedule." Caption="Step 6: the home page with a calendar button. The feed is a file, so it has no screenshot of its own." />

> [!NOTE]
> **Why it works this way.** `Links.Route` throws if no such route is mapped. A typo in `"/calendar.ics"` fails the export instead of shipping a dead link. Use `Links.To<TPage>()` for pages and `Links.Route` for everything else.

Next: <xref:get-started/tutorial/ship>.
