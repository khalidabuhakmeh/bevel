# Design

Applies a **Heritage Collector Showroom** visual variation on top of Bevel's static publishing features: warm alabaster paper, British racing green showroom bands, antique brass accents, and `Fraunces` editorial serif headings paired with `Inter` body text and `JetBrains Mono` spec data.

- **Photography:** Six verified royalty-free Wikimedia Commons classic-car photographs (`wwwroot/img/vehicles/*.jpg`, 5 Public Domain/CC0 + 1 CC BY 4.0) optimized via `Bevel.Images` into responsive WebP sets (`480w`, `800w`, `1200w`). Attribution lives in the footer colophon.
- **Surfaces & hierarchy:** Subtle `4px` gallery framing, hairline `1px` borders, and soft showroom shadows keep focus on the real vehicle photography without heavy geometric frames. Filter bars, inline `<ServiceStamp>` records, and payment estimators stay quiet.
- **Buyer-accurate states:** Sold archive vehicles hide financing and lift-booking controls; `/showroom` carries the complete 5-category 100-point rubric and clickable appointment contacts.
- **Themes & contrast:** Light mode uses `#F6F4EF` alabaster and `#123128` British racing green; dark mode shifts to `#0F1513` carbon garage with `#D6A54B`/`#E2B45A` brass accents. All body and status text maintains WCAG ≥ 4.5:1 contrast.
- **Brand mark:** `Components/BrandMark.razor` (standalone `wwwroot/img/logo.svg` and `favicon.svg`) renders a British Racing Green and brass classic 3-spoke steering-wheel roundel.
