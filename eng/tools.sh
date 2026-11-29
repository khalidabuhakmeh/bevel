# Sourced helper: fetch a pinned release tarball into .tools/, verify SHA256 from eng/pagefind.sha256, extract the binary.
# usage: fetch_tool <name> <url-base> <asset-prefix-template with {target}> -> prints path of binary
ENG_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
TOOLS_DIR="$ENG_DIR/../.tools"

host_os_arch() {
  case "$(uname -s)-$(uname -m)" in
    Darwin-arm64) echo "darwin-arm64" ;;
    Darwin-x86_64) echo "darwin-x64" ;;
    Linux-x86_64) echo "linux-x64" ;;
    *) echo "Unsupported platform $(uname -s)-$(uname -m) (supported: macOS arm64/x64, Linux x64)" >&2; return 1 ;;
  esac
}

sha256_of() { if command -v sha256sum >/dev/null; then sha256sum "$1" | cut -d' ' -f1; else shasum -a 256 "$1" | cut -d' ' -f1; fi; }

# fetch_tool <binary> <asset-file> <url> <version>
# Integrity is verified on EVERY call: the cached archive's pinned SHA256 is checked, then the binary is re-extracted
# from it (so a tampered extracted binary is overwritten). Mismatch -> delete, re-download once, then fail closed.
fetch_tool() {
  local bin="$1" asset="$2" url="$3" dir="$TOOLS_DIR/$1-$4"
  local expected; expected="$(grep -E "  ${asset}\$" "$ENG_DIR/pagefind.sha256" | cut -d' ' -f1)"
  [[ -n "$expected" ]] || { echo "No pinned checksum for $asset in eng/pagefind.sha256" >&2; return 1; }
  local attempt actual
  for attempt in 1 2; do
    if [[ -f "$dir/$asset" ]]; then
      actual="$(sha256_of "$dir/$asset")"
      [[ "$actual" == "$expected" ]] && break
      echo "Checksum mismatch for cached $asset (got $actual); discarding" >&2
      rm -rf "$dir"
    fi
    [[ "$attempt" == 2 ]] && { echo "Checksum verification failed for $asset after re-download" >&2; return 1; }
    mkdir -p "$dir"
    curl -fsSL "$url" -o "$dir/$asset" || { rm -rf "$dir"; return 1; }
  done
  find "$dir" -mindepth 1 ! -name "$asset" -delete 2>/dev/null || true
  tar -xzf "$dir/$asset" -C "$dir"
  # Some archives wrap the binary in a folder (lychee); flatten it.
  [[ -f "$dir/$bin" ]] || mv "$(find "$dir" -type f -name "$bin" | head -1)" "$dir/$bin"
  chmod +x "$dir/$bin"
  echo "$dir/$bin"
}
