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
dotnet pack src/Bevel.Csv -c Release -o artifacts        # Bevel.Csv.<version>.nupkg (+ .snupkg)
dotnet pack src/Bevel.Toml -c Release -o artifacts       # Bevel.Toml.<version>.nupkg (+ .snupkg)
dotnet pack src/Bevel.Formats -c Release -o artifacts    # Bevel.Formats.<version>.nupkg (+ .snupkg)
dotnet pack src/Bevel.Templates -c Release -o artifacts  # Bevel.Templates.<version>.nupkg (no symbols package)
./eng/smoke-test.sh                                      # installs the package into a fresh `dotnet new web` app (packs Bevel + Bevel.Markdown, wipes artifacts/)
./eng/template-test.sh                                   # repacks all packages, installs templates into an isolated hive, builds and exports each
```

Six packages are released together at the same version: `Bevel`, `Bevel.Markdown` (opt-in Markdown processors and components), `Bevel.Csv`, `Bevel.Toml`, `Bevel.Formats` (opt-in data formats) and `Bevel.Templates` (`dotnet new bevel`, `dotnet new bevel-blog`).
The templates pin their `Bevel` reference to the pack version at pack time (the literal `BEVEL_PACKAGE_VERSION` in the template
`.csproj` files is replaced while staging), so a template always restores the Bevel it was released with.

The single `Bevel` package contains the library (`lib/net10.0`), the MSBuild integration (`buildTransitive/`) and the
prebuild tool with its dependencies (`tools/net10.0/any/`). `Bevel.Prebuild` is not a NuGet dependency.

## Publishing (one-time setup)

Bevel publishes with [NuGet trusted publishing](https://learn.microsoft.com/nuget/nuget-org/trusted-publishing): GitHub Actions exchanges a short-lived OIDC token for a one-hour NuGet API key. No long-lived secret is stored.

1. On nuget.org, open **Trusted Publishing** and add a policy: Repository Owner `khalidabuhakmeh`, Repository `bevel`, Workflow File `release.yml`, Environment empty.
   The policy is a repo-wide wildcard, so it also covers `Bevel.Markdown`, `Bevel.Csv`, `Bevel.Toml` and `Bevel.Formats`; no per-package policy is needed.
2. Set the repository variable `NUGET_USER` to your nuget.org profile name (not your email): `gh variable set NUGET_USER -R khalidabuhakmeh/bevel`.
3. Until `NUGET_USER` is set, the release workflow builds, tests and creates the GitHub Release but skips the NuGet push (with a notice).

## Cutting a release

```sh
git tag v0.2.0
git push origin v0.2.0
```

`release.yml` builds, tests, packs, runs the smoke test and the template test (which repacks all packages into `artifacts/`, so it must run after the smoke test and before the push), pushes all `.nupkg` files to NuGet (`--skip-duplicate`) and attaches the `.nupkg`/`.snupkg` files to a GitHub Release.

## SDK pin

`global.json` pins SDK `10.0.100` with `rollForward: latestFeature`: builds use the newest installed 10.0.x SDK and never jump to a newer major, matching CI (`10.0.x`). The library targets `net10.0`.

## README screenshots

When the sample's design changes, re-capture `assets/readme/sample-home.png` and `assets/readme/sample-post.png` so the README matches.
