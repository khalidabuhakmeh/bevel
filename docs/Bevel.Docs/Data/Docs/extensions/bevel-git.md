---
title: Bevel.Git
description: Fill created and modified dates, commit SHA and contributors from git history with the optional Bevel.Git package and its member markers.
order: 9
since: "0.12"
---

Use Bevel.Git when a page should show when it was first published, when it last changed, or who worked on it. Bevel.Git
reads that from your git history at build time, so you do not repeat it in front matter.

```bash title="Terminal"
dotnet add package Bevel.Git
```

## Set it up

Call it from `IBevelDataStartup.ConfigureServices` (see <xref:content/loaders>). Calling it more than once is safe and
keeps one service.

```csharp title="Data/DataStartup.cs" nocompile
using Bevel.Git;

public sealed class DataStartup : IBevelDataStartup
{
    public void ConfigureServices(
        IServiceCollection services,
        IConfiguration configuration)
        => services.AddBevelGit();
}
```

Bevel.Git is opt-in. Core Bevel never runs git, and nothing in a build runs it until you call `AddBevelGit()`.

## Mark the members you want

Put `[Process<GitMetadata<Post>>]` on the item type. The item type needs a `string SourcePath` member, which Bevel fills for
Markdown files and for per-file JSON, YAML and registered-format datasets. Then mark the members that should receive git
data. Nothing reaches an unmarked member, and there is no fallback by member name.

<Screenshot Src="/img/bevel-git/git-metadata-light.png" Dark="/img/bevel-git/git-metadata-dark.png" Alt="Three-step pipeline diagram showing git commit history for a Markdown file matched by SourcePath, mapped through GitCreated, GitLastModified, GitCommit, and GitContributors attributes into typed ISiteData properties ready for Razor pages, with build-time diagnostics BEVEL140 through BEVEL142." Caption="File commit history mapped into typed record properties at build time." />

```csharp title="Data/Posts/Post.cs"
[DataSource("Posts", "./*.md")]
[Process<GitMetadata<Post>>]
public sealed record Post(string Title, string SourcePath)
{
    [GitCreated] public DateTimeOffset? Published { get; init; }
    [GitLastModified] public DateTimeOffset? Updated { get; init; }
    [GitCommit] public string? Commit { get; init; }
    [GitContributors]
    public IReadOnlyList<GitContributor> Authors
        { get; init; } = [];
}
```

Render the populated git fields directly in any Razor page:

```razor title="Pages/PostPage.razor"
<p class="meta">
  Updated @Post.Updated?.ToString("yyyy-MM-dd")
  · @string.Join(", ", Post.Authors.Select(a => a.Name))
</p>

@code {
  [Parameter, EditorRequired]
  public Post Post { get; set; } = default!;
}
```

| Marker              | Member type                                                                              | Receives                                                       |
|---------------------|------------------------------------------------------------------------------------------|----------------------------------------------------------------|
| `[GitCreated]`      | `DateTimeOffset?`, `DateTimeOffset`, `DateTime?`                                         | The date of the file's oldest commit.                          |
| `[GitLastModified]` | `DateTimeOffset?`, `DateTimeOffset`, `DateTime?`                                         | The date of the file's newest commit.                          |
| `[GitCommit]`       | `string?`                                                                                | The SHA of the newest commit.                                  |
| `[GitContributors]` | `IReadOnlyList<GitContributor>`, `GitContributor[]`, `IReadOnlyList<string>`, `string[]` | The people who changed the file. String forms hold names only. |

The member must have a public setter or `init`. A type with no markers, a marker on an unsupported type, or a member
without a setter fails the build with [[BEVEL140]]. A type with no readable `SourcePath` fails with [[BEVEL141]], and
using `GitMetadata<T>` without `AddBevelGit()` fails with [[BEVEL142]].

> [!NOTE]
> `BevelBuildInfo.Git` serves a different role: the record describes the commit of the build (hash, tag, branch). Bevel.Git describes
> the history of individual source files.

## When a value already exists

By default a value that is already set wins. A date from front matter is kept, and git fills only the members that are
still empty. Set `Overwrite = true` on a marker to let git replace the existing value.

```csharp title="Data/Posts/Post.cs"
public sealed record Post(
    string SourcePath,
    [property: GitLastModified(Overwrite = true)]
    DateTimeOffset? Updated = null);
```

Git never clears a value. When git has no data for a file, the existing value stays.

## Options

| Option               | Default          | What it does                                                                                                                                     |
|----------------------|------------------|--------------------------------------------------------------------------------------------------------------------------------------------------|
| `Enabled`            | `true`           | When `false`, git is never run and every lookup returns nothing.                                                                                 |
| `Timeout`            | 30 seconds       | The longest a single git run may take before it is killed.                                                                                       |
| `PathScope`          | `DatasetFolders` | `DatasetFolders` logs only the folders of datasets that ask for git data, one run per folder. `Repository` logs the whole repository in one run. |
| `Paths`              | empty            | Extra folders (`@/` repo paths or absolute) loaded together with the first scoped run.                                                           |
| `MaxScopeRuns`       | `16`             | The most distinct folders that get their own run. The next folder switches to one repository-wide run.                                           |
| `WarnOnShallowClone` | `true`           | Reports [[BEVEL138]] for a shallow clone.                                                                                                        |
| `Fallback`           | `None`           | `FileTime` uses a file's last write time for both dates when git has no history (no SHA, no contributors).                                       |
| `MaxOutputBytes`     | 128 MB           | The most output read from one run. More is a failure ([[BEVEL139]]).                                                                             |
| `ExcludeBots`        | `true`           | Leaves bot accounts out of contributors.                                                                                                         |
| `IncludeCoAuthors`   | `true`           | Counts `Co-authored-by:` trailers as contributors.                                                                                               |
| `MaxContributors`    | `null`           | The most contributors kept per file after ordering, or `null` for all. Must be positive.                                                         |
| `GitExecutable`      | `git`            | The git program to run. It is found on `PATH` by default.                                                                                        |

