# Design

Applies a **dark-first Live Rock Club & Gig Poster** visual world: warm tube-amp charcoal (`#11100F`), stage cream (`#F5EFE6`), stage crimson (`#C8321B`), and tungsten amber (`#E8A848`), toggling to a warm vintage gig-flyer light theme (`#F3ECE0` with `#B82A16`).

- **Typography:** Self-hosted `Oswald` (600–700, uppercase condensed poster display) paired with `DM Sans` body copy and `JetBrains Mono` for tour dates, catalog numbers, and track timings.
- **Photography & audio:** Six CC0 live concert and musician photographs from Wikimedia Commons / Unsplash (`wwwroot/img/hero-live.jpg`, `press-live.jpg`, `releases/*.jpg`), optimized via `Bevel.Images` into responsive WebP sets, plus three offline 4-second guitar power-chord WAV previews (`wwwroot/audio/*.wav`).
- **Brand mark:** `Components/BrandMark.razor` (standalone `wwwroot/img/logo.svg` and `favicon.svg`) renders a 12-inch vinyl disc spindle mark with a crimson center label and tonearm.
