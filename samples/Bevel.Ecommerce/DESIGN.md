# Design

World: a quiet boutique shelf. Warm paper, ink type, one citrine accent, high-key photography of blank white bottles on beige, grey and white. The Bevel cut (a 45-degree corner) appears once per photograph frame and once per button, nothing else. Fraunces carries the voice; Inter does the work.

## Mode

Persuade on the home page, Operate on cart and checkout, Read on product bodies and credits.

## Tokens

Defined as CSS custom properties at the top of `wwwroot/css/site.css`.

| Token | Light | Dark | Use |
| --- | --- | --- | --- |
| `--ink` | `#16161d` | | Text, borders, the demo strip, the footer |
| `--paper` / `--bg` | `#fbf8f2` | `#121216` | Page |
| `--cream` / `--surface` | `#f3ece0` | `#1b1b21` | Summary panels, image placeholders |
| `--sand` / `--line` | `#e4d9c6` | `#2f2f38` | Hairlines |
| `--graphite` / `--muted` | `#555560` | `#b4b1a9` | Secondary text (6.9:1 on paper) |
| `--citrine` | `#ffc21a` | same | Primary buttons, cart count, bevel edge, selection |
| `--citrine-deep` / `--accent-text` | `#7a4f00` | `#ffc21a` | The only accent that is safe as text |
| `--citrine-soft` / `--warn-bg` | `#fff0bd` / `#fff3cf` | `--warn-bg` `#36300f` | Soft citrine fills (order reference, warning notices) |
| `--ok-text`, `--danger-text` | `#1f6b4a`, `#a12b2b` | `#7fd9ae`, `#ff9d9d` | Status text |

Dark follows `prefers-color-scheme` and a masthead toggle (stored as `bevel-bottle.theme`). Citrine fills always carry ink text.

## Type

- Display: **Fraunces** (variable, roman and italic, latin subset), weight about 560, tracking -0.015em to -0.025em, balanced wraps. h1 at most 4.5rem. Italic is used for the ampersand in the wordmark and for the 404.
- Text: **Inter** (variable), 16px / 1.65. Product prose 19px / 1.7 at a 40rem measure.
- Numbers: Inter with `tabular-nums` for prices, quantities and totals.
- Both are SIL OFL 1.1, self-hosted, `font-display: swap`. There are no kickers above headings and no section numbers.

## The bevel

One top-right cut per frame, drawn with `clip-path` plus a 4px citrine strip along the diagonal (a gradient on `::after`). Photo frames cut 1.25rem (cards) to 3rem (hero, product). Buttons cut 0.75rem. Panels (`.cart-summary`) cut 1.75rem with no edge strip. No hard offset shadows, no outlines on frames. While a bevelled control has keyboard focus the clip is dropped so the focus ring is visible.

## Components

- **Product card**: no box. Image (4:5, bevelled), category link, title (stretched link), summary, price with size, compact add-to-cart. Titles clamp to two lines (reserved height) and the foot is pinned to the card bottom, so prices align across a row. A lone related product is capped at 22rem. Sold out: desaturated photo, an ink "Sold out" badge, a disabled button.
- **Buttons**: primary citrine on ink text; ghost has an inset 1.5px ink edge and a matching diagonal; quiet is a surface fill; `link-btn` for low-priority actions. Minimum height 2.5 to 2.875rem.
- **Quantity stepper**: one 1.5px bordered group, 2.75rem buttons, numeric input; the plus button turns citrine on hover.
- **Summary panel**: cream surface, totals as a definition list, a hint for free shipping.
- **Notices**: surface with a hairline; warnings use a pale citrine tint (`--warn-bg`) and a citrine border. Errors name the problem and the recovery.
- **Masthead**: sticky on wide screens (translucent with a blur), static below 44rem; wordmark, nav, Pagefind modal trigger, theme toggle, cart link with a count.

## Layout

76rem wrap, fluid gutter (`clamp(1rem, 4vw, 2.5rem)`). Product grid is `auto-fill, minmax(16.5rem, 1fr)`. Collections are three equal `minmax(0, 1fr)` columns from 48rem. The demo note is capped at 65ch. Hero and product pages are two columns from 60rem (on product pages the buy box is sticky and spans the photo and the details, so the right column never sits empty); cart from 56rem. Vertical rhythm: 3rem section padding, more above a heading than below it.

## Motion

One authored moment: the hero and product photos reveal with a clip-path unveil (0.9s, exponential ease-out). Cards zoom their photo 3.5% on hover. Buttons and nav underlines transition 0.2s. Everything is inside `prefers-reduced-motion: no-preference`.

## Accessibility

- Skip link, landmarks, one `h1` per page, breadcrumb `nav`, `aria-current`.
- Focus: 3px outline with 3px offset, theme-aware; cards show it on the whole card.
- Live regions: `#cart-live` announces adds, removals and failures; status text sits next to the control that caused it.
- Touch targets are at least 2.5rem; steppers and the theme toggle are 2.75rem.
- Contrast: ink on paper 17:1, graphite on paper 6.9:1, ink on citrine 11.1:1, citrine-deep on paper 6.7:1 (all measured).

## Imagery

Supliful's photographs from Unsplash only: bottles, capsules and softgels on beige, pale grey and white, with a little green. They are high-key, so the page is high-key. No illustration, no icons beyond the small authored set in `Components/Icon.razor` (1.6px stroke, round caps, 24px grid). Every photo has real alt text from front matter.

## Share cards

1200x630. A solid paper panel fills the left 570px; the product photo is full height and right-aligned behind its edge, so text never sits on a photo whatever the photo's ratio (a 3:2 photo loses its left edge under the panel). The Fraunces title (60px) and Inter description (26px) are capped at 456px wide; the description may use up to 4 lines (the engine ignores `--card-desc-lines`, so the clamp is a literal in `card.css`). Category and price chips stack above the site name in the bottom-left corner, under a citrine bar on top. Stylesheet: `wwwroot/css/card.css`. `EcommerceCardLayoutTests` renders all ten cards and checks the pixels.
