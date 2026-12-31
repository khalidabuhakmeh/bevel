---
title: Deterministic Build Graph
year: "2025"
metric: 24 min → 6 min median CI
summary: Unified 38 polyglot repositories behind a content-addressed task runner with local and remote artifact caching.
order: 2
roleId: northstar-labs
featured: true
skills:
  - Tooling
  - Distributed Systems
  - Go
  - Performance
---
## The problem

Pull requests queued for 20 to 40 minutes because every repo rebuilt shared schemas, front-end bundles, and generated SDKs from scratch. Flaky timestamps broke downstream Docker layer caching daily.

<OutcomeBanner Metric="24 min → 6 min" Label="Median CI build time" Detail="82% cache hit rate on pull requests across 38 repositories." />

## Approach

I mapped every build target's declared inputs and outputs into a strict DAG. Each task runs with normalized timestamps, stripped locale noise, and an SHA-256 key computed from its transitive inputs.

- **Hermetic outputs:** Re-running unchanged steps pulls prebuilt tarballs in under 2 seconds.
- **Zero-drift local dev:** Engineers run the exact same graph locally as CI.
- **Actionable tracing:** Every run writes a flat timeline showing the critical path so slow steps cannot hide.

## What changed

Daily merges increased by 34% with no increase in runner fleet size, and release builds became repeatable bit for bit.
