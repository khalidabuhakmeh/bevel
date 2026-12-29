# Design

Applies a **Swiss Architectural Cobalt Monograph** visual variation on top of Bevel's static site features: cool gallery paper (`#FAF9F7`), international cobalt (`#1D4ED8`), emerald-teal status tags (`#0F766E`), and self-hosted `Space Grotesk` display headings paired with `Inter` body text and `JetBrains Mono` metadata.

- **Hierarchy:** Direct dossier flow (identity → work history linked to case studies → featured case studies → skills, education, and advisory → talks and endorsements → contact) with crisp `2px` corners, hairline `1px` borders, and `2px` cobalt top rules on featured cards.
- **Dark mode & print CV:** Dark mode shifts to deep engineering slate (`#0D1117`) with sky cobalt (`#60A5FA`) and teal (`#2DD4BF`). `/print` always scopes light ink-on-white tokens with cobalt section rules and `@media print` hiding chrome.
- **Avatar:** `wwwroot/img/avatar.svg` (`avatar.png` WebP variants) renders a sapphire-faceted gem-person avatar on cool ice-slate (`#E8EEF7`) with a cobalt lapel accent.
- **Brand mark:** `Components/BrandMark.razor` (standalone `wwwroot/img/logo.svg` and `favicon.svg`) renders a Swiss cobalt `ML` monogram with theme-aware tokens (`#1D4ED8` light, `#60A5FA` dark and colophon).
