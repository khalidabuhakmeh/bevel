---
title: Build information
description: Show the version, commit, branch and CI run of a build in your pages with Data.Build.
order: 12
since: "0.7"
---

Use `Data.Build` to put the version and commit in a footer, so anyone can tell which build they are looking at.


```razor title="Components/Footer.razor"
@inject ISiteData Data

Built v@Data.Build.Version
(<a href="@Data.Build.Git.CommitUrl">@Data.Build.Git.ShortHash</a>)
· @Data.Build.Git.CommitDate?.ToString("yyyy-MM-dd")
```

For example, that renders as:

```text
Built v1.2.0 (a1b2c3d) · 2026-04-10
```

Every build records the version, git commit, toolchain, and CI run. Read it from `Data.Build` or inject `BevelBuildInfo`. Values are compiled into your assembly, so nothing reads disk or the environment at run time.

<Screenshot Src="/img/dev-tools/page-light.png" Dark="/img/dev-tools/page-dark.png" Alt="Full /_bevel dev tools dashboard displaying Build, Routes, Data, Config, Last export, Diagnostics, and extension inspector panels." Caption="Inspect generated build metadata and site state inside the /_bevel dashboard during development." />

## What you get

`Data.Build` is a `BevelBuildInfo`. A value is `null` when Bevel could not find it. The git members are `null` outside a git repository, and `Git` itself is never `null`.

| Member | Meaning |
| --- | --- |
| `Version`, `InformationalVersion` | The project's `Version` and informational version. |
| `RepositoryUrl` | The remote as `https://host/owner/repo`, with credentials removed. |
| `Git.Hash`, `Git.ShortHash` | The commit hash, and its first 7 characters. |
| `Git.Tag`, `Git.CommitsSinceTag` | The nearest tag, and how many commits you are past it (`0` on the tag). |
| `Git.Branch` | The branch. `null` for a detached HEAD. |
| `Git.IsDirty` | `true` when tracked files had uncommitted changes. |
| `Git.CommitDate` | When the last commit was made, as a `DateTimeOffset`. |
| `Git.AuthorName`, `Git.Subject` | The author name and the first line of the message (at most 200 characters). |
| `Git.CommitUrl` | A link to the commit on GitHub, GitLab or Azure DevOps. `null` for other hosts. |
| `Toolchain.BevelVersion`, `SdkVersion`, `TargetFramework` | Versions recorded at build time. |
| `Toolchain.RuntimeVersion` | The runtime the site is running on now. This is the one value read at run time. |
| `Ci.Provider`, `RunNumber`, `RunId`, `RunUrl` | The CI run, when the build ran on GitHub Actions, Azure DevOps or GitLab CI. `Ci` is `null` elsewhere. `CI=true` alone gives `Provider = "CI"`. |
| `ContentCounts` | The number of items in each dataset, by dataset name. |
| `Enabled` | `false` only when collecting failed (see below). |

## Where the values come from

Bevel runs `git` once per build, with a 5-second limit, and reads the CI environment variables listed below. Git wins when both have a value. The CI value fills a gap:

- A tag from the CI ref fills a missing `Tag`.
- A branch from the CI ref fills a missing `Branch`, which is how detached checkouts get a branch.
- The CI commit hash fills a missing `Hash`.
- The `SourceRevisionId` MSBuild property is a last resort for the hash, when it looks like a hash.

Bevel reads only these variables: `CI`, the `GITHUB_*` run, ref and sha variables, `TF_BUILD` with the `BUILD_*` and `SYSTEM_*` variables Azure DevOps sets, and the `GITLAB_CI` and `CI_*` pipeline and commit variables. Bevel does not read or record any other environment variable.

## Compiled into your assembly

Bevel writes the values as C# literals to `obj/<configuration>/<framework>/Bevel/BevelBuildInfo.g.cs`. Because no wall-clock timestamp is recorded, identical git and CI state skips recompilation.

