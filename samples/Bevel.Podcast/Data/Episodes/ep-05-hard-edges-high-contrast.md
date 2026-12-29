---
number: 5
title: Hard Edges, High Contrast
published: 2026-11-24
durationSeconds: 2295
season: 2
guests:
  - daniel-reed
topics:
  - Design
  - CSS
  - Accessibility
summary: Why sharp corners, hard offset shadows, and strict contrast tokens beat muddy blurs and low-contrast gray text.
artwork: /img/episodes/ep-05.svg
audioFile: /audio/facet-theme.wav
chapters:
  - timestamp: "00:00"
    seconds: 0
    title: Warm paper backgrounds vs. stark white
  - timestamp: "10:15"
    seconds: 615
    title: Building 45-degree chamfer cuts in pure CSS
  - timestamp: "24:00"
    seconds: 1440
    title: Enforcing 4.5:1 contrast in dual-theme token sets
---
## Show notes

Daniel Reed walks through translating Sketch color variables straight into CSS custom properties without losing WCAG contrast guarantees. We dissect the common failure mode of bright yellow accents used as body text on cream paper.

<PullQuote Quote="If a color looks electric as a button fill, stop before putting it inside a paragraph tag." Attribution="Daniel Reed, Gridline Studio" />

### Links & takeaways

- Keep light and dark tokens symmetric so components rarely need theme overrides
- Pair every status color with an icon or text label
- Gate hover motion behind `prefers-reduced-motion: no-preference`
