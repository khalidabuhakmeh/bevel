#!/usr/bin/env bash
# Social card background assets (Task 23).
#
#   eng/social-card-assets.sh --check    Verify committed assets + size budgets. Runs anywhere (CI); needs only bash + stat.
#   eng/social-card-assets.sh --export   Re-export from design/social-cards/social-card-backgrounds.sketch.
#                                        REQUIRES macOS with Sketch running, that file open, Sketch's MCP server enabled
#                                        (default http://localhost:31126/mcp, override with SKETCH_MCP_URL), curl, python3 + Pillow.
#                                        Exports 1x/2x PNG (+ SVG for vector styles), re-encodes PNGs losslessly as plain sRGB
#                                        truecolor (strips gamma/exif/ICC chunks), copies the 1x PNG into the package, then runs --check.
set -euo pipefail

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
OUT="$ROOT/design/social-cards/backgrounds"
PKG="$ROOT/src/Bevel.SocialCards/Assets/styles"
PNG_STYLES=(mesh blueprint geometric bevel)
SVG_STYLES=(blueprint geometric bevel)   # mesh uses Gaussian blur: PNG only
PNG_MAX=$((200 * 1024))                  # 1x PNG budget (the one embedded in the package)
PNG2X_MAX=$((600 * 1024))                # 2x PNG budget (template / design only)
SVG_MAX=$((100 * 1024))
STYLES_TOTAL_MAX=$((1024 * 1024))        # all embedded style files together

fsize() { stat -f%z "$1" 2>/dev/null || stat -c%s "$1"; }

