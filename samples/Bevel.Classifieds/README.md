# Bevel.Classifieds — Neighborhood Exchange (Portland)

A local community listings and classifieds board sample for [Bevel](https://getbevel.dev/). Uses a civic newsprint broadsheet palette (`#FAF9F5`), deep postal plum (`#6E1F46`), signal mustard stamps (`#F5D547` with `#151515` ink for `FREE`), dark charcoal mode (`#121113`), and self-hosted `Archivo`, `Figtree`, and `JetBrains Mono`.

## Bevel features demonstrated

- **All 5 data formats:** `board.toml`, `categories.yaml`, `neighborhoods.csv`, `Listings/*.md`, `safety-tips.jsonl`.
- **Relationships & grouping:** `[Reference]` to Categories and Neighborhoods, `ListingPriceBandGrouper` (`IGrouper<int, string>`), `[GroupByFlag("Pricing", "Free", "ForSale")]`.
- **Pagination & search:** `MapStaticPaged` (`/all/page/{PageNumber}`) and Pagefind 1.6.0 modal search with `Category` and `Neighborhood` filters.
- **Interactive progressive enhancement:** multi-facet filter/sort bar, copy listing ID, and a `localStorage` Saved Watchlist drawer (`wwwroot/js/classifieds.js`).
- **Markdown component:** `<SafetyNote />`.
- **Feeds, JSON & Social Cards:** `/listings.json`, `/rss.xml`, `/atom.xml`, `/feed.json`, and item-photo social cards.

## Photo attributions

All item photography is CC0 via Wikimedia Commons / Unsplash (EXIF/ICC stripped):
- `steel-road-bike.jpg` by Johan Mouchet (`File:The red bike (Unsplash).jpg`)
- `direct-drive-turntable.jpg` by Samuel Zeller (`File:Orange vinyl and stylus (Unsplash).jpg`)
- `espresso-machine.jpg` by Jordan Whitt (`File:Industrial coffee machine (Unsplash).jpg`)
- `dreadnought-acoustic.jpg` by Gabriel Gurrola (`File:Acoustic guitar player in pale light (Unsplash).jpg`)
- `canon-film-camera.jpg` by Chris Lawton (`File:Vintage canon camera on wooden table (Unsplash).jpg`)
- `danish-oak-chair.jpg` by Hanif Mahmad (`File:Wonder chair (Unsplash).jpg`)
- `stanley-hand-plane.jpg` by The Patriot Woodworker (`File:Stanley 45 Combination Plane.jpg`)
- `backcountry-tent.jpg` by Sam X (`File:Green tent on a snow covered mountain (Unsplash).jpg`)
