# Bundled Inter subset

`Inter.woff2` is a Latin + Latin-Ext subset (174,696 bytes, 1732 glyphs, wght/opsz axes kept) of
`docs/Bevel.Docs/wwwroot/fonts/InterVariable.woff2` (Inter v4.1, SIL OFL 1.1, see `Inter-OFL.txt`).

Command (fonttools + brotli in a venv):

    pyftsubset InterVariable.woff2 \
      --unicodes='U+0000-00FF,U+0100-024F,U+1E00-1EFF,U+2000-206F,U+20A0-20CF,U+2190-21FF,U+2212,U+2713,U+2022,U+2122' \
      --layout-features='*' --notdef-outline --notdef-glyph --flavor=woff2 --output-file=Inter.woff2

Cyrillic/Greek/Arabic/CJK are not included: add fonts through `BevelSocialCardOptions.Fonts`.

`--notdef-outline` (+ `--notdef-glyph`) is required: without it `.notdef` is empty and characters no font covers
render as blank gaps instead of visible "missing glyph" boxes.
