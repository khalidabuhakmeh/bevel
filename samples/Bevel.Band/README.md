# Bevel.Band

A music and band site sample (*GLASS HARBOR*) featuring a warm, human, dark-first rock-and-roll live-club aesthetic, real concert photography, and a vintage gig-flyer light theme toggle.

## Run & export

```bash
dotnet run --project samples/Bevel.Band
ASPNETCORE_ENVIRONMENT=Production dotnet run --project samples/Bevel.Band -c Release -- --bevel-build
```

## Features used

- Multi-format `[DataSource]`: TOML (`band.toml`), Markdown (`Releases/*.md`), CSV (`tour.csv`), YAML (`merch.yaml`), JSONL (`press.jsonl`).
- Valid RFC 5545 calendar export (`/tour.ics`), JSON catalog (`/discography.json`), and shared `BevelFeed` mapped to RSS 2.0, Atom 1.0, and JSON Feed 1.1 with WAV enclosures.
- `Bevel.Pagefind` modal search (`Format` filter), `Bevel.Images` WebP variants (`480w`, `800w`, `1280w`), `Bevel.SocialCards` (`MinimalDark`), `Bevel.StructuredData` (`MusicGroup`, `MusicAlbum`, `Event`, `Breadcrumb`), `Bevel.Minify`, `Bevel.Editor`, and custom DevTools panel.

## Photo credits (CC0 via Wikimedia Commons / Unsplash)

- Wesley Tingey (`Red spotlights in Metro Music Hall`)
- Yvette de Wit (`Audience enjoying a concert`)
- Austin Neill (`Singer In Concert`, `Bearded guitar concert`)
- Hannah Rodrigo (`Concert crowd`)
- Bailey Zindel (`Band member introducing a song`)
