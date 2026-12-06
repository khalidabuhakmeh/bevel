---
title: Build information
description: Show the version, commit, branch and CI run of a build in your pages with Data.Build.
order: 12
since: "0.7"
---

Use `Data.Build` to put the version and commit in a footer, so anyone can tell which build they are looking at.


```razor
Built v@Data.Build.Version
(<a href="@Data.Build.Git.CommitUrl">@Data.Build.Git.ShortHash</a>)
· @Data.Build.Git.CommitDate?.ToString("yyyy-MM-dd")
```

Every build records where it came from: the version, the git commit, the toolchain and the CI run. You read it as `Data.Build` in any page, or inject `BevelBuildInfo`. The values are compiled into your assembly, so nothing is read from disk or from the environment when the site runs.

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

Bevel runs `git` once per build, with a 5 second limit, and reads the CI environment variables listed below. Git wins when both have a value. The CI value fills a gap:

- A tag from the CI ref fills a missing `Tag`.
- A branch from the CI ref fills a missing `Branch`, which is how detached checkouts get a branch.
- The CI commit hash fills a missing `Hash`.
- The `SourceRevisionId` MSBuild property is a last resort for the hash, when it looks like a hash.

Bevel reads only these variables: `CI`, the `GITHUB_*` run, ref and sha variables, `TF_BUILD` with the `BUILD_*` and `SYSTEM_*` variables Azure DevOps sets, and the `GITLAB_CI` and `CI_*` pipeline and commit variables. It does not read or record any other environment variable.

## It is compiled in

Bevel writes the values to `obj/<configuration>/<framework>/Bevel/BevelBuildInfo.g.cs` as C# literals. Open it to see exactly what your site contains.

The file has no clock in it. With the same git state, the same CI run and the same properties, the bytes are identical, Bevel does not rewrite the file, and `CoreCompile` stays skipped. A new commit, a new tag, a branch switch or a change in dirty state rewrites it and recompiles your project. That is expected.

> [!NOTE]
> **There is no build time.** `Git.CommitDate` is the timestamp. A wall-clock value would change every build and force a recompile every time. See [Adding a build time yourself](#adding-a-build-time-yourself) if you want one.

## Dependency injection

`BevelBuildInfo` is registered as a singleton, and it is the same instance as `Data.Build`.

```razor
@inject Bevel.BevelBuildInfo Build

<p>@Build.Git.ShortHash</p>
```

## Content counts

`ContentCounts` has one entry for each dataset that is a collection, such as `Posts`. Single-value datasets (a `Site` record, for example) are not counted, and neither are group datasets, which are views of their parent. The counts are computed once, the first time you read them, and that loads the datasets.

```razor
@Data.Build.ContentCounts["Posts"] posts
```

## Turn it off

```xml title="MySite.csproj"
<PropertyGroup>
  <BevelBuildInfo>false</BevelBuildInfo>
</PropertyGroup>
```

Off means fully off. Bevel runs no `git`, writes no file, and removes an old `BevelBuildInfo.g.cs`. `ISiteData` has no `Build` member, and `BevelBuildInfo` is not registered. You can then name a dataset `Build`.

## When something is missing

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

- Credentials are removed from the repository URL before it is written anywhere, including logs. `https://user:token@github.com/o/r.git` and `git@github.com:o/r.git` both become `https://github.com/o/r`.
- Bevel passes your project's values (version, `RepositoryUrl` and so on) to its tool through a small file under `obj/`, never on a command line, so they cannot reach a shell or the build log. The tool removes credentials from the repository URL, in every form (`https://user:token@host/...`, `ssh://token@host/...`, `token@host:owner/repo`), as soon as it reads it. The file holds the URL exactly as your project file has it, so keep credentials out of `RepositoryUrl`.
- The author name is collected, and there is no option to turn that off. There is no email address field. Rendering the name is your choice, so leave it out of your pages if you do not want it published.
- The commit subject and author name come from your repository. Bevel writes them through one escaping routine and never builds code from them, so a hostile commit message cannot change what compiles.

## Adding a build time yourself

Bevel does not record the time of the build. If you want one, add a loader that returns it:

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

It appears as `Data.BuiltAt`. Bevel finds loaders in `Data/` by their interface, as for any <xref:content/loaders>.

> [!WARNING]
> Loaders run only when the prebuild runs, and the prebuild skips itself when no input changed. The value is the time of the last prebuild, not of every build. To refresh it on every build, set `BevelPrebuildAlwaysRun` (<xref:MSBuild.BevelPrebuildAlwaysRun>), which reruns every loader each time.

For a value computed per item, use a processor (<xref:content/processors>). Do not name the dataset `Build` while build info is on. That is `BEVEL125`.

## In dev tools

<Since Version="0.7" />

In Development, the dev tools toolbar shows a build line with the short commit, the branch and a marker when the working tree has uncommitted changes. The **Build** panel on `/_bevel` lists the same values as this page, without author emails. See <xref:help/dev-tools>.

## BEVEL125

A dataset named `Build` collides with `Data.Build`. Rename the dataset, for example `[DataSource("Builds", ...)]`, or turn build information off. See [[BEVEL125]].

## Related

- <xref:MSBuild.BevelBuildInfo>
- <xref:content/loaders>
- <xref:content/build-environment>
- <xref:help/dev-tools>
