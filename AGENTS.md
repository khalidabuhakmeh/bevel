# Agent instructions

## Keep command output small (this is a priority)

Every line a command prints goes into the session and is billed as tokens. CI logs and test output were the main
causes of rising session costs. Follow these rules for every task:

### GitHub Actions: use `eng/ci-status.sh`

```bash
eng/ci-status.sh              # wait for every run on the current HEAD commit, then summarize
eng/ci-status.sh <run-id>     # one specific run
```

It waits without printing anything, then prints one line per run. When a run fails, it adds the failed jobs and steps
and the last 40 lines of the failed-step logs. Exit code: 0 if all runs passed, 1 if any failed, 2 if no runs were found.

- **Never** run `gh run watch` without sending its output to `/dev/null`. Without a terminal it prints the full status
  tree again every few seconds.
- **Never** run `gh run view --log`. If the summary is not enough, use
  `gh run view <id> --log-failed | grep -i -m 20 'error'` or `| tail -n 60`.
- Do not poll with `sleep` loops around `gh run list`/`gh run view`. `eng/ci-status.sh` already waits.

### .NET tests: use `eng/test.sh`

```bash
eng/test.sh                                   # whole solution (Bevel.slnx)
eng/test.sh tests/Bevel.Markdown.Tests        # one project (dotnet test accepts only one)
eng/test.sh tests/Bevel.Markdown.Tests --filter "FullyQualifiedName~TocOutline"
```

It accepts the same arguments as `dotnet test`. It writes the full output to `artifacts/test-logs/` and prints only:
one result line per assembly, build errors with duplicates removed, and failures grouped by error message (count,
message, first source frame, and up to 3 test names). For example, 206 Playwright failures with one shared cause
print as a single 8-line group instead of 1,448 lines.

- **Never** run bare `dotnet test` or `dotnet build` with their full output in the session. Use `eng/test.sh`, or for
  builds `dotnet build <proj> --nologo -v q 2>&1 | grep -E ': (error|warning) ' | sort -u | head -n 30`.
- **Never** add `--logger "console;verbosity=detailed"`, `-v n`, `-v d`, or `-v diag` to a command whose output goes to
  the session. Detailed console logging made a passing run of `Bevel.Markdown.Tests` about 100 times larger (329 bytes to 36 KB).
- To investigate a failure, read the saved log in targeted pieces (`grep -n -A 30 '<TestName>' artifacts/test-logs/<log>`),
  or run that one test again with `--filter`. Do not print the whole log.
- Run the smallest test scope that covers your change first. Run the whole solution once, at the end.

### In general

- Pipe any command that could print more than about 100 lines through `tail`, `head`, or `grep`, or redirect it to a
  file and read only the parts you need.
- Prefer `--json ... --jq` output from `gh` over its tables or logs.

## Documentation graphics (`design.sketch`)

When creating or updating documentation graphics in `design.sketch` (via Sketch MCP on `http://127.0.0.1:31126/mcp`):

- **Brand grammar (`docs/Bevel.Docs/DESIGN.md`)**:
  - Bind every color to a live Color Variable (`Bevel/*` for light, `Bevel Dark/*` for dark; shared `Bevel/Citrine`, `Bevel/Mint`, `Bevel/Ink`). Never hardcode raw hex when a swatch exists.
  - No rounded corners, blur shadows, or gradients. Primary panels use 45° top-right chamfered `ShapePath` polygons with a 3px Inside border and 5–6px hard offset shadow; secondary panels use a quiet 1px `--line` border.
  - Typography: `Inter` (weights 5/6/8/9) and `JetBrainsMono Nerd Font` (weights 5/6).
  - Contrast: WCAG ≥ 4.5:1 on all text. Never place Mint text on White or Citrine text on Paper; use colored swatch squares paired with Ink/Text labels for section headers.
- **Data formatting**:
  - Use **whole numbers** for percentages and KB/MB/time figures (no decimals; use `ms` or `MB` instead of fractional `s` or `GB` when needed, e.g. `2,700 ms → 740 ms`, `3,600 MB → 1,400 MB`). Keep tables for exact values when precision matters.
  - Use **down arrows (`↓`)** for reductions/savings (`↓96%`, `↓143 ms`), never negative minus signs (`−`), paired with `→` for transitions (`665 KB → 26 KB`).
- **Frames, exports, and screenshots**:
  - **One clear idea per graphic.** Avoid stacking KPI cards that repeat the chart right below them, decorative top-right pills, or heavy boxed footer banners. Aim for compact, airy canvases (`960 × 400–530 px`) with generous breathing room.
  - Design Light and Dark pairs at `960 px` wide on a dedicated page per extension/topic in `design.sketch`. Visually verify every frame with `get_screenshot` before exporting.
  - Include the top-right `Brand/Diagram Colophon/Light` or `Brand/Diagram Colophon/Dark` symbol (`[Gem] Bevel | getbevel.dev`, flush right at `x = 924 - width`, aligned with the title row) on blog and documentation diagrams for subtle source attribution and Google Image SEO.
  - Export at `2x` (`1920 px` wide) into `docs/Bevel.Docs/wwwroot/img/<folder>/<name>-{light,dark}.png` and strip metadata chunks with `magick <file> -strip <file>` so `Bevel.Images` generates responsive WebP variants without `BEVEL133`.
  - For live UI captures (such as search modals), prefer clean raw Playwright captures at `1920 px` wide (`960 px` viewport at `deviceScaleFactor: 2`) in Light and Dark themes rather than wrapping them in decorative frames.
  - Embed with `<Screenshot Src="/img/..." Dark="/img/..." Alt="..." Caption="..." />` on its own line outside code fences, following `docs/Bevel.Docs/CONTRIBUTING-DOCS.md` (second-person voice, American English, no stacked headings).
  - Save `design.sketch` after completing each page/phase, then verify with `eng/test.sh tests/Bevel.Docs.Tests` and `./eng/docs-build.sh`.

## Writing and editing (`no-ai-slop`)

For every new or edited blog post, documentation page, and user-facing copy, apply the `no-ai-slop` skill (`/Users/khalidabuhakmeh/.agents/skills/no-ai-slop/SKILL.md` and `eval.md`):

- Preserve Bevel's direct, second-person, American English developer voice (matching `docs/Bevel.Docs/CONTRIBUTING-DOCS.md`).
- Cut banned filler words, empty adverbs, negative listings, binary contrasts, decorative mid-sentence bold, and em-dash crutches.
- Make the minimum effective edit and verify every line against `eval.md` before finishing.
