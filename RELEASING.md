# Releasing Bevel

## Versioning

Versions come from git tags via [MinVer](https://github.com/adamralph/minver); there is no version in any project file.

- Tag format: `v<major>.<minor>.<patch>`, e.g. `v0.1.0`, `v0.2.0`. Before v1.0.0 releases are plain increments; no preview/beta tags.
- Untagged commits get a pre-release version such as `0.1.0-alpha.0.N` (N = commits since the last tag/start).
- CI checks out with `fetch-depth: 0` so MinVer can see tags. Locally you need a real clone (or `git init`). Outside a git repo the version falls back to `1.0.0`.

## Local pack

```sh
dotnet pack src/Bevel -c Release -o artifacts            # Bevel.<version>.nupkg + .snupkg
dotnet pack src/Bevel.Markdown -c Release -o artifacts   # Bevel.Markdown.<version>.nupkg (+ .snupkg)
dotnet pack src/Bevel.Feeds -c Release -o artifacts      # Bevel.Feeds.<version>.nupkg (+ .snupkg)
dotnet pack src/Bevel.Csv -c Release -o artifacts        # Bevel.Csv.<version>.nupkg (+ .snupkg)
dotnet pack src/Bevel.Toml -c Release -o artifacts       # Bevel.Toml.<version>.nupkg (+ .snupkg)
dotnet pack src/Bevel.Formats -c Release -o artifacts    # Bevel.Formats.<version>.nupkg (+ .snupkg)
dotnet pack src/Bevel.SocialCards -c Release -o artifacts # Bevel.SocialCards.<version>.nupkg (+ .snupkg)
dotnet pack src/Bevel.Pagefind -c Release -o artifacts   # Bevel.Pagefind.<version>.nupkg (+ .snupkg)
dotnet pack src/Bevel.StructuredData -c Release -o artifacts # Bevel.StructuredData.<version>.nupkg (+ .snupkg)
dotnet pack src/Bevel.Images -c Release -o artifacts     # Bevel.Images.<version>.nupkg (+ .snupkg)
dotnet pack src/Bevel.Git -c Release -o artifacts        # Bevel.Git.<version>.nupkg (+ .snupkg)
dotnet pack src/Bevel.Minify -c Release -o artifacts     # Bevel.Minify.<version>.nupkg (+ .snupkg)
dotnet pack src/Bevel.Editor -c Release -o artifacts     # Bevel.Editor.<version>.nupkg (+ .snupkg)
dotnet pack src/Bevel.Templates -c Release -o artifacts  # Bevel.Templates.<version>.nupkg (no symbols package)
./eng/smoke-test.sh                                      # installs the package into a fresh `dotnet new web` app (packs Bevel + Bevel.Markdown + Bevel.SocialCards + Bevel.Images, wipes artifacts/)
./eng/template-test.sh                                   # repacks all packages, installs templates into an isolated hive, builds and exports each
```

Fourteen packages are released together at the same version: `Bevel`, `Bevel.Markdown` (opt-in Markdown processors and components), `Bevel.Feeds` (opt-in RSS, Atom and JSON Feed), `Bevel.Csv`, `Bevel.Toml`, `Bevel.Formats` (opt-in data formats), `Bevel.SocialCards` (opt-in Open Graph card images), `Bevel.Pagefind` (opt-in full-text search), `Bevel.StructuredData` (opt-in schema.org JSON-LD), `Bevel.Images` (opt-in responsive WebP images), `Bevel.Git` (opt-in git dates and contributors), `Bevel.Minify` (opt-in HTML, CSS and JavaScript minification), `Bevel.Editor` (opt-in local-only data editor) and `Bevel.Templates` (`dotnet new bevel`, `dotnet new bevel-blog`, `dotnet new bevel-socialcard`).
The templates pin their `Bevel` reference to the pack version at pack time (the literal `BEVEL_PACKAGE_VERSION` in the template
`.csproj` files is replaced while staging), so a template always restores the Bevel it was released with. The template packages use `VersionOverride` (not `Version`) so they also restore inside a repo whose parent `Directory.Packages.props` turns on central package management.

The single `Bevel` package contains the library (`lib/net10.0`), the MSBuild integration (`buildTransitive/`) and the
prebuild tool with its dependencies (`tools/net10.0/any/`). `Bevel.Prebuild` is not a NuGet dependency.

### Adding a package

A new optional package also needs one docs entry: `docs/Bevel.Docs/Data/Docs/extensions/bevel-<name>.md`, or a folder `bevel-<name>/` with an `_index.md` when it has more than one page, plus one card on `extensions/_index.md`. Recipes and guides for it live inside that entry, never in other sections. See "One extension = one group" in `docs/Bevel.Docs/CONTRIBUTING-DOCS.md`; `ExtensionsStructureTests` enforces it.

## Publishing (one-time setup)

Bevel publishes with [NuGet trusted publishing](https://learn.microsoft.com/nuget/nuget-org/trusted-publishing): GitHub Actions exchanges a short-lived OIDC token for a one-hour NuGet API key. No long-lived secret is stored.

1. On nuget.org, open **Trusted Publishing** and add a policy: Repository Owner `khalidabuhakmeh`, Repository `bevel`, Workflow File `release.yml`, Environment empty.
   The policy is a repo-wide wildcard, so it also covers `Bevel.Markdown`, `Bevel.Feeds`, `Bevel.Csv`, `Bevel.Toml`, `Bevel.Formats`, `Bevel.SocialCards`, `Bevel.Pagefind`, `Bevel.StructuredData`, `Bevel.Images`, `Bevel.Git`, `Bevel.Minify` and `Bevel.Editor`; no per-package policy is needed.
2. Set the repository variable `NUGET_USER` to your nuget.org profile name (not your email): `gh variable set NUGET_USER -R khalidabuhakmeh/bevel`.
3. Until `NUGET_USER` is set, the release workflow builds, tests and creates the GitHub Release but skips the NuGet push (with a notice).

## Cutting a release

The latest release is `v0.16.0` (adds in-process Development live reload over `/_bevel/live` SSE, atomic `ISiteData` swaps, in-place CSS `<link>` swaps, non-fatal `BEVELnnn` error banners, `MetadataUpdateHandler` cache invalidation, `IBevelDataChangeNotifier`, Development `Cache-Control: no-store`, `BevelBuildInfoInWatch`, and `Bevel.Editor` wired into all three sample sites). Patch releases for an older minor line are cut from a `release/<major>.<minor>.x` branch (for example `v0.8.2` from `release/0.8.x`). For a later release, use the next version in the commands below.

```sh
git tag v0.16.0
git push origin v0.16.0
```

`release.yml` builds, tests, packs, runs the smoke test and the template test (which repacks all packages into `artifacts/`, so it must run after the smoke test and before the push), pushes all `.nupkg` files to NuGet (`--skip-duplicate`) and attaches the `.nupkg`/`.snupkg` files to a GitHub Release.

## Social card checks

CI runs the `Bevel.SocialCards` golden image tests on Windows, macOS and Linux (`tests/Bevel.SocialCards.Tests`), runs the `Bevel.Images` WebP goldens (`tests/Bevel.Images.Tests/Golden`) on the same three operating systems, and also runs the docs UI tests. `eng/social-card-assets.sh --check` verifies the committed starter style backgrounds and their size budgets (runs anywhere); `eng/social-card-assets.sh --export` regenerates them and needs Sketch (macOS, maintainers only). The release job skips the UI tests cleanly because no browsers are installed.

## SDK pin

`global.json` pins SDK `10.0.100` with `rollForward: latestFeature`: builds use the newest installed 10.0.x SDK and never jump to a newer major, matching CI (`10.0.x`). The library targets `net10.0`.

## README screenshots

When the sample's design changes, re-capture `assets/readme/sample-home.png` and `assets/readme/sample-post.png` so the README matches.
