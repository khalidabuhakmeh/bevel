#!/usr/bin/env bash
# Docs site pipeline: build -> static export (Release, PathBase /bevel) -> Pagefind index -> internal link check.
# Output: artifacts/docs-site (deploy this folder as the root of https://khalidabuhakmeh.github.io/bevel/).
set -euo pipefail
ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
PROJ="${DOCS_PROJECT:-$ROOT/docs/Bevel.Docs}"
SITE="${DOCS_SITE:-$ROOT/artifacts/docs-site}"

dotnet build "$PROJ" -c Release --nologo -v q
dotnet run --project "$PROJ" -c Release --no-build --no-launch-profile -- --bevel-build
[[ -f "$SITE/index.html" ]] || { echo "Export missing $SITE/index.html" >&2; exit 1; }
"$ROOT/eng/pagefind.sh" "$SITE"
"$ROOT/eng/link-check.sh" "$SITE"
echo "docs-build OK -> $SITE"
