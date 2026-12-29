# The Facet Frequency — Podcast Sample

A podcast website built with Bevel. Episodes live in Markdown with chapters, transcripts, and guests; seasons live in YAML; show metadata lives in TOML; sponsors live in CSV. One shared feed builder (`PodcastFeed.cs`) generates RSS 2.0 (with real audio enclosures), Atom 1.0, and JSON Feed 1.1.

All show copy, guests, and sponsors are fictional. The audio file (`wwwroot/audio/facet-theme.wav`) is a 4-second synthesized chime for offline testing.

## Run and export

```sh
# Live in Development at http://localhost:5012:
dotnet run --launch-profile "Podcast (run)"

# Static export into wwwroot/ (minified HTML/CSS, WebP cover, social cards, feeds, Pagefind index):
dotnet run -c Release -- --bevel-build

# Skip downloading the Pagefind binary when offline:
Pagefind__Enabled=false dotnet run -c Release -- --bevel-build
```

## Make this yours in 5 minutes

| What to change | File |
| --- | --- |
| Show title, hosts, cadence, feed links | `Data/Show/show.toml` |
| Seasons | `Data/Seasons/seasons.yaml` |
| Guest profiles | `Data/Guests/guests.yaml` |
| Episodes, chapters, transcripts, audio paths | `Data/Episodes/*.md` |
| Sponsor slots and promo codes | `Data/Sponsors/sponsors.csv` |
| Audio files | `wwwroot/audio/` |
| Cover & episode SVG art | `wwwroot/img/show-cover.svg`, `wwwroot/img/episodes/` |

## Routes

`/`, `/episodes/page/{n}`, `/episodes/{slug}`, `/guests`, `/guests/{id}`, `/topics/{slug}`, `/seasons/{number}`, `/about`, `/404.html`, `/rss.xml`, `/atom.xml`, `/feed.json`, `/episodes.json`, `/sitemap.xml`, `/robots.txt`, `/cards/home.png`, `/cards/episodes/{slug}.png`.

## Bevel features used

| Feature | Where |
| --- | --- |
| `Bevel.Feeds` | Single `PodcastFeed.Build` mapped to `/rss.xml`, `/atom.xml`, and `/feed.json` with `BevelFeedEnclosure` |
| `MapStaticPaged` | `/episodes/page/{PageNumber}` paginated catalog (`pageSize: 4`) |
| Multi-format `[DataSource]` | TOML (`show.toml`), YAML (`seasons.yaml`, `guests.yaml`), Markdown (`Episodes`), CSV (`sponsors.csv`) |
| `[Reference]`, `[Unique]`, `[GroupBy]` | Season + optional Guests list references; Topics & Archive year grouping |
| `Bevel.Images` | `<BevelImage>` on `wwwroot/img/show-cover.png` producing responsive WebP variants |
| `Bevel.Pagefind` | Modal search in masthead indexing episode pages with `Season` and `Topic` filters |
| `Bevel.SocialCards` | `SocialCardStyles.Bevel` for show home and every episode |
| `Bevel.StructuredData` | `RawStructuredDataNode` (`PodcastSeries`, `PodcastEpisode`), `PersonNode`, `BreadcrumbNode` |
| Markdown components | `<PullQuote />` used directly in episode bodies |
| Progressive audio player | `wwwroot/js/player.js` enhancing native `<audio controls>` with seek, skip, speed, and chapter jumps |
