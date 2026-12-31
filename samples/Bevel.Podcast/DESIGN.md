# Design

Applies the Bevel Sketch brand grammar (`design.sketch` and `docs/Bevel.Docs/DESIGN.md`) as a calm editorial podcast index and listening room.

- **Palette & restraint:** Exact `Bevel/*` light and `Bevel Dark/*` dark swatches with zero rounded corners, zero blur shadows, and zero gradients. Full 45° bevels are reserved strictly for the show cover and the primary play action so the listening experience stays quiet.
- **Editorial episode ledger:** The homepage pairs a compact show intro with an inline latest-episode player and a single-column hairline episode list (no loud poster wall or duplicate badges). Quiet Cream SVG episode illustrations (`wwwroot/img/episodes/ep-01.svg`–`ep-06.svg`) live in the episode detail sidebar.
- **Accessibility:** Native `<audio controls>` fallback, 5-sided bevel focus rings inside `clip-path`, `aria-pressed` and `aria-live` player announcements, monochrome deterministic guest monograms, and Pagefind modal search themed with CSS variables.
- **Brand mark:** `Components/BrandMark.razor` (standalone `wwwroot/img/logo.svg` and `favicon.svg`) renders a 45°-chamfered Citrine broadcast frequency emblem.
