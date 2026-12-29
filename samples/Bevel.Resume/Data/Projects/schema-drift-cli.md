---
title: Schema Drift CLI
year: "2018"
metric: "0 breaking migrations in 2 yr"
summary: Static analyzer and pull-request gate that diffs SQL migrations against live reader queries before deploy.
order: 4
roleId: lattice-data
featured: false
skills:
  - .NET
  - Storage
  - Tooling
---
## The problem

Rolling deploys regularly tripped over column renames and tightened nullability constraints that looked harmless in review.

<OutcomeBanner Metric="0 incidents" Label="Breaking schema deploys" Detail="Ran on every pull request in under 3 seconds." />

## Approach

The CLI parses migration scripts alongside extracted query plans from integration tests. Whenever a migration drops or narrows a field still referenced by the previous release, CI fails with the exact offending file and line.

## What changed

Teams stopped scheduling midnight maintenance windows for routine table changes and shipped schema updates during normal business hours.