check() {
  local fail=0 total=0 s f n
  for s in "${PNG_STYLES[@]}"; do
    for f in "$OUT/$s.png" "$OUT/$s@2x.png" "$PKG/$s/background.png"; do
      [[ -f "$f" ]] || { echo "MISSING: $f"; fail=1; continue; }
    done
    [[ -f "$PKG/$s/background.png" ]] || continue
    n=$(fsize "$OUT/$s.png");    (( n < PNG_MAX ))   || { echo "TOO BIG: $s.png is $n bytes (budget < $PNG_MAX)"; fail=1; }
    n=$(fsize "$OUT/$s@2x.png"); (( n < PNG2X_MAX )) || { echo "TOO BIG: $s@2x.png is $n bytes (budget < $PNG2X_MAX)"; fail=1; }
    n=$(fsize "$PKG/$s/background.png"); total=$((total + n))
    (( n < PNG_MAX )) || { echo "TOO BIG: package $s/background.png is $n bytes (budget < $PNG_MAX)"; fail=1; }
    cmp -s "$OUT/$s.png" "$PKG/$s/background.png" || { echo "OUT OF SYNC: $s.png differs from the packaged background.png"; fail=1; }
  done
  for s in "${SVG_STYLES[@]}"; do
    f="$OUT/$s.svg"
    [[ -f "$f" ]] || { echo "MISSING: $f"; fail=1; continue; }
    n=$(fsize "$f"); (( n < SVG_MAX )) || { echo "TOO BIG: $s.svg is $n bytes (budget < $SVG_MAX)"; fail=1; }
  done
  for f in "$PKG"/*/style.css; do total=$((total + $(fsize "$f"))); done
  (( total < STYLES_TOTAL_MAX )) || { echo "TOO BIG: embedded style files total $total bytes (budget < $STYLES_TOTAL_MAX)"; fail=1; }
  if (( fail )); then echo "social-card-assets: FAILED"; return 1; fi
  echo "social-card-assets: OK (embedded styles total $total bytes)"
}

export_assets() {
  [[ "$(uname)" == Darwin ]] || { echo "--export needs macOS with Sketch running" >&2; exit 2; }
  command -v python3 >/dev/null || { echo "python3 with Pillow is required" >&2; exit 2; }
  local url="${SKETCH_MCP_URL:-http://localhost:31126/mcp}" tmp
  tmp="$(mktemp -d)"
  # shellcheck disable=SC2064
  trap "rm -rf '$tmp'" EXIT
  python3 - "$url" "$tmp" "$ROOT/design/social-cards/social-card-backgrounds.sketch" <<'PY'
import json, sys, urllib.request
url, out = sys.argv[1], sys.argv[2]
def call(method, params=None, i=[0]):
    i[0] += 1
    req = urllib.request.Request(url, json.dumps({"jsonrpc": "2.0", "id": i[0], "method": method, "params": params or {}}).encode(),
        {"Content-Type": "application/json", "Accept": "application/json, text/event-stream"})
    return json.load(urllib.request.urlopen(req, timeout=120))
call("initialize", {"protocolVersion": "2025-03-26", "capabilities": {}, "clientInfo": {"name": "social-card-assets", "version": "1"}})
tool = lambda n, a: call("tools/call", {"name": n, "arguments": a})["result"]
for t in ("mcp", "use", "assets"): tool("get_guide", {"topic": t})
info = json.loads(tool("get_document_info", {})["content"][0]["text"])
if info.get("fileName") != "social-card-backgrounds":
    sys.exit("Open design/social-cards/social-card-backgrounds.sketch in Sketch first (frontmost document is %r)" % info.get("fileName"))
script = f"""
const sketch = require('sketch');
const page = sketch.getSelectedDocument().pages.find(p => p.name === 'OG Backgrounds');
for (const n of ['mesh','blueprint','geometric','bevel']) {{
  const f = page.layers.find(l => l.name === n);
  sketch.export(f, {{formats: n === 'mesh' ? ['png'] : ['png','svg'], scales: ['1.0','2.0'], 'save-for-web': true, output: {json.dumps(out)}}});
}}
"""
r = tool("run_code", {"script": script, "targetDocumentID": info["documentID"]})
if r.get("isError"): sys.exit("Sketch export failed: %s" % r)
PY
  mkdir -p "$OUT"
  python3 - "$tmp" "$OUT" <<'PY'
import os, sys
from PIL import Image
src, out = sys.argv[1:3]
for s in ("mesh", "blueprint", "geometric", "bevel"):
    for suf, w in (("", 1200), ("@2x", 2400)):
        im = Image.open(f"{src}/{s}{suf}.png").convert("RGB")   # plain sRGB, drops gamma/exif/ICC
        assert im.width == w, (s, suf, im.size)
        im.save(f"{out}/{s}{suf}.png", "PNG", optimize=True)
    if os.path.exists(f"{src}/{s}.svg"):
        os.replace(f"{src}/{s}.svg", f"{out}/{s}.svg")          # @2x.svg is a duplicate of the 1x
PY
  for s in "${PNG_STYLES[@]}"; do mkdir -p "$PKG/$s"; cp "$OUT/$s.png" "$PKG/$s/background.png"; done
  sync_docs_copies
  check
}

# The docs site serves committed copies (wwwroot/social-card-builder); tests fail if they drift from these sources.
sync_docs_copies() {
  local dest="$ROOT/docs/Bevel.Docs/wwwroot/social-card-builder" s
  for s in "${PNG_STYLES[@]}"; do mkdir -p "$dest/styles/$s"; cp "$PKG/$s/background.png" "$dest/styles/$s/background.png"; done
  mkdir -p "$dest/fonts"
  cp "$ROOT/src/Bevel.SocialCards/Assets/fonts/Inter.woff2" "$ROOT/src/Bevel.SocialCards/Assets/fonts/Inter-OFL.txt" "$dest/fonts/"
  cp "$ROOT/design/social-cards/social-card-safe-area.svg" "$dest/social-card-safe-area.svg"
}

case "${1:---check}" in
  --check) check ;;
  --export) export_assets ;;
  *) echo "usage: $0 [--check|--export]" >&2; exit 2 ;;
esac
