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

<Screenshot Src="/img/deploy/export-pipeline-light.png" Dark="/img/deploy/export-pipeline-dark.png" Alt="Six-step export pipeline matching Bevel staging: probe and lock, stage and validate, journal moves, move and prune, commit manifest and clean up, then run AfterExport hooks." Caption="Staging and journaling protect the previous output folder if validation fails." />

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

1. **Probe & lock.** Bevel acquires `.bevel-output.lock` so concurrent exports fail fast, and probes case sensitivity if two routes differ only by letter case (`/Foo` vs `/foo`).
2. **Stage.** Pages render into a sibling `.bevel-staging-<id>` folder while only paths, SHA-256 hashes, and byte counts stay in memory. Failures or cancellations delete staging and leave existing output untouched.
3. **Journal.** Before modifying files, Bevel atomically writes `.bevel-output.pending.json` with old and planned hashes so an interrupted export can recover safely without overwriting manual edits. While the journal exists, Production serving falls back to live rendering with a warning.
4. **Move & prune.** Changed files move into place, unchanged files are skipped, and stale files from the prior manifest are deleted unless `CleanOutputDirectory` is `false`.
5. **Commit manifest.** `.bevel-output.json` records each written file's relative path, SHA-256 hash, and `ContentType`.
6. **Clean up.** Bevel removes `.bevel-output.pending.json` and releases `.bevel-output.lock`.

`bevel.json` (when present) is tracked as a prebuild input so changing project-level Bevel metadata invalidates the cache. For trust boundaries and symlink rules, see <xref:reference/security>.

## Related

- <xref:reference/security>
- <xref:get-started/how-bevel-works>
- <xref:deploy/exporting>
- <xref:reference/diagnostics>
