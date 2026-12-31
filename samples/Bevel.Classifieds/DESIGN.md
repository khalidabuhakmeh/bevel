# Design

Applies a sunlit Civic Newsprint Broadsheet visual world for a local classifieds board: newsprint background (`#FAF9F5`), postal plum (`#6E1F46`), signal mustard stamps (`#F5D547` with `#151515` ink for `FREE`), and a dark charcoal mode (`#121113`).

- **Typography:** Self-hosted `Archivo` (600–800 utility grotesque display), `Figtree` body copy, and `JetBrains Mono` for prices, listing codes, and ZIP codes.
- **Photography:** Eight CC0 item photographs from Wikimedia Commons / Unsplash (`wwwroot/img/*.jpg`), converted via `Bevel.Images` into responsive WebP sets.
- **Social cards:** `SocialCardStyles.MinimalLight` extended with `wwwroot/cards/card.css`, postal plum top bar, mustard stamps, `Archivo` titles, and right-aligned item photography.
- **Brand mark:** `Components/BrandMark.razor` (standalone `wwwroot/img/logo.svg` and `favicon.svg`) renders a perforated bulletin-tag mark.