## Scope

By default, Bevel.Git logs only the folders of the datasets that ask for git data, so a large repository is not read end
to end. Use `PathScope = GitPathScope.Repository` to read the entire repository history in one run, or `Paths` to add folders. If more than
`MaxScopeRuns` folders are needed, it switches to one run for the repository.

## Shallow clones

A shallow clone has only part of the history. Dates and contributors can then be wrong or incomplete: the created date
is the oldest commit that was fetched. Bevel.Git reports [[BEVEL138]] when it sees one. Many CI systems clone shallow by
default. In GitHub Actions, fetch full history:

```yaml title=".github/workflows/deploy.yml"
-   uses: actions/checkout@v4
    with:
        fetch-depth: 0
```

Or accept the limits and set `WarnOnShallowClone = false`.

## Contributors

A `GitContributor` has a `Name`, an `Email`, and a `Commits` count.

- **Ordering:** most commits first. Ties go to whoever committed to the file first, then by name.
- **`ExcludeBots`** (default `true`) drops `[bot]` accounts, GitHub `noreply` bot identities and the web-flow identity.
- **`IncludeCoAuthors`** (default `true`) counts `Co-authored-by:` trailers as commits. Trailers need git 2.23 or later.
  With an older git, co-authors are skipped.
- **`MaxContributors`** keeps only the first few after ordering.
- **Mailmap:** a `.mailmap` file is applied, so one person with several names or emails counts once. If mapping
  co-authors through `.mailmap` fails, Bevel reports [[BEVEL139]] and omits co-authors for that run; authors are still
  counted.
- **Emails** are always available on `GitContributor`. They are only published if your page renders them, so do not
  output `Email` unless you mean to.

## Limits

- Merge commits are not followed into the file history; only commits that changed the file count.
- Renames are followed within the logged scope, so a moved file keeps its original created date. A file moved in from
  outside the logged scope starts a new history at the move.

## Look up a file yourself

For metadata the markers do not cover, ask `IGitHistory` directly, for example in an `IDatasetProcessor` (the docs site
does this to keep dates for renamed pages).

```csharp title="Data/PageHistory.cs" nocompile
public sealed class PageHistory : IDatasetProcessor<Page>
{
    private readonly IGitHistory _git;

    public PageHistory(IGitHistory git)
    {
        _git = git;
        // Before any lookup, so the first git run
        // collects contributors along with the dates.
        _git.Request(GitFields.Contributors);
    }

    public IReadOnlyList<Page> Process(IReadOnlyList<Page> items)
        => items.Select(p =>
            _git.Find("@/docs/" + p.SourcePath,
                GitFields.Dates | GitFields.Contributors)
                is { } f
                ? p with
                {
                    Updated = f.LastModified,
                    Authors = f.Contributors
                }
                : p).ToList();
}
```

`Find` accepts an `@/` repo path, an absolute path, or a path relative to the dataset being loaded. It returns `null`
when git has no history, and it never throws. `IsAvailable` tells you whether git runs in this project.

### Choose what to read with GitFields

`Find` takes a `GitFields` value that says which data you need. `GitFields` is a flags enum, so combine values with `|`.

| Value                           | What you get                                                            |
|---------------------------------|-------------------------------------------------------------------------|
| `GitFields.Dates` (the default) | `Created`, `LastModified` and `LastCommitSha`. `Contributors` is empty. |
| `GitFields.Contributors`        | The contributors list as well. Dates and the SHA are always filled.     |

Contributors make git print more, so Bevel.Git collects contributors only when a marker or `Find` call requests them:

- `GitMetadata<T>` asks for you when the record has a `[GitContributors]` member.
- When you call `Find` yourself, call `Request(GitFields.Contributors)` in your processor's constructor, as above.
  Processors are created before any dataset loads, so the first git run already includes contributors. `Request` never
  runs git.
- If you skip `Request`, results are still correct: the first `Find` that asks for contributors reads that folder's
  history once more.

### What Find returns

`Find` returns a `GitFileInfo`, or `null` when git has no history for the file:

| Member          | Value                                                                                                                    |
|-----------------|--------------------------------------------------------------------------------------------------------------------------|
| `Created`       | Date of the first commit that touched the file.                                                                          |
| `LastModified`  | Date of the last commit that touched the file.                                                                           |
| `LastCommitSha` | Hash of that last commit. `null` for a date from the file-time fallback.                                                 |
| `Contributors`  | `GitContributor(Name, Email, Commits)` entries, most commits first. Empty unless you asked for `GitFields.Contributors`. |

## Diagnostics

- [[BEVEL138]]: the repository is a shallow clone.
- [[BEVEL139]]: git failed, timed out or printed too much.
- [[BEVEL140]]: no markers, or a marked member has an unsupported type or no setter.
- [[BEVEL141]]: the item type has no readable `SourcePath`.
- [[BEVEL142]]: `AddBevelGit()` was not called.

## Related

- <xref:content/processors>
- <xref:content/datasets>
- <xref:extensions/bevel-formats>
