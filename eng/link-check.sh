#!/usr/bin/env bash
# Offline internal link check over the export, honoring the /bevel/ base path:
# the export is exposed as <tmp>/bevel via symlink and lychee uses <tmp> as root-dir, so /bevel/x resolves to the export.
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

TMP="$(cd "$(mktemp -d)" && pwd -P)"
trap 'rm -rf "$TMP"' EXIT
ln -s "$SITE" "$TMP/bevel"
cd "$TMP"
# Builder links carry app state in the fragment ("#v=1&s=..."), not an element id; SocialCardBuilderLinksTests checks them.
"$BIN" --offline --exclude '#v=1&s=' --no-progress --root-dir "$TMP" --include-fragments --index-files index.html --exclude-path 'bevel/pagefind' 'bevel/**/*.html' 'bevel/*.html'
