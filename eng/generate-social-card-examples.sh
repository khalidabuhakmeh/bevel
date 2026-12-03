#!/usr/bin/env bash
# Regenerates the committed non-Latin social card examples (Task 18) with the real Bevel.SocialCards package:
#   docs/Bevel.Docs/wwwroot/img/social-card-examples/{arabic,japanese,chinese,emoji,missing-glyphs}.png
#   docs/Bevel.Docs/wwwroot/img/social-card-examples/missing-glyphs.log.txt   (the BEVEL104 warning)
#   docs/Bevel.Docs/wwwroot/img/social-card-styles/{style}.png   (Task 25 gallery: one sample card per preset;
#   re-run whenever a preset's CSS or background changes)
# Content: eng/SocialCardExamples/examples.json. Fonts: eng/subset-social-card-example-fonts.sh (committed output).
set -euo pipefail
ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
dotnet run --project "$ROOT/eng/SocialCardExamples" -c Release
