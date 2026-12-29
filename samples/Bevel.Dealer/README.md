# Bevel Motors — Inventory Dealer Sample

A classic-car and enthusiast inventory site built with Bevel. Styled as a Heritage Collector Showroom (Warm Alabaster, British Racing Green, Antique Brass, self-hosted `Fraunces` serif + `Inter` + `JetBrains Mono`), it demonstrates custom `IGrouper<TValue, TGroupValue>` groupers (`EraGrouper` and `PriceBandGrouper`), `<BevelImage>` responsive WebP photography, multi-point CSV inspection tables, live multi-facet filtering, 2-car spec comparison, and a payment estimator backed by `showroom.toml`.

All vehicles, prices, VIN masks, inspection logs, and showroom details are fictional placeholders. Nothing is for sale.

## Photo credits

Vehicle photographs live in `wwwroot/img/vehicles/*.jpg` and come from Wikimedia Commons (Public Domain and CC0, plus `File:1971_Datsun_240Z_bsj25.jpg` by Calreyn88 under CC BY 4.0).

## Run and export

```sh
# Live in Development at http://localhost:5013:
dotnet run --launch-profile "Dealer (run)"

# Static export into wwwroot/ (minified HTML/CSS, responsive WebP variants, social cards, Pagefind index):
dotnet run -c Release -- --bevel-build

# Skip downloading the Pagefind binary when offline:
Pagefind__Enabled=false dotnet run -c Release -- --bevel-build
```

## Make this yours in 5 minutes

| What to change | File |
| --- | --- |
| Showroom name, hours, address, APR/financing defaults | `Data/Showroom/showroom.toml` |
| Manufacturers / makes | `Data/Makes/makes.yaml` |
| Vehicles, specs, provenance, service stamps | `Data/Vehicles/*.md` |
| Decade and price-tier bucketing rules | `Data/Vehicles/VehicleGroupers.cs` |
| Multi-point inspection scores | `Data/Inspections/inspections.csv` |
| Recently sold archive ticker | `Data/Sales/recent-sales.jsonl` |
| Vehicle photographs | `wwwroot/img/vehicles/` |

## Routes

`/`, `/inventory`, `/vehicles/{slug}`, `/makes/{slug}`, `/styles/{slug}`, `/eras/{slug}`, `/price/{slug}`, `/showroom`, `/404.html`, `/inventory.json`, `/sitemap.xml`, `/robots.txt`, `/cards/home.png`, `/cards/vehicles/{slug}.png`.

## Bevel features used

| Feature | Where |
| --- | --- |
| Custom `IGrouper<int, string>` | `[GroupBy<EraGrouper>("Eras")]` and `[GroupBy<PriceBandGrouper>("PriceBands")]` in `Data/Vehicles/VehicleGroupers.cs` |
| Multi-format `[DataSource]` | TOML (`showroom.toml`), YAML (`makes.yaml`), Markdown (`Vehicles`), CSV (`inspections.csv`), JSONL (`recent-sales.jsonl`) |
| `[Reference]`, `[Unique]`, `[GroupByFlag]` | Vehicle → Make reference, unique stock numbers, Available/Sold flag grouping |
| Build-time validation & loader | `ValidateVehicle` processor (verifies vehicle photo exists), `InventoryStatsLoader` |
| `Bevel.Images` responsive WebP | `<BevelImage Src="@v.Image" />` generating `480w`, `800w`, and `1200w` WebP variants |
| `Bevel.Pagefind` | Modal search indexing vehicles with `Make`, `Era`, and `Body Style` filters |
| `Bevel.SocialCards` | `SocialCardStyles.MinimalLight` + `wwwroot/cards/card.css` (`Fraunces` + photo split) |
| `Bevel.StructuredData` | `CollectionPageNode`, `ItemListNode`, `ProductNode`, `OfferNode`, `BrandNode`, `BreadcrumbNode` with `Extra` vehicle fields |
| Markdown components | `<ServiceStamp />` inside vehicle provenance stories |
| Progressive enhancement | `wwwroot/js/dealer.js` (filter/sort + empty state, 2-car compare tray, payment estimator, copy inquiry ref) |
