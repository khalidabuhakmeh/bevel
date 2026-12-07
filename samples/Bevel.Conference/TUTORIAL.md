# Bevel Conf 2027: the finished tutorial project

This is the end result of the docs tutorial "Your first site". Each step lists the regions and files it uses.

## Region markers

Snippets are fenced with a region name, so a snippet include can pull them out by name:

| File type | Start | End |
|---|---|---|
| `.cs` | `#region name` | `#endregion name` |
| `.razor` | `@* #region name *@` | `@* #endregion name *@` |
| `.yaml` | `# #region name` | `# #endregion name` |

Marker lines are always on their own line. Regions may nest (`schedule-group` sits inside `sessions-record`).
Names are unique across the project.

## Steps

| Step | Regions | Files |
|---|---|---|
| 1. Create the site | `site-record`, `home-route` | `Data/Site/SiteConfig.cs`, `Data/Site/site.yaml`, `Program.cs`, `Components/MainLayout.razor`, `Pages/HomePage.razor`, `wwwroot/css/site.css`, `wwwroot/img/atmosphere.jpg` (banner), `Bevel.Conference.csproj` |
| 2. Speakers from YAML | `speakers-record`, `speakers-yaml` | `Data/Speakers/Speaker.cs` (optional `Photo`), `Data/Speakers/speakers.yaml`, `Components/SpeakerAvatar.razor` (copied, not explained) |
| 3. Sessions in Markdown | `sessions-record` | `Data/Sessions/Session.cs`, `Data/Sessions/*.md` (note `speakerId:` front matter) |
| 4. Schedule grouped by day | `schedule-group`, `schedule-route`, `schedule-days` | `Data/Sessions/Session.cs`, `Pages/SchedulePage.razor`, `Components/SessionCard.razor`, `Components/CurrentPage.cs` (active nav item, registered in `Program.cs`), `Components/MainLayout.razor`, `Program.cs` |
| 5. A page per session and speaker | `session-route`, `speaker-route`, `session-page`, `speaker-page` | `Program.cs`, `Pages/SessionPage.razor`, `Pages/SpeakerPage.razor`, `Components/Markdown.razor` |
| 6. Calendar feed | `ics-route`, `ics-build`, `ics-escape`, `ics-fold`, `nav` | `Program.cs`, `CalendarFeed.cs`, `Components/MainLayout.razor` |
| 7. Ship to GitHub Pages | `pathbase`, `not-found`, `not-found-route` | `Program.cs` (set `BEVEL_PATH_BASE=/bevel-conf`), `Pages/NotFoundPage.razor` |

Not in a step, but used by other docs pages: `nav` (the header links in `MainLayout.razor`, also used in step 6), `pages-head-outlet`, `structured-data`, `structured-data-event`, `structured-data-session`, `formats`, and the record regions `announcement-record`, `sponsor-record`, `venue-record`. The home page's venue photo (`wwwroot/img/venue-hall.jpg`), venue details, sponsors and announcements, `Components/CurrentPage.cs` and `Pages/NotFoundPage.razor` are whole-file includes.

## Components in Markdown (extra)

Not a tutorial step. `Components/SpeakerCard.razor` is marked `[MarkdownComponent]`, so a session body can place it with `<SpeakerCard Speaker="ada" />` on a line of its own. `Data/Sessions/closing-panel.md` does this for each panelist. See [Markdown components](https://khalidabuhakmeh.github.io/bevel/extensions/bevel-markdown/markdown-components/).

## Try it

```sh
dotnet run                                  # live site
dotnet run -- --bevel-build                 # export into wwwroot/ (git-ignored)
BEVEL_PATH_BASE=/bevel-conf dotnet run -- --bevel-build   # export for a sub-path
```
