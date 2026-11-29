#!/usr/bin/env bash
# Builds the Pagefind search index over the exported docs site (default artifacts/docs-site).
# Downloads the pinned Pagefind binary into .tools/ (gitignored), verifies SHA256 (eng/pagefind.sha256).
# The index lands in <site>/pagefind/ and is served at /bevel/pagefind/ (the export root *is* the /bevel/ root).
set -euo pipefail
source "$(dirname "${BASH_SOURCE[0]}")/tools.sh"

PAGEFIND_VERSION="1.6.0"
SITE="${1:-$ENG_DIR/../artifacts/docs-site}"
case "$(host_os_arch)" in
  darwin-arm64) TARGET="aarch64-apple-darwin" ;;
  darwin-x64) TARGET="x86_64-apple-darwin" ;;
  linux-x64) TARGET="x86_64-unknown-linux-musl" ;;
esac
ASSET="pagefind-v${PAGEFIND_VERSION}-${TARGET}.tar.gz"
BIN="$(fetch_tool pagefind "$ASSET" "https://github.com/Pagefind/pagefind/releases/download/v${PAGEFIND_VERSION}/${ASSET}" "$PAGEFIND_VERSION")"
"$BIN" --site "$SITE" --force-language en
