# Design

The look of the Bevel docs site. It extends the Bevel brand system ([`design.sketch`](../../design.sketch) and the sample blog's [DESIGN.md](../../samples/Bevel.SampleBlog/DESIGN.md)): paper and ink, one bright citrine, and a 45-degree bevel cut on the top-right corner of every panel. The docs site is calmer than the sample blog. Whimsy lives in the home hero (the gem) and the cards. Article pages stay plain: Inter, a 40rem measure, flat paper.

Mock-ups live on the **Docs** page of [`design.sketch`](../../design.sketch) (open it in Sketch). Artboards: Home (desktop, light and dark), Article (desktop, three columns, light and dark), Article and nav drawer (mobile, light and dark), and a Component sheet (light and dark).

Copy in every mock speaks to the reader in the second person ("You add a post…"). Citrine is never used as text color on paper.

## Colors

Every color is a Sketch Color Variable (swatch). Mocks never use raw hex. Dark values are the sample blog's dark palette plus the extra surfaces the docs need (alert tints, warning/caution accents).

| CSS custom property | Role | Light | Dark | Sketch swatch (light / dark; groups `Bevel` and `Bevel Dark`) |
|---|---|---|---|---|
| `--bg` | Page background | `#FBF6EE` | `#16161D` | Paper / dark Bg |
| `--text` | Body text, headings, icons | `#16161D` | `#FBF6EE` | Ink / dark Text |
| `--surface` | Code, cream cards, active nav row, tabs, TRY body | `#F2EADC` | `#22222B` | Cream / dark Surface |
| `--surface-raised` | Search box, header buttons, WARNING body | `#FFFFFF` | `#22222B` | White / dark Surface |
| `--band` | Alternate home section background (`.home-section--alt`), a half-step from `--bg` toward `--surface` | `#F6F0E5` | `#1C1C24` | Paper Band / dark Band |
| `--line` | Hairlines, tree guides, sidebar rule | `#E4DACA` | `#34343F` | Line / dark Line |
| `--muted` | Secondary text, line numbers, meta | `#5B5B66` | `#AAAAB6` | Graphite / dark Muted |
| `--edge` | Bevel border color | `#16161D` | `#FBF6EE` | Ink / dark Text |
| `--shadow` | Hard bevel shadow | `#16161D` | `#4A4A58` | Ink / dark Shadow |
| `--accent` | Citrine: buttons, underlines, active bars, chips, TRY rail | `#FFC21A` | `#FFC21A` | Citrine (both) |
| `--accent-tint` | Highlighted lines, active rows, TL;DR panel, IMPORTANT body | `#FFEAA6` | `#3D3414` | Citrine Light / dark Citrine Tint |
| `--on-accent` | Text and icons on citrine, mint, warning, brick-dark | `#16161D` | `#16161D` | Ink (both) |
| `--snippet-bg` | TL;DR snippet, ink button, footer | `#16161D` | `#0D0D12` | Ink / dark Footer |
| `--snippet-text` | Text on `--snippet-bg` | `#FBF6EE` | `#FBF6EE` | Paper (both) |
| `--snippet-muted` | Comments on `--snippet-bg` | `#AAAAB6` | `#AAAAB6` | dark Muted (both) |
| `--mint` | TIP rail, diff `+` bar, "New" badge | `#2FD18B` | `#2FD18B` | Mint (both) |
| `--mint-tint` | TIP body, diff `+` row | `#D6F5E7` | `#123A2B` | Mint Tint / dark Mint Tint |
| `--warning` | WARNING rail | `#C77A00` | `#E88F00` | Citrine Deep / dark Warning |
| `--brick` | CAUTION rail, diff `-` bar | `#B4412F` | `#FF8F7D` | Brick / dark Brick |
| `--brick-tint` | CAUTION body, diff `-` row, "Deprecated" badge | `#F6E0DA` | `#3F1E19` | Brick Tint / dark Brick Tint |
| `--scrim` | Behind the nav drawer | `#16161D` at 60% | `#16161D` at 70% | Ink + layer opacity |

New swatches added in `design.sketch`: dark Bg, `Text`, `Surface`, `Line`, `Muted`, `Citrine Tint`, `Shadow`, `Footer`, `Mint Tint`, `Brick Tint`, `Brick`, `Warning`, plus light Mint Tint and Brick Tint.

Notes:

- Citrine Deep (`#C77A00`) is a fill only (WARNING rail). Text on it is ink.
- Dark brick is lighter (`#FF8F7D`) because `#B4412F` on `#16161D` is only about 2.6:1. The CAUTION rail icon is ink in dark and paper in light.
- Light theme is the default. Dark follows `prefers-color-scheme`, and the header toggle writes `localStorage.theme` and sets `data-theme="light|dark"` on `<html>` before first paint (same mechanism as the sample blog). Put the dark values under `:root[data-theme="dark"]` and under `@media (prefers-color-scheme: dark) { :root:not([data-theme="light"]) { … } }`.

### Contrast (WCAG 2.x, computed from the hex values above)

Every body and label pairing in the mocks is at least 4.5:1.

| Pairing | Ratio |
|---|---|
| Light: ink on paper | 16.7 |
| Light: ink on cream | 15.1 |
| Light: graphite on paper | 6.2 |
| Light: graphite on cream | 5.6 |
| Light: ink on citrine light | 15.1 |
| Light: ink on citrine | 11.1 |
| Light: ink on mint | 9.1 |
| Light: ink on citrine deep | 5.3 |
| Light: paper on brick | 5.2 |
| Light: ink on mint tint / brick tint | 15.5 / 14.2 |
| Dark: paper on bg | 16.7 |
| Dark: paper on surface | 14.7 |
| Dark: muted on bg | 7.8 |
| Dark: muted on surface | 6.9 |
| Dark: paper on citrine tint | 11.5 |
| Dark: paper on mint tint / brick tint | 11.7 / 13.8 |
| Dark: ink on warning | 7.2 |
| Dark: ink on dark brick | 8.1 |
| Dark: citrine on bg (underline, active bar) | 11.1 |
| Dark: paper on footer | 18.0 |
| Label pill, light: graphite on cream (neutral) / ink on citrine tint (accent) / ink on mint (new) / ink on brick tint (caution) | 5.6 / 15.1 / 9.1 / 14.2 |
| Label pill, dark: muted on surface (neutral) / paper on citrine tint (accent) / ink on mint (new) / paper on brick tint (caution) | 6.9 / 11.5 / 9.1 / 13.8 |

Forbidden pairings (they fail): citrine text on paper (1.5), citrine deep text on paper (3.1), paper text on dark brick (2.1). Lines, shadows and hairlines are decoration, not text, and are not held to 4.5:1.

## Typography

- **Inter** (variable, self-hosted, weights 400-900, optical-size axis 14-32) for display and body.
- **JetBrains Mono** (400, 700, self-hosted) for code, eyebrows, tags, meta and line numbers.
- Both SIL OFL 1.1. `font-display: swap`. Set the Inter optical size to the font size, clamped to 14-32.

| Token | Face | Size / line-height | Weight | Tracking | Used for |
|---|---|---|---|---|---|
| `display` | Inter | 88 / 90 | 900 | -0.02em | Home hero h1 |
| `h1-section` | Inter | 48 / 54 | 900 | -0.02em | Home section titles, sheet title (44/50) |
| `h1` | Inter | 52 / 56 | 900 | -0.02em | Article title (mobile: 38 / 42) |
| `h2` | Inter | 32 / 38 | 800 | -0.02em | Article section heading |
| `card-title` | Inter | 24 / 28 | 800 | -0.017em | Card title (art 22 for prev/next, steps) |
| `h3` | Inter | 22 / 28 | 700 | 0 | Subsection, step title |
| `lead` | Inter | 21-22 / 32-34 | 500 | 0 | Intro paragraph, in `--muted` |
| `body` | Inter | 18 / 29 | 400 | 0 | Article text (mobile 17 / 27) |
| `body-sm` | Inter | 16 / 24-25 | 400 | 0 | Card text, alert text, step text (17 / 26) |
| `nav` | Inter | 15-16 | 500 / 700 | 0 | Sidebar items, TOC, header links (600) |
| `meta` | Inter | 14 / 20 | 400 | 0 | Search result excerpt |
| `code` | Mono | 14 / 26 | 400 | 0 | Code blocks (TL;DR snippet 15 / 24) |
| `code-inline` | Mono | 16 | 400 | 0 | Inline code, on `--surface`, no cut |
| `tag` | Mono | 13 | 700 | 0 | Badges, chips (12 for `DOCS` chip) |
| `label` | Mono | 12 | 700 | 0.08em | Alert labels, prev/next labels, UPPERCASE |
| `breadcrumb` | Mono | 13 | 400 | 0 | Breadcrumb, in `--muted` |

**Display tracking.** Never tighter than -0.02em at display sizes (`display`, `h1-section`, `h1`). Black-weight Inter at -0.03em closes up letter pairs. `h2` and `card-title` already sit at or looser than -0.02em; keep them there.

Links are `--text` with a 2px `--accent` underline, offset 0.22em so it clears descenders. Hover thickens the underline to 3px and adds no background. One hover cue per link: text links use the underline, navigation rows (sidebar, TOC) use a row fill and carry no underline, never both. Keep the underline: it is the only cue that separates a prose link from body text. There are no eyebrows or kickers above headings; the breadcrumb carries location.

## Spacing scale

4px base. Tokens: `--s-1` 4, `--s-2` 8, `--s-3` 12, `--s-4` 16, `--s-5` 20, `--s-6` 24, `--s-8` 32, `--s-10` 40, `--s-12` 48, `--s-16` 64, `--s-18` 72.

| Use | Value |
|---|---|
| Page gutter, desktop | 40 (`--s-10`) |
| Page gutter, mobile | 20 (`--s-5`) |
| Header height | 72 desktop, 68 mobile |
| Gap between the 3 columns | 72 |
| Between article blocks (alert, code, panel) | 24-28 |
| Before an `h2` | 40-48 |
| Card padding | 24 |
| Card grid gap | 32 |
| Alert padding | 16-20 (rail 46 wide) |
| Code block padding | 16 vertical, 26px line, 48px title bar |
| Sidebar row | 44 (section), 38 (child) |
| TOC row | 34 |

## Layout widths

| Token | Value |
|---|---|
| `--max` (page) | 1440 (full-bleed header and footer, content padded 40) |
| `--sidebar` | 280 (inside a 320 column with the 40 gutter; a 1px `--line` rule on its right) |
| `--measure` | 640 (40rem), the article text column |
| `--rail` | 296, the "On this page" column |
| Column gap | 72 |
| Home cards | 3 columns, 432 wide, 32 gap |
| Mobile content | 350 (390 viewport minus 2 x 20) |
| Mobile drawer | 334 wide plus a 6px hard shadow, full height |

Desktop grid: `280px 640px 296px`, centered in 1360 (40 + 280 + 72 + 640 + 72 + 296 + 40 = 1440). The page has one scroll: the sidebar flows with the content and stretches the full row so its divider reaches the footer. The header and the rail (ToC, "Back to top", sponsor card) are sticky; the rail only scrolls on its own if it is taller than the window. The mobile drawer keeps its own scroll.

## Breakpoints

| Name | Range | Layout |
|---|---|---|
| `xl` | 1280 and up | Three columns: sidebar, article, "On this page" rail |
| `lg` | 1024-1279 | Two columns: sidebar and article. The rail collapses into a bevel "On this page" disclosure above the article body |
| `md` | 768-1023 | One column. Sidebar becomes the drawer. Cards in 2 columns |
| `sm` | below 768 | One column, 20 gutters, h1 38px. Prev/next stack. Cards in 1 column. Header shows menu, logo, search and theme buttons |

The mocks show `xl` (1440) and `sm` (390).

## The bevel

A bevel is a 45-degree cut on the **top-right corner only**. All other corners are square. A hard, un-blurred offset shadow sits behind it. There is **one shared recipe** in `wwwroot/css/site.css` ("The bevel"). It covers `.bevel`, alerts, cards, prev/next links, file trees, the TL;DR box, buttons, the search trigger, icon buttons and code blocks (`.code-block`).

Inputs (custom properties): `--cut` (cut size), `--bw` (border width), `--sh` (shadow offset), `--fill`, `--edge`, `--shade`, `--ring`, `--ring-color`. Set them on the component; defaults sit in a zero-specificity `:where()` rule.

How it works:

1. A `clip-path` polygon draws one silhouette that includes the shadow: `(0 0) (100%-cut 0) (100%+sh, cut+sh) (100%+sh, 100%+sh) (sh, 100%+sh) (sh, 100%) (0 100%)`.
2. The shadow is a plain `box-shadow: inset 0 0 0 ring ring-color, sh sh 0 shade`. Because the shadow offset runs along the same 45-degree line as the cut, the clip's diagonal is the cut edge of the box and of its shadow. Border, fill and shadow therefore share one bevelled outline.
3. The diagonal border (and any inner focus ring) is drawn by an `::after` corner overlay above child strips so no child background ever cuts off the bevel line.

Do not paint a page-colored triangle over the corner. It breaks on other backgrounds and in dark mode, and the shadow shows as a bar beside the cut. While keyboard-focused, full-bevel items keep the `clip-path` silhouette and draw a 5-sided inner focus ring (`--ring`) with an accented bevel shadow (primary Citrine buttons use `--bg` for contrast on the fill). Quiet-tier and flat elements keep the square outline.

| Element | Cut | Border | Hard shadow | Fill |
|---|---|---|---|---|
| Hero gem panel | 40 | 3 | 8 | `--accent-tint` |
| Card | 24 | 3 | 6 | `--bg` and `--surface`, alternating |
| TL;DR panel | 24 | 3 | 6 | `--accent-tint` |
| Search results | 20 | 3 | 6 | `--bg` |
| Prev/next card | 20 | 3 | 5 | `--bg` (previous), `--surface` (next) |
| Mobile prev/next | 18 | 3 | 5 | same |
| Button | 14 | 3 | 5 | primary `--accent`, secondary `--bg`, ink `--snippet-bg` |
| Code block | 16 | 3 | 5 | `--surface` |
| Search input | 14 (header 12) | 3 (header 2) | 5 (header 4) | `--surface-raised` |
| Alert | 16 | 2 | 4 | per alert body |
| Sponsor card | 16 | 2 | 4 | `--bg`, ink badge strip |
| File tree | 16 | 2 | 4 | `--surface` |
| Header icon button, copy button | 8-10 | 2 | 3-4 | `--surface-raised` / `--bg` |
| Step number tile | 10 | 2 | 3 | `--accent` |
| Card icon tile | 10 | 2 | 0 | `--accent` |
| Tag / badge | none in the mock (square, 2px border); production uses an 8 cut with no shadow | 2 | 0 | per badge |

Border and edge color is `--edge` (ink in light, paper in dark). Shadow color is `--shadow`.

Interaction (production, `prefers-reduced-motion: no-preference` only): hover lifts -2px/-2px and grows the shadow by 1-2px. Press moves +3px/+3px and shrinks the shadow to 2px. Focus uses the unified `--focus` token: a single `3px` Citrine ring in Dark mode (and on dark/ink bands) or Ink in Light mode (and on Citrine bands like the deploy bar). Full-bevel items keep their 45-degree silhouette and show a 5-sided beveled focus frame (pure Citrine in Dark mode, Ink border + `3px` Citrine inner ring in Light mode; primary Citrine CTAs use a `--bg` inset ring).

No blur shadows, no gradients, no rounded corners. The only radius in the system is none.

## Section tones

Home sections come in three tones. Pick one per section in `Pages/HomePage.razor` (`Tones`); the hero is always `--bg`.

| Tone | Class | Background | Use |
|---|---|---|---|
| Plain | none | `--bg` | Default |
| Band | `.home-section--alt` | `--band` | A subtle step to give the scroll rhythm (How it works, A peek at the code) |
| Ink | `.home-section--ink` | Light `#16161D` (`--snippet-bg`), dark `#0D0D12` | The two strong beats: the testimonials and "See what people build" |

Ink inverts the section to the dark palette in **both** themes, like the footer. The class re-scopes the dark tokens so headings, muted text, prose links and inline code render correctly with no per-component rules. In dark mode the ink band is the deeper `#0D0D12` (the dark `--snippet-bg`), not `#16161D`, so it still reads as a step against the page. Home order: hero, How Bevel works (band), Testimonials (ink), Start here, See what people build (ink), A peek at the code (band), footer. Cards inside an ink section (testimonials, showcase items) are paper with ink text in light mode, so they pop; the testimonial bevel gets a citrine hard shadow (the gray `--shadow` disappears on `#16161D`), and showcase items hover with a citrine border. In dark mode they keep the `#22222B` surface, a paper edge and the gray shadow. Highlight marks stay ink on citrine (11.1:1). The `design.sketch` swatches for `--band` and the ink tone are not updated yet.

## Surface tiers

Not every panel earns the full bevel. On a dense article page, a hard shadow on every code block, alert and card competes with the text. Surfaces have two tiers.

| | Full bevel | Quiet |
|---|---|---|
| Use for | Home hero, the primary cards on landing and section pages, primary CTAs (the filled `--accent` button), the TL;DR panel | Code blocks, alerts, file trees, cards and prev/next links on article pages |
| Cut | Per the table above (14-40) | 0 (square, no `clip-path`) |
| Border | 3px `--edge` | 1px `--line` |
| Hard shadow | 6-8 `--shadow` (buttons 5) | none (`--sh: 0`) |
| Fill | Per the table above | `--surface` (code blocks, file trees, cards) or the alert body tint |
| Hover | Lift -2px/-2px, grow shadow 1-2px | Border becomes `--muted`. No movement |

Rules:

- **Tier by context, not by component.** A card is full bevel on `/` and section index pages (`SectionLanding`), and quiet inside an article. One page shows at most a few full-bevel surfaces, so they read as the primary actions.
- **Quiet surfaces keep their meaning.** Alerts keep the 46px rail, icon and text label. The rail replaces the 2px edge on its side; the other three sides use the 1px `--line` hairline. Code blocks keep the title bar, copy button and the 1px `--line` rule under the bar.
- **The sponsor card is the one deliberate full-bevel accent** in the article rail. It is the only brand flair on an article page, so keep it small and keep everything else on the page quiet.
- **Secondary and ink buttons** (`--bg` and `--snippet-bg` fills) use the quiet tier except when they sit beside a primary CTA in a hero, where they match it.
- **Implementation.** A modifier on the shared recipe (`.bevel--quiet`, or a `--tier: quiet` set by the page layout) sets `--cut: 0; --bw: 1px; --sh: 0; --edge: var(--line)`. It uses the existing inputs. Add no new colors. Focus styling is unchanged.
- **As shipped.** The quiet rules live at the end of `site.css` (doubled selectors lift them over the component rules). Code blocks, alerts, file trees, prev/next links and the `btn--plain`/`btn--ink` buttons are always quiet. Cards are quiet inside `article.doc--article` (a `page` doc) and full bevel on the home page and section/folder landings. Code blocks keep their `--cb-bg` fill (equal to `--surface` in light, one step darker than `--surface` in dark) so the syntax palette contrast stays verified. Hero terminal block is quiet too.

## Components

- **Header**: gem + `Bevel` wordmark (Inter 900 24) + `DOCS` citrine chip, nav (`Docs`, `Blog`, `GitHub`; active link has a 3px citrine underline), a compact bevel search button (`Search` label + `⌘K` keycap, `--surface-raised` fill with `--bg` keycap and hover/press bevel motion), an RSS icon button (`rss_feed` in `--muted` at rest and `--warning` on hover and focus; links to `/blog/rss.xml`, accessible name "Blog RSS feed"; hidden below 768 where the footer link remains), a sponsor icon button (`favorite` heart, outline (FILL 0) in `--muted` at rest and `--brick` on hover and focus, so it stays quiet until the reader reaches for it; links to GitHub Sponsors, accessible name "Sponsor Bevel on GitHub"; hidden below 768 where the footer link remains), theme toggle button. 1px `--line` bottom rule. Dark mode: the gem's ink outline disappears on `--bg`, so the production site should use `Logo/Gem Line` or put the gem on a small paper chip.
- **Sidebar**: 9 sections in this order: Get started, Content & data, Pages & routing, Build & deploy, Extensions, Recipes, Reference, Help, Community. Each has an icon and a chevron. The open section gets a `--surface` row, a 2px `--line` guide for its children, and the active child has a 4px `--accent` bar plus an `--accent-tint` row with weight 700.
- **Label pill** (front matter `label`, `labelTone`: `neutral`, `accent`, `new`, `caution`, `ink`; Data/DocsBuild.cs validates, DOCS034 and DOCS035): square, uppercase mono 10 (sidebar `.nav-label`, extends `.badge-mini`), inline-flex and nowrap, 1px border in the fill color (`--line` for neutral). Tones: neutral `--surface` + `--muted`, accent `--accent-tint` + `--text`, new `--mint` + `--on-accent`, caution `--brick-tint` + `--text`, ink `--text` + `--bg` (inverted, flips with the theme; about 17:1; used by Advanced). On the active row an accent pill fills solid `--accent` + `--on-accent` so it does not vanish into the `--accent-tint` row. The pill sits at the right edge of the row (`.nav-title` takes the rest), aligned to the title's first line. The same label shows as a full-size `.badge.badge--label-*` in the meta row under the H1. In the sidebar a visually hidden ", " precedes the pill, so the link name reads "Build a conference site, Tutorial". Breadcrumb and prev/next keep the plain title.
- **Article**: quiet mono breadcrumb, h1 (reading scale, no underline bar), lead, meta row only when meaningful (label, Since > 0.1, Experimental, and a muted "Updated Dec 8, 2026" `<time>` from the last git commit of the source; diagnostics: severity · code · Since), **TL;DR panel** first, then content, then `## Related`/`## Next` link lists as compact outlined rows (`.link-rows`: leading `article` page icon, no arrow, deduplicated against prev/next; arrows belong only to the pager), then prev/next (the first page has no Previous and the last has no Next; each empty column gets a flat **start/end panel**: 1px dashed `--muted` border, transparent fill, no bevel, no arrow, so it never reads as a link. Gem on a small paper chip (`--snippet-text` with a `--line` border, so the ink outline shows in dark mode), mono label "Press start" or "Level complete", title 18/24 700, muted text; the end panel carries one underlined "Star Bevel on GitHub" link with a leading `star` icon. Below 768 the real card comes first and the start panel moves after it. The gem tilts on hover under `no-preference` only), then a single muted footer row ("Edit this page on GitHub", "Report a problem"), then footer.
- **"On this page" rail**: a header row with the title (`toc` icon) on the left and a compact "Edit" link (`edit` icon, Inter 500 13, `--muted`, accessible name "Edit this page on GitHub") on the right; on hover and focus it turns `--text` with a 2px `--accent` underline. Under it a 2px `--line` rule, the active item has a 4px `--accent` bar and weight 700, others are `--muted`. A page with no headings still shows the header row with the edit link. Mobile: a plain disclosure row with hairline borders, no bevel.
- **Sponsor card**: the "Built with bevel" badge as a small full-bevel accent below the ToC in the rail (32 gap; alert geometry: cut 16, 2px `--edge`, 4px `--shadow`, `--bg` fill, on the shared `.bevel` recipe). An ink badge strip (40 tall, `--snippet-bg` with `--snippet-text`, padding 0 16) holds the gem (16x21), the label "SPONSOR BEVEL" (Mono 700 12, 0.08em, uppercase) and a `favorite` heart (18) in dark `--brick` `#FF8F7D` on the right, like the footer. The strip repeats the recipe's diagonal edge so the cut keeps its border in dark mode. The body (padding 16-20) has the title (h2, Inter 800 18/24, -0.01em, `--text`), the text (Inter 14/21, `--muted`) and a full-width primary citrine button (cut 10, 2px border, 3px shadow, 36 tall, Inter 600 14, ink text, trailing `arrow_forward`). Motion, only under `prefers-reduced-motion: no-preference`: on hover or focus-within the gem tilts (`rotate(-8deg) scale(1.08)`, 180ms) and the heart beats once (1 to 1.15 to 1); the button keeps the standard lift and press. No looping animation. The message depends on the page (`Data/Sponsor/sponsor.yml`, see CONTRIBUTING-DOCS.md). Wide and tool layouts have no rail, so no card.
- **Footer**: `--snippet-bg` band, gem, "Bevel docs", mono tagline "Razor in. Plain HTML out. Built with Bevel.", links with citrine underlines; the last link is "Sponsor" with a small outline `favorite` heart in `--snippet-muted` that turns `--brick` on hover (use dark `--brick` `#FF8F7D` on the footer).
- **Nav drawer** (mobile): 334 wide, `--bg`, 3px edge border and a 6px hard `--shadow` on the right, scrim over the rest, close button top right, search input, the same sidebar list, theme toggle pinned at the bottom.
- **Code block**: 48px title bar (file icon, filename in Mono 700 14, language label in `--muted`, copy button), a 1px `--line` rule under it, then a line-number gutter (52 wide, `--muted`, right-aligned, 1px `--line` rule). Lines are 26px tall. Highlighted lines: a full-row `--accent-tint` fill with a 1px hairline above and below (`--cb-mark`) and a bold line number, no side stripe. Diff lines: `+` on `--mint-tint` and `-` on `--brick-tint`, each with a 1px hairline above and below in `--mint` / `--brick`. The `+` and `-` signs are real characters (Mono 700), so diffs never rely on color alone. Code text stays `--text`; only comments use `--muted`. The token palette for syntax highlighting is chosen in the highlighting task and must keep 4.5:1 on `--surface`.
- **Tables**: Inter 15/22, `2px` `--edge` header rule, `1px` `--line` row dividers, unbroken single-line inline code tokens (`white-space: nowrap`, Mono 0.875em). Short headers stay single-line; prose columns (`col-prose`) hold a `15rem` minimum width so descriptions stay readable instead of collapsing into narrow strips. Tables that fit stay unframed; overflowing tables (`.table-frame[data-overflow="true"]`) get a quiet `1px` `--line` frame, a sticky `--surface` top scroll bar (Mono 11 label, live flat citrine progress track, square `←`/`→` step buttons), full-height 4px flat `--accent` edge indicators on clipped sides (no gradients/blur), and a flat square scrollbar.
- **Tabs**: 46px bar, 2px `--line` rule; the active tab has a `--surface` fill, a 5px `--accent` bottom bar and weight 800; inactive tabs are `--muted`. The panel is a titleless code block.
- **Steps**: 44px `--accent` bevel tile with `01`, `02`… in Mono 700, a 2px `--line` connector, title in `h3`, text in `body-sm`.
- **File tree**: Mono 15 on `--surface`, 32px rows, 24px indent, 1px guides, the highlighted row uses an `--accent-tint` fill and weight 700 (no side stripe), with an optional right-aligned mono note.
- **Search**: focused input shows a 6px `--accent` ring behind the bevel. Results panel: breadcrumb in Mono 12 `--muted`, title in Inter 700 17 with the matched prefix on an `--accent` mark (ink text), excerpt in 14 `--muted`. The active row has an `--accent-tint` fill and a 5px `--accent` bar. Footer row shows `↑ ↓ move  ↵ open  esc close`.
- **Badges**: `Since 1.2` (`--surface`, icon `history`), `Experimental` (`--accent-tint`, icon `science`), `New` (`--mint`, icon `new_releases`), `Deprecated` (`--brick-tint`, icon `block`). Mono 700 13, 2px edge, icon plus text, never color alone.

## Alert mapping

Six alert kinds. Every alert has a colored icon rail, an icon, and an uppercase mono **text label**, so meaning never depends on color alone. The label and body text always use `--text`.

| Kind | Icon (Material Symbols Rounded) | Rail, light | Rail icon, light | Body, light | Rail, dark | Rail icon, dark | Body, dark |
|---|---|---|---|---|---|---|---|
| `NOTE` | `info` | Ink | paper | Cream | dark Text | ink | dark Surface |
| `TIP` | `lightbulb` | Mint | ink | Mint Tint | Mint | ink | dark Mint Tint |
| `IMPORTANT` | `priority_high` | Citrine | ink | Citrine Light | Citrine | ink | dark Citrine Tint |
| `WARNING` | `warning` | Citrine Deep | ink | White | dark Warning | ink | dark Surface |
| `CAUTION` | `dangerous` | Brick | paper | Brick Tint | dark Brick | ink | dark Brick Tint |
| `TRY` (label "Try it") | `play_arrow` | Citrine | ink | Cream | Citrine | ink | dark Surface |

Markdown source maps to GitHub-style alerts: `> [!NOTE]`, `> [!TIP]`, `> [!IMPORTANT]`, `> [!WARNING]`, `> [!CAUTION]`, plus the docs-only `> [!TRY]` (an action callout: "do this now", citrine like the primary buttons, on the info surface). Geometry: 16 cut, 2px edge, 4px shadow, a 46px rail running the full height inside the border, label at 20px from the rail (Mono 700 12, 0.08em), body Inter 16 / 25.

## Icons

Google Material Symbols **Rounded** (Apache 2.0), unfilled (`FILL` 0), weight 400, grade 0, rendered through the font ligature (`<Icon Name="search" />`). Optical size 24 by default; 20 for small inline icons; 18 inside tags and the copy button; 22 in the sidebar and code title; 36 for the hero sparkle. Decorative icons get `aria-hidden="true"`; icon-only buttons get an `aria-label`. Vendored as a subset woff2 (`wwwroot/fonts/material-symbols-rounded.woff2`), the same way as the sample blog. The names in the subset are listed in `wwwroot/fonts/material-symbols.icons.txt`; add a name there and run the [icon fetch script](../../eng/fetch-icons.sh) (see CONTRIBUTING-DOCS.md, "Adding an icon"). The build and `IconManifestTests` reject unknown names.

| Area | Icons |
|---|---|
| Header | `search`, `rss_feed`, `favorite`, `dark_mode`, `light_mode`, `menu`, `close` |
| Sidebar sections | Get started `rocket_launch`, Content & data `dataset`, Pages & routing `alt_route`, Build & deploy `construction`, Recipes `menu_book`, Reference `code`, Help `help`, Community `groups` |
| Sidebar state | `expand_more`, `chevron_right` |
| Article | `home` (breadcrumb), `edit` (edit on GitHub), `arrow_back`, `arrow_forward`, `history` (since), `science` (experimental), `new_releases`, `block` |
| Rail | `toc`, `edit`, `favorite`, `arrow_forward`, `bug_report`, `arrow_upward` |
| Code | `description` (file title), `content_copy` (copy), `check` (copied state, production) |
| File tree | `folder`, `folder_open`, `description`, `data_object`, `code` |
| Alerts | `info`, `lightbulb`, `priority_high`, `warning`, `dangerous` |
| Home | `auto_awesome` (hero sparkle) and the sidebar section icons on the cards |

## Motion

All gated by `prefers-reduced-motion: no-preference`. Hover lift on cards and buttons. No opacity-only keyframes, no scroll-jacking. The drawer slides in from the left in 180ms and the scrim fades in with it (under reduced motion, both just appear).

## Accessibility checklist

- Body text and labels meet 4.5:1 in both themes (table above).
- Alerts carry an icon and a text label, diffs carry `+` / `-` characters, active nav carries a bar and weight, never color alone.
- Focus uses one `--focus` token everywhere: `3px` Citrine in Dark mode / dark bands, Ink in Light mode / Citrine bands. Full-bevel items preserve their 45-degree `clip-path` with a 5-sided beveled focus frame.
- Icon-only buttons (`menu`, `search`, theme toggle, `close`, copy) need an accessible name.
- The theme toggle works without JS: the OS scheme applies and the button stays hidden.
