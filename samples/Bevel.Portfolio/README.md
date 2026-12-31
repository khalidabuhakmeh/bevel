# Bevel.Portfolio

A studio art portfolio sample (*Sora Takahashi · Takahashi Ceramic Studio*) styled as a quiet clay-and-stone gallery monograph.

## Run & export

```bash
dotnet run --project samples/Bevel.Portfolio
ASPNETCORE_ENVIRONMENT=Production dotnet run --project samples/Bevel.Portfolio -c Release -- --bevel-build
```

## Features used

- Multi-format `[DataSource]`: YAML (`artist.yaml`, `series.yaml`), Markdown (`Works/*.md`), CSV (`exhibitions.csv`), JSONL (`press.jsonl`).
- Custom `IGrouper<int, string>` (`PeriodGrouper`), `IProcessor<Artwork>` (`ValidateWork`), `IBevelDataLoader<PortfolioStats>`, and `[MarkdownComponent]` (`<StudioNote />`).
- `Bevel.Images` WebP variants (`480w`, `800w`, `1200w`), `Bevel.SocialCards` (`MinimalLight`), `Bevel.StructuredData` (`VisualArtwork`, `Person`, `Breadcrumb`), `Bevel.Minify`, `Bevel.Editor`, custom DevTools panel, and `/catalog.json`.
- Progressive-enhancement medium/availability filters and native `<dialog>` lightbox viewer (`wwwroot/js/gallery.js`).

## Image credits

All six ceramic photographs are CC0 Public Domain Dedication Open Access works from The Metropolitan Museum of Art and the Rijksmuseum via Wikimedia Commons.
