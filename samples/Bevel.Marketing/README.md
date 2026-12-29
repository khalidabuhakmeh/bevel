# Bevel.Marketing — Plumb

A dark-first product marketing one-pager sample for [Bevel](https://getbevel.dev/). Uses a drafting-slate palette (`#0C1116`) with electric chartreuse (`#B8F135`) accents, a light vellum toggle (`#F5F7F4`), self-hosted `Bricolage Grotesque`, `IBM Plex Sans`, and `JetBrains Mono`, and a custom `SocialCardComponent` template.

## Bevel features demonstrated

- **All 5 data formats:** `product.toml`, `plans.yaml`, `benchmarks.csv`, `Changelog/*.md`, `faq.jsonl`.
- **Custom loader & validator:** `MarketingMetricsLoader` and `ValidateChangelog`.
- **Markdown component:** `<MetricDelta />` rendered inside changelog posts.
- **Custom `SocialCardComponent`:** `MarketingSocialCard.razor` (`IncludeBaseStyles => false`) with `wwwroot/cards/card.css` and self-hosted fonts.
- **Feeds & JSON:** `/rss.xml`, `/atom.xml`, `/feed.json`, and `/pricing.json`.
- **Interactive progressive enhancement:** copyable CLI install command, monthly/annual billing toggle, and team seat estimator (`wwwroot/js/marketing.js`).

## Photo attributions

All photography is CC0 via Wikimedia Commons / Unsplash (EXIF/ICC stripped):
- `desk-setup.jpg` by Norbert Levajsics (`File:Laptop on a neat desk (Unsplash).jpg`)
- `engineering-desk.jpg` by Luke Chesser (`File:Desk Setup (Unsplash).jpg`)
