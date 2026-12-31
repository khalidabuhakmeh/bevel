# Bevel.Fundraiser — Alder & Iron Community Woodshop

A crowdfunding / GoFundMe-style one-pager sample for [Bevel](https://getbevel.dev/). Uses a warm birch-cream palette (`#FBF8F2`), workshop blueprint indigo (`#1D3557`), cedar-vermilion progress meter (`#B83A16` / `#C2411D`), dark oiled-walnut mode (`#12161E`), and self-hosted `Zilla Slab`, `Public Sans`, and `JetBrains Mono`.

## Bevel features demonstrated

- **All 5 data formats:** `campaign.toml`, `milestones.yaml`, `tiers.yaml`, `backers.csv`, `budget.csv`, `Updates/*.md`, `faq.jsonl`.
- **Calculated campaign state:** `CampaignTotalsLoader` computes `$37,420 / $48,000 (78%)`, days left, and claimed spots per reward tier from `backers.csv`.
- **Strongly typed `SocialCardComponent<TData>`:** `FundraiserSocialCard.razor` renders a live progress bar from `FundraiserCardData` alongside the workshop photograph.
- **Markdown component:** `<MilestoneCallout />`.
- **Interactive progressive enhancement:** tier selection banner, copy campaign link, and backer wall amount filters (`wwwroot/js/fundraiser.js`).
- **Feeds & JSON:** `/campaign.json`, `/rss.xml`, `/atom.xml`, `/feed.json`.

## Photo attributions

All workshop photography is CC0 via Wikimedia Commons / Unsplash (EXIF/ICC stripped):
- `hero-woodshop.jpg` by Ian Schneider (`File:Woodworker in a workshop (Unsplash).jpg`)
- `shop-tools.jpg` by Igor Ovsyannykov (`File:Workshop Tools (Unsplash).jpg`)
- `shop-wall.jpg` by Mikael Kristenson (`File:Tools in order (Unsplash).jpg`)
- `shop-lumber.jpg` by Alex Jones (`File:Stacked wood planks (Unsplash).jpg`)
