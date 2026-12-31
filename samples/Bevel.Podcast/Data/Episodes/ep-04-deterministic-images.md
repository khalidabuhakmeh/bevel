---
number: 4
title: Deterministic Image Pipelines
published: 2026-11-10
durationSeconds: 2510
season: 2
guests:
  - kavita-desai
topics:
  - Performance
  - Tooling
summary: Content-hashed WebP encoding, metadata stripping, and keeping CI rebuilds fast when media folders grow large.
artwork: /img/episodes/ep-04.svg
audioFile: /audio/facet-theme.wav
chapters:
  - timestamp: "00:00"
    seconds: 0
    title: Why unstripped JPEGs surprise encoders
  - timestamp: "11:20"
    seconds: 680
    title: Caching responsive WebP variants by content hash
  - timestamp: "26:50"
    seconds: 1610
    title: Light and dark art direction with picture elements
---
## Show notes

Kavita Desai shares practical lessons from optimizing thousands of product and blog photos at build time. We cover aspect-ratio reservation to avoid layout shift, why `sizes` matters more than people think, and how content-addressed caches keep incremental exports fast.

<PullQuote Quote="Encode once, hash the output, and never make your users download a 2,400 px hero into a 360 px card." Attribution="Kavita Desai, Cedar CI" />
