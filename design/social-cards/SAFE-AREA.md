# Social card safe area (FROZEN)

> **Change note 2026-12-03 (styles may inset further):** the zones are the MINIMUM. A style may raise `--card-padding-inline` (left/right text inset, default = `--card-padding`, 72px) for extra clearance from decoration (`geometric` and `bevel` use 112px); it must never go below 72px. Chips can use `--card-chip-border` (default transparent) for a 1px ring.
>
> **Change note 2026-12-03:** bottom-right logo / footer interplay clarified (no zone moved). The footer reserves `--card-logo-size + 24px` = 72px on the inline-end side when the logo is bottom-right, so footer content ends at x1056 and never enters the logo slot. The bottom-right slot is the *inline-end* corner: in `dir=rtl` it is bottom-LEFT (72,542 48×48) and the footer reserves the left 72px instead. Top-left/top-right slots stay physical (y28–76 ends 20px above the title zone at y96: no collision).

Canvas 1200×630. Frozen once merged: background art (Tasks 22/23) is drawn against these zones, so changing them means redrawing every background. Overlay: [`social-card-safe-area.svg`](social-card-safe-area.svg) / [`.png`](social-card-safe-area.png). Source of truth in code: `src/Bevel.SocialCards/Components/social-card.css`.

| Zone | Rectangle (x, y → x, y) | Size | Contents |
|---|---|---|---|
| Outer padding | 72px on all sides | | text/chips never enter the padding band |
| Accent bar | 0,0 → 1200,12 | 1200×12 | `--card-accent` bar (`--card-accent-bar`) |
| Logo (top-left / top-right) | 72,28 → 120,76 / 1080,28 → 1128,76 | 48×48 | only when `--card-logo-image` is set |
| Logo (bottom-right, inline-end) | 1080,542 → 1128,590 (RTL: 72,542 → 120,590) | 48×48 | footer reserves 72px (logo + 24 gap) on that side: footer content spans 72–1056 (RTL: 144–1128) |
| **Title** | 72,96 → 1128,390 | 1056×294 | h1, 68px/1.12, max 3 lines (228px used) |
| **Description** | 72,400 → 1128,500 | 1056×100 | 30px/1.4, max 2 lines (84px used) |
| **Footer** | 72,530 → 1128,576 | 1056×46 | site name, date, tag chips (right-aligned) |
| Decoration only | outside the 72px padding (corners/edges) | | free for background art |

Notes: the description flows directly after the title (24px gap), so with a 3-line title it starts at y≈348, inside the title zone envelope. Treat **x72–1128, y96–576 as one text band**; only the zone gaps (390–400, 500–530) are spare.

## Rules for background art

1. Keep busy detail (patterns, high-contrast shapes, grid lines) out of the text band. Art lives in the decoration area (the 72px edge band, top 96px, bottom 54px) or must be low-contrast (< ±10% luminance variation) inside the band.
2. Luminance under the title zone must keep **≥ 4.5:1** with the preset `--card-text`, and under description/footer text **≥ 3:1** with `--card-muted` (checked by tests against the preset colors and by the Task 24 audit on rendered images).
3. Keep the logo slots (48×48 at the positions above) free of detail.
4. Platforms crop/round corners: avoid essential content in the outer ~24px.
5. Presets set variables only (no per-style markup).

## Starter styles

| Name | Kind | bg | text / muted | accent |
|---|---|---|---|---|
| `minimal-light` (default) | CSS-only | `#ffffff` | `#0f172a` / `#475569` | `#2563eb` |
| `minimal-dark` | CSS-only | `#0b1220` | `#f8fafc` / `#b6c2d4` | `#60a5fa` |
| `gradient` | CSS-only | gradient `#312e81 → #6d28d9 → #be185d` | `#ffffff` / `#f3e8ff` | `#fde047` |
| `mesh` | image (Task 22/23) | `#1e1b4b` | `#ffffff` / `#c7d2fe` | `#a78bfa` |
| `blueprint` | image (Task 22/23) | `#0b3d91` | `#ffffff` / `#bfdbfe` | `#7dd3fc` |
| `geometric` | image (Task 22/23) | `#fff7ed` | `#1c1917` / `#57534e` | `#ea580c` |
| `bevel` | image (Task 22/23) | Paper `#fbf6ee` | Ink `#16161d` / Graphite `#5b5b66` | Citrine `#ffc21a` |

Preset files: `src/Bevel.SocialCards/Assets/styles/{name}/style.css`, served at `/_card/bevel/styles/{name}/style.css`. Image presets will add `--card-bg-image: url("/_card/bevel/styles/{name}/background.png")` plus an embedded resource with that logical name.
