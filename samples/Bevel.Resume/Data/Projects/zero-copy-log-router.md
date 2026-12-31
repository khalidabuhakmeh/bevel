---
title: Zero-Copy Log Router
year: "2026"
metric: 840 ms → 115 ms p99
summary: Replaced allocating JSON ingestion workers with pooled span parsers and bounded channels, sustaining 140K events per second on half the hardware.
order: 1
roleId: northstar-labs
featured: true
skills:
  - .NET
  - Performance
  - Observability
  - Distributed Systems
---
## The problem

Our ingestion cluster spent more CPU time in garbage collection than routing logs. Peak traffic pushed p99 latency past 840 ms, delaying alert rules during incidents when engineers needed fresh telemetry most.

<OutcomeBanner Metric="$19K / mo" Label="Compute saved" Detail="Cut GC pause time by 91% and retired 14 of 28 ingestion nodes." />

## Approach

Instead of deserializing every line into dictionary trees, I wrote a single-pass UTF-8 scanner backed by `ArrayPool<byte>` and `Utf8JsonReader`. Routing metadata (tenant, service, severity) is parsed once into a compact struct; payloads stay sliced in pooled memory until batch flush.

- **Bounded backpressure:** `System.Threading.Channels` with explicit drop-lowest-priority policies kept memory flat under burst load.
- **Shadow replay:** We replayed 4 hours of captured production payloads against both pipelines to verify routing parity byte for byte.
- **Rollout:** Shipped behind a percentage split over 10 days with automatic rollback on dead-letter drift.

## What changed

Engineers stopped sizing alerts around ingestion lag. Compute spend fell by $19K per month, and new parsing rules now ship with benchmark regression gates in CI.
