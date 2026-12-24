---
title: Performance
description: Speed up rebuilds with the incremental prebuild and speed up exports with parallel rendering and workstation GC.
order: 5
since: "0.1"
---

Use this page when `dotnet build` or the export feels slow. Most sites need no changes, and the commands below are for
the ones that do.

```bash title="Terminal"
DOTNET_gcServer=0 dotnet run -c Release -- --bevel-build
```

Two stages can slow down a site: the prebuild during `dotnet build`, and the export. Bevel makes both fast by default. This page
shows you what to change when you need more.

## Fast rebuilds and `dotnet watch`

The prebuild skips itself when nothing has changed, so a second `dotnet build` is quick. The prebuild runs again when any of these inputs change:

- A file under `Data/`, such as `.cs`, `.md` or `.json`.
- A file a data source reads, including files outside `Data/`, and a file added to or removed from a wildcard folder.
- `appsettings*.json` or `bevel.json`.
- The resolved build environment.
- The project file or the prebuild tool.

`dotnet build --no-incremental` and a rebuild also run it. During Development, content and CSS edits reload in memory
without restarting the server (see <xref:get-started/local-development>). For `dotnet watch` rebuilds,
<xref:MSBuild.BevelBuildInfoInWatch> defaults to `false` so watch loops skip spawning `git`.

### Files Bevel cannot see

Bevel does not see databases or APIs. A loader that reads one must run every time:

```xml title="MySite.csproj"
<PropertyGroup>
    <BevelPrebuildAlwaysRun>true</BevelPrebuildAlwaysRun>
</PropertyGroup>
```

A loader that reads a file itself must register it, so editing the file reruns the step:

```csharp title="Data/MyFileLoader.cs" nocompile
public Task<IReadOnlyList<string>> LoadAsync(
    BevelLoadContext context,
    CancellationToken ct = default)
{
    var path = context.ResolvePath("Data/items.txt");
    context.RegisterInputFile(path);          // single file
    // or: context.RegisterInputDirectory(dir);
    // or: context.RegisterRecursiveInputDirectory(dir);
    return Task.FromResult<IReadOnlyList<string>>(
        File.ReadAllLines(path));
}
```

Files you read through `context.Read*Async`, `ReadAllText` and `FileExists` register themselves. In a processor,
`ctx.ReadAllText("@/path")` also registers the file.

> [!WARNING]
> Do not use the clock (`DateTime.Now`) in a loader or processor for time-dependent data. The
> result is frozen in the generated data, and incremental builds reuse it, so it goes stale. Store the value in your
> source data, or set `BevelPrebuildAlwaysRun`.

## Faster exports

An export plans and checks every output path, renders pages, compares with the previous manifest, commits, then cleans
up and writes the manifest.

### Parallel rendering

Pages render at the same time, up to `ExportParallelism`. The default is
`Math.Clamp(Environment.ProcessorCount / 2, 1, 8)`. The files and `.bevel-output.json` are byte-identical for every
value.

```csharp title="Program.cs"
// one page at a time
builder.AddBevel(options => options.ExportParallelism = 1);
```

Each page renders in its own scope, but singletons, static fields and caches are shared. Page components and the
services they call must be thread-safe. If yours are not, set `ExportParallelism = 1`.
See <xref:BevelOptions.ExportParallelism>.

If several pages fail, Bevel throws the error of the first failing route in route order, whatever the timing.

### Use workstation GC

The Web SDK turns on server GC. It suits a busy site, but an export is short-lived and the garbage piles up to
gigabytes. Turn it off for the export and in CI, or cap the heap at 1 GB:

```bash title="Terminal"
DOTNET_gcServer=0 dotnet run -c Release -- --bevel-build
# or
DOTNET_GCHeapHardLimit=0x40000000 \
    dotnet run -c Release -- --bevel-build
```

The publish export (<xref:MSBuild.BevelExportOnPublish>) already starts its child process with `DOTNET_gcServer=0`,
unless you set it. Your published site's GC does not change.

### Measured results

A stress site with 1,000 and 10,000 generated posts, on an Apple M4 Pro with 14 cores, in Release:

<Screenshot Src="/img/performance/export-speed-light.png" Dark="/img/performance/export-speed-dark.png" Alt="Horizontal bar chart comparing sequential and parallel export wall times on an Apple M4 Pro. Exporting 1,000 posts drops from 2,700 ms to 740 ms (73 percent faster), 10,000 posts drops from 28 seconds to 9 seconds (68 percent faster), and the 10,000-post prebuild drops from 8 seconds to 4 seconds (45 percent faster)." Caption="Export and prebuild times on an Apple M4 Pro, sequential versus 7 workers." />

<Screenshot Src="/img/performance/workstation-gc-light.png" Dark="/img/performance/workstation-gc-dark.png" Alt="Horizontal bar chart comparing Server GC and Workstation GC export peak memory on an Apple M4 Pro, alongside automatic parallel prebuild memory savings: exporting 1,000 posts with 7 workers drops from 643 MB to 238 MB (63 percent less), 10,000 posts drops from 3,600 MB to 1,400 MB (61 percent less), and the 10,000-post parallel prebuild drops from 1,900 MB to 1,400 MB (26 percent less)." Caption="Peak export memory with Server GC versus DOTNET_gcServer=0, plus automatic parallel prebuild." />

| Configuration | 1,000 posts | 10,000 posts |
| --- | --- | --- |
| Sequential (`ExportParallelism = 1`), Server GC | 2.5–2.9 s, 765 MB | 27.4–27.9 s, 2.6 GB |
| Sequential (`ExportParallelism = 1`), `DOTNET_gcServer=0` | 2.2–2.8 s, 224 MB | 27.4–28.1 s, 1.0–1.1 GB |
| Parallel (7 workers, default), Server GC | 0.74 s, 643 MB | 8.9–9.2 s, 3.4–3.6 GB |
| Parallel (7 workers, default), `DOTNET_gcServer=0` | 0.84 s, 238 MB | 9.3–9.6 s, 1.4 GB |

Parallel rendering uses more CPU in total, about 1.7 times the user time at 10,000 posts, and a larger heap, which is why
workstation GC matters more for parallel exports. If memory is tight, lower `ExportParallelism`.

### The prebuild

Parallelizing the prebuild cut 10,000-post load time from 7.7 s to 4.2 s and peak memory from 1.9 GB to 1.4 GB automatically — no configuration change is needed.

## Related

- <xref:help/what-bevel-processed>
- <xref:reference/cli-and-environment>
- <xref:reference/msbuild-properties>
