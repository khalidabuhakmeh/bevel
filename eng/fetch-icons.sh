#!/usr/bin/env bash
# Regenerates the docs site's Material Symbols Rounded subset font from the manifest.
#   1. Edit docs/Bevel.Docs/wwwroot/fonts/material-symbols.icons.txt (one icon name per line).
#   2. Run eng/fetch-icons.sh. It sorts the manifest (the Google Fonts API needs icon_names alphabetical),
#      fetches the CSS2 API response with a modern browser User-Agent, downloads the woff2 it points at and
#      records the request URL next to the font, and stamps the font's content hash (?v=…) onto the references in
#      wwwroot/css/site.css and Components/App.razor so browsers pick up the new subset. An unknown icon name makes the API return HTTP 400.
set -euo pipefail

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
FONTS="$ROOT/docs/Bevel.Docs/wwwroot/fonts"
MANIFEST="$FONTS/material-symbols.icons.txt"
UA="Mozilla/5.0 (Macintosh; Intel Mac OS X 10_15_7) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/124.0 Safari/537.36"

LC_ALL=C sort -u "$MANIFEST" | grep -v '^[[:space:]]*$' > "$MANIFEST.tmp"
mv "$MANIFEST.tmp" "$MANIFEST"
NAMES="$(paste -sd, "$MANIFEST")"
URL="https://fonts.googleapis.com/css2?family=Material+Symbols+Rounded:opsz,wght,FILL,GRAD@20..48,400,0,0&icon_names=${NAMES}"

CSS="$(curl -fsS -A "$UA" "$URL")" || { echo "Google Fonts rejected the request: an icon name in $MANIFEST is probably not a Material Symbol." >&2; exit 1; }
WOFF="$(printf '%s' "$CSS" | grep -oE 'url\(https://[^)]+\) format\(.woff2.\)' | head -1 | sed -E 's/^url\(//; s/\) format.*//')"
[ -n "$WOFF" ] || { echo "No woff2 URL in the CSS response." >&2; exit 1; }

curl -fsS -A "$UA" -o "$FONTS/material-symbols-rounded.woff2" "$WOFF"
printf '%s\n' "$URL" > "$FONTS/material-symbols-rounded.url.txt"

# Cache-bust: stamp the font's content hash onto every reference (?v=<hash>) so browsers never keep an old subset
# whose ligatures lack a newly added icon (an unknown ligature renders as its name, e.g. "favorite" -> "F").
HASH="$(shasum -a 256 "$FONTS/material-symbols-rounded.woff2" | cut -c1-10)"
for f in "$ROOT/docs/Bevel.Docs/wwwroot/css/site.css" "$ROOT/docs/Bevel.Docs/Components/App.razor"; do
  # Only quoted URLs (url("…") and href="…"), never prose in comments.
  perl -0pi -e "s/material-symbols-rounded\.woff2(\?v=[0-9a-f]+)?(?=\")/material-symbols-rounded.woff2?v=$HASH/g" "$f"
done
echo "Wrote $FONTS/material-symbols-rounded.woff2 ($(wc -l < "$MANIFEST" | tr -d ' ') icons, $(wc -c < "$FONTS/material-symbols-rounded.woff2" | tr -d ' ') bytes)"
