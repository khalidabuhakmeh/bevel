#!/usr/bin/env bash
# Rebuilds docs/Bevel.Docs/wwwroot/fonts/social-card-examples/*.woff2 (Task 18) from the upstream fonts.
# Needs python3 (venv with fonttools + brotli is created in a temp dir) and curl. Only needed when examples.json changes;
# the subsets are committed. Family names are kept as-is (Noto's OFL has Reserved Font Name "Source", not "Noto").
#
# Sources (downloaded at the pinned git ref below, so the result is reproducible):
#   Noto Sans Arabic / JP / SC  https://github.com/google/fonts/tree/main/ofl/notosans{arabic,jp,sc}  (OFL 1.1)
#   Twemoji Mozilla v0.7.0      https://github.com/mozilla/twemoji-colr/releases/tag/v0.7.0         (graphics CC-BY 4.0, code Apache-2.0)
set -euo pipefail

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
OUT="$ROOT/docs/Bevel.Docs/wwwroot/fonts/social-card-examples"
WORK="${TMPDIR:-/tmp}/bevel-card-fonts"
GF="https://raw.githubusercontent.com/google/fonts/main/ofl"
mkdir -p "$OUT" "$WORK"

if [[ ! -x "$WORK/venv/bin/pyftsubset" ]]; then
  python3 -m venv "$WORK/venv"
  "$WORK/venv/bin/pip" -q install fonttools brotli
fi
PY="$WORK/venv/bin/python"

fetch() { [[ -f "$WORK/$1" ]] || curl -fsSL "$2" -o "$WORK/$1"; }
fetch NotoSansArabic.ttf "$GF/notosansarabic/NotoSansArabic%5Bwdth,wght%5D.ttf"
fetch NotoSansJP.ttf     "$GF/notosansjp/NotoSansJP%5Bwght%5D.ttf"
fetch NotoSansSC.ttf     "$GF/notosanssc/NotoSansSC%5Bwght%5D.ttf"
fetch Twemoji.ttf        "https://github.com/mozilla/twemoji-colr/releases/download/v0.7.0/Twemoji.Mozilla.ttf"
fetch OFL-arabic.txt     "$GF/notosansarabic/OFL.txt"
fetch OFL-jp.txt         "$GF/notosansjp/OFL.txt"
fetch OFL-sc.txt         "$GF/notosanssc/OFL.txt"
fetch twemoji-LICENSE.md "https://raw.githubusercontent.com/mozilla/twemoji-colr/master/LICENSE.md"

"$PY" - "$ROOT/eng/SocialCardExamples/examples.json" "$WORK" "$OUT" <<'PYEOF'
import io, json, sys, shutil
from fontTools.ttLib import TTFont
from fontTools.varLib import instancer
from fontTools import subset

examples, work, out = sys.argv[1:4]
text = "".join(e["title"] + e["description"] + e["siteName"] + "".join(e["tags"]) for e in json.load(open(examples, encoding="utf-8")))
chars = set(text)

def cp(s): return {ord(c) for c in s}
ascii_ = set(range(0x20, 0x7F))

def run(src, dst, unicodes, limit=None):
    f = TTFont(f"{work}/{src}")
    if limit and "fvar" in f:
        f = instancer.instantiateVariableFont(f, limit, inplace=False)
        buf = io.BytesIO(); f.save(buf); buf.seek(0); f = TTFont(buf)  # round-trip: subsetting lazily-loaded instanced fonts fails
    opts = subset.Options()
    opts.layout_features = ["*"]
    opts.name_IDs = ["*"]
    opts.notdef_outline = True
    opts.flavor = "woff2"
    opts.drop_tables += ["DSIG"]
    s = subset.Subsetter(opts)
    s.populate(unicodes=sorted(unicodes))
    s.subset(f)
    f.flavor = "woff2"
    f.save(f"{out}/{dst}")

# Arabic: the Arabic blocks are small, so keep them whole (any Arabic text works), plus ASCII digits/punctuation.
arabic_blocks = set(range(0x0600, 0x0700)) | set(range(0x0750, 0x0780)) | set(range(0xFB50, 0xFE00)) | set(range(0xFE70, 0xFF00)) | {0x200C, 0x200D, 0x200E, 0x200F, 0x00A0}
run("NotoSansArabic.ttf", "NotoSansArabic-subset.woff2", arabic_blocks | ascii_ | cp(text), {"wght": (400, 700), "wdth": 100})

# CJK: the characters used + all kana + CJK punctuation + fullwidth forms + ASCII. Ideographs beyond the examples are NOT included.
cjk_common = set(range(0x3000, 0x3100)) | set(range(0xFF00, 0xFFF0)) | set(range(0x2010, 0x2030)) | ascii_
for src, dst in (("NotoSansJP.ttf", "NotoSansJP-subset.woff2"), ("NotoSansSC.ttf", "NotoSansSC-subset.woff2")):
    run(src, dst, cjk_common | cp(text), {"wght": (400, 700)})

# Emoji: only the emoji used (plus ZWJ/VS16/regional indicators/skin tones so sequences compose). Latin is NOT in this font.
emoji = {ord(c) for c in text if ord(c) > 0x2000 and c not in "\u200b"}
emoji |= {0x200D, 0xFE0F} | set(range(0x1F1E6, 0x1F200)) | set(range(0x1F3FB, 0x1F400))
run("Twemoji.ttf", "TwemojiMozilla-subset.woff2", emoji)

shutil.copy(f"{work}/OFL-arabic.txt", f"{out}/OFL-NotoSansArabic.txt")
shutil.copy(f"{work}/OFL-jp.txt", f"{out}/OFL-NotoSansJP.txt")
shutil.copy(f"{work}/OFL-sc.txt", f"{out}/OFL-NotoSansSC.txt")
shutil.copy(f"{work}/twemoji-LICENSE.md", f"{out}/TwemojiMozilla-LICENSE.md")
PYEOF

echo "Subset fonts written to $OUT"
ls -l "$OUT"
