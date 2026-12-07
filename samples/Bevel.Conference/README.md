# Bevel Conf 2027

A fictional two-day conference site in Lisbon, built as the finished project of the docs tutorial [Your first site](https://khalidabuhakmeh.github.io/bevel/get-started/tutorial/). Speakers come from YAML, sessions from Markdown, sponsors from CSV, the venue from TOML, announcements from JSON Lines, and `/calendar.ics` is generated from the sessions. Nothing is for sale; every sponsor is invented.

## Docs

The walkthrough for this sample is the tutorial [Your first site](https://khalidabuhakmeh.github.io/bevel/get-started/tutorial/). `TUTORIAL.md` lists the code regions it quotes.

## Run it

```sh
# Live in Development at http://localhost:5001 (toolbar and /_bevel dashboard):
dotnet run --launch-profile "Conference (run)"

# Static export into wwwroot/ (generated files are git-ignored; css/ is tracked)
dotnet run -c Release -- --bevel-build

# Export for a sub-path (GitHub Pages project site) with the absolute origin for the calendar feed
BEVEL_PATH_BASE=/bevel-conf BEVEL_SITE_URL=https://example.github.io dotnet run -c Release -- --bevel-build
```

In your IDE, choose **Conference (run)** or **Conference (watch)**. Both enable Development; port 5001 avoids macOS AirPlay's use of port 5000.

## What is where

| Path | What |
| --- | --- |
| `Data/` | The only source of site, speaker, session, sponsor, venue and announcement content. |
| `Pages/`, `Components/` | Razor pages, the layout and the session card. |
| `CalendarFeed.cs` | Builds the `.ics` text. |
| `wwwroot/css/site.css` | The one stylesheet. |
| `wwwroot/img/` | Two Unsplash photos (credits below). |
| `Components/SpeakerAvatar.razor` | Speaker monogram, or the speaker's photo when one is set. |
| `TUTORIAL.md` | Which regions of this project each tutorial step quotes. |
| `DESIGN.md`, `PRODUCT.md` | The look and the purpose. |

## Routes

`/`, `/schedule`, `/sessions/{slug}`, `/speakers/{id}`, `/404.html`, `/calendar.ics`.

## Which Bevel features it uses

| Feature | Where |
| --- | --- |
| Datasets and loaders | Site (YAML), speakers (YAML), sessions (Markdown), sponsors (CSV), venue (TOML), announcements (JSON Lines) under `Data/`; `DataStartup.cs` |
| `[Reference]`, `[Unique]`, `[GroupByDate]` | `Session.Speaker`, speaker and session keys, the schedule grouped by day |
| Static routes | `MapStatic` for pages, per-item routes and the generated `/calendar.ics`, all in `Program.cs` |
| Typed links | `ISiteLinks` in pages and the calendar feed |
| Markdown | `SiteMarkdown.cs`, session bodies, `SpeakerCard` as a Markdown component |
| Structured data | `AddBevelStructuredData`: a WebSite node on every page and an Event node on session pages |
| Export | `--bevel-build`, `PathBase` and `SiteUrl` from `BEVEL_PATH_BASE` and `BEVEL_SITE_URL` |
| Dev tools | Built-in panels at `/_bevel` in Development |

## Known limits

- There is no search, sitemap, `robots.txt` or social cards. The tutorial's last page suggests them as next steps.
- `BEVEL_SITE_URL` defaults to `https://example.com`, so `/calendar.ics` URLs are placeholders until you set it.

## Components in Markdown (extra)

Not a tutorial step. `Components/SpeakerCard.razor` is marked `[MarkdownComponent]`, so a session body can place it with `<SpeakerCard Speaker="ada" />` on a line of its own. `Data/Sessions/closing-panel.md` does this for each panelist. See [Markdown components](https://khalidabuhakmeh.github.io/bevel/extensions/bevel-markdown/markdown-components/).

## Speaker photos

Speakers show a monogram tile by default. To use a headshot, put the file under `wwwroot/img/speakers/` and add an optional `photo` to the speaker in `Data/Speakers/speakers.yaml`:

```yaml
- id: ada
  name: Ada Okafor
  photo: /img/speakers/ada.jpg
```

Use a square image (about 400 px). The sample's speakers are fictional, so none ships with a photo.

## Photo credits

- Audience banner: [Kevin Gonzalez](https://unsplash.com/@typegon), [photo on Unsplash](https://unsplash.com/photos/audience-watching-speaker-on-bright-screen--NXNaE9lu6w) (`wwwroot/img/atmosphere.jpg`).
- Venue hall: [yanzheng xia](https://unsplash.com/@novaspark), [photo on Unsplash](https://unsplash.com/photos/empty-hall-with-brick-walls-and-patterned-carpet-3S1AgG4Mq-g) (`wwwroot/img/venue-hall.jpg`).

Both are used under the [Unsplash License](https://unsplash.com/license), downloaded once at 2000 px (banner, cropped) and 1600 px, converted to sRGB, re-saved without metadata and stored in the repository. Nothing loads from Unsplash at runtime. The photos are illustrative; they do not show the fictional venue or its speakers. Credits also appear in the site footer.
