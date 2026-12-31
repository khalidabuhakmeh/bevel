# Design

Applies a **Quiet Clay & Stone Atelier** visual world for a ceramic and print portfolio: warm linen (`#F4EFE7`), deep umber ink (`#211B16`), kiln terracotta (`#9E472A`), and muted moss (`#3F5746`), with a charcoal kiln dark mode (`#14110F` with `#E08963`).

- **Typography:** Self-hosted `Cormorant Garamond` (500–700 + italic accents) for gallery display headings paired with `Plus Jakarta Sans` body text and `JetBrains Mono` for catalog numbers and dimensions.
- **Photography & framing:** Six CC0 Open Access ceramic photographs from The Metropolitan Museum of Art and the Rijksmuseum (`wwwroot/img/works/*.jpg`), matted inside crisp `0px` gallery frames with responsive WebP variants via `Bevel.Images`.
- **Brand mark:** `Components/BrandMark.razor` (standalone `wwwroot/img/logo.svg` and `favicon.svg`) renders a terracotta kiln hanko chop seal.
- **Interactions:** Filterable `/works` catalog and native `<dialog>` lightbox viewer (`wwwroot/js/gallery.js`) supporting `Prev`/`Next`, `←`/`→`/`Esc`, and focus restoration.