> [!NOTE]
> **There is no build time.** `Git.CommitDate` is the commit timestamp. See [Adding a build time yourself](#adding-a-build-time-yourself) if you need the time of the build.

## Dependency injection

`BevelBuildInfo` is registered as a singleton and returns the same instance as `Data.Build`:

```razor title="Components/Footer.razor"
@inject Bevel.BevelBuildInfo Build

<p>@Build.Git.ShortHash</p>
```

## Content counts

`ContentCounts` contains the item count for each collection dataset (excluding single objects and groups). Counts are computed once on first access:

```razor title="Components/Stats.razor"
@inject ISiteData Data

@Data.Build.ContentCounts["Posts"] posts
```

## Turn it off

Add `BevelBuildInfo` to your `.csproj` to disable git inspection and remove `Data.Build`:

```xml title="MySite.csproj"
<PropertyGroup>
  <BevelBuildInfo>false</BevelBuildInfo>
</PropertyGroup>
```

With build info disabled, Bevel runs no `git`, removes any old `BevelBuildInfo.g.cs`, drops `Data.Build`, and lets you name a dataset `Build`.

## When a build-info field is missing

- **No git, or not a repository.** The build succeeds. The git members are `null`, and Bevel prints one `bevel: build info: git unavailable` line.
- **The tool fails.** The build still succeeds. Bevel compiles a small fallback file where `Build.Enabled` is `false` and every other member is empty, even when an older `BevelBuildInfo.g.cs` exists, so old values are never compiled as current. A broken `git` never breaks your build.
- **No datasets.** `Data.Build` hangs off the generated site data. A project without datasets has no generated site data, so it has no `Data.Build`. Bevel does not compile a build-info file for it.
- **Design-time builds** (your editor) never run `git`.

## Shallow clones in CI

CI systems often check out one commit and no tags. Then git has no tag to find, and `Tag` comes from the CI ref only when the run is for a tag. To get the nearest tag and `CommitsSinceTag`, fetch the full history:

```yaml title=".github/workflows/deploy.yml"
- uses: actions/checkout@v4
  with:
    fetch-depth: 0
```

## Privacy

- Credentials are stripped from `RepositoryUrl` before writing to generated code or logs (for example, `https://user:token@github.com/o/r.git` becomes `https://github.com/o/r`). Still avoid placing secrets in your project's `RepositoryUrl`.
- Author emails are never collected. Author names are collected; omit `Git.AuthorName` from your templates if you prefer not to publish it.
- Commit subjects and author names are safely escaped as C# string literals. For details on Bevel's build-time trust boundaries, see <xref:reference/security>.

## Adding a build time yourself

Bevel does not record build time. If you want one, add a loader that returns it:

```csharp title="Data/BuiltAtLoader.cs"
public sealed class BuiltAtLoader : IBevelDataLoader<DateTimeOffset>
{
    public string Name => "BuiltAt";

    public Task<DateTimeOffset> LoadAsync(
        BevelLoadContext context,
        CancellationToken cancellationToken = default)
        => Task.FromResult(DateTimeOffset.UtcNow);
}
```

The loader value appears as `Data.BuiltAt`. Bevel finds loaders in `Data/` by their interface, as for any <xref:content/loaders>.

> [!WARNING]
> Loaders run only when the prebuild runs, and the prebuild skips itself when no input changed. The value is the time of the last prebuild, not of every build. To refresh it on every build, set `BevelPrebuildAlwaysRun` (<xref:MSBuild.BevelPrebuildAlwaysRun>), which reruns every loader each time.

For a value computed per item, use a processor (<xref:content/processors>). Do not name a dataset `Build` while build info is enabled, or the build fails with [[BEVEL125]].

## In dev tools

<Since Version="0.7" />

In Development, the dev tools toolbar shows a build line with the short commit, the branch, and a dirty-tree marker. The **Build** panel on `/_bevel` lists the same fields as this page. See <xref:help/dev-tools>.

## Related

- <xref:MSBuild.BevelBuildInfo>
- <xref:content/loaders>
- <xref:content/build-environment>
- <xref:help/dev-tools>
