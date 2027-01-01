#!/usr/bin/env bash
# Offline internal link check over the exported docs site.
set -euo pipefail
source "$(dirname "${BASH_SOURCE[0]}")/tools.sh"

LYCHEE_VERSION="0.24.2"
SITE="$(cd "${1:-$ENG_DIR/../artifacts/docs-site}" && pwd)"
case "$(host_os_arch)" in
  darwin-arm64) TARGET="aarch64-apple-darwin" ;;
  darwin-x64) TARGET="x86_64-apple-darwin" ;;
  linux-x64) TARGET="x86_64-unknown-linux-gnu" ;;
esac
ASSET="lychee-${TARGET}.tar.gz"
BIN="$(fetch_tool lychee "$ASSET" "https://github.com/lycheeverse/lychee/releases/download/lychee-v${LYCHEE_VERSION}/${ASSET}" "$LYCHEE_VERSION")"

cd "$SITE"
# Builder and visualizer links carry app state in the fragment ("#v=1&s=...", "#v=1&p=..."), not an element id.
"$BIN" --offline --exclude '#v=1&s=' --exclude '#v=1&p=' --no-progress --root-dir "$SITE" --include-fragments --index-files index.html --exclude-path 'pagefind' '**/*.html' '*.html'
