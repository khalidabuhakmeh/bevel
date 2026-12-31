# Design

Applies a dark-first Drafting Slate visual world for a developer-tool marketing page: slate background (`#0C1116`), chalk ink (`#F0F4F8`), electric chartreuse accent (`#B8F135`), and cyan-steel links (`#67D4F5`), toggling to a light architectural vellum theme (`#F5F7F4` with `#11161C` ink).

- **Typography:** Self-hosted `Bricolage Grotesque` (600–800 display headings), `IBM Plex Sans` body copy, and `JetBrains Mono` for CLI commands, benchmarks, and pricing figures.
- **Photography:** Two CC0 workstation photographs from Wikimedia Commons / Unsplash (`wwwroot/img/desk-setup.jpg`, `engineering-desk.jpg`), converted via `Bevel.Images` into responsive WebP sets.
- **Social cards:** Custom `SocialCardComponent` (`Components/MarketingSocialCard.razor`, `IncludeBaseStyles => false`) styled with `wwwroot/cards/card.css` and self-hosted fonts.
- **Brand mark:** `Components/BrandMark.razor` (standalone `wwwroot/img/logo.svg` and `favicon.svg`) renders a geometric plumb-bob alignment mark.
