---
title: Internals
description: How Bevel orders datasets into layers, embeds dataset resources, stages exports atomically, and tracks prebuild inputs.
order: 6
label: Advanced
labelTone: ink
---

You rarely need this page. Read it when you debug a build, inspect `obj/`, or want to understand how Bevel stores datasets and commits exports safely.

```text title="Build output"
data graph: [Authors, Site] -> [Posts] -> [Posts.Tags] -> [Metrics]
```

## Layers and load order

Bevel builds a graph of every dataset with edges from `[DependsOn]` and `[Reference]`, validates it, and runs datasets in dependency layers. The build prints the result as above.

`LoadOrder` only breaks ties inside a layer. Set it with `[LoadOrder]` on a custom loader or the `LoadOrder` property of `[DataSource]`. It never moves a dataset ahead of one it depends on. See <xref:reference/attributes#loadorder>.

## Embedded dataset resources

Bevel stores each dataset as a UTF-8 JSON file embedded in your assembly as a resource:

```text title="Resource name"
Bevel.Data.<Namespace>.<Dataset>.<hash>.json
```

The prebuild writes the file to `obj/.../Bevel/data/` during `dotnet build`. At run time, Bevel reads each dataset once on first use through a source-generated `System.Text.Json` context, keeping generated C# small regardless of content size. Bevel also reads every dataset back during the build so nothing is lost silently.

## Incremental prebuild inputs

The `BevelPrebuild` MSBuild target skips itself when no input changed. Tracked inputs are:

- `Data/**/*` (all formats), `appsettings*.json`, `bevel.json` and the project file,
- the prebuild tool and generated `.rsp` files,
- the resolved build environment,
- every additional file recorded in `obj/.../Bevel/bevel-inputs.txt` (including files read via `BevelLoadContext.Read*` or registered with `RegisterInputFile`).

The generated `BevelData.g.cs` stays in `Compile` when the target is skipped. Run `dotnet build --no-incremental` or set <xref:MSBuild.BevelPrebuildAlwaysRun> to force a run.

## Export staging and manifest

During `--bevel-build`, Bevel keeps memory bounded and prevents half-written output directories:

- **Staging directory.** Bevel renders each page directly into a sibling staging folder (`.bevel-staging-<id>`), keeping only the path, SHA-256 hash and size in memory. On failure or cancellation, Bevel deletes the staging directory and leaves existing output untouched.
- **Manifest.** `.bevel-output.json` in the output directory records the relative path, SHA-256 hash and `ContentType` of every file Bevel wrote. Subsequent exports move changed files into place, skip unchanged files, and delete stale files that were in the previous manifest unless `CleanOutputDirectory` is `false`.
- **Crash-recovery journal.** Before changing files, Bevel writes `.bevel-output.pending.json` (temp file, then atomic move) containing both the old manifest hashes and planned hashes. If an export dies midway, the next export accepts hashes from the journal to repair itself, while still refusing unrecognized user edits. Bevel removes the journal after writing the final manifest. While a journal exists, Production serving treats exported files as unverified and falls back to live rendering with a warning.
- **Lock file.** `.bevel-output.lock` makes a concurrent second export fail fast.
- **Case sensitivity probe.** When two routes differ only by letter case (`/Foo` and `/foo`), Bevel probes the output directory with a temporary file. On case-insensitive filesystems (macOS and Windows by default) the export fails before writing; on case-sensitive filesystems it writes both and logs a warning.

For the trust boundary and symlink rules around exports, asset folders and caches, see <xref:reference/security>.

## Related

- <xref:reference/security>
- <xref:get-started/how-bevel-works>
- <xref:deploy/exporting>
- <xref:reference/diagnostics>
