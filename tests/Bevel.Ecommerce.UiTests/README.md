# Bevel.Ecommerce.UiTests

Regression tests for `samples/Bevel.Ecommerce` (the fictional "Bevel & Bottle" store). They test the **exported static site** served under a non-root PathBase (`/shop-demo`), the same way it would be hosted on GitHub Pages.

## What runs

| Class | Needs Chromium? | Covers |
| --- | --- | --- |
| `StaticExportTests` | no | every route exists; `catalog.json` equals the front matter (cents, availability, urls); prices/titles/SKUs on pages; Product/Offer JSON-LD; `<picture>`/srcset files exist; every local URL resolves and stays under the PathBase; og/twitter social PNGs exist and are 1200x630; cart/checkout/confirmation `noindex`, not in the sitemap, disallowed in `robots.txt`; Pagefind scope; no-JS HTML fallbacks. |
| `DataValidationTests` | no | Builds **isolated copies** of the sample (`artifacts/ecommerce-test-variants/*`) with edited Markdown: a front matter edit (price, title, availability, category) flows into the catalog, pages, JSON-LD and sitemap; duplicate SKU, missing category, zero/negative/huge/fractional/text price, bad SKU, blank alt, missing photo and non-USD currency each **fail the build**. The live dataset is never touched. |
| `CartTests` | yes | add / change / remove / clear, header count, totals and the free-shipping threshold, quantity limits and typed quantities (fractional, NaN, Infinity, out of range, huge), empty cart, forged add buttons (sold out, unknown, hostile SKU), PathBase storage key and requests, cross-tab updates. |
| `HostileStorageTests` | yes | malformed/hostile `localStorage` (bad JSON, XSS strings, unknown/sold-out SKUs, non-integer/non-finite/out-of-range/duplicate quantities, oversized values, prototype keys), hostile catalog data rendered as text only, unusable catalog prices, the line cap. |
| `ResilienceTests` | yes | blocked storage (getter throws / quota), catalog network failure, 4xx/5xx, garbage and wrong-shape JSON, retry recovery, slow catalog. |
| `CheckoutTests` | yes | success clears the cart only after the simulation, `?fail` keeps it, acknowledgement required, stock changing during processing blocks the order, confirmation direct visit and forged orders are an honest empty state, no PII fields. |
| `NoJavaScriptTests` | yes | browsing with JavaScript disabled; cart/checkout fall back to a message and a way out; 404 status. |
| `AccessibilityTests` | yes | axe (serious/critical) on home, shop, category, product, sold-out product, cart, checkout, confirmation, credits, 404 in light and dark; error states; keyboard use and focus; heading/landmark checks. The Pagefind search trigger has its own test. |
| `ReviewScreenshotTests` | yes | desktop (1440) and mobile (390) full-page screenshots, light and dark, of 12 pages/states, plus a no-horizontal-overflow assertion. |

Browser tests **skip** (not fail) when Playwright's Chromium is not installed, unless `BEVEL_UI_TESTS_REQUIRED=1` (CI), same as `Bevel.Docs.UiTests`. Install once:
`dotnet build tests/Bevel.Ecommerce.UiTests && pwsh tests/Bevel.Ecommerce.UiTests/bin/Debug/net10.0/playwright.ps1 install chromium`.

## Run

```sh
dotnet test tests/Bevel.Ecommerce.UiTests
# or run the test exe directly (xUnit v3 filters):
dotnet run --project tests/Bevel.Ecommerce.UiTests -- -class "*CartTests*"
dotnet run --project tests/Bevel.Ecommerce.UiTests -- -trait "Category=UI"
```

`Bevel.Ecommerce.UiTests` is in `Bevel.slnx`. It does not reference the sample project: the fixture runs the sample as a process.

## Export fixture

`EcommerceSiteFixture` runs once per test run:

1. `dotnet build samples/Bevel.Ecommerce -c Release` (set `BEVEL_ECOMMERCE_NO_BUILD=1` to skip when it is already built).
2. Deletes and recreates `artifacts/ecommerce-test-site`, then exports with `BEVEL_PATH_BASE=/shop-demo`, `Pagefind__Enabled=true` (the real pinned Pagefind binary: needs network on first run, or a warm `BEVEL_PAGEFIND_CACHE`; offline with a cold cache the export and these tests fail rather than skip) and `ASPNETCORE_ENVIRONMENT=Production`. `BEVEL_ECOMMERCE_SITE=<dir>` uses a prebuilt export instead (it must have been made with `BEVEL_PATH_BASE=/shop-demo`).
3. Serves it with Kestrel on a random port under `/shop-demo` (nothing is served outside it; unknown paths return `404.html` with status 404).

## Artifacts (all under the git-ignored `artifacts/`)

- `artifacts/ecommerce-test-site/`: the export under test.
- `artifacts/ecommerce-test-variants/<name>/`: isolated sample copies for `DataValidationTests`.
- `artifacts/ecommerce-review/{desktop|mobile}/{light|dark}/NN-name.png`: review screenshots.
- `artifacts/ecommerce-test-results/`: Playwright trace + screenshot of each failing browser test.

## Limits

- The shared export has a real Pagefind index (trigger axe test and a query/result test). The isolated `DataValidationTests` variant exports keep Pagefind disabled for speed, so they do not cover search.
- Playwright keeps `<noscript>` content inert even with JavaScript disabled; those fallbacks are asserted from the DOM text and the exported HTML, not visually.
- The live 8-second catalog timeout and the 1.4 s fake processing delay are not shortened; the success/failure checkout tests simply wait for them.
- Real-device touch, Safari and Firefox are not covered; screenshots are for human review, not pixel comparison.
