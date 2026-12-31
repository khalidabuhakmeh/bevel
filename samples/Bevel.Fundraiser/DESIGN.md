# Design

Applies a warm Birch-Cream craft board visual world for a member-owned community fundraiser: birch cream (`#FBF8F2`), blueprint indigo (`#1D3557`), cedar-vermilion progress meter (`#B83A16` / `#C2411D`), and a dark oiled-walnut mode (`#12161E`).

- **Typography:** Self-hosted `Zilla Slab` (700 slab-serif display), `Public Sans` body copy, and `JetBrains Mono` for funding totals, tier amounts, budget shares, and dates.
- **Photography:** Four CC0 workshop photographs from Wikimedia Commons / Unsplash (`wwwroot/img/hero-woodshop.jpg`, `shop-tools.jpg`, `shop-wall.jpg`, `shop-lumber.jpg`), converted via `Bevel.Images` into responsive WebP sets.
- **Social cards:** Strongly typed `SocialCardComponent<FundraiserCardData>` (`Components/FundraiserSocialCard.razor`, `IncludeBaseStyles => false`) rendering a live funding bar beside right-aligned workshop photography via a two-layer CSS background split.
- **Brand mark:** `Components/BrandMark.razor` (standalone `wwwroot/img/logo.svg` and `favicon.svg`) renders an interlocking dovetail wood-joint mark.
