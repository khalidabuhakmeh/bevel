# Bevel.Charity — Cascadia Watershed Trust

A nonprofit transparency and conservation site sample for [Bevel](https://getbevel.dev/). Uses a warm field-journal newsprint palette (`#FAF7F0`), deep river-teal (`#0F4C5C`), Chinook ochre (`#A84A0C`), a dark river-night mode (`#0E1619`), and self-hosted `Newsreader`, `Work Sans`, and `JetBrains Mono`.

## Bevel features demonstrated

- **All 5 data formats:** `organization.yaml`, `board.toml` (wrapped `BoardFile`), `annual-report.csv`, `workparties.csv`, `Programs/*.md`, `dispatches.jsonl`.
- **Calculated 990 transparency:** `ImpactTotalsLoader` computes program efficiency and 5-year totals from `annual-report.csv`.
- **Markdown component:** `<ImpactStat />`.
- **Exports & feeds:** `/annual-report.csv`, `/financials.json`, `/workparties.ics` (RFC 5545), `/rss.xml`, `/atom.xml`, `/feed.json`.
- **Photo-backed social cards:** `Newsreader` + `Work Sans` left panel with right-aligned river and program photography.

## Photo attributions

All field photography is U.S. Federal Government Public Domain via Wikimedia Commons (EXIF/ICC stripped):
- `hero-river.jpg` by U.S. Forest Service - Pacific Northwest Region (`Winchuck River and Forest`)
- `volunteer-field.jpg` by National Park Service (`Volunteer planters using a planting bar`)
- `programs/riparian-canopy.jpg` by U.S. Forest Service - Pacific Northwest Region (`The Oregon Redwood Trail`)
- `programs/salmon-passage.jpg` by BLM Oregon & Washington (`Counting Fish on the Salmon River`)
- `programs/klamath-reconnection.jpg` by USFWS Pacific Southwest Region (`Lower Klamath River Restoration Project`)
- `programs/wetland-boardwalk.jpg` by U.S. Fish and Wildlife Service - Northeast Region (`Muddy Creek wetland restoration project`)
