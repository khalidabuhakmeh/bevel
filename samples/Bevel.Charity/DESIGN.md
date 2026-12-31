# Design

Applies a warm Field-Journal Newsprint visual world for a watershed conservation nonprofit: newsprint canvas (`#FAF7F0`), river teal (`#0F4C5C`), Chinook ochre (`#A84A0C`), and a dark river-night mode (`#0E1619`).

- **Typography:** Self-hosted `Newsreader` (serif display with italics), `Work Sans` body copy, and `JetBrains Mono` for fiscal years, EIN, acreage, and budget figures.
- **Photography:** Six U.S. Federal Government Public Domain photographs via Wikimedia Commons (`wwwroot/img/hero-river.jpg`, `volunteer-field.jpg`, `programs/*.jpg`), converted via `Bevel.Images` into responsive WebP sets.
- **Social cards:** `SocialCardStyles.MinimalLight` extended with `wwwroot/cards/card.css`, `Newsreader` + `Work Sans`, and right-aligned river and program photography.
- **Brand mark:** `Components/BrandMark.razor` (standalone `wwwroot/img/logo.svg` and `favicon.svg`) renders a circular watershed contour emblem.
