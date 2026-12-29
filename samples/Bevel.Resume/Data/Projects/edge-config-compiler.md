---
title: Edge Config Compiler
year: "2022"
metric: "Under 4 s global propagation"
summary: Replaced mutable config pushes across 36 PoPs with signed, immutable snapshots compiled at release time.
order: 3
roleId: foundry-cloud
featured: true
skills:
  - Rust
  - Distributed Systems
  - Security
  - Tooling
---
## The problem

Tenant routing updates occasionally applied out of order, leaving two regions serving contradictory TLS and rate-limit policies for up to ten minutes.

<OutcomeBanner Metric="Under 4 seconds" Label="36-PoP config propagation" Detail="Signed content-addressed snapshots eliminated partial-apply outages." />

## Approach

We built a compiler that validates every routing rule, emits a compact binary snapshot, and signs the manifest with Ed25519 keys. Edge nodes poll for a monotonically increasing version hash and swap tables atomically in memory.

- **Dry-run verifier:** Runs production traffic fixtures before any publish commits.
- **Instant rollback:** Reverting means pointing the manifest pointer at the previous hash.

## What changed

Configuration-related SEV-2 pages dropped from 11 per year to zero over the following 18 months.
