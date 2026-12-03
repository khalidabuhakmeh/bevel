# Social card backgrounds (design source)

`social-card-backgrounds.sketch` is the design source for the image-backed starter styles of `Bevel.SocialCards`.
It is a convenience for designers on macOS: **the exported SVG/PNG files (Task 23, `design/social-cards/backgrounds/`) are the primary, editable artefacts** and are what ships in the package. You do not need Sketch to use or change a style.

Page **OG Backgrounds**, one 1200×630 frame per style (x offsets of 1300):

| Frame | Look | Notes |
|---|---|---|
| `mesh` | Deep indigo `#1e1b4b` with soft blurred violet / pink / indigo / cyan color blobs pushed into the corners | Uses Gaussian blur layers: export as **PNG only** (blur does not export to SVG faithfully). |
| `blueprint` | Blue `#0b3d91` with a fine 24px grid (major lines every 120px) and technical drawings only in the margins: rulers top/bottom, dimension arrows, compass arcs, registration marks, set square | Pure vector strokes; exports cleanly to SVG. |
| `geometric` | Warm cream `#fff7ed` with bold flat shapes (orange, amber, teal, rose, ink) stacked on the left/right edges, a sawtooth along the bottom and a dotted rule at the top | Pure vector fills. |
| `bevel` | Paper `#fbf6ee` with the Bevel gem (facets copied from `design.sketch` → `Logo/Gem`, colors Citrine / Citrine Light / Citrine Deep / Ink) cropped at the edges plus a citrine/ink hazard stripe along the bottom | Pure vector. Brand tokens: Paper `#FBF6EE`, Ink `#16161D`, Citrine `#FFC21A`, Citrine Light `#FFEAA6`, Citrine Deep `#C77A00`. |
| `gradient`, `minimal-light`, `minimal-dark` (names end with “(CSS-only reference)”) | Reference frames only | These styles are CSS-only and need no image; do not export these frames. |

Every frame contains a hidden and locked **Safe area** layer: the overlay from `social-card-safe-area.svg`, imported as vector. Show it while designing (unlock → unhide) and hide it again before exporting; hidden layers are not exported.

## Rules (see `SAFE-AREA.md`, frozen)

- Text band x72–1128, y96–576: no busy detail, title ≥ 4.5:1 and muted ≥ 3:1 against every background pixel.
- Logo slots (72,28), (1080,28), (1080,542) 48×48 stay clear; nothing important in the outer ~24px.
- Decoration lives in the margins/corners; no text and no bitmaps (the `bevel` gem is vector).

Measured on the 1× exports of this file (worst pixel in the zone, text colors from each style's `style.css`):

| Style | Title | Muted (description) | Muted (footer) |
|---|---|---|---|
| mesh | 9.31 | 7.32 | 6.95 |
| blueprint | 7.56 | 5.32 | 5.32 |
| geometric | 16.47 | 7.19 | 7.19 |
| bevel | 16.73 | 6.23 | 6.23 |

## Exporting

Exports live in `design/social-cards/backgrounds/` (primary artefacts; use them without Sketch):

| File | Notes |
|---|---|
| `{style}.png` | 1200×630, sRGB truecolor, no ICC/gamma/exif; **the only file embedded in the package** (copied to `src/Bevel.SocialCards/Assets/styles/{style}/background.png`, served at `/_card/bevel/styles/{style}/background.png`) |
| `{style}@2x.png` | 2400×1260, for the starter kit / hi-dpi use |
| `{style}.svg` | `blueprint`, `geometric`, `bevel` only. `mesh` is PNG-only (Gaussian blur). Verified in tests to rasterize like the PNG (mean abs diff < 1/255) |

Budgets: 1× PNG < 200 KB, 2× PNG < 600 KB, SVG < 100 KB, all embedded style files together < 1 MB.

```bash
eng/social-card-assets.sh --check    # anywhere / CI: files present, packaged PNG in sync, budgets
eng/social-card-assets.sh --export   # macOS + Sketch running with this file open and the MCP server on (SKETCH_MCP_URL, default http://localhost:31126/mcp); needs python3 + Pillow
```

`--export` drives Sketch over MCP (`sketch.export` per frame, hidden "Safe area" layers stay out), re-encodes PNGs losslessly with Pillow (`optimize=True`, plain RGB: strips gamma/exif and any ICC profile, and shrinks mesh from 224 KB to 107 KB), copies the 1× PNGs into the package and runs `--check`.
Manual recipe: select the frame in Sketch → Export (PNG 1× and 2×, SVG), then run the Pillow step from the script.

## License and docs

The backgrounds are original work released under the repository license; they use no third-party images or fonts (THIRD-PARTY-NOTICES is unaffected).
The docs gallery images (`docs/Bevel.Docs/wwwroot/img/social-card-styles/{style}.png`) are rendered by the feature itself: re-run `eng/generate-social-card-examples.sh` whenever a preset's CSS or background changes.
The overlay is also copied to `docs/Bevel.Docs/wwwroot/img/social-card-safe-area/` for download; update the copy when the overlay changes.
The card builder serves committed copies in `docs/Bevel.Docs/wwwroot/social-card-builder/` (style backgrounds, Inter, this overlay). `eng/social-card-assets.sh --export` refreshes them; a docs test fails with the exact `cp` command if one drifts.
Docs: `extensions/bevel-socialcards/design` (sections "Styles" and "Design your own background").
