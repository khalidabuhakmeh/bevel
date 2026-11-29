# Releasing Bevel

## Versioning

Versions come from git tags via [MinVer](https://github.com/adamralph/minver); there is no version in any project file.

- Tag format: `v<major>.<minor>.<patch>[-prerelease]`, e.g. `v0.1.0`, `v0.2.0-beta.1`.
- Untagged commits get a pre-release version such as `0.1.0-alpha.0.N` (N = commits since the last tag/start).
- CI checks out with `fetch-depth: 0` so MinVer can see tags. Locally you need a real clone (or `git init`). Outside a git repo the version falls back to `1.0.0`.

## Local pack

```sh
dotnet pack src/Bevel -c Release -o artifacts   # Bevel.<version>.nupkg + .snupkg
./eng/smoke-test.sh                             # installs the package into a fresh `dotnet new web` app
```

The single `Bevel` package contains the library (`lib/net10.0`), the MSBuild integration (`buildTransitive/`) and the
prebuild tool with its dependencies (`tools/net10.0/any/`). `Bevel.Prebuild` is not a NuGet dependency.

## Publishing (one-time setup)

Bevel publishes with [NuGet trusted publishing](https://learn.microsoft.com/nuget/nuget-org/trusted-publishing): GitHub Actions exchanges a short-lived OIDC token for a one-hour NuGet API key. No long-lived secret is stored.

1. On nuget.org, open **Trusted Publishing** and add a policy: Repository Owner `khalidabuhakmeh`, Repository `bevel`, Workflow File `release.yml`, Environment empty.
2. Set the repository variable `NUGET_USER` to your nuget.org profile name (not your email): `gh variable set NUGET_USER -R khalidabuhakmeh/bevel`.
3. Until `NUGET_USER` is set, the release workflow builds, tests and creates the GitHub Release but skips the NuGet push (with a notice).

## Cutting a release

```sh
git tag v0.1.0
git push origin v0.1.0
```

`release.yml` builds, tests, packs, runs the smoke test, pushes to NuGet (`--skip-duplicate`) and attaches the `.nupkg`/`.snupkg` to a GitHub Release (marked pre-release when the tag has a suffix).

## SDK pin

`global.json` pins SDK `10.0.100` with `rollForward: latestFeature`: builds use the newest installed 10.0.x SDK and never jump to a newer major, matching CI (`10.0.x`). The library targets `net10.0`.

## README screenshots

When the sample's design changes, re-capture `assets/readme/sample-home.png` and `assets/readme/sample-post.png` so the README matches.
