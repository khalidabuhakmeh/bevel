# Bevel.Docs.UiTests

Playwright (Chromium) + axe tests against the **exported** docs site (what users get), served by a tiny Kestrel static server under `/bevel`.

- Included in `Bevel.slnx`, but tests **skip** with a clear message when Chromium is not installed, so `dotnet test Bevel.slnx` stays fast/offline-friendly. `BEVEL_UI_TESTS_REQUIRED=1` turns the skip into a failure (CI).
- Install browsers once: `dotnet build tests/Bevel.Docs.UiTests && pwsh tests/Bevel.Docs.UiTests/bin/Debug/net10.0/playwright.ps1 install chromium`
- Run: `dotnet test tests/Bevel.Docs.UiTests` (all UI tests carry `[Trait("Category","UI")]`; filter with `--filter-trait "Category=UI"`).
- Export: the fixture runs `--bevel-build` into its own `artifacts/ui-docs-site` (isolated from the docs pipeline output) once per run if the builder page is missing or older than the builder sources. `BEVEL_DOCS_NO_BUILD=1` requires a prebuilt export; `BEVEL_DOCS_SITE` points at another export (CI uses `artifacts/docs-site`).
- Failures leave traces (`npx playwright show-trace` / trace.playwright.dev) and screenshots in `artifacts/ui-test-results/`.
- Helpers for reuse: `UiTest` (base: skip, trace, color scheme, axe), `BuilderPage` (page object, hash encode/decode, output readers).

## Builder tests (Task 29)

- `SocialCardBuilderUiTests.cs`: controls, presets, contrast readout, safe areas, copy/download per output, share hash round trip, `v=1` backward-compatibility fixtures (`Fixtures/hash-v1-*.txt` + `.expected.json`; never edit them to make a test pass, a changed decode is a breaking change), malformed hashes, upload privacy, keyboard operation, themes, no-JS fallback, and axe on the builder and the whole page (light and dark).
- `SocialCardBuilderEmitTests.cs`: drives the builder for every config in `BuilderConfigs.cs`, writes the emitted files into `tests/Bevel.SocialCards.BuilderFixtures/Generated/` (gitignored), builds that project against `Bevel.SocialCards`, renders each config with the real engine and asserts no BEVEL101-104/107-109, a 1200x630 non-blank PNG, and matching snapshots in `Snapshots/`. Update snapshots with `BEVEL_UPDATE_BUILDER_SNAPSHOTS=1`.
- `SocialCardBuilderFidelityTests.cs`: browser preview (1:1) vs the engine PNG using `GoldenImage` tolerance mode; thresholds are constants at the top of the class (tunable). `DefaultCardStructureTests` compares `DefaultSocialCard.razor` (rendered with `HtmlRenderer`) with the JS port `renderCardHtml`.
- The fixture project is not in `Bevel.slnx` on purpose; the tests build it into `artifacts/builder-fixtures/`.
