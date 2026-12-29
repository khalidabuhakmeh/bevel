---
number: 6
title: Zero-Runtime Search in Static Docs
published: 2026-12-08
durationSeconds: 2640
season: 2
guests:
  - grace-cho
topics:
  - Search
  - Performance
  - Tooling
summary: How client-side chunked inverted indexes deliver instant search across thousands of static pages without running a search server.
artwork: /img/episodes/ep-06.svg
audioFile: /audio/facet-theme.wav
chapters:
  - timestamp: "00:00"
    seconds: 0
    title: Cold open & why search servers break side projects
  - timestamp: "06:40"
    seconds: 400
    title: Splitting inverted indexes into byte-ranged shards
  - timestamp: "19:15"
    seconds: 1155
    title: Ranking tuning, stemmers, and filter facets
  - timestamp: "34:10"
    seconds: 2050
    title: Accessibility pitfalls in modal search triggers
---
## Show notes

Grace Cho joins Naomi and Ben to unpack how static search tools like Pagefind ship sub-100 KB queries across huge documentation trees. We compare naive single-JSON-file search against chunked WebAssembly indexes and talk through real numbers from production sites.

<PullQuote Quote="The fastest search server is the one you never have to wake up or pay to keep warm." Attribution="Grace Cho, IndexLab" />

### Topics covered

- Designing shard boundaries so typical queries download less than 60 KB
- Marking content boundaries with `data-pagefind-body` and facets with `data-pagefind-filter`
- Testing modal focus return and keyboard navigation without fighting the browser

### Transcript excerpt

> **Naomi:** When people hear "client-side search," they assume the browser downloads a 4 MB JSON blob on page load.
>
> **Grace:** That breaks right around 200 articles. The trick is prefix-hash chunking: the browser fetches only the tiny slice that matches the characters you typed.
